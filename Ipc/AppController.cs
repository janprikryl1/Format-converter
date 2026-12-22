using System.Collections.Concurrent;
using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using AnyFormat.Models;
using AnyFormat.Services;
using Photino.NET;

namespace AnyFormat.Ipc;

/// <summary>
/// Obsluha všech akcí přicházejících z UI. Jedno místo, kde se potkává
/// webové rozhraní se službami aplikace.
/// </summary>
public sealed class AppController
{
    private static readonly (string Name, string[] Extensions)[] MediaFilters =
    {
        ("Multimediální soubory", new[]
        {
            "*.mp4", "*.mkv", "*.avi", "*.mov", "*.webm", "*.wmv", "*.flv", "*.m4v", "*.mpg", "*.ts",
            "*.mp3", "*.wav", "*.flac", "*.aac", "*.m4a", "*.ogg", "*.opus", "*.wma", "*.aiff",
            "*.png", "*.jpg", "*.jpeg", "*.webp", "*.bmp", "*.gif", "*.tiff", "*.ico", "*.heic"
        }),
        ("Všechny soubory", new[] { "*.*" })
    };

    private readonly PhotinoWindow _window;
    private readonly IpcBridge _bridge;
    private readonly FFmpegManager _ffmpeg;
    private readonly FileCollector _collector;
    private readonly ConversionQueue _queue;

    private CancellationTokenSource? _enrichment;

    // Dávka je „aktivní“ už od přijetí požadavku, i když se ještě čeká na FFmpeg –
    // jinak by druhý požadavek prošel kontrolou a spustil převod podruhé.
    private CancellationTokenSource? _conversion;

    // UI smí otevírat jen soubory, které aplikace sama vytvořila.
    private readonly ConcurrentDictionary<string, byte> _producedOutputs = new(StringComparer.OrdinalIgnoreCase);

    public AppController(PhotinoWindow window)
    {
        _window = window;
        _bridge = new IpcBridge(window);

        _ffmpeg = new FFmpegManager();
        var probe = new MediaProbe(_ffmpeg);
        _collector = new FileCollector(probe);
        _queue = new ConversionQueue(new ConversionService(_ffmpeg, probe));

        _ffmpeg.PreparationChanged += preparation => _bridge.Send("ffmpeg_preparation", preparation);
    }

    public void HandleMessage(object? sender, string message)
    {
        IpcRequest? request;

        try
        {
            request = JsonSerializer.Deserialize<IpcRequest>(message, IpcBridge.JsonOptions);
        }
        catch (JsonException ex)
        {
            Debug.WriteLine($"Neplatná zpráva z UI: {ex.Message}");
            return;
        }

        if (request is null || string.IsNullOrEmpty(request.Action)) return;

        try
        {
            Dispatch(request);
        }
        catch (Exception ex)
        {
            _bridge.SendError(request.Action, ex.Message);
        }
    }

    private void Dispatch(IpcRequest request)
    {
        switch (request.Action)
        {
            case "get_app_info":
                SendAppInfo();
                break;

            case "pick_files":
                AddPaths(ShowOpenFiles());
                break;

            case "pick_folder":
                AddPaths(ShowOpenFolder("Vyberte složku se soubory"));
                break;

            case "add_paths":
                AddPaths(ReadStringArray(request.Data));
                break;

            case "pick_output_folder":
                var folders = ShowOpenFolder("Vyberte cílovou složku");
                if (folders.Length > 0)
                {
                    _bridge.Send("output_folder", new { folder = folders[0] });
                }
                break;

            case "pick_ffmpeg":
                PickFFmpeg();
                break;

            case "prepare_ffmpeg":
                _ = PrepareFFmpegAsync();
                break;

            case "start_conversion":
                StartConversion(request.Data);
                break;

            case "cancel_conversion":
                _conversion?.Cancel();
                _queue.Cancel();
                break;

            case "open_file":
                if (TryGetProducedOutput(request.Data, out var openPath)) ShellHelper.OpenFile(openPath);
                break;

            case "reveal_file":
                if (TryGetProducedOutput(request.Data, out var revealPath)) ShellHelper.ShowInFolder(revealPath);
                break;

            default:
                _bridge.SendError(request.Action, $"Neznámá akce: {request.Action}");
                break;
        }
    }

    private void SendAppInfo()
    {
        var status = _ffmpeg.GetStatus();

        _bridge.Send("app_info", new AppInfo
        {
            Os = PlatformInfo.Name,
            Version = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "1.0.0",
            Ffmpeg = status
        });

        // Chybí-li engine, připravíme jej hned na pozadí – uživatel mezitím pracuje dál.
        if (!status.IsAvailable)
        {
            _ = PrepareFFmpegAsync();
        }
    }

    private async Task PrepareFFmpegAsync()
    {
        try
        {
            var status = await _ffmpeg.EnsureAvailableAsync().ConfigureAwait(false);
            _bridge.Send("ffmpeg_status", status);
        }
        catch (Exception ex)
        {
            _bridge.SendError("ffmpeg_status", ex.Message);
        }
    }

    private void PickFFmpeg()
    {
        var selected = _window.ShowOpenFile(
            "Vyberte binárku FFmpeg",
            string.Empty,
            multiSelect: false,
            filters: new[]
            {
                ("FFmpeg", new[] { PlatformInfo.IsWindows ? "*.exe" : "*" }),
                ("Všechny soubory", new[] { "*.*" })
            });

        if (selected is null || selected.Length == 0) return;

        _ffmpeg.SetCustomPath(selected[0]);
        _bridge.Send("ffmpeg_status", _ffmpeg.GetStatus(refresh: true));
    }

    private string[] ShowOpenFiles()
    {
        var selected = _window.ShowOpenFile(
            "Vyberte soubory k převodu",
            string.Empty,
            multiSelect: true,
            filters: MediaFilters);

        return selected ?? Array.Empty<string>();
    }

    private string[] ShowOpenFolder(string title)
    {
        var selected = _window.ShowOpenFolder(title, string.Empty);
        return selected ?? Array.Empty<string>();
    }

    private void AddPaths(IReadOnlyCollection<string> paths)
    {
        if (paths.Count == 0) return;

        var files = _collector.Collect(paths);
        if (files.Count == 0)
        {
            _bridge.Send("files_rejected", new { message = "Ve výběru nebyl žádný podporovaný soubor." });
            return;
        }

        _bridge.Send("files_added", files);

        // Vlastnosti a tagy se dočítají postupně, aby přidání velké složky bylo okamžité.
        _enrichment?.Cancel();
        _enrichment?.Dispose();
        _enrichment = new CancellationTokenSource();
        var token = _enrichment.Token;

        _ = Task.Run(() => _collector.EnrichAsync(
            files,
            file => _bridge.Send("file_details", file),
            token), token);
    }

    private void StartConversion(JsonElement? data)
    {
        ConversionRequest? request;
        try
        {
            request = IpcBridge.Deserialize<ConversionRequest>(data);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or InvalidOperationException)
        {
            _bridge.SendError("conversion_failed", "Požadavek na převod je neplatný.");
            return;
        }

        var jobs = request?.Files?.Where(job => job is not null).ToList() ?? new List<ConversionJob>();
        if (jobs.Count == 0)
        {
            _bridge.SendError("conversion_failed", "Ve frontě nejsou žádné soubory k převodu.");
            return;
        }

        // Obsluha zpráv běží na vlákně UI, takže kontrola a nastavení jsou atomické.
        if (_conversion is not null || _queue.IsRunning)
        {
            _bridge.SendError("conversion_rejected", "Převod už běží.");
            return;
        }

        var settings = request!.Settings ?? new ConversionSettings();
        settings.Codec ??= new CodecSettings();
        settings.Dsp ??= new DspSettings();

        var cancellation = new CancellationTokenSource();
        _conversion = cancellation;

        _ = RunConversionAsync(jobs, settings, cancellation);
    }

    private async Task RunConversionAsync(
        List<ConversionJob> jobs,
        ConversionSettings settings,
        CancellationTokenSource cancellation)
    {
        try
        {
            if (!_ffmpeg.GetStatus().IsAvailable)
            {
                _bridge.Send("conversion_waiting", new
                {
                    message = "Čekám na dokončení přípravy FFmpeg, převod se spustí sám…"
                });

                await _ffmpeg.EnsureAvailableAsync().WaitAsync(cancellation.Token).ConfigureAwait(false);
                _bridge.Send("ffmpeg_status", _ffmpeg.GetStatus());
            }

            cancellation.Token.ThrowIfCancellationRequested();

            var workers = ConversionQueue.ResolveWorkerCount(settings.Parallelism);
            _bridge.Send("conversion_started", new { total = jobs.Count, workers });

            // Synchronní hlášení zachová pořadí zpráv – Progress<T> by je bez
            // SynchronizationContext rozeslal přes thread pool v libovolném pořadí.
            var progress = new SynchronousProgress<ConversionProgress>(update => _bridge.Send("file_progress", update));

            var summary = await _queue.RunAsync(
                jobs,
                settings,
                progress,
                outcome =>
                {
                    if (outcome.OutputPath is not null)
                    {
                        _producedOutputs[Path.GetFullPath(outcome.OutputPath)] = 0;
                    }

                    _bridge.Send(
                        outcome.Cancelled ? "file_cancelled" : outcome.Error is null ? "file_completed" : "file_failed",
                        new
                        {
                            fileId = outcome.Job.Id,
                            outputPath = outcome.OutputPath,
                            error = outcome.Error
                        });
                },
                cancellation.Token).ConfigureAwait(false);

            _bridge.Send("conversion_finished", summary);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            // Zrušeno ještě během čekání na engine – nic se nepřevedlo.
            foreach (var job in jobs)
            {
                _bridge.Send("file_cancelled", new { fileId = job.Id });
            }

            _bridge.Send("conversion_finished", new ConversionSummary { Cancelled = true });
        }
        catch (Exception ex)
        {
            _bridge.SendError("conversion_failed", ex.Message);
        }
        finally
        {
            // CTS bez časovače není třeba uvolňovat; Dispose by jen riskoval
            // ObjectDisposedException při souběžném kliknutí na „Zrušit“.
            Interlocked.CompareExchange(ref _conversion, null, cancellation);
        }
    }

    private bool TryGetProducedOutput(JsonElement? data, out string path)
    {
        path = ReadString(data);
        if (string.IsNullOrWhiteSpace(path)) return false;

        try
        {
            if (!Path.IsPathFullyQualified(path)) return false;
            path = Path.GetFullPath(path);
        }
        catch (Exception)
        {
            return false;
        }

        return _producedOutputs.ContainsKey(path);
    }

    private static string ReadString(JsonElement? data) =>
        data?.ValueKind == JsonValueKind.String ? data.Value.GetString() ?? string.Empty : string.Empty;

    private static List<string> ReadStringArray(JsonElement? data)
    {
        var result = new List<string>();
        if (data?.ValueKind != JsonValueKind.Array) return result;

        foreach (var element in data.Value.EnumerateArray())
        {
            if (element.ValueKind != JsonValueKind.String) continue;

            var value = element.GetString();
            if (!string.IsNullOrWhiteSpace(value)) result.Add(value);
        }

        return result;
    }
}

/// <summary>IProgress, který hlášení doručí hned na volajícím vlákně a ve stejném pořadí.</summary>
internal sealed class SynchronousProgress<T> : IProgress<T>
{
    private readonly Action<T> _handler;

    public SynchronousProgress(Action<T> handler)
    {
        _handler = handler;
    }

    public void Report(T value) => _handler(value);
}
