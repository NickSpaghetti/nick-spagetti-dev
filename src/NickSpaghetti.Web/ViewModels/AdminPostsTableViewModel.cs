using NickSpaghetti.Web.Models;
using NickSpaghetti.Web.Models.Enums;

namespace NickSpaghetti.Web.ViewModels;

public sealed record AdminPostsTableViewModel(
    string CsrfToken,
    string? SearchQuery,
    PostStatusFilter ActiveStatus,
    IReadOnlyList<Post> Posts,
    int Page,
    int TotalPages,
    long TotalCount,
    long AllCount,
    long DraftCount,
    long PublishedCount);
