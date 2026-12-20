using System.Threading.Channels;
using Microsoft.Extensions.Options;

namespace MockInterview.Api.Jobs;

public class JobOptions
{
    /// <summary>The hour of the day, in UTC, at which the job boards are scanned.</summary>
    public int ScanHour { get; set; }
}

/// <summary>Lets an endpoint ask for a scan and see whether one is running.</summary>
public class JobScanTrigger
{
    private readonly Channel<bool> _requests = Channel.CreateUnbounded<bool>();
    private int _running;

    public bool Running => Volatile.Read(ref _running) == 1;

    public ChannelReader<bool> Requests => _requests.Reader;

    /// <summary>Returns false if a scan is already running or about to start.</summary>
    public bool TryStart() => TryBegin() && _requests.Writer.TryWrite(true);

    public bool TryBegin() => Interlocked.CompareExchange(ref _running, 1, 0) == 0;

    public void End() => Volatile.Write(ref _running, 0);
}

/// <summary>Scans the job boards once a day, and whenever <see cref="JobScanTrigger"/> is used.</summary>
public class JobScanService(
    JobScanTrigger trigger, JobScanner scanner, IServiceScopeFactory scopes, IOptions<JobOptions> options,
    ILogger<JobScanService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            using var scope = scopes.CreateScope();
            await scope.ServiceProvider.GetRequiredService<CompanySeeder>().SeedAsync(stoppingToken);
        }
        catch (Exception e) when (!stoppingToken.IsCancellationRequested)
        {
            logger.LogError(e, "Could not load the companies. The next scan tries again");
        }

        while (true)
        {
            var requested = await WaitAsync(stoppingToken);
            if (!requested && !trigger.TryBegin())
            {
                continue; // a requested scan is about to start, and replaces this one
            }

            try
            {
                await scanner.ScanAllAsync(stoppingToken);
            }
            catch (Exception e) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(e, "The job scan failed");
            }
            finally
            {
                trigger.End();
            }
        }
    }

    /// <summary>Returns true for a requested scan and false when it is time for the daily one.</summary>
    private async Task<bool> WaitAsync(CancellationToken stoppingToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        timeout.CancelAfter(NextScan(DateTime.UtcNow, options.Value.ScanHour) - DateTime.UtcNow);
        try
        {
            return await trigger.Requests.ReadAsync(timeout.Token);
        }
        catch (OperationCanceledException) when (!stoppingToken.IsCancellationRequested)
        {
            return false;
        }
    }

    public static DateTime NextScan(DateTime now, int hour)
    {
        var today = now.Date.AddHours(hour);
        return today > now ? today : today.AddDays(1);
    }
}
