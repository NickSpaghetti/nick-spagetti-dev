using System.Runtime.Serialization;
using NetEscapades.EnumGenerators;

namespace NickSpaghetti.Web.Models.Enums;

[EnumExtensions(MetadataSource = MetadataSource.EnumMemberAttribute)]
public enum BackupArchiveFolder
{
    [EnumMember(Value = "published")]
    Published = 0,

    [EnumMember(Value = "drafts")]
    Drafts = 1,
}
