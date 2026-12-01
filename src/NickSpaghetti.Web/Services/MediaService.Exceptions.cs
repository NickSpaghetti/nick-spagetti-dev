using Microsoft.Extensions.Logging;
using NickSpaghetti.Web.Models;
using NickSpaghetti.Web.Models.Exceptions;
using NickSpaghetti.Web.Models.Results;

namespace NickSpaghetti.Web.Services;

public sealed partial class MediaService
{
    private async ValueTask<MediaUploadResult> TryCatch(Func<ValueTask<UploadedMedia>> action, string operation)
    {
        try
        {
            return new MediaUploadResult(await action().ConfigureAwait(false));
        }
        catch (InvalidMediaException ex)
        {
            return new MediaValidationException(ex);
        }
        catch (MediaStorageNotConfiguredException ex)
        {
            return new MediaDependencyException(ex);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogMediaOperationFailed(logger, ex, operation);
            return new MediaDependencyException(new FailedMediaStorageException(ex));
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Media operation failed for {Operation}")]
    private static partial void LogMediaOperationFailed(ILogger logger, Exception exception, string operation);
}
