using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using AnyFormat.Models;

namespace AnyFormat.Services;

public sealed class ConversionResult
{
    public required string OutputPath { get; init; }

    public TimeSpan Elapsed { get; init; }
}

/// <summary>Převod jednoho souboru: příprava argumentů, spuštění FFmpeg a čtení průběhu.</summary>
public sealed class ConversionService
{
    // Hodiny mohou mít i víc než dvě číslice, proto \d+.
    private static readonly Regex DurationPattern =
        new(@"Duration:\s*(\d+):(\d{2}):(\d{2})\.(\d{1,3})", RegexOptions.Compiled);

    private static readonly TimeSpan ProgressInterval = TimeSpan.FromMilliseconds(120);

    private readonly FFmpegManager _ffmpeg;
    private readonly MediaProbe _probe;

    public ConversionService(FFmpegManager ffmpeg, MediaProbe probe)
    {
        _ffmpeg = ffmpeg;
        _probe = probe;
    }

    public async Task<ConversionResult> ConvertAsync(
        ConversionJob job,
        ConversionSettings settings,
        OutputReservations reservations,
        IProgress<ConversionProgress> progress,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(job.Path) || !Path.IsPathFullyQualified(job.Path) || !File.Exists(job.Path))
        {
            throw new FileNotFoundException($"Soubor už na disku není: {job.Path}");
        }

        var targetFormat = MediaFormats.Normalize(
            string.IsNullOrWhiteSpace(job.TargetFormat) ? "mp4" : job.TargetFormat);

        var sourceKind = MediaFormats.DetectKind(Path.GetExtension(job.Path));

        var incompatible = MediaFormats.Validate(sourceKind, targetFormat);
        if (incompatible is not null)
        {
            throw new NotSupportedException(incompatible);
        }

        var executable = _ffmpeg.ResolveFFmpeg();
        var (info, sourceTags) = await _probe.ReadAsync(job.Path, cancellationToken).ConfigureAwait(false);
        var tags = job.Tags ?? (settings.Dsp.KeepMetadata ? sourceTags : null);

        var outputPath = OutputNaming.Resolve(job.Path, targetFormat, tags, settings, reservations);

        try
        {
            var context = new ConversionContext(
                job.Path,
                outputPath,
                targetFormat,
                sourceKind,
                info,
                // Původní tagy není třeba vypisovat ručně, ty FFmpeg přenese sám.
                job.Tags,
                settings);

            var stopwatch = Stopwatch.StartNew();
            await RunFFmpegAsync(executable, FFmpegArguments.Build(context), job, info, outputPath, progress, cancellationToken)
                .ConfigureAwait(false);
            stopwatch.Stop();

            return new ConversionResult { OutputPath = outputPath, Elapsed = stopwatch.Elapsed };
        }
        catch
        {
            // Výstup nevznikl (chyba, zrušení, nespustitelný FFmpeg) – název je opět volný.
            reservations.Release(outputPath);
            throw;
        }
    }

    private async Task RunFFmpegAsync(
        string executable,
        IReadOnlyList<string> arguments,
        ConversionJob job,
        MediaInfo? info,
        string outputPath,
        IProgress<ConversionProgress> progress,
        CancellationToken cancellationToken)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = executable,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = new Process { StartInfo = startInfo };

        var totalSeconds = info?.DurationSeconds ?? 0;
        var errorTail = new Queue<string>();
        var speed = string.Empty;
        var lastReport = DateTime.MinValue;

        // Průběh chodí na standardní výstup díky volbě -progress pipe:1.
        process.OutputDataReceived += (_, e) =>
        {
            if (string.IsNullOrEmpty(e.Data)) return;

            var separator = e.Data.IndexOf('=');
            if (separator <= 0) return;

            var key = e.Data[..separator].Trim();
            var value = e.Data[(separator + 1)..].Trim();

            switch (key)
            {
                case "speed":
                    if (value is not "N/A" and not "0x") speed = value;
                    break;

                case "out_time_us":
                case "out_time_ms":
                    if (!long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var micros) ||
                        micros < 0)
                    {
                        return;
                    }

                    var elapsed = TimeSpan.FromSeconds(micros / 1_000_000.0);
                    var now = DateTime.UtcNow;
                    if (now - lastReport < ProgressInterval) return;
                    lastReport = now;

                    progress.Report(new ConversionProgress
                    {
                        FileId = job.Id,
                        // Bez známé délky (typicky obrázky) hlásíme neurčitý průběh.
                        Progress = totalSeconds > 0
                            ? Math.Clamp(elapsed.TotalSeconds / totalSeconds * 100, 0, 99)
                            : -1,
                        Speed = speed,
                        CurrentTime = FormatElapsed(elapsed),
                        Status = JobStatus.Converting
                    });
                    break;
            }
        };

        process.ErrorDataReceived += (_, e) =>
        {
            if (string.IsNullOrEmpty(e.Data)) return;

            if (totalSeconds <= 0)
            {
                var match = DurationPattern.Match(e.Data);
                if (match.Success)
                {
                    totalSeconds =
                        int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) * 3600 +
                        int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture) * 60 +
                        int.Parse(match.Groups[3].Value, CultureInfo.InvariantCulture) +
                        double.Parse("0." + match.Groups[4].Value, CultureInfo.InvariantCulture);
                }
            }

            // Pro hlášení chyby je užitečných posledních několik řádků, ne jen ten poslední.
            lock (errorTail)
            {
                errorTail.Enqueue(e.Data);
                while (errorTail.Count > 12) errorTail.Dequeue();
            }
        };

        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        try
        {
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            Terminate(process);
            DeletePartialOutput(outputPath);
            throw;
        }

        if (process.ExitCode != 0)
        {
            DeletePartialOutput(outputPath);
            throw new InvalidOperationException(DescribeFailure(process.ExitCode, errorTail));
        }

        if (!File.Exists(outputPath))
        {
            throw new FileNotFoundException("FFmpeg skončil v pořádku, ale výstupní soubor nevznikl.");
        }

        progress.Report(new ConversionProgress
        {
            FileId = job.Id,
            Progress = 100,
            Speed = speed,
            Status = JobStatus.Completed
        });
    }

    private static void Terminate(Process process)
    {
        try
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
        }
        catch
        {
            // Proces už skončil sám.
        }
    }

    /// <summary>Po přerušení nebo chybě zůstává na disku nedokončený soubor – ten je třeba smazat.</summary>
    private static void DeletePartialOutput(string outputPath)
    {
        try
        {
            if (File.Exists(outputPath)) File.Delete(outputPath);
        }
        catch
        {
            // Soubor může držet antivirus nebo přehrávač; necháme ho být.
        }
    }

    private static string DescribeFailure(int exitCode, Queue<string> errorTail)
    {
        string[] lines;
        lock (errorTail)
        {
            lines = errorTail.ToArray();
        }

        var reason = lines
            .Reverse()
            .FirstOrDefault(line =>
                line.Contains("Error", StringComparison.OrdinalIgnoreCase) ||
                line.Contains("Invalid", StringComparison.OrdinalIgnoreCase) ||
                line.Contains("Unknown encoder", StringComparison.OrdinalIgnoreCase) ||
                line.Contains("No such", StringComparison.OrdinalIgnoreCase));

        reason ??= lines.LastOrDefault();

        return string.IsNullOrWhiteSpace(reason)
            ? $"FFmpeg skončil s chybou (kód {exitCode})."
            : reason.Trim();
    }

    private static string FormatElapsed(TimeSpan elapsed) =>
        elapsed.TotalHours >= 1
            ? $"{(int)elapsed.TotalHours}:{elapsed.Minutes:00}:{elapsed.Seconds:00}"
            : $"{elapsed.Minutes}:{elapsed.Seconds:00}";
}
