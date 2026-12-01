namespace NickSpaghetti.Web.Models.Exceptions;

public readonly record struct ValidationRule(bool Condition, string Message);

public abstract class DomainException : Exception
{
    private readonly Dictionary<string, List<string>> _errors = new(StringComparer.Ordinal);

    protected DomainException(string message)
        : base(message)
    {
    }

    protected DomainException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public IReadOnlyDictionary<string, IReadOnlyList<string>> Errors =>
        _errors.ToDictionary(
            static kvp => kvp.Key,
            static kvp => (IReadOnlyList<string>)kvp.Value,
            StringComparer.Ordinal);

    public bool HasErrors => _errors.Count > 0;

    public void UpsertError(string parameter, string message)
    {
        if (!_errors.TryGetValue(parameter, out List<string>? list))
        {
            list = [];
            _errors[parameter] = list;
        }

        list.Add(message);
    }

    public string FormatErrors()
    {
        if (_errors.Count == 0)
        {
            return InnerException?.Message ?? Message;
        }

        return string.Join("; ", _errors.Select(static kvp => $"{kvp.Key}: {string.Join(", ", kvp.Value)}"));
    }

    public void ThrowIfContainsErrors()
    {
        if (_errors.Count > 0)
        {
            throw this;
        }
    }
}
