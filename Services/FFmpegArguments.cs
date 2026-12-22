using System.Globalization;
using AnyFormat.Models;

namespace AnyFormat.Services;

/// <summary>Vše, co je potřeba k sestavení jednoho převodu.</summary>
public sealed record ConversionContext(
    string InputPath,
    string OutputPath,
    string TargetFormat,
    MediaKind SourceKind,
    MediaInfo? Info,
    MediaTags? Tags,
    ConversionSettings Settings);

/// <summary>
/// Staví argumenty pro FFmpeg jako seznam položek – ne jako jeden řetězec.
/// Díky tomu projdou v pořádku i cesty s mezerami, uvozovkami a diakritikou.
/// </summary>
public static class FFmpegArguments
{
    public static List<string> Build(ConversionContext context)
    {
        var target = MediaFormats.Normalize(context.TargetFormat);

        var args = new List<string>
        {
            "-hide_banner",
            "-nostdin",
            "-nostats",
            // Strojově čitelný průběh na standardní výstup.
            "-progress", "pipe:1",
            "-y",
            "-i", context.InputPath
        };

        if (target == "gif")
        {
            AppendAnimatedGif(args, context);
        }
        else if (MediaFormats.IsImage(target))
        {
            AppendImage(args, target, context);
        }
        else if (MediaFormats.IsAudio(target))
        {
            AppendAudio(args, target, context);
        }
        else
        {
            AppendVideo(args, target, context);
        }

        AppendMetadata(args, target, context);

        args.Add(context.OutputPath);
        return args;
    }

    private static void AppendImage(List<string> args, string target, ConversionContext context)
    {
        var quality = Math.Clamp(context.Settings.ImageQuality, 1, 100);

        // Z videa bere jeden snímek, jinak by FFmpeg zapisoval celou sekvenci do jednoho souboru.
        if (context.SourceKind == MediaKind.Video)
        {
            args.Add("-frames:v");
            args.Add("1");
        }

        args.Add("-update");
        args.Add("1");

        switch (target)
        {
            case "jpg":
            case "jpeg":
                // FFmpeg stupnice je 1 (nejlepší) až 31 (nejhorší).
                var qscale = Math.Clamp((int)Math.Round((100 - quality) / 3.3) + 1, 1, 31);
                args.Add("-q:v");
                args.Add(qscale.ToString(CultureInfo.InvariantCulture));
                break;

            case "webp":
                args.Add("-c:v");
                args.Add("libwebp");
                if (quality >= 100)
                {
                    args.Add("-lossless");
                    args.Add("1");
                }
                else
                {
                    args.Add("-quality");
                    args.Add(quality.ToString(CultureInfo.InvariantCulture));
                }
                break;

            case "png":
                args.Add("-c:v");
                args.Add("png");
                // Nižší kvalita = vyšší úroveň komprese (PNG zůstává bezeztrátový).
                args.Add("-compression_level");
                args.Add(Math.Clamp((100 - quality) / 10, 0, 9).ToString(CultureInfo.InvariantCulture));
                break;

            case "ico":
                args.Add("-vf");
                args.Add("scale=256:256:force_original_aspect_ratio=decrease," +
                         "pad=256:256:(ow-iw)/2:(oh-ih)/2:color=0x00000000");
                break;
        }
    }

    private static void AppendAudio(List<string> args, string target, ConversionContext context)
    {
        var settings = context.Settings;
        var codec = settings.Codec;
        var dsp = settings.Dsp;

        var keepCover = dsp.KeepCoverArt
                        && context.SourceKind == MediaKind.Audio
                        && context.Info?.HasCoverArt == true
                        && SupportsCoverArt(target);

        if (keepCover)
        {
            args.Add("-map");
            args.Add("0:a");
            args.Add("-map");
            args.Add("0:v?");
            args.Add("-c:v");
            args.Add("copy");
            args.Add("-disposition:v");
            args.Add("attached_pic");
        }
        else
        {
            args.Add("-vn");
        }

        switch (target)
        {
            case "mp3":
                args.Add("-c:a");
                args.Add("libmp3lame");
                if (codec.AudioMode == "cbr")
                {
                    AddBitrate(args, codec.Bitrate);
                }
                else
                {
                    // LAME VBR: 0 = nejlepší, 9 = nejmenší.
                    args.Add("-q:a");
                    args.Add(Math.Clamp(codec.VbrQuality, 0, 9).ToString(CultureInfo.InvariantCulture));
                }

                args.Add("-id3v2_version");
                args.Add("3");
                break;

            case "wav":
                args.Add("-c:a");
                args.Add(dsp.BitDepth == 24 ? "pcm_s24le" : dsp.BitDepth == 32 ? "pcm_s32le" : "pcm_s16le");
                break;

            case "flac":
                args.Add("-c:a");
                args.Add("flac");
                args.Add("-compression_level");
                args.Add(Math.Clamp(codec.FlacCompression, 0, 8).ToString(CultureInfo.InvariantCulture));
                AddLosslessSampleFormat(args, dsp.BitDepth);
                break;

            case "aac":
            case "m4a":
                args.Add("-c:a");
                args.Add("aac");
                AddBitrate(args, codec.AudioMode == "cbr" ? codec.Bitrate : VbrToBitrate(codec.VbrQuality));
                break;

            case "ogg":
                args.Add("-c:a");
                args.Add("libvorbis");
                if (codec.AudioMode == "cbr")
                {
                    AddBitrate(args, codec.Bitrate);
                }
                else
                {
                    // Vorbis stupnice je obrácená: 10 = nejlepší.
                    args.Add("-q:a");
                    args.Add((10 - Math.Clamp(codec.VbrQuality, 0, 9)).ToString(CultureInfo.InvariantCulture));
                }
                break;

            case "opus":
                args.Add("-c:a");
                args.Add("libopus");
                AddBitrate(args, codec.AudioMode == "cbr" ? codec.Bitrate : VbrToBitrate(codec.VbrQuality));
                args.Add("-vbr");
                args.Add(codec.AudioMode == "cbr" ? "off" : "on");
                break;

            default:
                AddBitrate(args, codec.Bitrate);
                break;
        }

        AppendAudioProcessing(args, context, allowSampleFormat: false);
    }

    private static void AppendVideo(List<string> args, string target, ConversionContext context)
    {
        var settings = context.Settings;

        switch (target)
        {
            case "webm":
                args.Add("-c:v");
                args.Add("libvpx-vp9");
                args.Add("-crf");
                args.Add(settings.QualityPreset switch { "high" => "24", "low" => "36", _ => "30" });
                args.Add("-b:v");
                args.Add("0");
                args.Add("-row-mt");
                args.Add("1");
                args.Add("-c:a");
                args.Add("libopus");
                AddBitrate(args, "128k");
                break;

            case "avi":
                // Starý kontejner – MPEG-4 Part 2 řídí kvalitu přes -q:v, ne přes CRF.
                args.Add("-c:v");
                args.Add("mpeg4");
                args.Add("-q:v");
                args.Add(settings.QualityPreset switch { "high" => "2", "low" => "8", _ => "4" });
                args.Add("-c:a");
                args.Add("libmp3lame");
                AddBitrate(args, settings.AudioBitrate);
                break;

            default:
                args.Add("-c:v");
                args.Add("libx264");
                args.Add("-crf");
                args.Add(settings.QualityPreset switch { "high" => "18", "low" => "28", _ => "23" });
                args.Add("-preset");
                args.Add("medium");
                // Zajišťuje přehratelnost na televizích a v prohlížečích.
                args.Add("-pix_fmt");
                args.Add("yuv420p");
                args.Add("-c:a");
                args.Add("aac");
                AddBitrate(args, settings.AudioBitrate);

                if (target is "mp4" or "mov" or "m4v")
                {
                    args.Add("-movflags");
                    args.Add("+faststart");
                }
                break;
        }

        var scale = ScaleFilter(settings.Resolution);
        if (scale is not null)
        {
            args.Add("-vf");
            args.Add(scale);
        }

        AppendAudioProcessing(args, context, allowSampleFormat: false);
    }

    private static void AppendAnimatedGif(List<string> args, ConversionContext context)
    {
        if (context.SourceKind == MediaKind.Image)
        {
            // Statický obrázek do GIFu – stačí jeden snímek.
            args.Add("-update");
            args.Add("1");
            return;
        }

        var width = context.Settings.Resolution switch
        {
            "1080p" => 1080,
            "720p" => 720,
            "480p" => 480,
            _ => 640
        };

        // Dvouprůchodová paleta: výrazně lepší obraz než výchozí 256 barev „na slepo“.
        args.Add("-filter_complex");
        args.Add($"fps=15,scale={width}:-1:flags=lanczos,split[a][b];" +
                 "[a]palettegen=stats_mode=diff[p];[b][p]paletteuse=dither=bayer:bayer_scale=5");
        args.Add("-loop");
        args.Add("0");
    }

    /// <summary>DSP řetězec: vyrovnání hlasitosti, vzorkovací frekvence, kanály.</summary>
    private static void AppendAudioProcessing(List<string> args, ConversionContext context, bool allowSampleFormat)
    {
        var dsp = context.Settings.Dsp;
        if (context.Info?.HasAudio == false && context.SourceKind != MediaKind.Audio) return;

        if (dsp.NormalizeLoudness)
        {
            var target = Math.Clamp(dsp.TargetLoudness, -36, -5);
            args.Add("-af");
            args.Add($"loudnorm=I={target.ToString("0.#", CultureInfo.InvariantCulture)}:TP=-1.5:LRA=11");
        }

        if (dsp.SampleRate > 0)
        {
            args.Add("-ar");
            args.Add(dsp.SampleRate.ToString(CultureInfo.InvariantCulture));
        }

        if (dsp.Channels > 0)
        {
            args.Add("-ac");
            args.Add(dsp.Channels.ToString(CultureInfo.InvariantCulture));
        }

        if (allowSampleFormat)
        {
            AddLosslessSampleFormat(args, dsp.BitDepth);
        }
    }

    private static void AppendMetadata(List<string> args, string target, ConversionContext context)
    {
        if (MediaFormats.IsImage(target) && target != "gif")
        {
            return;
        }

        if (!context.Settings.Dsp.KeepMetadata)
        {
            args.Add("-map_metadata");
            args.Add("-1");
        }

        var tags = context.Tags;
        if (tags is null || tags.IsEmpty) return;

        foreach (var (key, value) in tags.AsFFmpegMetadata())
        {
            args.Add("-metadata");
            args.Add($"{key}={value}");
        }
    }

    private static void AddLosslessSampleFormat(List<string> args, int bitDepth)
    {
        switch (bitDepth)
        {
            case 16:
                args.Add("-sample_fmt");
                args.Add("s16");
                break;
            case 24:
                args.Add("-sample_fmt");
                args.Add("s32");
                args.Add("-bits_per_raw_sample");
                args.Add("24");
                break;
        }
    }

    private static void AddBitrate(List<string> args, string? bitrate)
    {
        if (string.IsNullOrWhiteSpace(bitrate)) return;

        args.Add("-b:a");
        args.Add(bitrate);
    }

    /// <summary>Přibližný přepočet VBR kvality na datový tok pro kodeky bez VBR stupnice.</summary>
    private static string VbrToBitrate(int vbrQuality) => Math.Clamp(vbrQuality, 0, 9) switch
    {
        0 or 1 => "256k",
        2 or 3 => "192k",
        4 or 5 => "160k",
        6 or 7 => "128k",
        _ => "96k"
    };

    private static bool SupportsCoverArt(string target) => target is "mp3" or "m4a" or "flac";

    private static string? ScaleFilter(string resolution) => resolution switch
    {
        // -2 drží poměr stran a zároveň sudou výšku, kterou kodeky vyžadují.
        "1080p" => "scale=-2:1080",
        "720p" => "scale=-2:720",
        "480p" => "scale=-2:480",
        _ => null
    };
}
