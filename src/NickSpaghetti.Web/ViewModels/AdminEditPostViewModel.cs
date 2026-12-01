using NickSpaghetti.Web.Models;

namespace NickSpaghetti.Web.ViewModels;

public sealed record AdminEditPostViewModel(
    string AdminSubject,
    string CsrfToken,
    Post Post,
    string TagsCsv,
    IReadOnlyList<Tag> AllTags,
    string InitialPreviewHtml);
