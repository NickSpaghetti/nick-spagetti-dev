namespace NickSpaghetti.Web.Configuration;

public sealed class BackupImportStoreOptions
{
    public int MaxEntries { get; set; } = 2;
    public long MaxTotalEstimatedBytes { get; set; } = ByteSize.FromMegabytes(32);
    public TimeSpan EntryTtl { get; set; } = TimeSpan.FromMinutes(15);
    public long PerEntryOverheadBytes { get; set; } = ByteSize.FromKilobytes(4);
}
