namespace NickSpaghetti.Web.Models;

public sealed record AdminPostCounts
{
    public long Drafts { get; init; }
    public long Published { get; init; }
    public long All => Drafts + Published;
}
