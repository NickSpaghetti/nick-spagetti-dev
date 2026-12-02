namespace NickSpaghetti.Web.Configuration;

public static class ByteSize
{
    public const long BytesPerKilobyte = 1024;
    public const long BytesPerMegabyte = BytesPerKilobyte * 1024;

    public static long FromKilobytes(long kilobytes) => kilobytes * BytesPerKilobyte;
    public static long FromMegabytes(long megabytes) => megabytes * BytesPerMegabyte;
}
