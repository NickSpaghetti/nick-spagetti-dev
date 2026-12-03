using System.Reflection;

namespace NickSpaghetti.Web.Services;

public static class AppVersion
{
    private const string ReleaseTagBaseUrl = "https://github.com/NickSpaghetti/nick-spagetti-dev/releases/tag/";

    public static string Display { get; } = Normalize(
        typeof(AppVersion).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion);

    public static string? ReleaseUrl { get; } = BuildReleaseUrl(Display);

    public static string Normalize(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return "dev";
        }

        ReadOnlySpan<char> trimmed = raw.AsSpan().Trim();
        int plusIndex = trimmed.IndexOf('+');
        if (plusIndex >= 0)
        {
            trimmed = trimmed[..plusIndex].Trim();
        }

        if (trimmed.IsEmpty || trimmed.Equals("1.0.0", StringComparison.Ordinal))
        {
            return "dev";
        }

        return trimmed.ToString();
    }

    public static string? BuildReleaseUrl(string display) =>
        display.Length >= 2 && display[0] == 'v' && char.IsAsciiDigit(display[1])
            ? $"{ReleaseTagBaseUrl}{Uri.EscapeDataString(display)}"
            : null;
}
