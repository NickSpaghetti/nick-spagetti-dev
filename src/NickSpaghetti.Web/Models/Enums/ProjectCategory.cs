using System.Runtime.Serialization;
using NetEscapades.EnumGenerators;

namespace NickSpaghetti.Web.Models.Enums;

[EnumExtensions(MetadataSource = MetadataSource.EnumMemberAttribute)]
public enum ProjectCategory
{
    [EnumMember(Value = "software")]
    Software = 0,

    [EnumMember(Value = "games")]
    Games = 1,

    [EnumMember(Value = "infra")]
    Infra = 2,

    [EnumMember(Value = "hardware")]
    Hardware = 3,

    [EnumMember(Value = "3d-printing")]
    ThreeDPrinting = 4,
}
