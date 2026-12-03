using NickSpaghetti.Web.Services;
using Xunit;

namespace NickSpaghetti.Web.UnitTests;

public sealed class AppVersionTests
{
    [Theory]
    [InlineData(null, "dev")]
    [InlineData("", "dev")]
    [InlineData("   ", "dev")]
    [InlineData("dev", "dev")]
    [InlineData("v0.4.2", "v0.4.2")]
    [InlineData("v0.4.2+913920b", "v0.4.2")]
    [InlineData("v1.0.0", "v1.0.0")]
    public void Normalize_ResolvesExpectedDisplayVersion(string? raw, string expected)
    {
        Assert.Equal(expected, AppVersion.Normalize(raw));
    }

    [Fact]
    public void Display_DefaultsToDevInUntaggedBuilds()
    {
        Assert.Equal("dev", AppVersion.Display);
        Assert.Null(AppVersion.ReleaseUrl);
    }

    [Fact]
    public void BuildReleaseUrl_LinksSemVerTagsAndOmitsDev()
    {
        Assert.Equal(
            "https://github.com/NickSpaghetti/nick-spagetti-dev/releases/tag/v0.4.2",
            AppVersion.BuildReleaseUrl("v0.4.2"));
        Assert.Null(AppVersion.BuildReleaseUrl("dev"));
        Assert.Null(AppVersion.BuildReleaseUrl("vercel"));
    }
}
