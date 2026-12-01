using NickSpaghetti.Web.Models.Exceptions;
using NickSpaghetti.Web.Services;
using Xunit;

namespace NickSpaghetti.Web.UnitTests;

public sealed class TagServiceTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("dotnet")]
    [InlineData("c#, dotnet, game-dev, esp32")]
    [InlineData("c++, iot_2026")]
    public void ValidateTagsCsv_ValidInputs_ReturnsNull(string? input)
    {
        Assert.Null(TagService.ValidateTagsCsv(input));
    }

    [Theory]
    [InlineData("c# dotnet")]
    [InlineData("dotnet; homelab")]
    [InlineData("dotnet,")]
    [InlineData(",dotnet")]
    [InlineData("dotnet,,homelab")]
    [InlineData("bad!tag")]
    public void ValidateTagsCsv_InvalidInputs_ReturnsInvalidTagException(string input)
    {
        InvalidTagException? error = TagService.ValidateTagsCsv(input);
        Assert.NotNull(error);
        Assert.True(error.Errors.ContainsKey("tags"));
    }
}
