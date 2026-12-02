using System.Runtime.Serialization;
using NetEscapades.EnumGenerators;

namespace NickSpaghetti.Web.Models.Enums;

[EnumExtensions(MetadataSource = MetadataSource.EnumMemberAttribute)]
public enum MarkdownImportKind
{
    [EnumMember(Value = "auto")]
    Auto = 0,

    [EnumMember(Value = "post")]
    Post = 1,

    [EnumMember(Value = "project")]
    Project = 2,
}
