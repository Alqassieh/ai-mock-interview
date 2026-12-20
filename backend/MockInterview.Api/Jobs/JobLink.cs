using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;
using MockInterview.Api.Data;

namespace MockInterview.Api.Jobs;

/// <summary>
/// A link to a posting on one of the supported job boards. The link itself is never requested: only these parts of it
/// are used, to call the job board's API (see <see cref="JobBoardClient"/>).
/// </summary>
public partial record JobLink(Ats Ats, string Slug, string ExternalId)
{
    private const int MaxUrlLength = 2000;

    public static bool TryParse(string? url, [NotNullWhen(true)] out JobLink? link)
    {
        link = null;
        url = url?.Trim() ?? "";
        if (url.Length is 0 or > MaxUrlLength)
        {
            return false;
        }

        if (!url.Contains("://"))
        {
            url = "https://" + url; // as shown in the address bar of some browsers
        }

        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme is not ("https" or "http")
            || !uri.IsDefaultPort || uri.UserInfo != "")
        {
            return false;
        }

        var path = uri.Segments.Select(segment => Uri.UnescapeDataString(segment.Trim('/')))
            .Where(segment => segment != "").ToArray();
        link = (uri.Host, path) switch
        {
            ("boards.greenhouse.io" or "job-boards.greenhouse.io", ["embed", "job_app"]) => FromEmbed(uri.Query),
            ("boards.greenhouse.io" or "job-boards.greenhouse.io", [var slug, "jobs", var id, ..]) =>
                new JobLink(Ats.Greenhouse, slug, id),
            ("jobs.lever.co", [var slug, var id, ..]) => new JobLink(Ats.Lever, slug, id.ToLowerInvariant()),
            ("jobs.ashbyhq.com", [var slug, var id, ..]) => new JobLink(Ats.Ashby, slug, id.ToLowerInvariant()),
            _ => null,
        };

        if (link is not null && (!SlugFormat().IsMatch(link.Slug) || !(link.Ats == Ats.Greenhouse
            ? NumericId().IsMatch(link.ExternalId)
            : Guid.TryParseExact(link.ExternalId, "D", out _))))
        {
            link = null;
        }

        return link is not null;
    }

    // Companies that show the posting on their own site: /embed/job_app?for=acme&token=123
    private static JobLink? FromEmbed(string query)
    {
        var values = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(query);
        return values.TryGetValue("for", out var slug) && values.TryGetValue("token", out var id)
            ? new JobLink(Ats.Greenhouse, slug.ToString(), id.ToString())
            : null;
    }

    [GeneratedRegex(@"\A[A-Za-z0-9][A-Za-z0-9._ -]{0,99}\z")]
    private static partial Regex SlugFormat();

    [GeneratedRegex(@"\A[0-9]{1,18}\z")]
    private static partial Regex NumericId();
}
