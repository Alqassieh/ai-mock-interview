using System.Net;
using MockInterview.Api.Data;

namespace MockInterview.Api.Jobs;

/// <summary>
/// Calls the public APIs of the three job boards. The hosts are fixed and slugs and IDs are escaped,
/// so nothing a user enters can make it call another address.
/// </summary>
public class JobBoardClient(HttpClient http)
{
    /// <exception cref="HttpRequestException">The board doesn't exist or can't be read.</exception>
    public async Task<JobPosting[]> GetBoardAsync(Ats ats, string slug, CancellationToken cancellationToken)
    {
        var name = Uri.EscapeDataString(slug);
        var json = await http.GetByteArrayAsync(ats switch
        {
            Ats.Greenhouse => $"https://boards-api.greenhouse.io/v1/boards/{name}/jobs?content=true",
            Ats.Lever => $"https://api.lever.co/v0/postings/{name}?mode=json",
            Ats.Ashby => $"https://api.ashbyhq.com/posting-api/job-board/{name}?includeCompensation=true",
            _ => throw new ArgumentOutOfRangeException(nameof(ats)),
        }, cancellationToken);
        return JobBoardParser.ParseBoard(ats, json);
    }

    /// <summary>Gets a single posting, or null if it doesn't exist (anymore).</summary>
    /// <exception cref="HttpRequestException">The job board can't be reached.</exception>
    public async Task<JobPosting?> GetPostingAsync(
        Ats ats, string slug, string externalId, CancellationToken cancellationToken)
    {
        var name = Uri.EscapeDataString(slug);
        var id = Uri.EscapeDataString(externalId);
        try
        {
            if (ats == Ats.Ashby)
            {
                // Has no API for a single posting.
                return (await GetBoardAsync(ats, slug, cancellationToken))
                    .FirstOrDefault(posting => posting.ExternalId.Equals(externalId, StringComparison.OrdinalIgnoreCase));
            }

            return JobBoardParser.ParsePosting(ats, await http.GetByteArrayAsync(
                ats == Ats.Greenhouse
                    ? $"https://boards-api.greenhouse.io/v1/boards/{name}/jobs/{id}"
                    : $"https://api.lever.co/v0/postings/{name}/{id}?mode=json",
                cancellationToken));
        }
        catch (HttpRequestException e) when (e.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    /// <summary>The company's real name, or null if the job board doesn't tell.</summary>
    public async Task<string?> GetCompanyNameAsync(Ats ats, string slug, CancellationToken cancellationToken)
    {
        if (ats != Ats.Greenhouse)
        {
            return null;
        }

        var json = await http.GetByteArrayAsync(
            $"https://boards-api.greenhouse.io/v1/boards/{Uri.EscapeDataString(slug)}", cancellationToken);
        return JobBoardParser.ParseCompanyName(json);
    }

    public static void Configure(HttpClient client)
    {
        client.Timeout = TimeSpan.FromSeconds(10); // includes reading the answer
        client.MaxResponseContentBufferSize = 50 * 1024 * 1024;
        client.DefaultRequestHeaders.UserAgent.ParseAdd("AiMockInterview/1.0 (public job board reader)");
    }

    // Redirects could lead to any address, so they count as failures.
    public static SocketsHttpHandler CreateHandler() => new()
    {
        AllowAutoRedirect = false,
        AutomaticDecompression = DecompressionMethods.All,
    };
}
