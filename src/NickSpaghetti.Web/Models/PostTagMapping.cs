namespace NickSpaghetti.Web.Models;

public sealed record PostTagMapping
{
    public string PostId { get; init; } = string.Empty;
    public string TagName { get; init; } = string.Empty;
}
