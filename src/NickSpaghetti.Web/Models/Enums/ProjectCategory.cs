using System.Runtime.Serialization;
using NetEscapades.EnumGenerators;

namespace NickSpaghetti.Web.Models.Enums;

[EnumExtensions(MetadataSource = MetadataSource.EnumMemberAttribute)]
public enum ProjectCategory
{
    [EnumMember(Value = "repo")]
    Repo = 0,

    [EnumMember(Value = "beastcoast")]
    BeastCoast = 1,
}
