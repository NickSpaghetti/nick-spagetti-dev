namespace NickSpaghetti.Web.Models;

public sealed record PagedPosts(
    IReadOnlyList<Post> Items,
    int Page,
    int PageSize,
    long TotalCount,
    bool HasMore);
