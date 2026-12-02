using NickSpaghetti.Web.Models.Enums;

namespace NickSpaghetti.Web.Models;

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
