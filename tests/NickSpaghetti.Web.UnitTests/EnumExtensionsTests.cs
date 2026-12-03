using NickSpaghetti.Web.Extensions;
using NickSpaghetti.Web.Models.Enums;
using Xunit;

namespace NickSpaghetti.Web.UnitTests;

public sealed class EnumExtensionsTests
{
    [Fact]
    public void EnumSlugs_UseCanonicalWireValues()
    {
        Assert.Equal("all", PostStatusFilter.All.ToQueryValue());
        Assert.Equal("draft", PostStatusFilter.Draft.ToQueryValue());
        Assert.Equal("published", PostStatusFilter.Published.ToQueryValue());

        Assert.Equal("software", ProjectCategory.Software.ToSlug());
        Assert.Equal("games", ProjectCategory.Games.ToSlug());
        Assert.Equal("infra", ProjectCategory.Infra.ToSlug());
        Assert.Equal("hardware", ProjectCategory.Hardware.ToSlug());
        Assert.Equal("3d-printing", ProjectCategory.ThreeDPrinting.ToSlug());
        Assert.Equal("3d printing", ProjectCategory.ThreeDPrinting.ToLabel());

        Assert.Equal("devlog", PostCategory.Devlog.ToSlug());
        Assert.Equal("game-development", PostCategory.GameDevelopment.ToSlug());
        Assert.Equal("game development", PostCategory.GameDevelopment.ToLabel());
        Assert.Equal("iot", PostCategory.Iot.ToSlug());
        Assert.Equal("IoT", PostCategory.Iot.ToLabel());
    }

    [Theory]
    [InlineData("999")]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("BeastCoast")]
    [InlineData("GameDevelopment")]
    public void TryParseCategories_RejectsNumericAndNonCanonicalStrings(string raw)
    {
        Assert.False(EnumExtensions.TryParseProjectCategory(raw, out _));
        Assert.False(EnumExtensions.TryParsePostCategory(raw, out _));
    }

    [Theory]
    [InlineData("999")]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("unknown")]
    public void TryParsePostStatusFilter_RejectsNumericAndInvalidValues(string raw)
    {
        Assert.False(EnumExtensions.TryParsePostStatusFilter(raw, out _));
    }

    [Fact]
    public void TryParseCategories_AcceptsCanonicalWireSlugs()
    {
        Assert.True(EnumExtensions.TryParseProjectCategory("3d-printing", out ProjectCategory projCat));
        Assert.Equal(ProjectCategory.ThreeDPrinting, projCat);

        Assert.True(EnumExtensions.TryParsePostCategory("game-development", out PostCategory postCat));
        Assert.Equal(PostCategory.GameDevelopment, postCat);
    }
}
