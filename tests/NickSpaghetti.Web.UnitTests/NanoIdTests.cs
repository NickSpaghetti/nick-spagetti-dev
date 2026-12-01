using NickSpaghetti.Web.Services;
using Xunit;

namespace NickSpaghetti.Web.UnitTests;

public sealed class NanoIdTests
{
    [Fact]
    public void NewId_ReturnsValid12CharLowercaseAlphanumericId()
    {
        string id = NanoId.NewId();

        Assert.Equal(NanoId.DefaultLength, id.Length);
        Assert.True(NanoId.IsValid(id));
    }

    [Theory]
    [InlineData("")]
    [InlineData("short")]
    [InlineData("UPPERCASE123")]
    [InlineData("bad-char_123")]
    [InlineData("toolong123456789")]
    public void IsValid_RejectsInvalidIds(string candidate)
    {
        Assert.False(NanoId.IsValid(candidate));
    }
}
