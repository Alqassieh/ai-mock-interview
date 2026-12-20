using MockInterview.Api.Resumes;

namespace MockInterview.Api.Tests;

public class ResumeExperienceTests
{
    private static readonly DateTime Today = new(2026, 12, 20, 0, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData("Acme, Engineer, Jan 2022 – Present", 4)]
    [InlineData("Acme, Engineer, January 2022 - current", 4)]
    [InlineData("Acme 03/2020 — 04/2023", 3)]
    [InlineData("Acme 2019 - 2021", 2)]
    [InlineData("Acme Sept. 2023 to Dec. 2024", 1)]
    [InlineData("Acme Jan 2020 - Jan 2022\nBeta Jan 2021 - Jan 2023", 3)] // the overlap counts once
    [InlineData("Acme Jan 2020 - Jan 2021\nBeta Jan 2023 - Jan 2024", 2)] // the gap doesn't count
    [InlineData("Internship May 2024 - Aug 2024", 0)]
    [InlineData("Acme Jan 1990 - Present", 20)] // capped
    [InlineData("Acme Jan 2025 - Dec 2030", 1)] // not beyond today
    [InlineData("Acme Dec 2024 - Jan 2020", 0)]
    [InlineData("Call 2019-2021-555. Five years of experience.", 2)]
    [InlineData("", 0)]
    public void Adds_up_date_ranges(string text, int years) =>
        Assert.Equal(years, ResumeExperience.EstimateYears(text, Today));

    [Fact]
    public void Studies_and_projects_do_not_count()
    {
        const string resume = """
            Jane Doe
            EDUCATION
            State University, BSc, Aug 2016 - May 2020
            Work Experience:
            Acme, Engineer, Jan 2024 - Jan 2026
            Projects
            Chess engine, Jan 2010 - Present
            """;
        Assert.Equal(2, ResumeExperience.EstimateYears(resume, Today));
        Assert.Equal(1, ResumeExperience.EstimateYears(
            "State University 2016 - 2020\nAcme, Engineer, Jan 2024 - Jan 2025", Today));
    }
}
