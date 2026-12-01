using System.Runtime.Serialization;
using NetEscapades.EnumGenerators;

namespace NickSpaghetti.Web.Models.Enums;

[EnumExtensions(MetadataSource = MetadataSource.EnumMemberAttribute)]
public enum PostCategory
{
    [EnumMember(Value = "devlog")]
    Devlog = 0,

    [EnumMember(Value = "blog")]
    Blog = 1,

    [EnumMember(Value = "homelab")]
    Homelab = 2,

    [EnumMember(Value = "electronics")]
    Electronics = 3,

    [EnumMember(Value = "game-development")]
    GameDevelopment = 4,

    [EnumMember(Value = "iot")]
    Iot = 5,
}
