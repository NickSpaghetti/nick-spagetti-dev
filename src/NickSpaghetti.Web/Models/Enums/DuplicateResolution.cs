using System.Runtime.Serialization;
using NetEscapades.EnumGenerators;

namespace NickSpaghetti.Web.Models.Enums;

[EnumExtensions(MetadataSource = MetadataSource.EnumMemberAttribute)]
public enum DuplicateResolution
{
    [EnumMember(Value = "skip")]
    Skip = 0,

    [EnumMember(Value = "overwrite")]
    OverwriteAsDraft = 1,

    [EnumMember(Value = "copy")]
    ImportAsCopy = 2,
}
