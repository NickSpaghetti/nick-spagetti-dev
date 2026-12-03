using System.Text.Json.Serialization;

namespace NickSpaghetti.Web.Services;

internal sealed record CloudflarePurgeHostsRequest(
    [property: JsonPropertyName("hosts")] string[] Hosts);
