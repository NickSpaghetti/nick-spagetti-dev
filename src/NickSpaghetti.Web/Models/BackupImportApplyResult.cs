namespace NickSpaghetti.Web.Models;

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
