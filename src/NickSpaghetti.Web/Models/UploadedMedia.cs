namespace NickSpaghetti.Web.Models;

public sealed record UploadedMedia(
    string Key,
    string Url,
    string MarkdownSnippet,
    string ContentType,
    long SizeBytes);
