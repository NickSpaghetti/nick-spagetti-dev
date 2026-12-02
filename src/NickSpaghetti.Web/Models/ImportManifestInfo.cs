namespace NickSpaghetti.Web.Models;

public sealed record ImportManifestInfo(
    string Schema,
    int FormatVersion,
    string ExportedAt,
    int PostsCount,
    int ProjectsCount,
    int TagsCount);
