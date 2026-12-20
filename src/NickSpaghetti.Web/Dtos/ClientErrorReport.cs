namespace NickSpaghetti.Web.Dtos;

public sealed record ClientErrorReport(
    string? Source,
    string? Path,
    string? Message,
    int? Status);
