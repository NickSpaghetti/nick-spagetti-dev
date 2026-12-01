namespace NickSpaghetti.Web.Models.Exceptions;

public sealed class InvalidPostException : DomainException
{
    public InvalidPostException()
        : base("Post is invalid. Fix the errors and try again.")
    {
    }
}

public sealed class NotFoundPostException(string identifier)
    : DomainException($"Post '{identifier}' was not found.");

public sealed class FailedPostStorageException(Exception innerException)
    : DomainException("Failed post storage operation.", innerException);

public sealed class PostValidationException(DomainException innerException)
    : DomainException("Post validation error occurred.", innerException)
{
    public bool IsNotFound => InnerException is NotFoundPostException;
    public string DetailMessage => InnerException is DomainException domain ? domain.FormatErrors() : Message;
}

public sealed class PostDependencyException(Exception innerException)
    : DomainException("Post dependency error occurred.", innerException);
