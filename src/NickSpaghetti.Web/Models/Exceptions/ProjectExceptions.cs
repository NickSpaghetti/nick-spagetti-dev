namespace NickSpaghetti.Web.Models.Exceptions;

public sealed class InvalidProjectException : DomainException
{
    public InvalidProjectException()
        : base("Project is invalid. Fix the errors and try again.")
    {
    }
}

public sealed class NotFoundProjectException(string identifier)
    : DomainException($"Project '{identifier}' was not found.");

public sealed class AlreadyExistsProjectException(string slug)
    : DomainException($"A project with slug '{slug}' already exists.");

public sealed class FailedProjectStorageException(Exception innerException)
    : DomainException("Failed project storage operation.", innerException);

public sealed class ProjectValidationException(DomainException innerException)
    : DomainException("Project validation error occurred.", innerException)
{
    public bool IsNotFound => InnerException is NotFoundProjectException;
    public bool IsConflict => InnerException is AlreadyExistsProjectException;
    public string DetailMessage => InnerException is DomainException domain ? domain.FormatErrors() : Message;
}

public sealed class ProjectDependencyException(Exception innerException)
    : DomainException("Project dependency error occurred.", innerException);
