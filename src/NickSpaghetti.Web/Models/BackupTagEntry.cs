namespace NickSpaghetti.Web.Models;

public sealed record BackupTagEntry(
    string Id,
    string Name,
    string Slug,
    string CreatedAt,
    string UpdatedAt);
