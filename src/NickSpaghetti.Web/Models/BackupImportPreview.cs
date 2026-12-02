using NickSpaghetti.Web.Models.Enums;

namespace NickSpaghetti.Web.Models;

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
