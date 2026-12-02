using System.Runtime.Serialization;
using NetEscapades.EnumGenerators;

namespace NickSpaghetti.Web.Models.Enums;

[EnumExtensions(MetadataSource = MetadataSource.EnumMemberAttribute)]
public enum AdminTab
{
    [EnumMember(Value = "posts")]
    Posts = 0,

    [EnumMember(Value = "projects")]
    Projects = 1,

    [EnumMember(Value = "tags")]
    Tags = 2,

    [EnumMember(Value = "backup")]
    Backup = 3,
}
