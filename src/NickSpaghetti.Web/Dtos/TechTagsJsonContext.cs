using System.Text.Json.Serialization;

namespace NickSpaghetti.Web.Dtos;

[JsonSerializable(typeof(string[]))]
internal sealed partial class TechTagsJsonContext : JsonSerializerContext;
