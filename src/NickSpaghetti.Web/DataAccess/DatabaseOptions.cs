namespace NickSpaghetti.Web.DataAccess;

public sealed class DatabaseOptions
{
    public string DatabaseUrl { get; set; } = string.Empty;
    public string? AuthToken { get; set; }
}
