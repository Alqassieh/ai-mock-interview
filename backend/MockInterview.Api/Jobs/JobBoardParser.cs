using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using MockInterview.Api.Data;

namespace MockInterview.Api.Jobs;

/// <summary>A posting in the same form for every job board, before any rules are applied.</summary>
/// <param name="Salary">If the job board has it as structured data.</param>
public record JobPosting(
    string ExternalId, string Title, string Location, bool IsRemote, bool IsUsBased, string Url, DateTime PostedAt,
    string DescriptionHtml, string? Salary = null);

/// <summary>Reads the answers of the job boards' public APIs. Postings without the basics are left out.</summary>
public static class JobBoardParser
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    public static JobPosting[] ParseBoard(Ats ats, ReadOnlySpan<byte> json) => ats switch
    {
        Ats.Greenhouse => Convert(Read<GreenhouseBoard>(json).Jobs, FromGreenhouse),
        Ats.Lever => Convert(Read<LeverPosting[]>(json), FromLever),
        Ats.Ashby => Convert(Read<AshbyBoard>(json).Jobs, FromAshby),
        _ => throw new ArgumentOutOfRangeException(nameof(ats)),
    };

    /// <summary>Reads a single posting. Ashby has no API for that.</summary>
    public static JobPosting? ParsePosting(Ats ats, ReadOnlySpan<byte> json) => ats switch
    {
        Ats.Greenhouse => FromGreenhouse(Read<GreenhouseJob>(json)),
        Ats.Lever => FromLever(Read<LeverPosting>(json)),
        _ => throw new ArgumentOutOfRangeException(nameof(ats)),
    };

    public static string? ParseCompanyName(ReadOnlySpan<byte> greenhouseBoard) =>
        HtmlText.Clean(Read<GreenhouseCompany>(greenhouseBoard).Name ?? "") is { Length: > 0 } name ? name : null;

    private static T Read<T>(ReadOnlySpan<byte> json) =>
        JsonSerializer.Deserialize<T>(json, Options) ?? throw new JsonException("The answer is null.");

    private static JobPosting[] Convert<T>(T?[]? items, Func<T, JobPosting?> convert) where T : class =>
        [.. (items ?? []).OfType<T>().Select(convert).OfType<JobPosting>().DistinctBy(posting => posting.ExternalId)];

    private static JobPosting? FromGreenhouse(GreenhouseJob job)
    {
        var location = job.Location?.Name ?? "";
        return Create(
            job.Id.ToString(), job.Title, location, HasRemote(location), UsLocation.IsUs(location), job.AbsoluteUrl,
            job.FirstPublished ?? job.UpdatedAt,
            WebUtility.HtmlDecode(job.Content ?? "")); // the HTML itself is escaped
    }

    private static JobPosting? FromLever(LeverPosting posting)
    {
        var main = posting.Categories?.Location ?? "";
        string[] others = [.. (posting.Categories?.AllLocations ?? []).Where(location => location != main)];

        // The country only says something about the main location.
        var isUs = posting.Country switch
        {
            "US" => true,
            null or "" => UsLocation.IsUs(main),
            _ => false,
        };
        var lists = (posting.Lists ?? []).Select(list => $"<h3>{list.Text}</h3><ul>{list.Content}</ul>");
        return Create(
            posting.Id, posting.Text, string.Join("; ", others.Prepend(main)),
            posting.WorkplaceType == "remote" || HasRemote(main),
            isUs || others.Any(UsLocation.IsUs), posting.HostedUrl,
            posting.CreatedAt is { } created ? DateTimeOffset.FromUnixTimeMilliseconds(created) : null,
            $"{posting.Description}{string.Concat(lists)}{posting.Additional}{posting.SalaryDescription}",
            posting.SalaryRange is { } range ? FormatRange(range.Min, range.Max, range.Currency, range.Interval) : null);
    }

    private static JobPosting? FromAshby(AshbyJob job)
    {
        if (job.IsListed == false)
        {
            return null;
        }

        var places = (job.SecondaryLocations ?? []).Select(other => (other.Location, other.Address))
            .Prepend((job.Location, job.Address))
            .Where(place => !string.IsNullOrWhiteSpace(place.Location))
            .ToArray();
        return Create(
            job.Id, job.Title, string.Join("; ", places.Select(place => place.Location)),
            job.IsRemote == true || job.WorkplaceType == "Remote",
            // Adding the country tells Dublin, Ohio from Dublin, Ireland, and where a "Remote" job is.
            places.Any(place => UsLocation.IsUs($"{place.Location}, {place.Address?.PostalAddress?.AddressCountry}")),
            job.JobUrl, job.PublishedAt, job.DescriptionHtml ?? "",
            job.Compensation?.ScrapeableCompensationSalarySummary);
    }

    private static JobPosting? Create(
        string? id, string? title, string location, bool isRemote, bool isUs, string? url, DateTimeOffset? postedAt,
        string html, string? salary = null)
    {
        title = HtmlText.Clean(title ?? "").ReplaceLineEndings(" ");

        // The URL becomes a link in the app, so nothing like "javascript:" may get through.
        if (string.IsNullOrWhiteSpace(id) || title.Length == 0 || postedAt is null
            || !Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme is not ("https" or "http"))
        {
            return null;
        }

        return new JobPosting(
            id, title, HtmlText.Clean(location), isRemote, isUs, uri.AbsoluteUri, postedAt.Value.UtcDateTime, html,
            string.IsNullOrWhiteSpace(salary) ? null : HtmlText.Clean(salary));
    }

    private static bool HasRemote(string location) => location.Contains("remote", StringComparison.OrdinalIgnoreCase);

    private static string? FormatRange(decimal? min, decimal? max, string? currency, string? interval)
    {
        var symbol = currency is null or "USD" ? "$" : $"{currency} ";
        string[] amounts = [.. new[] { min, max }.OfType<decimal>().Where(amount => amount > 0).Distinct()
            .Select(amount => symbol + amount.ToString(amount % 1 == 0 ? "N0" : "N2",
                System.Globalization.CultureInfo.InvariantCulture))];
        return amounts.Length == 0
            ? null
            : string.Join(" - ", amounts) + (interval?.Contains("hour") == true ? "/hr" : "");
    }

    private record GreenhouseBoard(GreenhouseJob?[]? Jobs);

    private record GreenhouseCompany(string? Name);

    private record GreenhouseJob(
        long Id, string? Title, GreenhouseLocation? Location, string? Content,
        [property: JsonPropertyName("absolute_url")] string? AbsoluteUrl,
        [property: JsonPropertyName("first_published")] DateTimeOffset? FirstPublished,
        [property: JsonPropertyName("updated_at")] DateTimeOffset? UpdatedAt);

    private record GreenhouseLocation(string? Name);

    private record LeverPosting(
        string? Id, string? Text, LeverCategories? Categories, string? Country, string? WorkplaceType,
        string? HostedUrl, long? CreatedAt, string? Description, LeverList[]? Lists, string? Additional,
        string? SalaryDescription, LeverSalary? SalaryRange);

    private record LeverCategories(string? Location, string[]? AllLocations);

    private record LeverList(string? Text, string? Content);

    private record LeverSalary(decimal? Min, decimal? Max, string? Currency, string? Interval);

    private record AshbyBoard(AshbyJob?[]? Jobs);

    private record AshbyJob(
        string? Id, string? Title, string? Location, AshbyAddress? Address, AshbyLocation[]? SecondaryLocations,
        bool? IsRemote, bool? IsListed, string? WorkplaceType, string? JobUrl, DateTimeOffset? PublishedAt,
        string? DescriptionHtml, AshbyCompensation? Compensation);

    private record AshbyLocation(string? Location, AshbyAddress? Address);

    private record AshbyAddress(AshbyPostalAddress? PostalAddress);

    private record AshbyPostalAddress(string? AddressCountry);

    private record AshbyCompensation(string? ScrapeableCompensationSalarySummary);
}
