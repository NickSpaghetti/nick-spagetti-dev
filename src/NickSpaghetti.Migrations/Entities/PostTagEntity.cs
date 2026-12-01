namespace NickSpaghetti.Migrations;

public sealed class PostTagEntity
{
    public required string PostId { get; init; }
    public required string TagId { get; init; }
}
