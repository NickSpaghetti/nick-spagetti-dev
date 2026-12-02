using NickSpaghetti.Web.Models;

namespace NickSpaghetti.Web.ViewModels;

public sealed record AdminImportReconcileViewModel(
    string AdminSubject,
    string CsrfToken,
    BackupImportPreview Preview);

public sealed record AdminImportResultViewModel(
    string AdminSubject,
    BackupImportApplyResult Result);
