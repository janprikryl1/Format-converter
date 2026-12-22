using System.Collections.Concurrent;
using System.Diagnostics;
using AnyFormat.Models;

namespace AnyFormat.Services;

/// <summary>Co se stalo s jednou položkou dávky.</summary>
public sealed record QueueOutcome(ConversionJob Job, string? OutputPath, string? Error, bool Cancelled);

/// <summary>
/// Zpracuje celou dávku. Souborů se převádí víc současně – FFmpeg sám jedno
/// vlákno plně nevytíží, takže vícejádrový režim zkracuje čas dávky násobně.
/// </summary>
public sealed class ConversionQueue
{
    private readonly ConversionService _conversion;

    private CancellationTokenSource? _cancellation;

    public ConversionQueue(ConversionService conversion)
    {
        _conversion = conversion;
    }

    public bool IsRunning { get; private set; }

    public void Cancel() => _cancellation?.Cancel();

    public static int ResolveWorkerCount(int requested)
    {
        if (requested > 0) return Math.Min(requested, 16);

        // Jedno jádro ponecháváme systému, ať zůstane aplikace plynulá.
        return Math.Clamp(Environment.ProcessorCount - 1, 1, 8);
    }

    public async Task<ConversionSummary> RunAsync(
        IReadOnlyList<ConversionJob> jobs,
        ConversionSettings settings,
        IProgress<ConversionProgress> progress,
        Action<QueueOutcome> onItemFinished,
        CancellationToken cancellationToken = default)
    {
        if (IsRunning)
        {
            throw new InvalidOperationException("Převod už běží.");
        }

        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _cancellation = cancellation;
        IsRunning = true;

        var stopwatch = Stopwatch.StartNew();
        var reservations = new OutputReservations();
        var pending = new ConcurrentQueue<ConversionJob>(jobs);
        var completed = 0;
        var failed = 0;

        var workers = Enumerable
            .Range(0, Math.Min(ResolveWorkerCount(settings.Parallelism), Math.Max(jobs.Count, 1)))
            .Select(_ => Task.Run(async () =>
            {
                while (pending.TryDequeue(out var job))
                {
                    if (cancellation.IsCancellationRequested)
                    {
                        onItemFinished(new QueueOutcome(job, null, null, Cancelled: true));
                        continue;
                    }

                    progress.Report(new ConversionProgress
                    {
                        FileId = job.Id,
                        Progress = 0,
                        Status = JobStatus.Converting
                    });

                    try
                    {
                        var result = await _conversion
                            .ConvertAsync(job, settings, reservations, progress, cancellation.Token)
                            .ConfigureAwait(false);

                        Interlocked.Increment(ref completed);
                        onItemFinished(new QueueOutcome(job, result.OutputPath, null, Cancelled: false));
                    }
                    catch (OperationCanceledException)
                    {
                        onItemFinished(new QueueOutcome(job, null, null, Cancelled: true));
                    }
                    catch (Exception ex)
                    {
                        Interlocked.Increment(ref failed);
                        onItemFinished(new QueueOutcome(job, null, ex.Message, Cancelled: false));
                    }
                }
            }))
            .ToArray();

        try
        {
            await Task.WhenAll(workers).ConfigureAwait(false);
        }
        finally
        {
            stopwatch.Stop();
            IsRunning = false;
            _cancellation = null;
        }

        return new ConversionSummary
        {
            Completed = completed,
            Failed = failed,
            Cancelled = cancellation.IsCancellationRequested,
            Elapsed = FormatElapsed(stopwatch.Elapsed)
        };
    }

    private static string FormatElapsed(TimeSpan elapsed) =>
        elapsed.TotalMinutes >= 1
            ? $"{(int)elapsed.TotalMinutes} min {elapsed.Seconds} s"
            : $"{elapsed.TotalSeconds:0.#} s";
}
