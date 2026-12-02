using NickSpaghetti.Web.Models;

namespace NickSpaghetti.Web.ViewModels;

public sealed record AdminViewModel(
    string AdminSubject,
    string CsrfToken,
    AdminPostsTableViewModel PostsTable,
    IReadOnlyList<Project> Projects,
    IReadOnlyList<Tag> Tags,
    string ActiveTab = "posts");
