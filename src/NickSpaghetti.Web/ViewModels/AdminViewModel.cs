using NickSpaghetti.Web.Models;
using NickSpaghetti.Web.Models.Enums;

namespace NickSpaghetti.Web.ViewModels;

public sealed record AdminViewModel(
    string AdminSubject,
    string CsrfToken,
    AdminPostsTableViewModel PostsTable,
    IReadOnlyList<Project> Projects,
    IReadOnlyList<Tag> Tags,
    AdminTab ActiveTab = AdminTab.Posts);
