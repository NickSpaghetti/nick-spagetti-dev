namespace NickSpaghetti.Web.Models;

public enum ImportItemStatus
{
    New = 0,
    Duplicate = 1,
    Error = 2,
}

public enum DuplicateResolution
{
    Skip = 0,
    OverwriteAsDraft = 1,
    ImportAsCopy = 2,
}

public sealed record ImportManifestInfo(
    string Schema,
    int FormatVersion,
    string ExportedAt,
    int PostsCount,
    int ProjectsCount,
    int TagsCount);

public sealed record ImportTagPreview(
    string Name,
    string Slug,
    ImportItemStatus Status,
    IReadOnlyList<string> Errors);

public sealed record ImportFieldDiff(string Field, string ExistingValue, string IncomingValue);

public sealed record ImportDiffLine(char Prefix, string Text);

public sealed record ImportProjectPreview(
    string Key,
    string SourcePath,
    string Slug,
    string Name,
    string Tagline,
    string Category,
    long FeaturedOrder,
    string DescriptionMarkdown,
    string? RepoUrl,
    string? LiveUrl,
    string? CoverImageUrl,
    string TechTagsCsv,
    ImportItemStatus Status,
    string? ExistingId,
    string? ExistingName,
    bool ExistingIsPublished,
    string? ExistingUpdatedAt,
    IReadOnlyList<ImportFieldDiff> MetadataDiffs,
    IReadOnlyList<ImportDiffLine> BodyDiff,
    IReadOnlyList<string> Errors);

public sealed record ImportPostPreview(
    string Key,
    string SourcePath,
    string Slug,
    string Title,
    string Summary,
    string Category,
    string BodyMarkdown,
    string? CoverImageUrl,
    IReadOnlyList<string> Tags,
    ImportItemStatus Status,
    string? ExistingId,
    string? ExistingTitle,
    bool ExistingIsPublished,
    string? ExistingUpdatedAt,
    IReadOnlyList<ImportFieldDiff> MetadataDiffs,
    IReadOnlyList<ImportDiffLine> BodyDiff,
    IReadOnlyList<string> Errors);

public sealed record BackupImportPreview(
    string ImportId,
    string FileName,
    ImportManifestInfo? Manifest,
    IReadOnlyList<string> GlobalErrors,
    IReadOnlyList<ImportTagPreview> Tags,
    IReadOnlyList<ImportProjectPreview> Projects,
    IReadOnlyList<ImportPostPreview> Posts)
{
    public int NewCount =>
        Tags.Count(t => t.Status == ImportItemStatus.New)
        + Projects.Count(p => p.Status == ImportItemStatus.New)
        + Posts.Count(p => p.Status == ImportItemStatus.New);

    public int DuplicateCount =>
        Projects.Count(p => p.Status == ImportItemStatus.Duplicate)
        + Posts.Count(p => p.Status == ImportItemStatus.Duplicate);

    public int ErrorCount =>
        GlobalErrors.Count
        + Tags.Count(t => t.Status == ImportItemStatus.Error)
        + Projects.Count(p => p.Status == ImportItemStatus.Error)
        + Posts.Count(p => p.Status == ImportItemStatus.Error);

    public bool HasActionableItems =>
        Tags.Any(t => t.Status == ImportItemStatus.New)
        || Projects.Any(p => p.Status is ImportItemStatus.New or ImportItemStatus.Duplicate)
        || Posts.Any(p => p.Status is ImportItemStatus.New or ImportItemStatus.Duplicate);
}

public sealed record ImportApplySelection(
    IReadOnlySet<string> SelectedNewTagSlugs,
    IReadOnlySet<string> SelectedNewProjectKeys,
    IReadOnlyDictionary<string, DuplicateResolution> ProjectDuplicateResolutions,
    IReadOnlySet<string> SelectedNewPostKeys,
    IReadOnlyDictionary<string, DuplicateResolution> PostDuplicateResolutions);

public sealed record BackupImportApplyResult(
    bool Success,
    string? FatalError,
    int TagsCreated,
    int TagsReused,
    int ProjectsCreated,
    int ProjectsOverwritten,
    int ProjectsSkipped,
    int PostsCreated,
    int PostsOverwritten,
    int PostsSkipped,
    IReadOnlyList<string> Errors);
