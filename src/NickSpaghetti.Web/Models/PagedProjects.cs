namespace NickSpaghetti.Web.Models;

public sealed record PagedProjects(
    IReadOnlyList<Project> Items,
    int Page,
    int PageSize,
    bool HasMore);
