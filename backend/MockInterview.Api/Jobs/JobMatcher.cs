using System.Text.RegularExpressions;
using MockInterview.Api.Data;

namespace MockInterview.Api.Jobs;

/// <summary>Everything about a job except its long description.</summary>
public record JobFacts(
    Guid Id, string Company, string? CompanyDomain, string Title, string Location, bool IsRemote, DateTime PostedAt,
    string Url, int? MinYears, string? Salary, Sponsorship Sponsorship, string[] Skills);

public record JobMatch(
    Guid Id, string Company, string? CompanyDomain, string Title, string Location, bool IsRemote, DateTime PostedAt,
    string Url, int? MinYears, string? Salary, string Sponsorship, string[] Skills, int FitScore,
    string[] MatchedSkills, string[] MissingSkills, string[] Reasons);

public enum JobLevel
{
    Any,
    Intern,
    Junior,
    Mid,
}

/// <summary>Compares jobs with a resume. Plain arithmetic, so that it can run on thousands of jobs.</summary>
public static partial class JobMatcher
{
    private const double TitlePoints = 30;
    private const double SkillPoints = 45;
    private const double ExperiencePoints = 15;
    private const double SponsorshipPoints = 10;

    // A job that lists fewer skills than this says little about the fit, whether they match or not.
    private const int MeaningfulSkillCount = 3;

    /// <param name="searchedTitle">If empty, the other parts of the score make up the whole.</param>
    public static JobMatch Match(JobFacts job, ResumeProfile? profile, string? searchedTitle, bool needsSponsorship)
    {
        var known = profile?.Skills ?? [];
        string[] matched = [.. job.Skills.Intersect(known)];
        var years = profile?.EstimatedYears ?? 0;

        var score = SkillPoints * ScoreSkills(matched.Length, job.Skills.Length)
            + ExperiencePoints * ScoreExperience(job.MinYears, years)
            + SponsorshipPoints * ScoreSponsorship(job.Sponsorship, needsSponsorship);
        var searched = Tokenize(searchedTitle ?? "");
        double? titleScore = searched.Count > 0 ? ScoreTitle(searched, Tokenize(job.Title)) : null;
        score = titleScore is not null
            ? score + TitlePoints * titleScore.Value
            : score * 100 / (100 - TitlePoints);

        return new JobMatch(
            job.Id, job.Company, job.CompanyDomain, job.Title, job.Location, job.IsRemote, job.PostedAt, job.Url,
            job.MinYears, job.Salary, job.Sponsorship.ToApiName(), job.Skills, (int)Math.Round(score),
            matched, [.. job.Skills.Except(known)], [.. GetReasons(job, titleScore, matched.Length, years)]);
    }

    public static bool IsLevel(string title, int? minYears, JobLevel level)
    {
        if (level == JobLevel.Any)
        {
            return true;
        }

        var isIntern = InternTitle().IsMatch(title);
        if (level == JobLevel.Intern || isIntern)
        {
            return level == JobLevel.Intern && isIntern;
        }

        if (SeniorTitle().IsMatch(title))
        {
            return false;
        }

        var isJunior = JuniorTitle().IsMatch(title);
        return level == JobLevel.Junior
            ? isJunior || minYears <= 2
            : !isJunior && minYears is null or >= 2 and <= 5;
    }

    private static double ScoreSkills(int matched, int total)
    {
        // Skills the job doesn't name count as half matched.
        var unnamed = Math.Max(0, MeaningfulSkillCount - total);
        return (matched + unnamed * 0.5) / (total + unnamed);
    }

    private static double ScoreExperience(int? minYears, int years) =>
        minYears is null ? 2 / 3.0 : 1 - Math.Clamp((minYears.Value - (years + 1)) / 3.0, 0, 1);

    // Someone who doesn't need a visa loses nothing when there is no sponsorship.
    private static double ScoreSponsorship(Sponsorship sponsorship, bool needed) => (needed, sponsorship) switch
    {
        (false, _) or (_, Sponsorship.Ok) => 1,
        (_, Sponsorship.Unknown) => 0.5,
        _ => 0,
    };

    /// <summary>Mostly how much of the searched title is there, and a bit how much else is.</summary>
    private static double ScoreTitle(HashSet<string> searched, HashSet<string> title)
    {
        double shared = searched.Count(title.Contains);
        return title.Count == 0 ? 0 : 0.8 * shared / searched.Count + 0.2 * shared / title.Count;
    }

    private static IEnumerable<string> GetReasons(JobFacts job, double? titleScore, int matched, int years)
    {
        if (titleScore is not null)
        {
            yield return titleScore switch
            {
                >= 0.8 => "Title matches your search",
                >= 0.3 => "Title partly matches your search",
                _ => "Title doesn't match your search",
            };
        }

        yield return job.Skills.Length == 0
            ? "Lists no specific tech skills"
            : $"Matches {matched} of {job.Skills.Length} skill{(job.Skills.Length == 1 ? "" : "s")}";

        if (job.MinYears is { } minYears)
        {
            yield return minYears == 0 ? "No experience required"
                : minYears > years + 1 ? $"Asks {minYears}+ years, your resume shows about {years}"
                : $"Asks {minYears}+ year{(minYears == 1 ? "" : "s")}";
        }

        yield return job.Sponsorship switch
        {
            Sponsorship.Ok => "Offers visa sponsorship",
            Sponsorship.Blocked => "No visa sponsorship",
            _ => "No sponsorship blocker",
        };
    }

    private static HashSet<string> Tokenize(string title)
    {
        var text = title.ToLowerInvariant()
            .Replace("front end", "frontend").Replace("front-end", "frontend")
            .Replace("back end", "backend").Replace("back-end", "backend")
            .Replace("full stack", "fullstack").Replace("full-stack", "fullstack")
            .Replace("machine learning", "ml");
        return [.. Token().Matches(text).Select(match => match.Value.TrimEnd('.') switch
        {
            "developer" or "programmer" or "engineering" or "development" => "engineer",
            "sr" => "senior",
            "jr" => "junior",
            "internship" => "intern",
            "and" or "of" or "the" or "a" or "for" or "in" => "",
            var token => token,
        }).Where(token => token != "")];
    }

    [GeneratedRegex(@"[\p{L}\d.][\p{L}\d+#.]*")]
    private static partial Regex Token();

    [GeneratedRegex(@"\b(?:interns?|internships?|co-?op)\b", RegexOptions.IgnoreCase)]
    private static partial Regex InternTitle();

    [GeneratedRegex(@"\b(?:junior|jr|entry[ -]level|associate|new grad(?:uate)?|graduate|early career|university|apprentice)\b",
        RegexOptions.IgnoreCase)]
    private static partial Regex JuniorTitle();

    [GeneratedRegex(
        @"\b(?:senior|sr|staff|principal|lead|manager|director|head|vp|vice president|chief|architect|distinguished|fellow|partner|III|IV|V)\b",
        RegexOptions.IgnoreCase)]
    private static partial Regex SeniorTitle();
}
