using System.Text;
using MockInterview.Api.Data;
using MockInterview.Api.Jobs;

namespace MockInterview.Api.Tests;

public class JobBoardParserTests
{
    [Fact]
    public void Reads_greenhouse_jobs()
    {
        var posting = Assert.Single(Parse(Ats.Greenhouse, """
            {"jobs":[
              {"id":8138044,"title":"Backend  Engineer ","location":{"name":"Austin, TX or Remote"},
               "absolute_url":"https://boards.greenhouse.io/acme/jobs/8138044",
               "updated_at":"2026-12-15T17:31:45-05:00","first_published":"2026-12-10T13:00:00-05:00",
               "content":"&lt;p&gt;Pay &amp;amp; perks: 3 &amp;lt; 5&lt;/p&gt;&lt;ul&gt;&lt;li&gt;&lt;p&gt;C#&lt;/p&gt;&lt;/li&gt;&lt;li&gt;SQL&lt;/li&gt;&lt;/ul&gt;"},
              {"id":2,"title":"Bad link","location":{"name":"Remote"},"absolute_url":"javascript:alert(1)",
               "first_published":"2026-12-10T13:00:00-05:00","content":""},
              {"id":3,"title":null},
              null
            ]}
            """));

        Assert.Equal(("8138044", "Backend Engineer", "Austin, TX or Remote", true, true),
            (posting.ExternalId, posting.Title, posting.Location, posting.IsRemote, posting.IsUsBased));
        Assert.Equal(new DateTime(2026, 12, 10, 18, 0, 0, DateTimeKind.Utc), posting.PostedAt);
        Assert.Equal("Pay & perks: 3 < 5\n\n- C#\n\n- SQL", HtmlText.Strip(posting.DescriptionHtml));
    }

    [Fact]
    public void Reads_lever_postings()
    {
        var postings = Parse(Ats.Lever, """
            [{"id":"a-1","text":"Engineer","country":"US","workplaceType":"remote","createdAt":1795942666195,
              "categories":{"location":"Springfield","allLocations":["Springfield","Toronto"]},
              "hostedUrl":"https://jobs.lever.co/acme/a-1","description":"<div>Intro</div>",
              "lists":[{"text":"Requirements","content":"<li>3+ years of C#</li>"}],"additional":"<p>Benefits</p>",
              "salaryRange":{"min":20,"max":27.5,"currency":"USD","interval":"per-hour-wage"}},
             {"id":"a-2","text":"Engineer","country":"GB","createdAt":1795942666195,
              "categories":{"location":"Remote"},"hostedUrl":"https://jobs.lever.co/acme/a-2"}]
            """);

        Assert.Equal([true, false], postings.Select(posting => posting.IsUsBased));
        Assert.Equal(("Springfield; Toronto", true, "$20 - $27.50/hr"),
            (postings[0].Location, postings[0].IsRemote, postings[0].Salary));
        Assert.Equal("Intro\n\nRequirements\n\n- 3+ years of C#\n\nBenefits",
            HtmlText.Strip(postings[0].DescriptionHtml).Replace("\n\n\n", "\n\n"));
    }

    [Fact]
    public void Reads_ashby_jobs()
    {
        var postings = Parse(Ats.Ashby, """
            {"jobs":[
              {"id":"b-1","title":"Engineer","location":"London, UK","isRemote":false,"isListed":true,
               "address":{"postalAddress":{"addressCountry":"United Kingdom"}},
               "secondaryLocations":[{"location":"Remote","address":{"postalAddress":{"addressCountry":"United States"}}}],
               "publishedAt":"2026-12-19T06:47:34.720+00:00","jobUrl":"https://jobs.ashbyhq.com/acme/b-1",
               "descriptionHtml":"<p>Hi</p>","compensation":{"scrapeableCompensationSalarySummary":"$120K - $150K"}},
              {"id":"b-2","title":"Remote elsewhere","location":"Remote","publishedAt":"2026-12-19T06:47:34Z",
               "address":{"postalAddress":{"addressCountry":"Canada"}},"jobUrl":"https://jobs.ashbyhq.com/acme/b-2"},
              {"id":"b-3","title":"Hidden","location":"Remote","isListed":false,"publishedAt":"2026-12-19T06:47:34Z",
               "jobUrl":"https://jobs.ashbyhq.com/acme/b-3"}
            ]}
            """);

        Assert.Equal(["b-1", "b-2"], postings.Select(posting => posting.ExternalId));
        Assert.Equal([true, false], postings.Select(posting => posting.IsUsBased));
        Assert.Equal(("London, UK; Remote", "$120K - $150K"), (postings[0].Location, postings[0].Salary));
    }

    [Fact]
    public void Strips_html()
    {
        Assert.Equal("Title\n\nOne two\nthree\n<b>not a tag</b>", HtmlText.Strip(
            "<style>p{}</style><h1>Title</h1><p class=\"a>\">One\n <b>two</b><br/>three</p>&lt;b&gt;not a tag&lt;/b&gt;<script>x()</script>\0")
            .Replace("\">", ""));
    }

    [Fact]
    public void Reads_companies_from_csv()
    {
        var companies = CompanySeeder.Read(new StringReader(
            "name,ats,slug,domain\n\"Glossier, Inc.\",greenhouse,glossier,glossier.com\nX,workday,x,x.com\nY,ashby,y,\n"));

        Assert.Equal([("Glossier, Inc.", Ats.Greenhouse, "glossier", "glossier.com"), ("Y", Ats.Ashby, "y", null)],
            companies.Select(company => (company.Name, company.Ats, company.Slug, company.Domain)));
    }

    private static JobPosting[] Parse(Ats ats, string json) =>
        JobBoardParser.ParseBoard(ats, Encoding.UTF8.GetBytes(json));
}
