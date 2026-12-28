using System.Text;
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
        var lines = markdown.Split('\n');

        for (var index = 0; index < lines.Length; index++)
        {
            var line = lines[index];
            var trimmed = line.Trim();
            if (trimmed.Length == 0)
            {
                list = null;
                paragraph = null;
                continue;
            }

            if (IsListItem(trimmed))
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
            var headingMarker = HeadingMarker(trimmed);
            if (headingMarker > 0)
            {
                // Keep feedback headings subordinate to the page's Coach feedback heading.
                var level = Math.Min(6, headingMarker + 2);
                result.AppendHtml(Block($"h{level}", trimmed[(headingMarker + 1)..]));
                paragraph = null;
                continue;
            }

            if (ReadTable(lines, ref index) is { } table)
            {
                result.AppendHtml(table);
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

    private static bool IsListItem(string text) =>
        text.Length >= 2 && text[1] == ' ' && text[0] is '-' or '*' or '+';

    private static int HeadingMarker(string text)
    {
        var marker = text.IndexOf(' ');
        return marker is >= 1 and <= 6 && text[..marker].All(character => character == '#') ? marker : 0;
    }

    private static TagBuilder? ReadTable(string[] lines, ref int index)
    {
        if (index + 1 >= lines.Length || SplitCells(lines[index]) is not { } headings ||
            SplitCells(lines[index + 1]) is not { } dividers || headings.Count != dividers.Count ||
            !dividers.All(divider => TableDivider().IsMatch(divider)))
        {
            return null;
        }

        var alignment = dividers.Select(divider => (divider.StartsWith(':'), divider.EndsWith(':')) switch
        {
            (true, true) => "coach-align-center",
            (false, true) => "coach-align-end",
            _ => null
        }).ToArray();

        var head = new TagBuilder("thead");
        head.InnerHtml.AppendHtml(TableRow(headings, alignment, header: true));
        var body = new TagBuilder("tbody");
        index++;
        while (index + 1 < lines.Length)
        {
            var nextLine = lines[index + 1].Trim();
            if (IsListItem(nextLine) || HeadingMarker(nextLine) > 0 || SplitCells(nextLine) is not { } cells)
            {
                break;
            }

            body.InnerHtml.AppendHtml(TableRow(cells, alignment, header: false));
            index++;
        }

        var table = new TagBuilder("table");
        table.InnerHtml.AppendHtml(head);
        table.InnerHtml.AppendHtml(body);
        var scroll = new TagBuilder("div");
        scroll.AddCssClass("coach-table-scroll");
        scroll.Attributes["role"] = "region";
        scroll.Attributes["aria-label"] = "Feedback table";
        scroll.Attributes["tabindex"] = "0";
        scroll.InnerHtml.AppendHtml(table);
        return scroll;
    }

    private static List<string>? SplitCells(string line)
    {
        var text = line.Trim();
        if (!text.Contains('|')) return null;

        var cells = new List<string>();
        var cell = new StringBuilder();
        var hasSeparator = false;
        for (var index = 0; index < text.Length; index++)
        {
            var character = text[index];
            if (character == '\\' && index + 1 < text.Length && text[index + 1] is '\\' or '|')
            {
                cell.Append(text[++index]);
            }
            else if (character == '|')
            {
                hasSeparator = true;
                if (index > 0) cells.Add(cell.ToString().Trim());
                cell.Clear();
            }
            else
            {
                cell.Append(character);
            }
        }

        if (cell.Length > 0) cells.Add(cell.ToString().Trim());
        return hasSeparator && cells.Count > 0 ? cells : null;
    }

    private static TagBuilder TableRow(List<string> cells, string?[] alignment, bool header)
    {
        var row = new TagBuilder("tr");
        for (var column = 0; column < alignment.Length; column++)
        {
            var element = Block(header ? "th" : "td", column < cells.Count ? cells[column] : string.Empty);
            if (header) element.Attributes["scope"] = "col";
            if (alignment[column] is { } cssClass) element.AddCssClass(cssClass);
            row.InnerHtml.AppendHtml(element);
        }

        return row;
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

    [GeneratedRegex(@"\A:?-+:?\z", RegexOptions.NonBacktracking)]
    private static partial Regex TableDivider();
}
