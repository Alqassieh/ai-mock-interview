using System.Collections.Concurrent;
using System.Net;

namespace MockInterview.Api.Tests;

/// <summary>Stands in for the internet: answers the URLs it knows, and 404 for all others.</summary>
public class FakeJobBoards : HttpMessageHandler
{
    public ConcurrentDictionary<string, string> Pages { get; } = new();

    /// <summary>How many of the next requests are answered with 429.</summary>
    public int TooManyRequests { get; set; }

    public ConcurrentQueue<string> Requests { get; } = new();

    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var url = request.RequestUri!.AbsoluteUri;
        Requests.Enqueue(url);
        if (TooManyRequests > 0)
        {
            TooManyRequests--;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.TooManyRequests));
        }

        return Task.FromResult(Pages.TryGetValue(url, out var json)
            ? new HttpResponseMessage { Content = new StringContent(json) }
            : new HttpResponseMessage(HttpStatusCode.NotFound));
    }

    // The handler is shared by all clients of a test.
    protected override void Dispose(bool disposing)
    {
    }
}
