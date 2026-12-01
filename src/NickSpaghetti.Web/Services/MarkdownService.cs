using Markdig;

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

        return Markdown.ToHtml(markdown, Pipeline);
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
