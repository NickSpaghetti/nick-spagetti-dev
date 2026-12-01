using System.Runtime.Serialization;
using NetEscapades.EnumGenerators;

namespace NickSpaghetti.Web.Models.Enums;

[EnumExtensions(MetadataSource = MetadataSource.EnumMemberAttribute)]
public enum PostStatusFilter
{
    [EnumMember(Value = "all")]
    All = 0,

    [EnumMember(Value = "draft")]
    Draft = 1,

    [EnumMember(Value = "published")]
    Published = 2,
}
