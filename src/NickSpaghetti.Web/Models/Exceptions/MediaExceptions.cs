namespace NickSpaghetti.Web.Models.Exceptions;

public sealed class InvalidMediaException : DomainException
{
    public InvalidMediaException()
        : base("Media validation failed.")
    {
    }
}

public sealed class MediaStorageNotConfiguredException : DomainException
{
    public MediaStorageNotConfiguredException()
        : base("Media storage is not configured.")
    {
    }
}

public sealed class FailedMediaStorageException : DomainException
{
    public FailedMediaStorageException(Exception innerException)
        : base("Media storage operation failed.", innerException)
    {
    }
}

public sealed class MediaValidationException : DomainException
{
    public MediaValidationException(DomainException innerException)
        : base("Media validation error occurred.", innerException)
    {
    }

    public string DetailMessage => InnerException is DomainException domain
        ? domain.FormatErrors()
        : Message;
}

public sealed class MediaDependencyException : DomainException
{
    public MediaDependencyException(DomainException innerException)
        : base("Media dependency error occurred.", innerException)
    {
    }
}
