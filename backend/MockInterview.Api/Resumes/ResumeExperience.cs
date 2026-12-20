using System.Globalization;
using System.Text.RegularExpressions;

namespace MockInterview.Api.Resumes;

/// <summary>
/// Estimates the years of work experience from date ranges such as "Jan 2022 – Present". Conservative: jobs at the
/// same time count once, and studies and projects don't count.
/// </summary>
public static partial class ResumeExperience
{
    private const int MaxYears = 20;
    private const int MaxHeadingLength = 40;

    private const string Months = "Jan|Feb|Mar|Apr|May|Jun|Jul|Aug|Sep|Oct|Nov|Dec";
    private const string Month = $@"(?:{Months})[a-z]*\.?,?\s*|(?:0?[1-9]|1[0-2])\s?/\s?";

    public static int EstimateYears(string resumeText, DateTime today)
    {
        // Ranges as months since year 0. The end is exclusive, so "Jan 2022 – Mar 2022" counts as two months.
        var now = today.Year * 12 + today.Month - 1;
        var ranges = DateRange().Matches(FindWorkHistory(resumeText))
            .Select(match => (
                Start: ToMonths(match.Groups["startMonth"], match.Groups["startYear"]),
                End: match.Groups["endYear"].Success
                    ? Math.Min(now, ToMonths(match.Groups["endMonth"], match.Groups["endYear"]))
                    : now))
            .Where(range => range.Start < range.End)
            .OrderBy(range => range.Start);

        var months = 0;
        var covered = 0;
        foreach (var (start, end) in ranges)
        {
            months += Math.Max(0, end - Math.Max(start, covered));
            covered = Math.Max(covered, end);
        }

        return Math.Min(MaxYears, months / 12);
    }

    /// <summary>The sections about work, or everything except the sections about something else if there are none.</summary>
    private static string FindWorkHistory(string text)
    {
        var work = new List<string>();
        var unknown = new List<string>();
        var current = unknown;
        foreach (var line in text.Split('\n'))
        {
            var heading = line.Trim(' ', '\t', ':', '-', '•', '*', '_');
            if (heading.Length <= MaxHeadingLength && OtherHeading().IsMatch(heading))
            {
                current = null;
            }
            else if (heading.Length <= MaxHeadingLength && WorkHeading().IsMatch(heading))
            {
                current = work;
            }

            if (current == work || !Studies().IsMatch(line))
            {
                current?.Add(line);
            }
        }

        return string.Join('\n', work.Count > 0 ? work : unknown);
    }

    private static int ToMonths(Group month, Group year)
    {
        // Without a month, the middle of the year is closest on average.
        var number = 7;
        if (month.Success)
        {
            var digits = month.Value.TrimEnd(' ', '/', '\t');
            number = int.TryParse(digits, CultureInfo.InvariantCulture, out var parsed)
                ? parsed
                : Array.FindIndex(Months.Split('|'),
                    name => month.Value.StartsWith(name, StringComparison.OrdinalIgnoreCase)) + 1;
        }

        return int.Parse(year.Value, CultureInfo.InvariantCulture) * 12 + number - 1;
    }

    [GeneratedRegex(
        $@"(?<![\d/])(?<startMonth>{Month})?(?<startYear>(?:19|20)\d\d)\s*(?:-|–|—|\bto\b|\buntil\b)\s*"
        + $@"(?:(?<endMonth>{Month})?(?<endYear>(?:19|20)\d\d)(?!\d)|(?:present|current|now|today|ongoing)\b)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DateRange();

    [GeneratedRegex(
        @"^(?:(?:work|professional|relevant|industry|employment|career|technical|internship|engineering|research|teaching)\s+)*"
        + @"(?:experiences?|employment|history|internships?)(?:\s*(?:&|and)\s+\w+)?$",
        RegexOptions.IgnoreCase)]
    private static partial Regex WorkHeading();

    [GeneratedRegex(
        @"^(?:\w+\s+){0,2}(?:education|academics?|projects?|project experience|certifications?|certificates|skills|coursework|"
        + @"volunteer(?:ing| work| experience)?|activities|awards|honou?rs|publications|interests|languages|leadership(?: experience)?|summary|objective|profile|references)"
        + @"(?:\s*(?:&|and|,)\s+\w+(?:\s+\w+)?)?$",
        RegexOptions.IgnoreCase)]
    private static partial Regex OtherHeading();

    [GeneratedRegex(@"\b(?:university|college|bachelor|master|school|degree|diploma|GPA|B\.?S\.?c?|M\.?S\.?c?|Ph\.?D)\b",
        RegexOptions.IgnoreCase)]
    private static partial Regex Studies();
}
