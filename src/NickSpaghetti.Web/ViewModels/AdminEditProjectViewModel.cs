using NickSpaghetti.Web.Models;

namespace NickSpaghetti.Web.ViewModels;

public sealed record AdminEditProjectViewModel(
    string CsrfToken,
    Project Project,
    string TechTagsCsv,
    string InitialPreviewHtml);
