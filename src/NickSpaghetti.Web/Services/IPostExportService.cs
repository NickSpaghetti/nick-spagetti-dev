using NickSpaghetti.Web.Models.Results;

namespace NickSpaghetti.Web.Services;

public interface IPostExportService
{
    ValueTask<ExportResult> ExportPostsZipAsync(CancellationToken cancellationToken = default);
}
