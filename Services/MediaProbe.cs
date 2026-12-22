using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using AnyFormat.Models;

namespace AnyFormat.Services;

/// <summary>
/// Čte technické vlastnosti a tagy souborů pomocí ffprobe.
/// Pokud ffprobe není k dispozici, aplikace funguje dál – jen bez podrobností.
/// </summary>
public sealed class MediaProbe
{
    private readonly FFmpegManager _ffmpeg;

    public MediaProbe(FFmpegManager ffmpeg)
    {
        _ffmpeg = ffmpeg;
    }

    public async Task<(MediaInfo? Info, MediaTags? Tags)> ReadAsync(
        string path,
        CancellationToken cancellationToken = default)
    {
        var probe = _ffmpeg.ResolveFFprobe();
        if (probe is null || !File.Exists(path)) return (null, null);

        var json = await RunProbeAsync(probe, path, cancellationToken).ConfigureAwait(false);
        if (json is null) return (null, null);

        try
        {
            using var document = JsonDocument.Parse(json);
            return Parse(document.RootElement);
        }
        catch (JsonException)
        {
            return (null, null);
        }
    }

    private static async Task<string?> RunProbeAsync(string probePath, string filePath, CancellationToken cancellationToken)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = probePath,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        foreach (var argument in new[]
                 {
                     "-v", "quiet",
                     "-print_format", "json",
                     "-show_format",
                     "-show_streams",
                     filePath
                 })
        {
            startInfo.ArgumentList.Add(argument);
        }

        try
        {
            using var process = new Process { StartInfo = startInfo };
            if (!process.Start()) return null;

            var output = process.StandardOutput.ReadToEndAsync(cancellationToken);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(15));

            try
            {
                await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                try
                {
                    if (!process.HasExited) process.Kill(entireProcessTree: true);
                }
                catch
                {
                    // Proces už skončil.
                }

                return null;
            }

            return await output.ConfigureAwait(false);
        }
        catch
        {
            return null;
        }
    }

    private static (MediaInfo?, MediaTags?) Parse(JsonElement root)
    {
        JsonElement? audio = null;
        JsonElement? video = null;
        var hasCoverArt = false;

        if (root.TryGetProperty("streams", out var streams) && streams.ValueKind == JsonValueKind.Array)
        {
            foreach (var stream in streams.EnumerateArray())
            {
                var type = GetString(stream, "codec_type");

                if (type == "audio")
                {
                    audio ??= stream;
                }
                else if (type == "video")
                {
                    // Vložený obal albumu je v kontejneru veden jako obrázkový videostream.
                    var isCover = stream.TryGetProperty("disposition", out var disposition) &&
                                  GetInt(disposition, "attached_pic") == 1;

                    if (isCover)
                    {
                        hasCoverArt = true;
                    }
                    else
                    {
                        video ??= stream;
                    }
                }
            }
        }

        var hasFormat = root.TryGetProperty("format", out var format);
        var duration = hasFormat ? GetDouble(format, "duration") : 0;

        var bitDepth = 0;
        if (audio is { } audioStream)
        {
            bitDepth = GetInt(audioStream, "bits_per_raw_sample");
            if (bitDepth == 0) bitDepth = GetInt(audioStream, "bits_per_sample");
        }

        var info = new MediaInfo
        {
            DurationSeconds = duration,
            Duration = FormatDuration(duration),
            Bitrate = hasFormat ? (int)Math.Round(GetDouble(format, "bit_rate") / 1000) : 0,
            SampleRate = audio is { } s ? GetInt(s, "sample_rate") : 0,
            Channels = audio is { } ch ? GetInt(ch, "channels") : 0,
            BitDepth = bitDepth,
            AudioCodec = audio is { } ac ? GetString(ac, "codec_name") ?? string.Empty : string.Empty,
            VideoCodec = video is { } vc ? GetString(vc, "codec_name") ?? string.Empty : string.Empty,
            Width = video is { } w ? GetInt(w, "width") : 0,
            Height = video is { } h ? GetInt(h, "height") : 0,
            HasAudio = audio is not null,
            HasVideo = video is not null,
            HasCoverArt = hasCoverArt
        };

        var tags = ReadTags(hasFormat ? format : default, audio);
        return (BuildSummary(info), tags);
    }

    private static MediaInfo BuildSummary(MediaInfo info)
    {
        var parts = new List<string>();

        if (info.HasVideo && info.Width > 0)
        {
            parts.Add($"{info.Width}×{info.Height}");
        }

        if (!string.IsNullOrEmpty(info.VideoCodec))
        {
            parts.Add(info.VideoCodec.ToUpperInvariant());
        }
        else if (!string.IsNullOrEmpty(info.AudioCodec))
        {
            parts.Add(info.AudioCodec.ToUpperInvariant());
        }

        if (info.SampleRate > 0)
        {
            parts.Add($"{info.SampleRate / 1000.0:0.#} kHz");
        }

        if (info.BitDepth > 0)
        {
            parts.Add($"{info.BitDepth} bit");
        }

        if (info.Channels > 0)
        {
            parts.Add(info.Channels switch
            {
                1 => "mono",
                2 => "stereo",
                var n => $"{n} kanálů"
            });
        }

        if (info.Bitrate > 0)
        {
            parts.Add($"{info.Bitrate} kb/s");
        }

        return new MediaInfo
        {
            DurationSeconds = info.DurationSeconds,
            Duration = info.Duration,
            Bitrate = info.Bitrate,
            SampleRate = info.SampleRate,
            Channels = info.Channels,
            BitDepth = info.BitDepth,
            AudioCodec = info.AudioCodec,
            VideoCodec = info.VideoCodec,
            Width = info.Width,
            Height = info.Height,
            HasAudio = info.HasAudio,
            HasVideo = info.HasVideo,
            HasCoverArt = info.HasCoverArt,
            Summary = string.Join(" · ", parts)
        };
    }

    private static MediaTags ReadTags(JsonElement format, JsonElement? audioStream)
    {
        var tags = new MediaTags();

        // Tagy bývají na kontejneru (MP4, MP3) i na streamu (často u FLAC/OGG).
        if (format.ValueKind == JsonValueKind.Object &&
            format.TryGetProperty("tags", out var formatTags))
        {
            Apply(tags, formatTags);
        }

        if (audioStream is { } stream && stream.TryGetProperty("tags", out var streamTags))
        {
            Apply(tags, streamTags);
        }

        return tags;
    }

    private static void Apply(MediaTags tags, JsonElement source)
    {
        foreach (var property in source.EnumerateObject())
        {
            var value = property.Value.ValueKind == JsonValueKind.String
                ? property.Value.GetString() ?? string.Empty
                : property.Value.ToString();

            if (string.IsNullOrWhiteSpace(value)) continue;

            switch (property.Name.ToLowerInvariant())
            {
                case "title": tags.Title = Prefer(tags.Title, value); break;
                case "artist": tags.Artist = Prefer(tags.Artist, value); break;
                case "album_artist":
                case "albumartist": tags.AlbumArtist = Prefer(tags.AlbumArtist, value); break;
                case "album": tags.Album = Prefer(tags.Album, value); break;
                case "track":
                case "tracknumber": tags.Track = Prefer(tags.Track, value); break;
                case "disc":
                case "discnumber": tags.Disc = Prefer(tags.Disc, value); break;
                case "date":
                case "year":
                case "originalyear": tags.Year = Prefer(tags.Year, TakeYear(value)); break;
                case "genre": tags.Genre = Prefer(tags.Genre, value); break;
                case "composer": tags.Composer = Prefer(tags.Composer, value); break;
                case "comment": tags.Comment = Prefer(tags.Comment, value); break;
            }
        }
    }

    private static string Prefer(string current, string candidate) =>
        string.IsNullOrWhiteSpace(current) ? candidate : current;

    private static string TakeYear(string value)
    {
        var digits = value.Where(char.IsDigit).Take(4).ToArray();
        return digits.Length == 4 ? new string(digits) : value;
    }

    private static string FormatDuration(double seconds)
    {
        if (seconds <= 0) return string.Empty;

        var span = TimeSpan.FromSeconds(seconds);
        return span.TotalHours >= 1
            ? $"{(int)span.TotalHours}:{span.Minutes:00}:{span.Seconds:00}"
            : $"{span.Minutes}:{span.Seconds:00}";
    }

    private static string? GetString(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static int GetInt(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value)) return 0;

        return value.ValueKind switch
        {
            JsonValueKind.Number => value.TryGetInt32(out var number) ? number : 0,
            JsonValueKind.String => int.TryParse(value.GetString(), NumberStyles.Integer,
                CultureInfo.InvariantCulture, out var parsed) ? parsed : 0,
            _ => 0
        };
    }

    private static double GetDouble(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value)) return 0;

        return value.ValueKind switch
        {
            JsonValueKind.Number => value.TryGetDouble(out var number) ? number : 0,
            JsonValueKind.String => double.TryParse(value.GetString(), NumberStyles.Float,
                CultureInfo.InvariantCulture, out var parsed) ? parsed : 0,
            _ => 0
        };
    }
}
