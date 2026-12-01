using Microsoft.Extensions.Logging;
using NickSpaghetti.Web.Models;
using NickSpaghetti.Web.Models.Exceptions;
using NickSpaghetti.Web.Models.Results;

namespace NickSpaghetti.Web.Services;

public sealed partial class ProjectService
{
    private async ValueTask<ProjectResult> TryCatch(Func<ValueTask<Project>> action, string context)
    {
        try
        {
            return await action().ConfigureAwait(false);
        }
        catch (DomainException ex)
        {
            return new ProjectValidationException(ex);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogProjectOperationFailed(logger, ex, context);
            return new ProjectDependencyException(new FailedProjectStorageException(ex));
        }
    }

    private async ValueTask<ProjectListResult> TryCatch(Func<ValueTask<IReadOnlyList<Project>>> action, string context)
    {
        try
        {
            return new ProjectListResult(await action().ConfigureAwait(false));
        }
        catch (DomainException ex)
        {
            return new ProjectValidationException(ex);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogProjectOperationFailed(logger, ex, context);
            return new ProjectDependencyException(new FailedProjectStorageException(ex));
        }
    }

    private async ValueTask<PagedProjectListResult> TryCatch(Func<ValueTask<PagedProjects>> action, string context)
    {
        try
        {
            return await action().ConfigureAwait(false);
        }
        catch (DomainException ex)
        {
            return new ProjectValidationException(ex);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogProjectOperationFailed(logger, ex, context);
            return new ProjectDependencyException(new FailedProjectStorageException(ex));
        }
    }

    private async ValueTask<DeleteProjectResult> TryCatch(Func<ValueTask<DeletedResult>> action, string context)
    {
        try
        {
            return await action().ConfigureAwait(false);
        }
        catch (DomainException ex)
        {
            return new ProjectValidationException(ex);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogProjectOperationFailed(logger, ex, context);
            return new ProjectDependencyException(new FailedProjectStorageException(ex));
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Project operation failed for {Context}")]
    private static partial void LogProjectOperationFailed(ILogger logger, Exception exception, string context);
}
