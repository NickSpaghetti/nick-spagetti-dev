namespace NickSpaghetti.Web.Models;

public sealed record BackupManifest(
    string Schema,
    int FormatVersion,
    string ExportedAt,
    BackupManifestCounts Counts);
