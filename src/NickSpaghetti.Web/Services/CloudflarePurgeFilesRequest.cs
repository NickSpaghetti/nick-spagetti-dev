using System.Text.Json.Serialization;

namespace NickSpaghetti.Web.Services;

internal sealed record CloudflarePurgeFilesRequest(
    [property: JsonPropertyName("files")] string[] Files);
