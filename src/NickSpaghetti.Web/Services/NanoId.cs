using System.Security.Cryptography;

namespace NickSpaghetti.Web.Services;

public static class NanoId
{
    public const int DefaultLength = 12;
    private const string Alphabet = "0123456789abcdefghijklmnopqrstuvwxyz";

    public static string NewId(int length = DefaultLength)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(length);
        return RandomNumberGenerator.GetString(Alphabet, length);
    }

    public static bool IsValid(ReadOnlySpan<char> value, int expectedLength = DefaultLength)
    {
        if (value.Length != expectedLength)
        {
            return false;
        }

        foreach (char c in value)
        {
            if (!Alphabet.AsSpan().Contains(c))
            {
                return false;
            }
        }

        return true;
    }
}
