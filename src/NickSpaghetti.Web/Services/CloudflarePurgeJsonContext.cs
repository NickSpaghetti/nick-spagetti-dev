using System.Text.Json.Serialization;

namespace NickSpaghetti.Web.Services;

[JsonSerializable(typeof(CloudflarePurgeFilesRequest))]
[JsonSerializable(typeof(CloudflarePurgeHostsRequest))]
internal sealed partial class CloudflarePurgeJsonContext : JsonSerializerContext;
