using MockInterview.Api.Data;
using MockInterview.Api.Jobs;

namespace MockInterview.Api.Tests;

public class JobRuleTests
{
    [Theory]
    [InlineData("Due to federal contracts, you must be a U.S. citizen. No exceptions.")]
    [InlineData("Applicants must be a US Citizen or permanent resident")]
    [InlineData("To conform to export regulations, applicant must be a (i) U.S. citizen or national, (ii) ...")]
    [InlineData("U.S. citizenship is required for this role.")]
    [InlineData("This position is limited to U.S. persons under ITAR.")]
    [InlineData("We are unable to sponsor or take over sponsorship of an employment visa at this time.")]
    [InlineData("Acme is not able to provide visa sponsorship for this position.")]
    [InlineData("At this time, we cannot offer visa sponsorship.")]
    [InlineData("We don’t sponsor visas.")]
    [InlineData("We do not currently offer immigration sponsorship.")]
    [InlineData("This role is not eligible for visa sponsorship.")]
    [InlineData("Visa sponsorship is not available for this role.")]
    [InlineData("Must be authorized to work in the U.S. without sponsorship now or in the future.")]
    [InlineData("Work in the US without the need for current or future visa sponsorship.")]
    [InlineData("Candidates must not require sponsorship now or in the future.")]
    [InlineData("No visa sponsorship.")]
    [InlineData("Active Top Secret security clearance required.")]
    [InlineData("Security clearance is required.")]
    [InlineData("Must be able to obtain and maintain a U.S. government security clearance.")]
    [InlineData("Visa Sponsorship Available: No Minimum Requirements")]
    [InlineData("Visa sponsorship (including H-1B sponsorship) is not available for this position.")]
    [InlineData("Work authorization that does not now or in the future require sponsorship of a visa.")]
    [InlineData("What You Must Have\n- U.S. citizenship and an active TS/SCI clearance")]
    [InlineData("What You'll Need\n- An active TS/SCI clearance, or eligibility to obtain one.")]
    public void Sponsorship_blocked(string text) => Assert.Equal(Sponsorship.Blocked, SponsorshipRule.Detect(text));

    [Theory]
    [InlineData("Visa sponsorship is available for this role.")]
    [InlineData("We offer H-1B visa sponsorship to qualified candidates.")]
    [InlineData("We're happy to sponsor visas for exceptional engineers.")]
    [InlineData("Visa sponsorship: We do sponsor visas! However, we aren't able to successfully sponsor visas for every role and every candidate.")]
    [InlineData("We do sponsor and take over sponsorship of employment visas for this role.")]
    [InlineData("Candidates requiring visa sponsorship are welcome to apply")]
    public void Sponsorship_ok(string text) => Assert.Equal(Sponsorship.Ok, SponsorshipRule.Detect(text));

    [Theory]
    [InlineData("You must be authorized to work in the U.S. We are an equal opportunity employer.")]
    [InlineData("Serve as executive sponsor for key accounts, and advocate and sponsor change.")]
    [InlineData("Experience in sports marketing and sponsorship activations.")]
    [InlineData("No security clearance required.")]
    [InlineData("A security clearance is not required.")]
    [InlineData("We hire regardless of race, religion or citizenship status.")]
    [InlineData("")]
    [InlineData("Able to close mid-market deals without executive sponsorship.")]
    [InlineData("Each posting states whether visa sponsorship for employment is available for that role.")]
    [InlineData("Teamwork is not optional. 401k with a company-sponsored match")]
    public void Sponsorship_unknown(string text) => Assert.Equal(Sponsorship.Unknown, SponsorshipRule.Detect(text));

    [Theory]
    [InlineData("3+ years of experience with C#", 3)]
    [InlineData("3+ years", 3)]
    [InlineData("2–5 years of industry experience", 2)] // en dash
    [InlineData("2—5 years of experience", 2)] // em dash
    [InlineData("2-5+ yrs experience", 2)]
    [InlineData("0 to 2 years of experience", 0)]
    [InlineData("A minimum of 3-6 years of sales experience", 3)]
    [InlineData("At least 4 years of full-stack software development", 4)]
    [InlineData("minimum of 2 years in a similar role", 2)]
    [InlineData("Must have at least 3+ years of pre-sales experience", 3)]
    [InlineData("4 years + experience in a software engineering role", 4)]
    [InlineData("5 years of experience", 5)]
    [InlineData("5+ years of software experience, including 2+ years with Kubernetes", 5)]
    [InlineData("For over 10+ years we have built software. You have 3+ years of experience.", 3)]
    [InlineData("We are searching for 8+ years of experience across the stack", 8)]
    [InlineData("- 3+ years of service desk or IT support experience", 3)]
    [InlineData("- 3-4 years in business development", 3)]
    [InlineData("- 5 years working in an electronics inspection environment", 5)]
    [InlineData("- 10+ years of growth marketing experience", 10)]
    [InlineData("Must be 18 years of age or older. 1+ years of retail experience", 1)]
    public void Minimum_years(string text, int years) => Assert.Equal(years, ExperienceRule.FindMinYears(text));

    [Theory]
    [InlineData("You must be at least 18 years old.")]
    [InlineData("2–3 company holidays per year")]
    [InlineData("Multi-year roadmaps and a 4 year degree")]
    [InlineData("Over the past 25+ years, we have grown")]
    [InlineData("With 50+ years of innovation")]
    [InlineData("")]
    [InlineData("Must be 18 years of age or older.")]
    [InlineData("We have been in business for 90 years! An award for 10 years running.")]
    public void No_minimum_years(string text) => Assert.Null(ExperienceRule.FindMinYears(text));

    [Theory]
    [InlineData("The pay range is $120,000 - $150,000 plus equity", "$120,000 - $150,000")]
    [InlineData("range for this role is $170,400 – $255,700. This", "$170,400 - $255,700")]
    [InlineData("Salary: $161,637.00 - $238,700.50/yr.", "$161,637 - $238,700.50")]
    [InlineData("$120K—$150K", "$120,000 - $150,000")]
    [InlineData("$120-150K DOE", "$120,000 - $150,000")]
    [InlineData("from $95,000 to $110,000 USD", "$95,000 - $110,000")]
    [InlineData("We pay $60/hr", "$60/hr")]
    [InlineData("$20 - $27.50 per hour", "$20 - $27.50/hr")]
    [InlineData("a base of $150,000 per year", "$150,000")]
    [InlineData("a $100B market and $20M–$50M in volume. Pay: $65,000-$70,000.", "$65,000 - $70,000")]
    [InlineData("Annual Salary: $240,000—$240,000 USD", "$240,000")]
    [InlineData("a salary range of $164,000– - $205,000 .", "$164,000 - $205,000")]
    public void Salary(string text, string salary) => Assert.Equal(salary, SalaryRule.Find(text));

    [Theory]
    [InlineData("Businesses processing $20M–$50M in annual payment volume")]
    [InlineData("We automate over $275B in annualized spend")]
    [InlineData("A $500 - $1,500 learning stipend and $2,000 per year for travel")]
    [InlineData("We raised $150 million to $200 million")]
    public void No_salary(string text) => Assert.Null(SalaryRule.Find(text));

    [Theory]
    [InlineData("C#, .NET and SQL Server", "C#|SQL|.NET|SQL Server")]
    [InlineData("csharp / ASP.NET Core", "C#|.NET")]
    [InlineData("C++ (not C#)", "C#|C++")]
    [InlineData("React.js, Node.js and Postgres.", "React|Node.js|PostgreSQL")]
    [InlineData("ReactJS with TypeScript/JavaScript", "JavaScript|TypeScript|React")]
    [InlineData("React Native", "React|React Native")]
    [InlineData("JavaScript, not the other one", "JavaScript")]
    [InlineData("Java, Go, and Rust", "Java|Rust|Go")]
    [InlineData("Experience in Go or Golang", "Go")]
    [InlineData("Python/Go/TypeScript", "TypeScript|Python|Go")]
    [InlineData("tape measures, and Go/NoGo gauges, and Go/No-Go positions", "")]
    [InlineData("K8s on AWS and GCP", "AWS|Google Cloud|Kubernetes")]
    [InlineData("You react quickly, excel at your go-to-market job, and express ideas. Go above and beyond.", "")]
    [InlineData("Silver Spring office, TS/SCI clearance, American Express", "")]
    [InlineData("Java with Spring Boot, JS/TS", "Java|TypeScript|Spring|JavaScript")]
    [InlineData("Legit digital reactions, javascripts", "")]
    public void Skills(string text, string skills) => Assert.Equal(skills, string.Join('|', SkillCatalog.Find(text)));

    [Fact]
    public void Long_descriptions_are_fast()
    {
        // Descriptions are untrusted: no text may make the patterns backtrack for long.
        string[] fillers = ["not be a an the ", "- 5 years of a, ", "$100,000 - ", "must be U.S. sponsor ", "sponsorship not, ", "1 1 1 "];
        var timer = System.Diagnostics.Stopwatch.StartNew();
        foreach (var filler in fillers)
        {
            var text = string.Concat(Enumerable.Repeat(filler, HtmlText.MaxLength / filler.Length));
            SponsorshipRule.Detect(text);
            ExperienceRule.FindMinYears(text);
            SalaryRule.Find(text);
            SkillCatalog.Find(text);
        }

        Assert.InRange(timer.Elapsed.TotalSeconds, 0, 5);
    }
}
