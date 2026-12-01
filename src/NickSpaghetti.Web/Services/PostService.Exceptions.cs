using Microsoft.Extensions.Logging;
using NickSpaghetti.Web.Models;
using NickSpaghetti.Web.Models.Exceptions;
using NickSpaghetti.Web.Models.Results;

namespace NickSpaghetti.Web.Services;

public sealed partial class PostService
{
    private async ValueTask<PostResult> TryCatch(Func<ValueTask<Post>> action, string context)
    {
        try
        {
            return await action().ConfigureAwait(false);
        }
        catch (DomainException ex)
        {
            return new PostValidationException(ex);
        }
        catch (Exception ex) when (ex is not OperationCanceledException && IsUniqueSlugConstraintViolation(ex))
        {
            return new PostValidationException(new AlreadyExistsPostException(context));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogPostOperationFailed(logger, ex, context);
            return new PostDependencyException(new FailedPostStorageException(ex));
        }
    }

    private static bool IsUniqueSlugConstraintViolation(Exception ex) =>
        ex.Message.Contains("UNIQUE constraint failed: posts.slug", StringComparison.OrdinalIgnoreCase);

    private async ValueTask<PostListResult> TryCatch(Func<ValueTask<IReadOnlyList<Post>>> action, string context)
    {
        try
        {
            return new PostListResult(await action().ConfigureAwait(false));
        }
        catch (DomainException ex)
        {
            return new PostValidationException(ex);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogPostOperationFailed(logger, ex, context);
            return new PostDependencyException(new FailedPostStorageException(ex));
        }
    }

    private async ValueTask<PagedPostListResult> TryCatch(Func<ValueTask<PagedPosts>> action, string context)
    {
        try
        {
            return await action().ConfigureAwait(false);
        }
        catch (DomainException ex)
        {
            return new PostValidationException(ex);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogPostOperationFailed(logger, ex, context);
            return new PostDependencyException(new FailedPostStorageException(ex));
        }
    }

    private async ValueTask<DeletePostResult> TryCatch(Func<ValueTask<DeletedResult>> action, string context)
    {
        try
        {
            return await action().ConfigureAwait(false);
        }
        catch (DomainException ex)
        {
            return new PostValidationException(ex);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogPostOperationFailed(logger, ex, context);
            return new PostDependencyException(new FailedPostStorageException(ex));
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Post operation failed for {Context}")]
    private static partial void LogPostOperationFailed(ILogger logger, Exception exception, string context);
}
