using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Markdig;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using Microsoft.Extensions.Logging;
using NickSpaghetti.Web.Configuration;
using NickSpaghetti.Web.DataAccess;
using NickSpaghetti.Web.Dtos;
using NickSpaghetti.Web.Extensions;
using NickSpaghetti.Web.Models;
using NickSpaghetti.Web.Models.Enums;
using NickSpaghetti.Web.Models.Exceptions;
using NickSpaghetti.Web.Models.Results;
using NickSpaghetti.Web.Services.Orchestrations;

namespace NickSpaghetti.Web.Services;

public sealed partial class BackupImportService(
    IPostDataAccess postDataAccess,
    IProjectDataAccess projectDataAccess,
    ITagDataAccess tagDataAccess,
    IAdminOrchestrationService adminOrchestrationService,
    IProjectService projectService,
    ITagService tagService,
    BackupImportStore store,
    ILogger<BackupImportService> logger) : IBackupImportService
{
    public static readonly long MaxUploadBytes = ByteSize.FromMegabytes(10);
    public static readonly long MaxUncompressedBytes = ByteSize.FromMegabytes(25);
    public static readonly long MultipartFormOverheadBytes = ByteSize.FromKilobytes(64);
    public const int MaxZipEntries = 500;
    public const int MaxTags = 200;
    public static readonly long MaxMarkdownFileBytes = ByteSize.FromKilobytes(512);
    private const int MaxDiffLines = 80;

    private static readonly MarkdownPipeline AstPipeline = new MarkdownPipelineBuilder()
        .UsePipeTables()
        .UseGridTables()
        .UseAutoLinks()
        .UseTaskLists()
        .UseEmphasisExtras()
        .UseFootnotes()
        .UseDefinitionLists()
        .UseAbbreviations()
        .DisableHtml()
        .Build();

    public async ValueTask<BackupImportPreview> PreviewZipAsync(
        string ownerSubject,
        Stream stream,
        string fileName,
        CancellationToken cancellationToken = default)
    {
        string importId = NanoId.NewId();
        List<string> globalErrors = [];
        List<ImportTagPreview> tags = [];
        List<ImportProjectPreview> projects = [];
        List<ImportPostPreview> posts = [];
        ImportManifestInfo? manifest = null;

        try
        {
            using MemoryStream buffered = new();
            await CopyBoundedAsync(stream, buffered, MaxUploadBytes, cancellationToken).ConfigureAwait(false);
            buffered.Position = 0;

            using ZipArchive archive = new(buffered, ZipArchiveMode.Read, leaveOpen: false);
            if (archive.Entries.Count == 0)
            {
                globalErrors.Add("The uploaded .zip archive is empty.");
                return BuildAndStagePreview(ownerSubject, importId, fileName, null, globalErrors, tags, projects, posts);
            }

            if (archive.Entries.Count > MaxZipEntries)
            {
                globalErrors.Add($"Archive contains {archive.Entries.Count} entries (maximum allowed is {MaxZipEntries}).");
                return BuildAndStagePreview(ownerSubject, importId, fileName, null, globalErrors, tags, projects, posts);
            }

            long totalUncompressed = 0;
            string? manifestJson = null;
            string? tagsJson = null;
            HashSet<string> seenPaths = new(StringComparer.OrdinalIgnoreCase);
            List<(string Path, string Content)> postFiles = [];
            List<(string Path, string Content)> projectFiles = [];

            foreach (ZipArchiveEntry entry in archive.Entries)
            {
                string entryPath = entry.FullName;

                if (entryPath.EndsWith('/'))
                {
                    if (IsUnsafePath(entryPath.TrimEnd('/')))
                    {
                        globalErrors.Add($"Unsafe directory path rejected: '{entryPath}'.");
                    }

                    continue;
                }

                if (IsUnsafePath(entryPath))
                {
                    globalErrors.Add($"Unsafe archive entry path rejected: '{entryPath}'.");
                    continue;
                }

                if (!IsAllowedArchivePath(entryPath))
                {
                    globalErrors.Add($"Unexpected file in backup archive rejected: '{entryPath}'. Allowed: manifest.json, tags.json, posts/{{published,drafts}}/*.md, projects/{{published,drafts}}/*.md.");
                    continue;
                }

                if (!seenPaths.Add(entryPath))
                {
                    globalErrors.Add($"Duplicate archive entry rejected: '{entryPath}'.");
                    continue;
                }

                using MemoryStream entryBuffer = new();
                await using Stream entryStream = entry.Open();
                long remaining = MaxUncompressedBytes - totalUncompressed;
                long entryLimit = Math.Min(MaxMarkdownFileBytes, Math.Max(0, remaining));
                if (entryLimit <= 0)
                {
                    globalErrors.Add($"Archive exceeds maximum uncompressed size of {MaxUncompressedBytes / (1024 * 1024)} MB.");
                    return BuildAndStagePreview(ownerSubject, importId, fileName, null, globalErrors, tags, projects, posts);
                }

                long readBytes = await CopyBoundedCountingAsync(entryStream, entryBuffer, entryLimit, cancellationToken).ConfigureAwait(false);
                totalUncompressed += readBytes;
                if (totalUncompressed > MaxUncompressedBytes)
                {
                    globalErrors.Add($"Archive exceeds maximum uncompressed size of {MaxUncompressedBytes / (1024 * 1024)} MB.");
                    return BuildAndStagePreview(ownerSubject, importId, fileName, null, globalErrors, tags, projects, posts);
                }

                if (readBytes > entryLimit)
                {
                    globalErrors.Add($"Entry '{entryPath}' exceeds maximum allowed file size ({MaxMarkdownFileBytes / 1024} KB).");
                    continue;
                }

                string content = Encoding.UTF8.GetString(entryBuffer.GetBuffer(), 0, (int)entryBuffer.Length);

                if (string.Equals(entryPath, "manifest.json", StringComparison.Ordinal))
                {
                    manifestJson = content;
                }
                else if (string.Equals(entryPath, "tags.json", StringComparison.Ordinal))
                {
                    tagsJson = content;
                }
                else if (entryPath.StartsWith("posts/", StringComparison.Ordinal))
                {
                    postFiles.Add((entryPath, content));
                }
                else if (entryPath.StartsWith("projects/", StringComparison.Ordinal))
                {
                    projectFiles.Add((entryPath, content));
                }
            }

            if (manifestJson is null)
            {
                globalErrors.Add("Missing required manifest.json at archive root. Upload a .zip created by Export All, or upload an individual .md file.");
                return BuildAndStagePreview(ownerSubject, importId, fileName, null, globalErrors, tags, projects, posts);
            }

            manifest = ParseAndValidateManifest(manifestJson, globalErrors);
            if (manifest is null)
            {
                return BuildAndStagePreview(ownerSubject, importId, fileName, null, globalErrors, tags, projects, posts);
            }

            // Load existing DB state only after archive + manifest pass validation
            Task<IReadOnlyList<Post>> existingPostsTask = postFiles.Count > 0
                ? postDataAccess.SelectAllAsync(cancellationToken).AsTask()
                : Task.FromResult<IReadOnlyList<Post>>([]);
            Task<IReadOnlyList<Project>> existingProjectsTask = projectFiles.Count > 0
                ? projectDataAccess.SelectAllForExportAsync(cancellationToken).AsTask()
                : Task.FromResult<IReadOnlyList<Project>>([]);
            Task<IReadOnlyList<Tag>> existingTagsTask = tagsJson is not null
                ? tagDataAccess.SelectAllAsync(cancellationToken).AsTask()
                : Task.FromResult<IReadOnlyList<Tag>>([]);
            await Task.WhenAll(existingPostsTask, existingProjectsTask, existingTagsTask).ConfigureAwait(false);

            Dictionary<string, Post> existingPostsBySlug = (await existingPostsTask.ConfigureAwait(false))
                .ToDictionary(p => p.Slug, StringComparer.OrdinalIgnoreCase);
            Dictionary<string, Project> existingProjectsBySlug = (await existingProjectsTask.ConfigureAwait(false))
                .ToDictionary(p => p.Slug, StringComparer.OrdinalIgnoreCase);
            Dictionary<string, Tag> existingTagsBySlug = (await existingTagsTask.ConfigureAwait(false))
                .ToDictionary(t => t.Slug, StringComparer.OrdinalIgnoreCase);

            HashSet<string> seenTagSlugs = new(StringComparer.OrdinalIgnoreCase);
            if (tagsJson is not null)
            {
                ParseTagsJson(tagsJson, existingTagsBySlug, seenTagSlugs, tags, globalErrors);
            }

            HashSet<string> seenProjectSlugs = new(StringComparer.OrdinalIgnoreCase);
            long nextDefaultProjectOrder = existingProjectsBySlug.Count == 0
                ? 1
                : existingProjectsBySlug.Values.Max(p => p.FeaturedOrder) + 1;
            int projectIndex = 0;
            foreach ((string path, string content) in projectFiles)
            {
                ImportProjectPreview parsedProject = ParseProjectMarkdown($"proj-{projectIndex++}", path, content, existingProjectsBySlug, seenProjectSlugs, nextDefaultProjectOrder);
                if (parsedProject.FeaturedOrder >= nextDefaultProjectOrder)
                {
                    nextDefaultProjectOrder = parsedProject.FeaturedOrder + 1;
                }

                projects.Add(parsedProject);
            }

            HashSet<string> seenPostSlugs = new(StringComparer.OrdinalIgnoreCase);
            int postIndex = 0;
            foreach ((string path, string content) in postFiles)
            {
                posts.Add(ParsePostMarkdown($"post-{postIndex++}", path, content, existingPostsBySlug, seenPostSlugs));
            }

            if (manifest.PostsCount != postFiles.Count)
            {
                globalErrors.Add($"Manifest mismatch: expected {manifest.PostsCount} post(s), found {postFiles.Count} file(s) under posts/.");
            }

            if (manifest.ProjectsCount != projectFiles.Count)
            {
                globalErrors.Add($"Manifest mismatch: expected {manifest.ProjectsCount} project(s), found {projectFiles.Count} file(s) under projects/.");
            }

            if (manifest.TagsCount != tags.Count)
            {
                globalErrors.Add($"Manifest mismatch: expected {manifest.TagsCount} tag(s) in tags.json, found {tags.Count}.");
            }
        }
        catch (InvalidOperationException ex)
        {
            globalErrors.Add(ex.Message);
        }
        catch (InvalidDataException)
        {
            globalErrors.Add("The uploaded file is not a valid .zip archive.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogPreviewFailed(logger, fileName, ex);
            globalErrors.Add("Failed to inspect the uploaded archive.");
        }

        return BuildAndStagePreview(ownerSubject, importId, fileName, manifest, globalErrors, tags, projects, posts);
    }

    public async ValueTask<BackupImportPreview> PreviewMarkdownAsync(
        string ownerSubject,
        Stream stream,
        string fileName,
        MarkdownImportKind kind,
        CancellationToken cancellationToken = default)
    {
        string importId = NanoId.NewId();
        List<string> globalErrors = [];
        List<ImportTagPreview> tags = [];
        List<ImportProjectPreview> projects = [];
        List<ImportPostPreview> posts = [];

        try
        {
            using MemoryStream buffered = new();
            await CopyBoundedAsync(stream, buffered, MaxMarkdownFileBytes, cancellationToken).ConfigureAwait(false);
            string content = Encoding.UTF8.GetString(buffered.GetBuffer(), 0, (int)buffered.Length);

            if (kind == MarkdownImportKind.Project)
            {
                IReadOnlyList<Project> existing = await projectDataAccess.SelectAllForExportAsync(cancellationToken).ConfigureAwait(false);
                Dictionary<string, Project> existingBySlug = existing.ToDictionary(p => p.Slug, StringComparer.OrdinalIgnoreCase);
                long nextOrder = existing.Count == 0 ? 1 : existing.Max(p => p.FeaturedOrder) + 1;
                projects.Add(ParseProjectMarkdown("proj-0", fileName, content, existingBySlug, new HashSet<string>(StringComparer.OrdinalIgnoreCase), nextOrder));
            }
            else if (kind == MarkdownImportKind.Post)
            {
                IReadOnlyList<Post> existing = await postDataAccess.SelectAllAsync(cancellationToken).ConfigureAwait(false);
                Dictionary<string, Post> existingBySlug = existing.ToDictionary(p => p.Slug, StringComparer.OrdinalIgnoreCase);
                posts.Add(ParsePostMarkdown("post-0", fileName, content, existingBySlug, new HashSet<string>(StringComparer.OrdinalIgnoreCase)));
            }
            else
            {
                globalErrors.Add("For single .md uploads, select 'single .md -> post' or 'single .md -> project' before previewing.");
            }
        }
        catch (InvalidOperationException ex)
        {
            globalErrors.Add(ex.Message);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogPreviewFailed(logger, fileName, ex);
            globalErrors.Add("Failed to parse the uploaded Markdown file.");
        }

        return BuildAndStagePreview(ownerSubject, importId, fileName, null, globalErrors, tags, projects, posts);
    }

    public async ValueTask<BackupImportApplyResult> ApplyAsync(
        string ownerSubject,
        string importId,
        ImportApplySelection selection,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(importId) || !store.TryTake(ownerSubject, importId, out BackupImportPreview? preview) || preview is null)
        {
            return new BackupImportApplyResult(
                Success: false,
                FatalError: "This import session expired, belongs to another user, or was already applied. Please upload your file again.",
                0, 0, 0, 0, 0, 0, 0, 0, []);
        }

        if (preview.GlobalErrors.Count > 0)
        {
            return new BackupImportApplyResult(
                Success: false,
                FatalError: "Cannot apply an import with archive-level errors. Fix the archive and re-upload.",
                0, 0, 0, 0, 0, 0, 0, 0, preview.GlobalErrors);
        }

        int tagsCreated = 0, tagsReused = 0;
        int projectsCreated = 0, projectsOverwritten = 0, projectsSkipped = 0;
        int postsCreated = 0, postsOverwritten = 0, postsSkipped = 0;
        List<string> errors = [];

        // 1. Tags
        foreach (ImportTagPreview tag in preview.Tags)
        {
            if (tag.Status == ImportItemStatus.Duplicate)
            {
                tagsReused++;
                continue;
            }

            if (tag.Status != ImportItemStatus.New || !selection.SelectedNewTagSlugs.Contains(tag.Slug))
            {
                continue;
            }

            TagResult result = await tagService.CreateAsync(tag.Name, cancellationToken).ConfigureAwait(false);
            if (result.Value is Tag)
            {
                tagsCreated++;
            }
            else if (result.Value is TagValidationException ex)
            {
                if (ex.DetailMessage.Contains("already exists", StringComparison.OrdinalIgnoreCase))
                {
                    tagsReused++;
                }
                else
                {
                    errors.Add($"Tag '{tag.Name}': {ex.DetailMessage}");
                }
            }
            else
            {
                errors.Add($"Tag '{tag.Name}': failed to save.");
            }
        }

        // 2. Projects (always Publish: false -> draft!)
        HashSet<string> usedProjectSlugs = preview.Projects.Count > 0
            ? (await projectDataAccess.SelectAllAsync(cancellationToken).ConfigureAwait(false))
                .Select(p => p.Slug)
                .ToHashSet(StringComparer.OrdinalIgnoreCase)
            : new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (ImportProjectPreview proj in preview.Projects)
        {
            if (proj.Status == ImportItemStatus.Error)
            {
                continue;
            }

            if (proj.Status == ImportItemStatus.New)
            {
                if (!selection.SelectedNewProjectKeys.Contains(proj.Key))
                {
                    projectsSkipped++;
                    continue;
                }

                CreateProjectRequest req = new(
                    proj.Slug, proj.Name, proj.Tagline, proj.DescriptionMarkdown,
                    proj.Category, proj.RepoUrl, proj.LiveUrl, proj.TechTagsCsv,
                    proj.FeaturedOrder, proj.CoverImageUrl, false);
                ProjectResult res = await projectService.CreateAsync(req, cancellationToken).ConfigureAwait(false);
                if (res.Value is Project created)
                {
                    usedProjectSlugs.Add(created.Slug);
                    projectsCreated++;
                }
                else
                {
                    errors.Add($"Project '{proj.SourcePath}': {FormatProjectError(res)}");
                }
            }
            else if (proj.Status == ImportItemStatus.Duplicate)
            {
                DuplicateResolution resolution = selection.ProjectDuplicateResolutions.GetValueOrDefault(proj.Key, DuplicateResolution.Skip);
                if (resolution == DuplicateResolution.Skip)
                {
                    projectsSkipped++;
                }
                else if (resolution == DuplicateResolution.OverwriteAsDraft && proj.ExistingId is not null)
                {
                    CreateProjectRequest req = new(
                        proj.Slug, proj.Name, proj.Tagline, proj.DescriptionMarkdown,
                        proj.Category, proj.RepoUrl, proj.LiveUrl, proj.TechTagsCsv,
                        proj.FeaturedOrder, proj.CoverImageUrl, false);
                    ProjectResult res = await projectService.UpdateAsync(proj.ExistingId, req, cancellationToken).ConfigureAwait(false);
                    if (res.Value is Project)
                    {
                        projectsOverwritten++;
                    }
                    else
                    {
                        errors.Add($"Project '{proj.SourcePath}': {FormatProjectError(res)}");
                    }
                }
                else if (resolution == DuplicateResolution.ImportAsCopy)
                {
                    string copySlug = AllocateCopySlug(proj.Slug, usedProjectSlugs);
                    CreateProjectRequest req = new(
                        copySlug, proj.Name, proj.Tagline, proj.DescriptionMarkdown,
                        proj.Category, proj.RepoUrl, proj.LiveUrl, proj.TechTagsCsv,
                        proj.FeaturedOrder, proj.CoverImageUrl, false);
                    ProjectResult res = await projectService.CreateAsync(req, cancellationToken).ConfigureAwait(false);
                    if (res.Value is Project created)
                    {
                        usedProjectSlugs.Add(created.Slug);
                        projectsCreated++;
                    }
                    else
                    {
                        errors.Add($"Project '{proj.SourcePath}': {FormatProjectError(res)}");
                    }
                }
            }
        }

        // 3. Posts (always Publish: false -> draft!)
        HashSet<string> usedPostSlugs = preview.Posts.Count > 0
            ? (await postDataAccess.SelectAllAsync(cancellationToken).ConfigureAwait(false))
                .Select(p => p.Slug)
                .ToHashSet(StringComparer.OrdinalIgnoreCase)
            : new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (ImportPostPreview post in preview.Posts)
        {
            if (post.Status == ImportItemStatus.Error)
            {
                continue;
            }

            string tagsCsv = string.Join(", ", post.Tags);

            if (post.Status == ImportItemStatus.New)
            {
                if (!selection.SelectedNewPostKeys.Contains(post.Key))
                {
                    postsSkipped++;
                    continue;
                }

                CreatePostRequest req = new(
                    post.Slug, post.Title, post.Summary, post.BodyMarkdown,
                    post.Category, post.CoverImageUrl, false);
                AdminPostMutationResult res = await adminOrchestrationService.CreatePostWithTagsAsync(req, tagsCsv, cancellationToken).ConfigureAwait(false);
                if (res.Value is Post created)
                {
                    usedPostSlugs.Add(created.Slug);
                    postsCreated++;
                }
                else
                {
                    errors.Add($"Post '{post.SourcePath}': {FormatPostError(res)}");
                }
            }
            else if (post.Status == ImportItemStatus.Duplicate)
            {
                DuplicateResolution resolution = selection.PostDuplicateResolutions.GetValueOrDefault(post.Key, DuplicateResolution.Skip);
                if (resolution == DuplicateResolution.Skip)
                {
                    postsSkipped++;
                }
                else if (resolution == DuplicateResolution.OverwriteAsDraft && post.ExistingId is not null)
                {
                    CreatePostRequest req = new(
                        post.Slug, post.Title, post.Summary, post.BodyMarkdown,
                        post.Category, post.CoverImageUrl, false);
                    AdminPostMutationResult res = await adminOrchestrationService.UpdatePostWithTagsAsync(post.ExistingId, req, tagsCsv, cancellationToken).ConfigureAwait(false);
                    if (res.Value is Post)
                    {
                        postsOverwritten++;
                    }
                    else
                    {
                        errors.Add($"Post '{post.SourcePath}': {FormatPostError(res)}");
                    }
                }
                else if (resolution == DuplicateResolution.ImportAsCopy)
                {
                    string copySlug = AllocateCopySlug(post.Slug, usedPostSlugs);
                    CreatePostRequest req = new(
                        copySlug, post.Title, post.Summary, post.BodyMarkdown,
                        post.Category, post.CoverImageUrl, false);
                    AdminPostMutationResult res = await adminOrchestrationService.CreatePostWithTagsAsync(req, tagsCsv, cancellationToken).ConfigureAwait(false);
                    if (res.Value is Post created)
                    {
                        usedPostSlugs.Add(created.Slug);
                        postsCreated++;
                    }
                    else
                    {
                        errors.Add($"Post '{post.SourcePath}': {FormatPostError(res)}");
                    }
                }
            }
        }

        return new BackupImportApplyResult(
            Success: errors.Count == 0,
            FatalError: null,
            tagsCreated,
            tagsReused,
            projectsCreated,
            projectsOverwritten,
            projectsSkipped,
            postsCreated,
            postsOverwritten,
            postsSkipped,
            errors);
    }

    private BackupImportPreview BuildAndStagePreview(
        string ownerSubject,
        string importId,
        string fileName,
        ImportManifestInfo? manifest,
        List<string> globalErrors,
        List<ImportTagPreview> tags,
        List<ImportProjectPreview> projects,
        List<ImportPostPreview> posts)
    {
        BackupImportPreview preview = new(importId, fileName, manifest, globalErrors, tags, projects, posts);
        if (globalErrors.Count == 0 && preview.HasActionableItems)
        {
            store.Save(ownerSubject, preview);
        }

        return preview;
    }

    private static ImportManifestInfo? ParseAndValidateManifest(string json, List<string> globalErrors)
    {
        try
        {
            using JsonDocument doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                globalErrors.Add("manifest.json must be a JSON object.");
                return null;
            }

            JsonElement root = doc.RootElement;
            string? schema = root.TryGetProperty("schema", out JsonElement schemaEl) && schemaEl.ValueKind == JsonValueKind.String
                ? schemaEl.GetString()
                : null;
            if (!string.Equals(schema, PostExportService.BackupSchema, StringComparison.Ordinal))
            {
                globalErrors.Add($"Unsupported manifest.json schema '{schema ?? "(missing)"}'. Expected '{PostExportService.BackupSchema}'.");
                return null;
            }

            if (!root.TryGetProperty("formatVersion", out JsonElement versionEl) || !versionEl.TryGetInt32(out int version))
            {
                globalErrors.Add("manifest.json is missing integer 'formatVersion'.");
                return null;
            }

            if (version != PostExportService.CurrentFormatVersion)
            {
                globalErrors.Add($"Unsupported backup formatVersion '{version}'. Supported version: {PostExportService.CurrentFormatVersion}.");
                return null;
            }

            string? exportedAt = root.TryGetProperty("exportedAt", out JsonElement exportedAtEl) && exportedAtEl.ValueKind == JsonValueKind.String
                ? exportedAtEl.GetString()
                : null;
            if (string.IsNullOrWhiteSpace(exportedAt) || !DateTimeOffset.TryParse(exportedAt, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out _))
            {
                globalErrors.Add("manifest.json 'exportedAt' must be a valid ISO-8601 timestamp.");
                return null;
            }

            if (!root.TryGetProperty("counts", out JsonElement countsEl) || countsEl.ValueKind != JsonValueKind.Object)
            {
                globalErrors.Add("manifest.json is missing 'counts' object.");
                return null;
            }

            if (!countsEl.TryGetProperty("posts", out JsonElement postsEl) || !postsEl.TryGetInt32(out int postsCount) || postsCount < 0
                || !countsEl.TryGetProperty("projects", out JsonElement projectsEl) || !projectsEl.TryGetInt32(out int projectsCount) || projectsCount < 0
                || !countsEl.TryGetProperty("tags", out JsonElement tagsEl) || !tagsEl.TryGetInt32(out int tagsCount) || tagsCount < 0)
            {
                globalErrors.Add("manifest.json 'counts' must contain non-negative integers for posts, projects, and tags.");
                return null;
            }

            return new ImportManifestInfo(schema!, version, exportedAt, postsCount, projectsCount, tagsCount);
        }
        catch (JsonException ex)
        {
            globalErrors.Add($"Malformed manifest.json: {ex.Message}");
            return null;
        }
    }

    private static void ParseTagsJson(
        string json,
        Dictionary<string, Tag> existingBySlug,
        HashSet<string> seenTagSlugs,
        List<ImportTagPreview> results,
        List<string> globalErrors)
    {
        try
        {
            using JsonDocument doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Array)
            {
                globalErrors.Add("tags.json must be a JSON array.");
                return;
            }

            int index = 0;
            foreach (JsonElement item in doc.RootElement.EnumerateArray())
            {
                index++;
                if (index > MaxTags)
                {
                    globalErrors.Add($"tags.json exceeds maximum allowed tag count ({MaxTags}).");
                    return;
                }

                List<string> errors = [];
                if (item.ValueKind != JsonValueKind.Object)
                {
                    results.Add(new ImportTagPreview($"(item #{index})", string.Empty, ImportItemStatus.Error, ["Tag entry must be a JSON object."]));
                    continue;
                }

                string name = item.TryGetProperty("name", out JsonElement nameEl) && nameEl.ValueKind == JsonValueKind.String
                    ? (nameEl.GetString() ?? string.Empty).Trim()
                    : string.Empty;

                if (string.IsNullOrWhiteSpace(name) || name.Length > 48)
                {
                    errors.Add("Tag 'name' is required (max 48 chars).");
                }
                else if (!IsValidSingleTagName(name))
                {
                    errors.Add($"Tag '{name}' contains invalid characters (allowed: letters, numbers, #, +, _, -).");
                }

                string slug = TagService.ToSlug(name);
                if (string.IsNullOrWhiteSpace(slug))
                {
                    errors.Add("Tag produces an empty slug.");
                }
                else if (!seenTagSlugs.Add(slug))
                {
                    errors.Add($"Duplicate tag slug '{slug}' in tags.json.");
                }

                if (errors.Count > 0)
                {
                    results.Add(new ImportTagPreview(name, slug, ImportItemStatus.Error, errors));
                    continue;
                }

                ImportItemStatus status = existingBySlug.ContainsKey(slug)
                    ? ImportItemStatus.Duplicate
                    : ImportItemStatus.New;
                results.Add(new ImportTagPreview(name, slug, status, []));
            }
        }
        catch (JsonException ex)
        {
            globalErrors.Add($"Malformed tags.json: {ex.Message}");
        }
    }

    private static ImportPostPreview ParsePostMarkdown(
        string key,
        string sourcePath,
        string content,
        Dictionary<string, Post> existingBySlug,
        HashSet<string> seenSlugs)
    {
        List<string> errors = [];
        (Dictionary<string, string> meta, IReadOnlyList<string> tags, string body, string? fmError) = ParseFrontmatter(content);
        if (fmError is not null)
        {
            errors.Add(fmError);
        }

        string slug = meta.GetValueOrDefault("slug", string.Empty).Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(slug))
        {
            slug = Path.GetFileNameWithoutExtension(sourcePath).Trim().ToLowerInvariant();
        }

        string title = meta.GetValueOrDefault("title", string.Empty).Trim();
        string summary = meta.GetValueOrDefault("summary", string.Empty).Trim();
        string category = meta.GetValueOrDefault("category", string.Empty).Trim().ToLowerInvariant();
        string? coverImageUrl = NormalizeOptional(meta.GetValueOrDefault("cover_image_url"));

        if (!IsValidSlug(slug))
        {
            errors.Add("Slug must be lowercase alphanumeric and hyphens (1-128 chars).");
        }
        else if (!seenSlugs.Add(slug))
        {
            errors.Add($"Duplicate post slug '{slug}' inside the uploaded archive.");
        }

        if (string.IsNullOrWhiteSpace(title) || title.Length > 200)
        {
            errors.Add("Frontmatter 'title' is required (max 200 chars).");
        }

        if (string.IsNullOrWhiteSpace(summary) || summary.Length > 500)
        {
            errors.Add("Frontmatter 'summary' is required (max 500 chars).");
        }

        if (!PostCategories.IsValid(category))
        {
            string allowed = string.Join(", ", PostCategories.All.Select(c => c.Slug));
            errors.Add($"Invalid 'category' '{category}'. Must be one of: {allowed}.");
        }

        if (string.IsNullOrWhiteSpace(body))
        {
            errors.Add("Markdown body cannot be empty.");
        }

        if (coverImageUrl is not null && !IsHttpsUrl(coverImageUrl))
        {
            errors.Add($"Frontmatter 'cover_image_url' must be a valid https:// URL (got '{coverImageUrl}').");
        }

        foreach (string tag in tags)
        {
            if (tag.Length > 48 || !IsValidSingleTagName(tag))
            {
                errors.Add($"Invalid tag '{tag}' in frontmatter 'tags'.");
            }
        }

        ValidateMarkdownLinksAndImages(body, errors);

        if (errors.Count > 0)
        {
            return new ImportPostPreview(key, sourcePath, slug, title, summary, category, body, coverImageUrl, tags, ImportItemStatus.Error, null, null, false, null, [], [], errors);
        }

        if (existingBySlug.TryGetValue(slug, out Post? existing))
        {
            List<ImportFieldDiff> metaDiffs = BuildPostMetaDiffs(existing, title, summary, category, coverImageUrl);
            List<ImportDiffLine> bodyDiff = ComputeLineDiff(existing.BodyMarkdown ?? string.Empty, body);
            return new ImportPostPreview(
                key, sourcePath, slug, title, summary, category, body, coverImageUrl, tags,
                ImportItemStatus.Duplicate, existing.Id, existing.Title, existing.IsPublished == 1, existing.UpdatedAt, metaDiffs, bodyDiff, []);
        }

        return new ImportPostPreview(key, sourcePath, slug, title, summary, category, body, coverImageUrl, tags, ImportItemStatus.New, null, null, false, null, [], [], []);
    }

    private static ImportProjectPreview ParseProjectMarkdown(
        string key,
        string sourcePath,
        string content,
        Dictionary<string, Project> existingBySlug,
        HashSet<string> seenSlugs,
        long defaultFeaturedOrder)
    {
        List<string> errors = [];
        (Dictionary<string, string> meta, _, string body, string? fmError) = ParseFrontmatter(content);
        if (fmError is not null)
        {
            errors.Add(fmError);
        }

        string slug = meta.GetValueOrDefault("slug", string.Empty).Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(slug))
        {
            slug = Path.GetFileNameWithoutExtension(sourcePath).Trim().ToLowerInvariant();
        }

        string name = meta.GetValueOrDefault("name", string.Empty).Trim();
        string tagline = meta.GetValueOrDefault("tagline", string.Empty).Trim();
        string category = meta.GetValueOrDefault("category", string.Empty).Trim().ToLowerInvariant();
        string? repoUrl = NormalizeOptional(meta.GetValueOrDefault("repo_url"));
        string? liveUrl = NormalizeOptional(meta.GetValueOrDefault("live_url"));
        string? coverImageUrl = NormalizeOptional(meta.GetValueOrDefault("cover_image_url"));
        long featuredOrder = defaultFeaturedOrder;
        if (meta.TryGetValue("featured_order", out string? orderStr) && !string.IsNullOrWhiteSpace(orderStr))
        {
            if (!long.TryParse(orderStr.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out featuredOrder))
            {
                errors.Add($"Frontmatter 'featured_order' must be an integer (got '{orderStr}').");
            }
        }

        string techTagsCsv = ParseTechTagsCsv(meta.GetValueOrDefault("tech_tags_json"), errors);

        if (!IsValidSlug(slug))
        {
            errors.Add("Slug must be lowercase alphanumeric and hyphens (1-128 chars).");
        }
        else if (!seenSlugs.Add(slug))
        {
            errors.Add($"Duplicate project slug '{slug}' inside the uploaded archive.");
        }

        if (string.IsNullOrWhiteSpace(name) || name.Length > 120)
        {
            errors.Add("Frontmatter 'name' is required (max 120 chars).");
        }

        if (string.IsNullOrWhiteSpace(tagline) || tagline.Length > 240)
        {
            errors.Add("Frontmatter 'tagline' is required (max 240 chars).");
        }

        if (!EnumExtensions.TryParseProjectCategory(category, out _))
        {
            errors.Add($"Invalid 'category' '{category}'. Must be 'repo' or 'beastcoast'.");
        }

        if (string.IsNullOrWhiteSpace(body))
        {
            errors.Add("Project Markdown description cannot be empty.");
        }

        if (repoUrl is not null && !IsHttpsUrl(repoUrl))
        {
            errors.Add($"Frontmatter 'repo_url' must be a valid https:// URL (got '{repoUrl}').");
        }

        if (liveUrl is not null && !IsHttpsUrl(liveUrl))
        {
            errors.Add($"Frontmatter 'live_url' must be a valid https:// URL (got '{liveUrl}').");
        }

        if (coverImageUrl is not null && !IsHttpsUrl(coverImageUrl))
        {
            errors.Add($"Frontmatter 'cover_image_url' must be a valid https:// URL (got '{coverImageUrl}').");
        }

        ValidateMarkdownLinksAndImages(body, errors);

        if (errors.Count > 0)
        {
            return new ImportProjectPreview(
                key, sourcePath, slug, name, tagline, category, featuredOrder, body,
                repoUrl, liveUrl, coverImageUrl, techTagsCsv, ImportItemStatus.Error, null, null, false, null, [], [], errors);
        }

        if (existingBySlug.TryGetValue(slug, out Project? existing))
        {
            List<ImportFieldDiff> metaDiffs = BuildProjectMetaDiffs(existing, name, tagline, category, featuredOrder, repoUrl, liveUrl, coverImageUrl);
            List<ImportDiffLine> bodyDiff = ComputeLineDiff(existing.DescriptionMarkdown ?? string.Empty, body);
            return new ImportProjectPreview(
                key, sourcePath, slug, name, tagline, category, featuredOrder, body,
                repoUrl, liveUrl, coverImageUrl, techTagsCsv,
                ImportItemStatus.Duplicate, existing.Id, existing.Name, existing.IsPublished == 1, existing.UpdatedAt, metaDiffs, bodyDiff, []);
        }

        return new ImportProjectPreview(
            key, sourcePath, slug, name, tagline, category, featuredOrder, body,
            repoUrl, liveUrl, coverImageUrl, techTagsCsv, ImportItemStatus.New, null, null, false, null, [], [], []);
    }

    internal static void ValidateMarkdownLinksAndImages(string markdown, List<string> errors)
    {
        if (string.IsNullOrWhiteSpace(markdown))
        {
            return;
        }

        MarkdownDocument document = Markdown.Parse(markdown, AstPipeline);
        foreach (LinkInline link in document.Descendants<LinkInline>())
        {
            string? url = link.Url?.Trim();
            if (string.IsNullOrWhiteSpace(url))
            {
                continue;
            }

            if (link.IsImage)
            {
                if (!IsSafeImageUrl(url))
                {
                    errors.Add($"Disallowed image URL '{url}'. Only https:// or relative / paths are allowed.");
                }
            }
            else if (!IsSafeLinkUrl(url))
            {
                errors.Add($"Disallowed link URL '{url}'. Only https://, mailto:, #anchor, or relative / paths are allowed.");
            }
        }

        foreach (AutolinkInline autolink in document.Descendants<AutolinkInline>())
        {
            string? url = autolink.Url?.Trim();
            if (string.IsNullOrWhiteSpace(url) || autolink.IsEmail)
            {
                continue;
            }

            if (!IsSafeLinkUrl(url))
            {
                errors.Add($"Disallowed autolink URL '{url}'. Only https://, mailto:, #anchor, or relative / paths are allowed.");
            }
        }
    }

    private static List<ImportFieldDiff> BuildPostMetaDiffs(Post existing, string title, string summary, string category, string? coverImageUrl)
    {
        List<ImportFieldDiff> diffs = [];
        if (!string.Equals(existing.Title, title, StringComparison.Ordinal))
        {
            diffs.Add(new ImportFieldDiff("title", existing.Title, title));
        }

        if (!string.Equals(existing.Summary, summary, StringComparison.Ordinal))
        {
            diffs.Add(new ImportFieldDiff("summary", existing.Summary, summary));
        }

        if (!string.Equals(existing.Category, category, StringComparison.Ordinal))
        {
            diffs.Add(new ImportFieldDiff("category", existing.Category, category));
        }

        if (!string.Equals(existing.CoverImageUrl ?? string.Empty, coverImageUrl ?? string.Empty, StringComparison.Ordinal))
        {
            diffs.Add(new ImportFieldDiff("cover", existing.CoverImageUrl ?? "(none)", coverImageUrl ?? "(none)"));
        }

        if (existing.IsPublished == 1)
        {
            diffs.Add(new ImportFieldDiff("status", "published (live)", "draft (unpublished on overwrite)"));
        }

        return diffs;
    }

    private static List<ImportFieldDiff> BuildProjectMetaDiffs(
        Project existing,
        string name,
        string tagline,
        string category,
        long featuredOrder,
        string? repoUrl,
        string? liveUrl,
        string? coverImageUrl)
    {
        List<ImportFieldDiff> diffs = [];
        if (!string.Equals(existing.Name, name, StringComparison.Ordinal))
        {
            diffs.Add(new ImportFieldDiff("name", existing.Name, name));
        }

        if (!string.Equals(existing.Tagline, tagline, StringComparison.Ordinal))
        {
            diffs.Add(new ImportFieldDiff("tagline", existing.Tagline, tagline));
        }

        if (!string.Equals(existing.Category, category, StringComparison.Ordinal))
        {
            diffs.Add(new ImportFieldDiff("category", existing.Category, category));
        }

        if (existing.FeaturedOrder != featuredOrder)
        {
            diffs.Add(new ImportFieldDiff("order", existing.FeaturedOrder.ToString(CultureInfo.InvariantCulture), featuredOrder.ToString(CultureInfo.InvariantCulture)));
        }

        if (!string.Equals(existing.RepoUrl ?? string.Empty, repoUrl ?? string.Empty, StringComparison.Ordinal))
        {
            diffs.Add(new ImportFieldDiff("repo_url", existing.RepoUrl ?? "(none)", repoUrl ?? "(none)"));
        }

        if (!string.Equals(existing.LiveUrl ?? string.Empty, liveUrl ?? string.Empty, StringComparison.Ordinal))
        {
            diffs.Add(new ImportFieldDiff("live_url", existing.LiveUrl ?? "(none)", liveUrl ?? "(none)"));
        }

        if (!string.Equals(existing.CoverImageUrl ?? string.Empty, coverImageUrl ?? string.Empty, StringComparison.Ordinal))
        {
            diffs.Add(new ImportFieldDiff("cover", existing.CoverImageUrl ?? "(none)", coverImageUrl ?? "(none)"));
        }

        if (existing.IsPublished == 1)
        {
            diffs.Add(new ImportFieldDiff("status", "published (live)", "draft (unpublished on overwrite)"));
        }

        return diffs;
    }

    private static List<ImportDiffLine> ComputeLineDiff(string existingText, string incomingText)
    {
        string[] oldLines = existingText.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        string[] newLines = incomingText.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');

        int prefix = 0;
        int minLen = Math.Min(oldLines.Length, newLines.Length);
        while (prefix < minLen && string.Equals(oldLines[prefix], newLines[prefix], StringComparison.Ordinal))
        {
            prefix++;
        }

        int oldEnd = oldLines.Length - 1;
        int newEnd = newLines.Length - 1;
        while (oldEnd >= prefix && newEnd >= prefix && string.Equals(oldLines[oldEnd], newLines[newEnd], StringComparison.Ordinal))
        {
            oldEnd--;
            newEnd--;
        }

        if (prefix > oldEnd && prefix > newEnd)
        {
            return [];
        }

        List<ImportDiffLine> lines = [];
        int contextStart = Math.Max(0, prefix - 1);
        for (int i = contextStart; i < prefix; i++)
        {
            lines.Add(new ImportDiffLine(' ', oldLines[i]));
        }

        for (int i = prefix; i <= oldEnd && lines.Count < MaxDiffLines; i++)
        {
            lines.Add(new ImportDiffLine('-', oldLines[i]));
        }

        for (int i = prefix; i <= newEnd && lines.Count < MaxDiffLines; i++)
        {
            lines.Add(new ImportDiffLine('+', newLines[i]));
        }

        if (oldEnd + 1 < oldLines.Length && lines.Count < MaxDiffLines)
        {
            lines.Add(new ImportDiffLine(' ', oldLines[oldEnd + 1]));
        }

        return lines;
    }

    private static bool IsSafeRelativePath(string url) =>
        url.StartsWith('/')
        && !url.StartsWith("//", StringComparison.Ordinal)
        && !url.StartsWith("/\\", StringComparison.Ordinal)
        && !ContainsControlChars(url);

    private static bool IsSafeImageUrl(string url) =>
        IsSafeRelativePath(url) || IsHttpsUrl(url);

    private static bool IsSafeLinkUrl(string url) =>
        (!ContainsControlChars(url) && url.StartsWith('#'))
        || IsSafeRelativePath(url)
        || IsHttpsUrl(url)
        || (!ContainsControlChars(url) && Uri.TryCreate(url, UriKind.Absolute, out Uri? parsed) && parsed.Scheme == Uri.UriSchemeMailto);

    private static bool IsHttpsUrl(string url) =>
        !ContainsControlChars(url)
        && Uri.TryCreate(url, UriKind.Absolute, out Uri? parsed)
        && parsed.Scheme == Uri.UriSchemeHttps;

    private static bool ContainsControlChars(ReadOnlySpan<char> value)
    {
        foreach (char c in value)
        {
            if (char.IsControl(c))
            {
                return true;
            }
        }

        return false;
    }

    private static (Dictionary<string, string> Meta, IReadOnlyList<string> Tags, string Body, string? Error) ParseFrontmatter(string raw)
    {
        Dictionary<string, string> meta = new(StringComparer.OrdinalIgnoreCase);
        List<string> tags = [];

        string normalized = raw.Replace("\r\n", "\n", StringComparison.Ordinal).TrimStart('\uFEFF');
        if (!normalized.StartsWith("---\n", StringComparison.Ordinal))
        {
            return (meta, tags, normalized, "Missing YAML frontmatter block (file must start with '---').");
        }

        int closingIdx = normalized.IndexOf("\n---", 4, StringComparison.Ordinal);
        if (closingIdx < 0)
        {
            return (meta, tags, string.Empty, "Unterminated YAML frontmatter block (missing closing '---').");
        }

        string headerBlock = normalized[4..closingIdx];
        int bodyStart = closingIdx + 4;
        if (bodyStart < normalized.Length && normalized[bodyStart] == '\n')
        {
            bodyStart++;
        }

        string body = normalized[bodyStart..].Trim();
        string[] lines = headerBlock.Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i].Trim();
            if (string.IsNullOrEmpty(line) || line.StartsWith('#'))
            {
                continue;
            }

            int colon = line.IndexOf(':');
            if (colon <= 0)
            {
                return (meta, tags, body, $"Malformed frontmatter on line {i + 2}: expected 'key: value'.");
            }

            string key = line[..colon].Trim();
            string rawValue = line[(colon + 1)..].Trim();

            if (string.Equals(key, "tags", StringComparison.OrdinalIgnoreCase))
            {
                tags.AddRange(ParseInlineYamlList(rawValue));
            }
            else
            {
                meta[key] = UnquoteYaml(rawValue);
            }
        }

        return (meta, tags, body, null);
    }

    private static IEnumerable<string> ParseInlineYamlList(string rawValue)
    {
        string trimmed = rawValue.Trim();
        if (trimmed.StartsWith('[') && trimmed.EndsWith(']'))
        {
            string inner = trimmed[1..^1].Trim();
            if (string.IsNullOrEmpty(inner))
            {
                yield break;
            }

            foreach (string part in inner.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                string unquoted = UnquoteYaml(part);
                if (!string.IsNullOrWhiteSpace(unquoted))
                {
                    yield return unquoted;
                }
            }
        }
        else if (!string.IsNullOrWhiteSpace(trimmed))
        {
            foreach (string part in trimmed.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                string unquoted = UnquoteYaml(part);
                if (!string.IsNullOrWhiteSpace(unquoted))
                {
                    yield return unquoted;
                }
            }
        }
    }

    private static string UnquoteYaml(string raw)
    {
        if (raw.Length >= 2 && raw[0] == '"' && raw[^1] == '"')
        {
            return raw[1..^1]
                .Replace("\\n", "\n", StringComparison.Ordinal)
                .Replace("\\r", "\r", StringComparison.Ordinal)
                .Replace("\\\"", "\"", StringComparison.Ordinal)
                .Replace("\\\\", "\\", StringComparison.Ordinal);
        }

        if (raw.Length >= 2 && raw[0] == '\'' && raw[^1] == '\'')
        {
            return raw[1..^1].Replace("''", "'", StringComparison.Ordinal);
        }

        return raw;
    }

    private static string ParseTechTagsCsv(string? techTagsJson, List<string> errors)
    {
        if (string.IsNullOrWhiteSpace(techTagsJson))
        {
            return string.Empty;
        }

        try
        {
            using JsonDocument doc = JsonDocument.Parse(techTagsJson);
            if (doc.RootElement.ValueKind != JsonValueKind.Array)
            {
                errors.Add("Frontmatter 'tech_tags_json' must be a JSON array of strings.");
                return string.Empty;
            }

            List<string> items = [];
            foreach (JsonElement el in doc.RootElement.EnumerateArray())
            {
                if (el.ValueKind == JsonValueKind.String)
                {
                    string? v = el.GetString();
                    if (!string.IsNullOrWhiteSpace(v))
                    {
                        items.Add(v.Trim());
                    }
                }
            }

            return string.Join(", ", items);
        }
        catch (JsonException)
        {
            return techTagsJson.Trim();
        }
    }

    private static bool IsUnsafePath(string path) =>
        string.IsNullOrWhiteSpace(path)
        || path.StartsWith('/')
        || path.Contains('\\', StringComparison.Ordinal)
        || path.Contains("..", StringComparison.Ordinal);

    private static bool IsAllowedArchivePath(string path)
    {
        if (string.Equals(path, "manifest.json", StringComparison.Ordinal)
            || string.Equals(path, "tags.json", StringComparison.Ordinal))
        {
            return true;
        }

        string[] parts = path.Split('/');
        if (parts.Length != 3)
        {
            return false;
        }

        bool validRoot = parts[0] is "posts" or "projects";
        bool validFolder = EnumExtensions.TryParseBackupArchiveFolder(parts[1], out _);
        bool validFile = parts[2].EndsWith(".md", StringComparison.OrdinalIgnoreCase) && parts[2].Length > 3;
        return validRoot && validFolder && validFile;
    }

    private static bool IsValidSlug(ReadOnlySpan<char> slug)
    {
        if (slug.IsEmpty || slug.Length > 128)
        {
            return false;
        }

        foreach (char c in slug)
        {
            if (!((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '-'))
            {
                return false;
            }
        }

        return !slug.StartsWith('-') && !slug.EndsWith('-');
    }

    private static bool IsValidSingleTagName(ReadOnlySpan<char> tag)
    {
        if (tag.IsEmpty)
        {
            return false;
        }

        foreach (char c in tag)
        {
            if (!(char.IsAsciiLetterOrDigit(c) || c is '#' or '+' or '_' or '-'))
            {
                return false;
            }
        }

        return true;
    }

    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string AllocateCopySlug(string baseSlug, HashSet<string> usedSlugs)
    {
        string candidate = $"{baseSlug}-import";
        int suffix = 2;
        while (usedSlugs.Contains(candidate))
        {
            candidate = $"{baseSlug}-import-{suffix++}";
        }

        return candidate;
    }

    private static async Task CopyBoundedAsync(Stream source, MemoryStream destination, long maxBytes, CancellationToken ct)
    {
        byte[] buffer = new byte[16 * 1024];
        long total = 0;
        int read;
        while ((read = await source.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
        {
            total += read;
            if (total > maxBytes)
            {
                throw new InvalidOperationException($"Uploaded file exceeds maximum allowed size ({maxBytes / 1024} KB).");
            }

            destination.Write(buffer, 0, read);
        }
    }

    private static async Task<long> CopyBoundedCountingAsync(Stream source, MemoryStream destination, long maxBytes, CancellationToken ct)
    {
        byte[] buffer = new byte[16 * 1024];
        long total = 0;
        int read;
        while ((read = await source.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
        {
            total += read;
            if (total > maxBytes)
            {
                return total;
            }

            destination.Write(buffer, 0, read);
        }

        return total;
    }

    private static string FormatPostError(AdminPostMutationResult result) =>
        result.Value switch
        {
            PostValidationException ex => ex.DetailMessage,
            TagValidationException ex => ex.DetailMessage,
            _ => "Failed to save post.",
        };

    private static string FormatProjectError(ProjectResult result) =>
        result.Value switch
        {
            ProjectValidationException ex => ex.DetailMessage,
            _ => "Failed to save project.",
        };

    [LoggerMessage(Level = LogLevel.Error, Message = "Failed to preview backup import for file {FileName}")]
    private static partial void LogPreviewFailed(ILogger logger, string fileName, Exception exception);
}
