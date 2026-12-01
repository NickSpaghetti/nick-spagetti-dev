using Microsoft.Extensions.Logging;
using NickSpaghetti.Web.Models;
using NickSpaghetti.Web.Models.Exceptions;
using NickSpaghetti.Web.Models.Results;

namespace NickSpaghetti.Web.Services;

public sealed partial class TagService
{
    private async ValueTask<TagResult> TryCatch(Func<ValueTask<Tag>> action, string context)
    {
        try
        {
            return await action().ConfigureAwait(false);
        }
        catch (DomainException ex)
        {
            return new TagValidationException(ex);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogTagOperationFailed(logger, ex, context);
            return new TagDependencyException(new FailedTagStorageException(ex));
        }
    }

    private async ValueTask<TagListResult> TryCatch(Func<ValueTask<IReadOnlyList<Tag>>> action, string context)
    {
        try
        {
            return new TagListResult(await action().ConfigureAwait(false));
        }
        catch (DomainException ex)
        {
            return new TagValidationException(ex);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogTagOperationFailed(logger, ex, context);
            return new TagDependencyException(new FailedTagStorageException(ex));
        }
    }

    private async ValueTask<DeleteTagResult> TryCatch(Func<ValueTask<DeletedResult>> action, string context)
    {
        try
        {
            return await action().ConfigureAwait(false);
        }
        catch (DomainException ex)
        {
            return new TagValidationException(ex);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogTagOperationFailed(logger, ex, context);
            return new TagDependencyException(new FailedTagStorageException(ex));
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Tag operation failed for {Context}")]
    private static partial void LogTagOperationFailed(ILogger logger, Exception exception, string context);
}
