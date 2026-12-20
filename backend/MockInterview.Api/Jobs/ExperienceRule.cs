using System.Globalization;
using System.Text.RegularExpressions;

namespace MockInterview.Api.Jobs;

/// <summary>Finds the minimum years of experience a job asks for.</summary>
public static partial class ExperienceRule
{
    private const int MaxYears = 20;

    public static int? FindMinYears(string text)
    {
        var mentions = Years().Matches(text)
            .Where(match => !OtherYears().IsMatch(Before(text, match)) && !OtherSubject().IsMatch(After(text, match)))
            .Select(match => (Match: match, Years: int.Parse(match.Groups["years"].Value, CultureInfo.InvariantCulture)))
            .Where(mention => mention.Years <= MaxYears)
            .ToArray();
        if (mentions.Length == 0)
        {
            return null;
        }

        // The first requirement is usually the overall one, followed by more specific ones.
        var experience = mentions.FirstOrDefault(mention => Experience().IsMatch(After(text, mention.Match)));
        return (experience.Match is null ? mentions[0] : experience).Years;
    }

    private static string Before(string text, Match match) =>
        text[Math.Max(0, match.Index - 40)..match.Index];

    private static string After(string text, Match match)
    {
        var start = match.Index + match.Length;
        return text[start..Math.Min(text.Length, start + 120)];
    }

    // At any position the range is tried first, so "2–5 years" is 2 and not 5.
    [GeneratedRegex(
        @"(?<![\d.,$])(?:"
        + @"(?<years>\d{1,2})\s*\+?\s*(?:-|–|—|‑|to)\s*\d{1,2}\s*\+?\s*(?:years?|yrs?)\b"
        + @"|(?<years>\d{1,2})\s*(?:\+|plus|or more)\s*(?:years?|yrs?)\b"
        + @"|(?<years>\d{1,2})\s*(?:years?|yrs?)\b['’]?(?=\s*(?:\+|or more|of\b|experience|working\b|in\b|as\b|leading\b|managing\b|building\b)|[\w ,/-]{1,40}\bexperience)"
        + @"|(?:at least|minimum(?: of)?|min\.?)\s+(?<years>\d{1,2})\s*(?:years?|yrs?)\b)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Years();

    // "Over the past 10+ years, we have ..."
    [GeneratedRegex(@"\b(?:past|last|for (?:over|more than|nearly|almost)|(?<!\b(?:look|looking|searching|asking) )for|next|in business|history of|within|every)\s*$",
        RegexOptions.IgnoreCase)]
    private static partial Regex OtherYears();

    [GeneratedRegex(@"^\W*(?:old|of age|or older|ago|in business\W*(?:$|and\b)|of (?:age|history|innovation|university|college|education))\b",
        RegexOptions.IgnoreCase)]
    private static partial Regex OtherSubject();

    [GeneratedRegex(@"\bexperience", RegexOptions.IgnoreCase)]
    private static partial Regex Experience();
}
