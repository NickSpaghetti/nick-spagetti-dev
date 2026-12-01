using NickSpaghetti.Web.Models;

namespace NickSpaghetti.Web.ViewModels;

public sealed record AdminPostsTableViewModel(
    string CsrfToken,
    string? SearchQuery,
    string ActiveStatus,
    IReadOnlyList<Post> Posts,
    int Page,
    int TotalPages,
    long TotalCount,
    long AllCount,
    long DraftCount,
    long PublishedCount);
