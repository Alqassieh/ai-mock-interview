using MockInterview.Api.Data;
using MockInterview.Api.Jobs;

namespace MockInterview.Api.Tests;

public class JobMatcherTests
{
    private static readonly ResumeProfile Profile = new() { Skills = ["C#", "SQL", "React"], EstimatedYears = 2 };

    [Fact]
    public void A_perfect_match_scores_100()
    {
        var match = Match(Job("Backend Engineer", ["C#", "SQL", "React"], minYears: 3), "Backend Developer");

        Assert.Equal(100, match.FitScore);
        Assert.Equal(["Title matches your search", "Matches 3 of 3 skills", "Asks 3+ years", "No sponsorship blocker"], match.Reasons);
    }

    [Fact]
    public void Nothing_in_common_scores_almost_nothing()
    {
        var match = JobMatcher.Match(
            Job("Nurse", ["Java", "AWS", "Docker"], minYears: 10, Sponsorship.Blocked), Profile, "Backend Developer", true);

        Assert.Equal(0, match.FitScore);
        Assert.Equal(["Title doesn't match your search", "Matches 0 of 3 skills",
                "Asks 10+ years, your resume shows about 2", "No visa sponsorship"],
            match.Reasons);
    }

    [Fact]
    public void Splits_skills_into_matched_and_missing()
    {
        var match = Match(Job("Engineer", ["C#", "Docker", "SQL", "AWS"]));

        Assert.Equal(["C#", "SQL"], match.MatchedSkills);
        Assert.Equal(["Docker", "AWS"], match.MissingSkills);
        Assert.Equal(["Title partly matches your search", "Matches 2 of 4 skills", "No sponsorship blocker"], match.Reasons);
    }

    [Theory]
    [InlineData("Backend Developer", "Title matches your search")]
    [InlineData("Senior Back-End Engineer, Payments", "Title matches your search")]
    [InlineData("Sales Engineer", "Title partly matches your search")]
    [InlineData("Nurse", "Title doesn't match your search")]
    public void Says_how_well_the_title_matches(string title, string reason) =>
        Assert.Equal(reason, Match(Job(title, ["C#"])).Reasons[0]);

    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    public void Says_nothing_about_the_title_without_a_search(string? searched) =>
        Assert.DoesNotContain(Match(Job("Nurse", ["C#"]), searched).Reasons, reason => reason.StartsWith("Title"));

    [Fact]
    public void Each_part_changes_the_score()
    {
        var best = Job("Backend Engineer", ["C#", "SQL", "React"], minYears: 2);
        var score = Match(best).FitScore;

        Assert.True(score > Match(best with { Title = "Sales Engineer" }).FitScore);
        Assert.True(score > Match(best with { Skills = ["C#", "SQL", "Docker"] }).FitScore);
        Assert.True(score > Match(best with { MinYears = 4 }).FitScore);
        Assert.True(Match(best with { MinYears = 4 }).FitScore > Match(best with { MinYears = 8 }).FitScore);
        Assert.Equal(score, Match(best with { MinYears = 3 }).FitScore); // one year short is fine
    }

    [Fact]
    public void Sponsorship_only_matters_to_those_who_need_it()
    {
        int Score(Sponsorship sponsorship, bool needed) => JobMatcher.Match(
            Job("Engineer", ["C#"], sponsorship: sponsorship), Profile, "Engineer", needed).FitScore;

        Assert.Equal(Score(Sponsorship.Ok, false), Score(Sponsorship.Blocked, false));
        Assert.True(Score(Sponsorship.Ok, true) > Score(Sponsorship.Unknown, true));
        Assert.True(Score(Sponsorship.Unknown, true) > Score(Sponsorship.Blocked, true));
    }

    [Fact]
    public void Scores_without_a_searched_title_or_resume_stay_in_range()
    {
        Assert.Equal(100, Match(Job("Engineer", ["C#", "SQL", "React"], minYears: 1), title: null).FitScore);
        Assert.InRange(JobMatcher.Match(Job("Engineer", []), null, null, false).FitScore, 0, 100);
    }

    [Theory]
    [InlineData("Software Engineer Intern", null, JobLevel.Intern)]
    [InlineData("Software Engineering Internship (Summer 2027)", 0, JobLevel.Intern)]
    [InlineData("Junior Developer", null, JobLevel.Junior)]
    [InlineData("Software Engineer, New Grad", null, JobLevel.Junior)]
    [InlineData("Software Engineer", 1, JobLevel.Junior)]
    [InlineData("Software Engineer", 2, JobLevel.Junior, JobLevel.Mid)]
    [InlineData("Software Engineer", 4, JobLevel.Mid)]
    [InlineData("Software Engineer", null, JobLevel.Mid)]
    [InlineData("Software Engineer", 8)]
    [InlineData("Senior Software Engineer", 3)]
    [InlineData("Sr. Engineer", null)]
    [InlineData("Engineering Manager", 1)]
    [InlineData("International Account Executive", 3, JobLevel.Mid)] // not an intern
    public void Levels(string title, int? minYears, params JobLevel[] levels)
    {
        Assert.Equal(levels, new[] { JobLevel.Intern, JobLevel.Junior, JobLevel.Mid }
            .Where(level => JobMatcher.IsLevel(title, minYears, level)));
        Assert.True(JobMatcher.IsLevel(title, minYears, JobLevel.Any));
    }

    private static JobMatch Match(JobFacts job, string? title = "Backend Engineer") =>
        JobMatcher.Match(job, Profile, title, needsSponsorship: false);

    private static JobFacts Job(
        string title, string[] skills, int? minYears = null, Sponsorship sponsorship = Sponsorship.Unknown) =>
        new(Guid.NewGuid(), "Acme", null, title, "Remote", true, DateTime.UtcNow, "https://acme.example", minYears, null,
            sponsorship, skills);
}
