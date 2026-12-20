using System.Net;
using System.Text.RegularExpressions;

namespace MockInterview.Api.Jobs;

/// <summary>Turns the HTML of a job description into readable plain text.</summary>
public static partial class HtmlText
{
    public const int MaxLength = 30_000;

    public static string Strip(string html)
    {
        var text = Hidden().Replace(html, " ");
        text = Whitespace().Replace(text, " "); // line breaks in the source mean nothing
        text = ListItem().Replace(text, "\n- ");
        text = Block().Replace(text, "\n");
        text = Tag().Replace(text, "");

        // Only after removing the tags: an escaped "&lt;" is text.
        return Clean(WebUtility.HtmlDecode(text));
    }

    /// <summary>Tidies up whitespace, and removes NUL characters, which Postgres can't store.</summary>
    public static string Clean(string text)
    {
        text = text.Replace("\0", "").Replace('\u00a0', ' ').ReplaceLineEndings("\n");
        text = Spaces().Replace(text, " ");
        text = LineEdges().Replace(text, "\n");
        text = BlankLines().Replace(text, "\n\n").Trim();
        if (text.Length <= MaxLength)
        {
            return text;
        }

        // Don't cut a character that takes two chars (e.g. an emoji) in half.
        return text[..(char.IsHighSurrogate(text[MaxLength - 1]) ? MaxLength - 1 : MaxLength)];
    }

    [GeneratedRegex(@"<!--.*?-->|<(script|style)\b.*?</\1\s*>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex Hidden();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    [GeneratedRegex(@"<li\b[^>]*>(?:\s|<(?:p|div)\b[^>]*>)*", RegexOptions.IgnoreCase)]
    private static partial Regex ListItem();

    [GeneratedRegex(@"<br\b[^>]*>|</?(?:p|div|h[1-6]|ul|ol|table|tr|section|article|blockquote)\b[^>]*>",
        RegexOptions.IgnoreCase)]
    private static partial Regex Block();

    [GeneratedRegex(@"</?[a-zA-Z][^>]*>")]
    private static partial Regex Tag();

    [GeneratedRegex(@"[ \t]+")]
    private static partial Regex Spaces();

    [GeneratedRegex(@" ?\n ?")]
    private static partial Regex LineEdges();

    [GeneratedRegex(@"\n{3,}")]
    private static partial Regex BlankLines();
}
