using System.Text.RegularExpressions;
using MockInterview.Api.Data;

namespace MockInterview.Api.Jobs;

/// <summary>
/// Finds out whether a company sponsors visas. Always looks at the whole text: splitting it into sentences at ". "
/// would break "U.S. citizen" apart.
/// </summary>
public static partial class SponsorshipRule
{
    private const string Us = @"(?:U\.?\s?S\.?(?:\s?A\.?)?|United States|American)";
    private const string Not =
        @"(?:unable|not able|cannot|can not|can't|won't|will not|do not|does not|don't|doesn't|aren't|isn't|"
        + @"are not|is not|not in a position|not currently|no longer)";
    private const string Give = @"(?:offer|provide|support|consider|extend|grant)(?:s|ing)?";
    private const string Clearance = @"(?:security|government|secret|TS|TS/SCI|DoD|public trust)[\w /-]{0,27}? clearance";

    // Enough to see the rest of the phrase, in characters.
    private const int Context = 160;

    public static Sponsorship Detect(string text)
    {
        var normalized = Whitespace().Replace(text, " ").Replace('’', '\'').Replace('‑', '-');
        normalized = OtherSponsors().Replace(normalized, "");

        // Only the text around the words that matter is checked: the patterns are slow on long descriptions.
        var available = false;
        var end = 0;
        foreach (Match keyword in Keyword().Matches(normalized))
        {
            if (keyword.Index < end)
            {
                continue; // already part of the previous piece
            }

            var start = Math.Max(0, keyword.Index - Context);
            end = Math.Min(normalized.Length, keyword.Index + Context);
            var length = Math.Min(normalized.Length, end + Context) - start;
            var piece = normalized.Substring(start, length);
            if (Blocked().IsMatch(piece))
            {
                return Sponsorship.Blocked;
            }

            available |= Available().IsMatch(piece);
        }

        return available ? Sponsorship.Ok : Sponsorship.Unknown;
    }

    // Words between two phrases are matched as one run of characters, "[\w ]{0,54}?". Repeated groups such as
    // "(?: \w+){0,6}?" would backtrack for minutes on some descriptions.

    // "We can't sponsor visas for every role" means that they do for some, hence the lookaheads.
    [GeneratedRegex(
        // Citizens only
        $@"\bmust (?:be|hold|have|possess)(?: an?)?(?: sole| current| active| \([i1a]\))? {Us} (?:citizen|national|person)"
        + $@"|\b{Us} citizens? only\b"
        + $@"|(?<!\b(?:no|not|without) (?:\w+ )?){Us} citizenship (?:status )?(?:is )?(?:a )?(?:required|requirement|mandatory)"
        + $@"|(?<!\bnot )\brequires?d?:? (?:an? )?{Us} citizenship"
        + $@"|\b(?:only|limited to|open to|restricted to)(?: \w+)? {Us} (?:citizens|persons)"
        + $@"|(?<=^|[•*:-] ){Us} citizen(?:ship)?\b(?! (?:is )?(?:preferred|a plus|status))"

        // Clearance
        + $@"|(?<!\b(?:no|not|without)(?: an?)?(?: active| current)? ){Clearance}(?: is| are)? (?:required|mandatory|needed)"
        + $@"|(?<!\bnot )\b(?:must|requires?|required to|ability to|able to|eligible to|eligible for)[\w ,./-]{{0,72}}? {Clearance}"
        + $@"|(?<=^|[•*:-] )(?:an? )?(?:active|current|existing|top secret|TS/SCI)[\w ./-]{{0,36}}? clearance\b"
        + @"(?! (?:is |are )?(?:preferred|a plus|desired|nice))"

        // No sponsorship
        + $@"|\b{Not}[\w ,/-]{{0,54}}? sponsor(?:ing)?\b(?! events)(?![\w ]{{0,27}}? (?:every|all)\b)"
        + $@"|\b{Not}[\w ,/-]{{0,54}}? {Give}[\w ,/-]{{0,54}}? sponsorship"
        + $@"|\b{Not}(?: \w+)?(?: be)? (?:eligible|available|open)[\w /-]{{0,45}}? sponsorship"
        + @"|\bsponsorship(?: available| offered| provided)? ?[:?-] ?(?:no\b|none|not\b|unavailable)"
        + @"|\bsponsorship(?: \([^)]{0,60}\))?[\w /-]{0,36}? (?:(?:is|are|will|can)(?: \w+)? ?not\b|cannot\b|isn't|won't|unavailable|not (?:available|offered|provided|possible|supported))"
        + @"|\bno [\w /-]{0,36}?\bsponsorship\b"
        + @"|\bwithout [\w ,/-]{0,72}?\b(?:sponsorship|sponsoring|sponsor)\b"
        + @"|\bnot(?:,? (?:now|currently|presently|or|in|the|future|at|any|this|time))*,? (?:need|require)[\w /-]{0,54}? sponsorship",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Blocked();

    [GeneratedRegex(
        @"(?<!\b(?:whether|if)[\w ]{0,27}? )\bsponsorship[\w /-]{0,36}? (?:is |are |may be |can be |will be )?(?:available|offered|provided|possible|considered|supported)"
        + @"|\b(?:visa|immigration|H-?1B|green card) sponsorship ?[:-] ?(?:yes|available)"
        + @"|\b(?:we|will|can|do|does|able to|willing to|happy to|open to|offer|offers) [\w /-]{0,18}?\bsponsor(?:ing)? [\w /-]{0,63}?\b(?:visas?|H-?1B|work permits?|green cards?)"
        + $@"|\b(?:we|will|can|do|does|able to|willing to|happy to) [\w ]{{0,18}}?\b{Give} [\w ,/-]{{0,36}}?\b(?:visa|immigration|H-?1B|green card|employment|work authorization) sponsorship"
        + @"|\b(?:visa|H-?1B) sponsorship is included"
        + @"|\bsponsorship are (?:welcome|encouraged)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Available();

    [GeneratedRegex(@"sponsor|citizen|clearance|\bpersons?\b|\bnational\b", RegexOptions.IgnoreCase)]
    private static partial Regex Keyword();

    [GeneratedRegex(@"\b(?:executive|bank|BIN|plan|event|financial|project|clinical|study|brand|sports)[ -]sponsor\w*",
        RegexOptions.IgnoreCase)]
    private static partial Regex OtherSponsors();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}
