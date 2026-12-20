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
