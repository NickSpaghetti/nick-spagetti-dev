namespace NickSpaghetti.Web.Models.Exceptions;

public sealed class InvalidTagException : DomainException
{
    public InvalidTagException()
        : base("Tag is invalid. Fix the errors and try again.")
    {
    }
}

public sealed class NotFoundTagException(string identifier)
    : DomainException($"Tag '{identifier}' was not found.");

public sealed class FailedTagStorageException(Exception innerException)
    : DomainException("Failed tag storage operation.", innerException);

public sealed class TagValidationException(DomainException innerException)
    : DomainException("Tag validation error occurred.", innerException)
{
    public bool IsNotFound => InnerException is NotFoundTagException;
    public string DetailMessage => InnerException is DomainException domain ? domain.FormatErrors() : Message;
}

public sealed class TagDependencyException(Exception innerException)
    : DomainException("Tag dependency error occurred.", innerException);
