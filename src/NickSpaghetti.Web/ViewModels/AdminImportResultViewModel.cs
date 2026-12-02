using NickSpaghetti.Web.Models;

namespace NickSpaghetti.Web.ViewModels;

public sealed record AdminImportResultViewModel(
    string AdminSubject,
    BackupImportApplyResult Result);
