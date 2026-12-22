using AnyFormat.Models;

namespace AnyFormat.Services;

/// <summary>Jediné místo, kde se rozhoduje, co je video, audio a obrázek.</summary>
public static class MediaFormats
{
    private static readonly HashSet<string> Video = new(StringComparer.OrdinalIgnoreCase)
    {
        "mp4", "mkv", "avi", "mov", "webm", "wmv", "flv", "m4v", "mpg", "mpeg", "ts", "m2ts", "vob", "3gp", "ogv"
    };

    private static readonly HashSet<string> Audio = new(StringComparer.OrdinalIgnoreCase)
    {
        "mp3", "wav", "flac", "aac", "m4a", "ogg", "opus", "wma", "aiff", "alac", "amr"
    };

    private static readonly HashSet<string> Image = new(StringComparer.OrdinalIgnoreCase)
    {
        "png", "jpg", "jpeg", "webp", "bmp", "gif", "tif", "tiff", "ico", "heic", "avif", "tga"
    };

    public static string Normalize(string extensionOrFormat) =>
        extensionOrFormat.TrimStart('.').Trim().ToLowerInvariant();

    public static bool IsVideo(string ext) => Video.Contains(Normalize(ext));

    public static bool IsAudio(string ext) => Audio.Contains(Normalize(ext));

    public static bool IsImage(string ext) => Image.Contains(Normalize(ext));

    public static MediaKind DetectKind(string ext)
    {
        var normalized = Normalize(ext);
        if (Video.Contains(normalized)) return MediaKind.Video;
        if (Audio.Contains(normalized)) return MediaKind.Audio;
        if (Image.Contains(normalized)) return MediaKind.Image;
        return MediaKind.Other;
    }

    /// <summary>
    /// Ověří, že požadovaný převod má smysl. Vrací <c>null</c>, když je v pořádku,
    /// jinak text chyby pro uživatele.
    /// </summary>
    public static string? Validate(MediaKind source, string targetFormat)
    {
        var target = Normalize(targetFormat);
        var targetKind = DetectKind(target);

        if (targetKind == MediaKind.Other)
        {
            return $"Formát .{target} není podporován.";
        }

        return (source, targetKind) switch
        {
            // Z obrázku lze udělat jen obrázek (včetně GIF).
            (MediaKind.Image, MediaKind.Audio) => "Obrázek neobsahuje žádný zvuk.",
            (MediaKind.Image, MediaKind.Video) => "Z jednoho obrázku nelze vytvořit video.",

            // Zvuk neobsahuje obraz.
            (MediaKind.Audio, MediaKind.Image) => "Zvukový soubor neobsahuje obraz.",
            (MediaKind.Audio, MediaKind.Video) => "Ze zvuku nelze vytvořit video.",

            _ => null
        };
    }

    public static string FormatBytes(long bytes)
    {
        string[] units = { "B", "kB", "MB", "GB", "TB" };
        double value = bytes;
        var unit = 0;

        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        return unit == 0
            ? $"{bytes} {units[unit]}"
            : $"{value:0.#} {units[unit]}";
    }
}
