using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Html;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace WitseeCompanion.Web.Coach;

public static partial class CoachMarkdown
{
    public static IHtmlContent Render(string markdown)
    {
        var result = new HtmlContentBuilder();
        TagBuilder? list = null;
        TagBuilder? paragraph = null;

        foreach (var line in markdown.Split('\n'))
        {
            var trimmed = line.Trim();
            if (trimmed.Length == 0)
            {
                list = null;
                paragraph = null;
                continue;
            }

            if (trimmed.StartsWith("- ", StringComparison.Ordinal) ||
                trimmed.StartsWith("* ", StringComparison.Ordinal) ||
                trimmed.StartsWith("+ ", StringComparison.Ordinal))
            {
                if (list is null)
                {
                    list = new TagBuilder("ul");
                    result.AppendHtml(list);
                }

                list.InnerHtml.AppendHtml(Block("li", trimmed[2..]));
                paragraph = null;
                continue;
            }

            list = null;
            var headingMarker = trimmed.IndexOf(' ');
            if (headingMarker is >= 1 and <= 6 && trimmed[..headingMarker].All(character => character == '#'))
            {
                // Keep feedback headings subordinate to the page's Coach feedback heading.
                var level = Math.Min(6, headingMarker + 2);
                result.AppendHtml(Block($"h{level}", trimmed[(headingMarker + 1)..]));
                paragraph = null;
                continue;
            }

            if (paragraph is null)
            {
                paragraph = new TagBuilder("p");
                result.AppendHtml(paragraph);
            }
            else
            {
                paragraph.InnerHtml.Append("\n");
            }

            AppendInline(paragraph.InnerHtml, line);
        }

        return result;
    }

    private static TagBuilder Block(string tag, string text)
    {
        var element = new TagBuilder(tag);
        AppendInline(element.InnerHtml, text);
        return element;
    }

    private static void AppendInline(IHtmlContentBuilder output, string text)
    {
        var position = 0;
        foreach (Match match in Emphasis().Matches(text))
        {
            output.Append(text[position..match.Index]);
            var content = match.Groups[1].Success ? match.Groups[1] : match.Groups[2];
            var element = new TagBuilder(match.Groups[1].Success ? "strong" : "em");
            element.InnerHtml.Append(content.Value);
            output.AppendHtml(element);
            position = match.Index + match.Length;
        }

        output.Append(text[position..]);
    }

    [GeneratedRegex(@"\*\*([^*]+)\*\*|\*([^*]+)\*", RegexOptions.NonBacktracking)]
    private static partial Regex Emphasis();
}
