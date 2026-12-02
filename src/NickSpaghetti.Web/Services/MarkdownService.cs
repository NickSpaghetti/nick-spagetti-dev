using Markdig;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace NickSpaghetti.Web.Services;

public sealed class MarkdownService
{
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder()
        .UsePipeTables()
        .UseGridTables()
        .UseAutoLinks()
        .UseTaskLists()
        .UseEmphasisExtras()
        .UseFootnotes()
        .UseDefinitionLists()
        .UseAbbreviations()
        .UseAutoIdentifiers()
        .DisableHtml()
        .Build();

    public static string RenderToHtml(string markdown)
    {
        if (string.IsNullOrWhiteSpace(markdown))
        {
            return string.Empty;
        }

        MarkdownDocument document = Markdown.Parse(markdown, Pipeline);
        SanitizeDocumentUrls(document);
        using StringWriter writer = new();
        Markdig.Renderers.HtmlRenderer renderer = new(writer);
        Pipeline.Setup(renderer);
        renderer.Render(document);
        writer.Flush();
        return writer.ToString();
    }

    private static void SanitizeDocumentUrls(MarkdownDocument document)
    {
        foreach (LinkInline link in document.Descendants<LinkInline>())
        {
            if (!IsSafeRenderUrl(link.Url))
            {
                link.Url = string.Empty;
            }
        }

        foreach (AutolinkInline autolink in document.Descendants<AutolinkInline>())
        {
            if (!autolink.IsEmail && !IsSafeRenderUrl(autolink.Url))
            {
                autolink.Url = string.Empty;
            }
        }
    }

    private static bool IsSafeRenderUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return true;
        }

        string trimmed = url.Trim();
        if (trimmed.StartsWith('#'))
        {
            return true;
        }

        if (trimmed.StartsWith('/') && !trimmed.StartsWith("//", StringComparison.Ordinal) && !trimmed.StartsWith("/\\", StringComparison.Ordinal))
        {
            return true;
        }

        return Uri.TryCreate(trimmed, UriKind.Absolute, out Uri? parsed)
            && (parsed.Scheme == Uri.UriSchemeHttps
                || parsed.Scheme == Uri.UriSchemeHttp
                || parsed.Scheme == Uri.UriSchemeMailto);
    }

    public static int EstimateReadMinutes(ReadOnlySpan<char> markdown)
    {
        int words = 0;
        bool inWord = false;

        foreach (char c in markdown)
        {
            if (char.IsWhiteSpace(c))
            {
                inWord = false;
            }
            else if (!inWord)
            {
                words++;
                inWord = true;
            }
        }

        return Math.Max(1, (words + 199) / 200);
    }
}
