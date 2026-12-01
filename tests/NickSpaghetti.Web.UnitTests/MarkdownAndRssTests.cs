using NickSpaghetti.Web.Models;
using NickSpaghetti.Web.Services;
using Xunit;

namespace NickSpaghetti.Web.UnitTests;

public sealed class MarkdownAndRssTests
{
    [Fact]
    public void RenderToHtml_DisablesRawHtmlAndScriptTags()
    {
        string html = MarkdownService.RenderToHtml("# Title\n\n<script>alert('xss')</script>");

        Assert.Contains("<h1", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<script>", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("&lt;script&gt;", html, StringComparison.Ordinal);
    }

    [Fact]
    public void EstimateReadMinutes_AllocatesZeroBytes()
    {
        const string sample = "Hello world from BeastCoast game devlog running on .NET 11 Native AOT.";
        _ = MarkdownService.EstimateReadMinutes(sample);

        long before = GC.GetAllocatedBytesForCurrentThread();
        int total = 0;
        for (int i = 0; i < 1_000; i++)
        {
            total += MarkdownService.EstimateReadMinutes(sample);
        }

        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(1_000, total);
        Assert.Equal(0L, allocated);
    }

    [Fact]
    public void BuildFeed_ProducesValidRss20Xml()
    {
        Post[] posts =
        [
            new Post
            {
                Id = "a1b2c3d4e5f6",
                Slug = "first-post",
                Title = "First Post",
                Summary = "Summary text",
                BodyMarkdown = "# Hi",
                Category = "devlog",
                PublishedAt = "2026-11-30T12:00:00Z",
                UpdatedAt = "2026-11-30T12:00:00Z",
                IsPublished = 1,
            },
        ];

        string xml = RssService.BuildFeed("https://nickspaghetti.dev", posts);

        Assert.Contains("<rss version=\"2.0\">", xml, StringComparison.Ordinal);
        Assert.Contains("<link>https://nickspaghetti.dev/posts/first-post</link>", xml, StringComparison.Ordinal);
        Assert.Contains("<title>First Post</title>", xml, StringComparison.Ordinal);
    }
}
