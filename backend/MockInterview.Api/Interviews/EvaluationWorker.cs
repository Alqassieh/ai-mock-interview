using System.Threading.Channels;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using MockInterview.Api.Data;
using MockInterview.Api.Llm;

namespace MockInterview.Api.Interviews;

public record EvaluationJob(Guid InterviewId, int Attempt);

/// <summary>
/// Interviews with answers to evaluate. This only says where to look: what still has to be done is in the
/// database, so nothing is lost when the process stops.
/// </summary>
public class EvaluationQueue
{
    // Jobs for the same interview always end up in the same channel. Each channel is processed one job at a
    // time, so an interview is never evaluated twice in parallel, and a slow one only delays some of the others.
    private readonly Channel<EvaluationJob>[] _channels =
        [.. Enumerable.Range(0, 4).Select(_ => Channel.CreateUnbounded<EvaluationJob>())];

    public IEnumerable<ChannelReader<EvaluationJob>> Readers => _channels.Select(channel => channel.Reader);

    public void Enqueue(Guid interviewId, int attempt = 0) =>
        _channels[(uint)interviewId.GetHashCode() % _channels.Length].Writer
            .TryWrite(new EvaluationJob(interviewId, attempt));
}

/// <summary>Evaluates answers in the background, so that submitting one doesn't wait for the AI service.</summary>
public class EvaluationWorker(
    EvaluationQueue queue, IServiceScopeFactory scopes, IOptions<InterviewOptions> options,
    ILogger<EvaluationWorker> logger) : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        Task.WhenAll(queue.Readers.Select(reader => ProcessAsync(reader, stoppingToken)));

    private async Task ProcessAsync(ChannelReader<EvaluationJob> jobs, CancellationToken stoppingToken)
    {
        await foreach (var job in jobs.ReadAllAsync(stoppingToken))
        {
            try
            {
                await RunAsync(job, stoppingToken);
            }
            catch (Exception e)
            {
                // Must not end the loop. The interview is picked up again on the next start.
                logger.LogError(e, "Could not handle the evaluation of interview {InterviewId}", job.InterviewId);
            }
        }
    }

    private async Task RunAsync(EvaluationJob job, CancellationToken stoppingToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        try
        {
            await scope.ServiceProvider.GetRequiredService<InterviewEvaluator>().EvaluateAsync(job.InterviewId);
        }
        catch (Exception e)
        {
            var delays = options.Value.EvaluationRetrySeconds;
            if (e is not InvalidLlmOutputException && job.Attempt < delays.Length)
            {
                logger.LogWarning("Evaluating interview {InterviewId} failed, trying again in {Seconds} s: {Reason}",
                    job.InterviewId, delays[job.Attempt], e.Message);
                _ = EnqueueLaterAsync(job with { Attempt = job.Attempt + 1 }, delays[job.Attempt], stoppingToken);
                return;
            }

            logger.LogError(e, "Evaluating interview {InterviewId} failed", job.InterviewId);

            // Interviews in progress keep their status: submitting the next answer starts a new job.
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Interviews
                .Where(i => i.Id == job.InterviewId && i.Status == InterviewStatus.Evaluating)
                .ExecuteUpdateAsync(
                    set => set.SetProperty(i => i.Status, InterviewStatus.EvaluationFailed), CancellationToken.None);
        }
    }

    private async Task EnqueueLaterAsync(EvaluationJob job, int seconds, CancellationToken stoppingToken)
    {
        await Task.Delay(TimeSpan.FromSeconds(seconds), stoppingToken);
        queue.Enqueue(job.InterviewId, job.Attempt);
    }
}

/// <summary>On startup, continues evaluations that were interrupted when the process stopped.</summary>
public class EvaluationRecovery(
    EvaluationQueue queue, IServiceScopeFactory scopes, ILogger<EvaluationRecovery> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (true)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var interviewIds = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Interviews
                    .Where(i => i.Status == InterviewStatus.Evaluating || (i.Status == InterviewStatus.InProgress
                        && i.Questions.Any(q => q.Answer!.SubmittedAt != null && q.Answer.Score == null)))
                    .Select(i => i.Id)
                    .ToListAsync(stoppingToken);
                interviewIds.ForEach(id => queue.Enqueue(id));
                return;
            }
            catch (Exception e) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning("Could not look for interrupted evaluations, trying again: {Reason}", e.Message);
                await Task.Delay(TimeSpan.FromSeconds(10), stoppingToken);
            }
        }
    }
}
