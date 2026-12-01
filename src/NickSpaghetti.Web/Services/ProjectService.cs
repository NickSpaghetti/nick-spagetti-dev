using System.Text.Json;
using Microsoft.Extensions.Logging;
using NickSpaghetti.Web.DataAccess;
using NickSpaghetti.Web.Dtos;
using NickSpaghetti.Web.Models;
using NickSpaghetti.Web.Models.Exceptions;
using NickSpaghetti.Web.Models.Results;

namespace NickSpaghetti.Web.Services;

public interface IProjectService
{
    ValueTask<PagedProjectListResult> GetPublishedPagedAsync(string? category, int page = 1, int pageSize = 9, CancellationToken cancellationToken = default);
    ValueTask<ProjectListResult> GetAllAsync(CancellationToken cancellationToken = default);
    ValueTask<ProjectListResult> GetPublishedAsync(string? category, CancellationToken cancellationToken = default);
    ValueTask<ProjectResult> GetBySlugAsync(string slug, CancellationToken cancellationToken = default);
    ValueTask<ProjectResult> GetByIdAsync(string id, CancellationToken cancellationToken = default);
    ValueTask<ProjectResult> CreateAsync(CreateProjectRequest request, CancellationToken cancellationToken = default);
    ValueTask<ProjectResult> UpdateAsync(string id, CreateProjectRequest request, CancellationToken cancellationToken = default);
    ValueTask<DeleteProjectResult> DeleteAsync(string id, CancellationToken cancellationToken = default);
}

public sealed partial class ProjectService(
    IProjectDataAccess dataAccess,
    TimeProvider timeProvider,
    ILogger<ProjectService> logger) : IProjectService
{
    public ValueTask<PagedProjectListResult> GetPublishedPagedAsync(
        string? category,
        int page = 1,
        int pageSize = 9,
        CancellationToken cancellationToken = default) =>
        TryCatch(async () =>
        {
            string? normalizedCategory = string.IsNullOrWhiteSpace(category) ? null : category.Trim();
            ValidateCategoryFilter(normalizedCategory);

            int safePage = Math.Max(1, page);
            int safeSize = Math.Clamp(pageSize, 1, 50);
            int offset = (safePage - 1) * safeSize;

            IReadOnlyList<Project> fetched = await dataAccess.SelectPublishedPagedAsync(normalizedCategory, safeSize + 1, offset, cancellationToken).ConfigureAwait(false);
            bool hasMore = fetched.Count > safeSize;
            IReadOnlyList<Project> items = hasMore ? fetched.Take(safeSize).ToList() : fetched;
            return new PagedProjects(items, safePage, safeSize, hasMore);
        }, category ?? "all");

    public ValueTask<ProjectListResult> GetAllAsync(CancellationToken cancellationToken = default) =>
        TryCatch(() => dataAccess.SelectAllAsync(cancellationToken), "admin-all");

    public ValueTask<ProjectListResult> GetPublishedAsync(string? category, CancellationToken cancellationToken = default) =>
        TryCatch(async () =>
        {
            string? normalizedCategory = string.IsNullOrWhiteSpace(category) ? null : category.Trim();
            ValidateCategoryFilter(normalizedCategory);
            return await dataAccess.SelectPublishedAsync(normalizedCategory, cancellationToken).ConfigureAwait(false);
        }, category ?? "all");

    public ValueTask<ProjectResult> GetBySlugAsync(string slug, CancellationToken cancellationToken = default) =>
        TryCatch(async () =>
        {
            ValidateSlugLookup(slug);
            Project? project = await dataAccess.SelectBySlugAsync(slug, cancellationToken).ConfigureAwait(false);
            ValidateProjectFound(project, slug);
            return project!;
        }, slug);

    public ValueTask<ProjectResult> GetByIdAsync(string id, CancellationToken cancellationToken = default) =>
        TryCatch(async () =>
        {
            ValidateId(id);
            Project? project = await dataAccess.SelectByIdAsync(id, cancellationToken).ConfigureAwait(false);
            ValidateProjectFound(project, id);
            return project!;
        }, id);

    public ValueTask<ProjectResult> CreateAsync(CreateProjectRequest request, CancellationToken cancellationToken = default) =>
        TryCatch(async () =>
        {
            string normalizedSlug = TagService.ToSlug(request.Slug);
            ValidateCreateOrUpdate(request, normalizedSlug);

            Project? conflict = await dataAccess.SelectBySlugAsync(normalizedSlug, cancellationToken).ConfigureAwait(false);
            if (conflict is not null)
            {
                throw new AlreadyExistsProjectException(normalizedSlug);
            }

            string now = timeProvider.GetUtcNow().ToString("O");
            Project project = new()
            {
                Id = NanoId.NewId(),
                Slug = normalizedSlug,
                Name = request.Name.Trim(),
                Tagline = request.Tagline.Trim(),
                DescriptionMarkdown = request.DescriptionMarkdown,
                RepoUrl = NullIfEmpty(request.RepoUrl),
                LiveUrl = NullIfEmpty(request.LiveUrl),
                Category = request.Category.Trim(),
                TechTagsJson = SerializeTechTags(request.TechTagsCsv),
                FeaturedOrder = request.FeaturedOrder,
                CoverImageUrl = NullIfEmpty(request.CoverImageUrl),
                CreatedAt = now,
                UpdatedAt = now,
                IsPublished = request.IsPublished ? 1 : 0,
                IsDeleted = 0,
            };

            await dataAccess.InsertAsync(project, cancellationToken).ConfigureAwait(false);
            return project;
        }, request.Slug);

    public ValueTask<ProjectResult> UpdateAsync(string id, CreateProjectRequest request, CancellationToken cancellationToken = default) =>
        TryCatch(async () =>
        {
            ValidateId(id);
            string normalizedSlug = TagService.ToSlug(request.Slug);
            ValidateCreateOrUpdate(request, normalizedSlug);

            Project? existing = await dataAccess.SelectByIdAsync(id, cancellationToken).ConfigureAwait(false);
            ValidateProjectFound(existing, id);

            if (!string.Equals(existing!.Slug, normalizedSlug, StringComparison.Ordinal))
            {
                Project? conflict = await dataAccess.SelectBySlugAsync(normalizedSlug, cancellationToken).ConfigureAwait(false);
                if (conflict is not null)
                {
                    throw new AlreadyExistsProjectException(normalizedSlug);
                }
            }

            string now = timeProvider.GetUtcNow().ToString("O");
            Project updated = existing with
            {
                Slug = normalizedSlug,
                Name = request.Name.Trim(),
                Tagline = request.Tagline.Trim(),
                DescriptionMarkdown = request.DescriptionMarkdown,
                RepoUrl = NullIfEmpty(request.RepoUrl),
                LiveUrl = NullIfEmpty(request.LiveUrl),
                Category = request.Category.Trim(),
                TechTagsJson = SerializeTechTags(request.TechTagsCsv),
                FeaturedOrder = request.FeaturedOrder,
                CoverImageUrl = NullIfEmpty(request.CoverImageUrl),
                UpdatedAt = now,
                IsPublished = request.IsPublished ? 1 : 0,
            };

            await dataAccess.UpdateAsync(updated, cancellationToken).ConfigureAwait(false);
            return updated;
        }, id);

    public ValueTask<DeleteProjectResult> DeleteAsync(string id, CancellationToken cancellationToken = default) =>
        TryCatch(async () =>
        {
            ValidateId(id);
            string now = timeProvider.GetUtcNow().ToString("O");
            int affected = await dataAccess.SoftDeleteByIdAsync(id, now, cancellationToken).ConfigureAwait(false);
            if (affected == 0)
            {
                throw new NotFoundProjectException(id);
            }

            return new DeletedResult(id);
        }, id);

    private static string? NullIfEmpty(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string SerializeTechTags(string? csv)
    {
        if (string.IsNullOrWhiteSpace(csv))
        {
            return "[]";
        }

        string[] tags = csv
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(static t => t.Length > 0 && t.Length <= 40)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(12)
            .ToArray();

        return JsonSerializer.Serialize(tags, TechTagsJsonContext.Default.StringArray);
    }
}
