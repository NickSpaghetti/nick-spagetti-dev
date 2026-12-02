using NickSpaghetti.Web.Models;

namespace NickSpaghetti.Web.ViewModels;

public sealed record AdminImportReconcileViewModel(
    string AdminSubject,
    string CsrfToken,
    BackupImportPreview Preview);
