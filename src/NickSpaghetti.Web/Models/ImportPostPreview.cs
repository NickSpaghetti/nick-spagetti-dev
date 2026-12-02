using NickSpaghetti.Web.Models.Enums;

namespace NickSpaghetti.Web.Models;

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
