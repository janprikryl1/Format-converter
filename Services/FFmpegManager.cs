using System.Diagnostics;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using AnyFormat.Models;

namespace AnyFormat.Services;

/// <summary>
/// Hledá, ověřuje a případně automaticky stahuje FFmpeg.
/// Stahování je „single-flight“: ať o engine požádá kdokoli, běží vždy
/// nejvýš jedno stahování a ostatní čekají na stejný úkol.
/// </summary>
public sealed class FFmpegManager
{
    // Pevná verze s ověřeným otiskem: stažená binárka se spouští, takže se nesmí
    // spolehnout jen na HTTPS. Při povýšení verze je nutné změnit obě konstanty
    // (otisk viz <URL>.sha256 na gyan.dev).
    private const string WindowsPackageUrl =
        "https://www.gyan.dev/ffmpeg/builds/packages/ffmpeg-9.0.2-essentials_build.zip";

    private const string WindowsPackageSha256 =
        "60f467265b1e312373dbcd92200c2618a74850f98d3d078e94296bb3fa2047ba";

    private const long MaxPackageBytes = 512L * 1024 * 1024;

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(10) };

    private readonly object _gate = new();

    // Do složky aplikace (např. Program Files) běžný uživatel zapisovat nemůže,
    // proto se engine stahuje do profilu uživatele.
    private readonly string _toolsDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.Create),
        "AnyFormat",
        "tools");

    // Přenosná varianta může mít engine přibalený přímo vedle aplikace.
    private readonly string _portableToolsDirectory =
        Path.Combine(AppContext.BaseDirectory, "tools");

    private FFmpegStatus? _cachedStatus;
    private string? _customPath;
    private Task<FFmpegStatus>? _preparation;

    /// <summary>Hlásí průběh automatického stahování. Odebírá jej IPC vrstva.</summary>
    public event Action<FFmpegPreparation>? PreparationChanged;

    public string ToolsDirectory => _toolsDirectory;

    public bool IsPreparing
    {
        get
        {
            lock (_gate)
            {
                return _preparation is { IsCompleted: false };
            }
        }
    }

    public void SetCustomPath(string path)
    {
        if (!File.Exists(path)) return;

        lock (_gate)
        {
            _customPath = path;
            _cachedStatus = null;
        }
    }

    /// <summary>
    /// Vrací stav enginu. Výsledek se cachuje, protože zjišťování verze
    /// spouští externí proces – bez cache by se dělo při každém souboru.
    /// </summary>
    public FFmpegStatus GetStatus(bool refresh = false)
    {
        lock (_gate)
        {
            if (!refresh && _cachedStatus is not null)
            {
                return WithPreparingFlag(_cachedStatus);
            }
        }

        var status = Probe();

        lock (_gate)
        {
            _cachedStatus = status;
            return WithPreparingFlag(status);
        }
    }

    /// <summary>Cesta (nebo jen název) ke spuštění ffmpeg. Vyhazuje, pokud engine chybí.</summary>
    public string ResolveFFmpeg()
    {
        var status = GetStatus();
        if (!status.IsAvailable)
        {
            throw new InvalidOperationException(
                "FFmpeg není připraven. Zkuste jej stáhnout v nastavení nebo zadejte cestu k existující binárce.");
        }

        return status.Path;
    }

    /// <summary>
    /// Cesta k ffprobe – hledá se vedle ffmpeg. Vrací <c>null</c>, pokud chybí;
    /// aplikace pak jen nezobrazí podrobné vlastnosti souborů.
    /// </summary>
    public string? ResolveFFprobe()
    {
        var status = GetStatus();
        var probeName = PlatformInfo.ExecutableName("ffprobe");

        if (status.IsAvailable)
        {
            var directory = Path.GetDirectoryName(status.Path);
            if (!string.IsNullOrEmpty(directory))
            {
                var sibling = Path.Combine(directory, probeName);
                if (File.Exists(sibling)) return sibling;
            }
        }

        foreach (var toolsDirectory in new[] { _toolsDirectory, _portableToolsDirectory })
        {
            var bundled = Path.Combine(toolsDirectory, probeName);
            if (File.Exists(bundled)) return bundled;
        }

        return status.Source == FFmpegSource.SystemPath ? FindOnPath(probeName) : null;
    }

    /// <summary>
    /// Zajistí dostupnost enginu. Pokud chybí, spustí (nebo připojí se k již běžícímu) stahování.
    /// </summary>
    public Task<FFmpegStatus> EnsureAvailableAsync(CancellationToken cancellationToken = default)
    {
        var status = GetStatus();
        if (status.IsAvailable)
        {
            return Task.FromResult(status);
        }

        lock (_gate)
        {
            if (_preparation is { IsCompleted: false })
            {
                return _preparation;
            }

            _preparation = RunPreparationAsync(cancellationToken);
            return _preparation;
        }
    }

    private async Task<FFmpegStatus> RunPreparationAsync(CancellationToken cancellationToken)
    {
        // Uvolní zámek volajícího dřív, než se rozběhne stahování.
        await Task.Yield();

        try
        {
            await DownloadAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Report(0, $"Přípravu FFmpeg nebylo možné dokončit: {ex.Message}");
            throw;
        }

        return GetStatus(refresh: true);
    }

    private FFmpegStatus Probe()
    {
        string? custom;
        lock (_gate)
        {
            custom = _customPath;
        }

        if (!string.IsNullOrEmpty(custom) && File.Exists(custom))
        {
            var version = ReadVersion(custom);
            if (version is not null)
            {
                return new FFmpegStatus
                {
                    IsAvailable = true,
                    Source = FFmpegSource.Custom,
                    Path = custom,
                    Version = version
                };
            }
        }

        foreach (var toolsDirectory in new[] { _toolsDirectory, _portableToolsDirectory })
        {
            var bundled = Path.Combine(toolsDirectory, PlatformInfo.ExecutableName("ffmpeg"));
            if (!File.Exists(bundled)) continue;

            var version = ReadVersion(bundled);
            if (version is not null)
            {
                return new FFmpegStatus
                {
                    IsAvailable = true,
                    Source = FFmpegSource.Bundled,
                    Path = bundled,
                    Version = version
                };
            }
        }

        // Plnou cestu dohledáme sami: Windows by jinak hledal binárku nejdřív
        // v pracovním adresáři, kam ji může podstrčit kdokoli (binary planting).
        var system = FindOnPath(PlatformInfo.ExecutableName("ffmpeg"));
        var systemVersion = system is null ? null : ReadVersion(system);
        if (system is not null && systemVersion is not null)
        {
            return new FFmpegStatus
            {
                IsAvailable = true,
                Source = FFmpegSource.SystemPath,
                Path = system,
                Version = systemVersion
            };
        }

        return new FFmpegStatus();
    }

    /// <summary>Najde spustitelný soubor v adresářích proměnné PATH. Relativní položky přeskakuje.</summary>
    private static string? FindOnPath(string executableName)
    {
        var path = Environment.GetEnvironmentVariable("PATH");
        if (string.IsNullOrEmpty(path)) return null;

        foreach (var entry in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                var directory = entry.Trim().Trim('"');
                if (!Path.IsPathFullyQualified(directory)) continue;

                var candidate = Path.Combine(directory, executableName);
                if (File.Exists(candidate)) return candidate;
            }
            catch (Exception)
            {
                // Neplatná položka PATH – přeskočíme ji.
            }
        }

        return null;
    }

    /// <summary>Spustí <c>ffmpeg -version</c> a vytáhne číslo verze. <c>null</c> = nespustitelné.</summary>
    private static string? ReadVersion(string executable)
    {
        try
        {
            using var process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = executable,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                }
            };

            process.StartInfo.ArgumentList.Add("-hide_banner");
            process.StartInfo.ArgumentList.Add("-version");

            if (!process.Start()) return null;

            // Výstup je nutné přečíst celý, jinak se proces může zablokovat na plné roury.
            var stdout = process.StandardOutput.ReadToEndAsync();
            var stderr = process.StandardError.ReadToEndAsync();

            if (!process.WaitForExit(5000))
            {
                TryKill(process);
                return null;
            }

            var output = stdout.GetAwaiter().GetResult();
            if (string.IsNullOrWhiteSpace(output))
            {
                output = stderr.GetAwaiter().GetResult();
            }

            var firstLine = output.Split('\n').FirstOrDefault()?.Trim() ?? string.Empty;
            if (!firstLine.StartsWith("ffmpeg version", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            // "ffmpeg version 7.0.2-essentials_build-www.gyan.dev Copyright ..."
            var parts = firstLine.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var version = parts.Length >= 3 ? parts[2] : firstLine;

            // Z dlouhého názvu buildu ponecháme jen číslo verze.
            var dash = version.IndexOf('-');
            return dash > 0 ? version[..dash] : version;
        }
        catch
        {
            return null;
        }
    }

    private static void TryKill(Process process)
    {
        try
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
        }
        catch
        {
            // Proces už mezitím skončil.
        }
    }

    private async Task DownloadAsync(CancellationToken cancellationToken)
    {
        if (!PlatformInfo.IsWindows)
        {
            throw new PlatformNotSupportedException(PlatformInfo.IsMacOs
                ? "Na macOS nainstalujte engine příkazem: brew install ffmpeg"
                : "Na Linuxu nainstalujte engine příkazem: sudo apt install ffmpeg");
        }

        Directory.CreateDirectory(_toolsDirectory);

        var archivePath = Path.Combine(Path.GetTempPath(), $"ffmpeg-{Guid.NewGuid():N}.zip");

        try
        {
            Report(0, "Připojuji se ke zdroji oficiálního balíčku FFmpeg…");

            using (var response = await Http
                .GetAsync(WindowsPackageUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                .ConfigureAwait(false))
            {
                response.EnsureSuccessStatusCode();

                var totalBytes = response.Content.Headers.ContentLength ?? -1L;
                if (totalBytes > MaxPackageBytes)
                {
                    throw new InvalidDataException("Balíček FFmpeg je neočekávaně velký.");
                }

                await using var source = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
                await using var target = new FileStream(
                    archivePath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true);

                var buffer = new byte[81920];
                long received = 0;
                var lastReport = DateTime.UtcNow;
                int read;

                while ((read = await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
                {
                    await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                    received += read;

                    if (received > MaxPackageBytes)
                    {
                        throw new InvalidDataException("Balíček FFmpeg je neočekávaně velký.");
                    }

                    if ((DateTime.UtcNow - lastReport).TotalMilliseconds < 200) continue;
                    lastReport = DateTime.UtcNow;

                    var receivedMb = received / (1024.0 * 1024.0);
                    if (totalBytes > 0)
                    {
                        // 0–90 % patří stahování, zbytek rozbalení.
                        var percent = (int)(received / (double)totalBytes * 90);
                        var totalMb = totalBytes / (1024.0 * 1024.0);
                        Report(percent, $"Stahuji FFmpeg – {receivedMb:0.#} MB z {totalMb:0.#} MB");
                    }
                    else
                    {
                        Report(45, $"Stahuji FFmpeg – {receivedMb:0.#} MB");
                    }
                }
            }

            Report(91, "Ověřuji pravost staženého balíčku…");
            await VerifyChecksumAsync(archivePath, cancellationToken).ConfigureAwait(false);

            Report(92, "Rozbaluji binárky enginu…");
            ExtractBinaries(archivePath);

            Report(100, "FFmpeg je připraven.");
        }
        finally
        {
            try
            {
                if (File.Exists(archivePath)) File.Delete(archivePath);
            }
            catch
            {
                // Dočasný soubor uklidí systém.
            }
        }
    }

    private static async Task VerifyChecksumAsync(string archivePath, CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(
            archivePath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);

        var hash = Convert.ToHexString(
            await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false));

        if (!hash.Equals(WindowsPackageSha256, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException(
                "Stažený balíček FFmpeg neodpovídá očekávanému otisku – mohl být poškozen nebo podvržen.");
        }
    }

    private void ExtractBinaries(string archivePath)
    {
        var wanted = new[] { "ffmpeg.exe", "ffprobe.exe" };
        var extracted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        using var archive = ZipFile.OpenRead(archivePath);

        foreach (var entry in archive.Entries)
        {
            var match = wanted.FirstOrDefault(name =>
                entry.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

            if (match is null || extracted.Contains(match)) continue;

            // Rozbalení přes dočasný soubor: přerušené rozbalení nezanechá poloviční binárku.
            var destination = Path.Combine(_toolsDirectory, match);
            var temporary = destination + ".tmp";
            entry.ExtractToFile(temporary, overwrite: true);
            File.Move(temporary, destination, overwrite: true);
            extracted.Add(match);
        }

        if (!extracted.Contains("ffmpeg.exe"))
        {
            throw new FileNotFoundException("Ve staženém archivu se nepodařilo najít ffmpeg.exe.");
        }
    }

    private FFmpegStatus WithPreparingFlag(FFmpegStatus status)
    {
        // Hotový engine už se nepřipravuje, i kdyby úloha ještě doběhla.
        var preparing = !status.IsAvailable && _preparation is { IsCompleted: false };
        if (preparing == status.IsPreparing) return status;

        return new FFmpegStatus
        {
            IsAvailable = status.IsAvailable,
            Source = status.Source,
            Path = status.Path,
            Version = status.Version,
            IsPreparing = preparing
        };
    }

    private void Report(int progress, string message) =>
        PreparationChanged?.Invoke(new FFmpegPreparation { Progress = progress, Message = message });
}
