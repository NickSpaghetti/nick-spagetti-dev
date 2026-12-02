using System.Text.Json;
using System.Text.Json.Serialization;
using NickSpaghetti.Web.Models;

namespace NickSpaghetti.Web.Services;

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    WriteIndented = true)]
[JsonSerializable(typeof(BackupManifest))]
[JsonSerializable(typeof(List<BackupTagEntry>))]
internal sealed partial class BackupJsonContext : JsonSerializerContext;
