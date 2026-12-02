using NickSpaghetti.Web.Models;

namespace NickSpaghetti.Web.Services;

public interface IBackupImportService
{
    ValueTask<BackupImportPreview> PreviewZipAsync(string ownerSubject, Stream stream, string fileName, CancellationToken cancellationToken = default);
    ValueTask<BackupImportPreview> PreviewMarkdownAsync(string ownerSubject, Stream stream, string fileName, string kind, CancellationToken cancellationToken = default);
    ValueTask<BackupImportApplyResult> ApplyAsync(string ownerSubject, string importId, ImportApplySelection selection, CancellationToken cancellationToken = default);
}
