using Microsoft.EntityFrameworkCore;
using Microsoft.VisualBasic.FileIO;
using MockInterview.Api.Data;

namespace MockInterview.Api.Jobs;

/// <summary>Copies the companies from Data/Seed/companies.csv (name,ats,slug,domain) into the database.</summary>
public class CompanySeeder(AppDbContext db, IWebHostEnvironment environment)
{
    /// <summary>Adds new companies and updates changed ones. Removing a row doesn't remove the company.</summary>
    public async Task SeedAsync(CancellationToken cancellationToken)
    {
        var known = (await db.Companies.ToListAsync(cancellationToken))
            .ToDictionary(company => (company.Ats, company.Slug.ToLowerInvariant()));
        using var file = File.OpenText(Path.Combine(environment.ContentRootPath, "Data", "Seed", "companies.csv"));
        foreach (var row in Read(file))
        {
            if (known.TryGetValue((row.Ats, row.Slug.ToLowerInvariant()), out var company))
            {
                company.Name = row.Name;
                company.Domain = row.Domain;
            }
            else
            {
                db.Companies.Add(row);
                known.Add((row.Ats, row.Slug.ToLowerInvariant()), row);
            }
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Reads the file, skipping the header and rows for job boards that aren't supported.</summary>
    public static IEnumerable<Company> Read(TextReader csv)
    {
        using var parser = new TextFieldParser(csv);
        parser.SetDelimiters(",");
        parser.HasFieldsEnclosedInQuotes = true;
        while (!parser.EndOfData)
        {
            if (parser.ReadFields() is [var name, var ats, var slug, var domain, ..]
                && Enum.TryParse<Ats>(ats, ignoreCase: true, out var parsed) && name != "" && slug != "")
            {
                yield return new Company
                {
                    Name = name,
                    Ats = parsed,
                    Slug = slug,
                    Domain = domain == "" ? null : domain,
                };
            }
        }
    }
}
