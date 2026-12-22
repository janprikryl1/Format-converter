using System.Text;
using AnyFormat.Models;

namespace AnyFormat.Services;

public static class OutputNaming
{
    public static readonly string[] AvailableTokens =
    {
        "[artist]", "[albumartist]", "[album]", "[title]", "[track]",
        "[disc]", "[year]", "[genre]", "[filename]", "[format]"
    };

    public static string Resolve(
        string inputPath,
        string targetFormat,
        MediaTags? tags,
        ConversionSettings settings,
        OutputReservations reservations)
    {
        var format = MediaFormats.Normalize(targetFormat);
        var sourceDirectory = Path.GetDirectoryName(Path.GetFullPath(inputPath))!;
        var originalName = Path.GetFileNameWithoutExtension(inputPath);

        var root = !string.IsNullOrWhiteSpace(settings.OutputFolder)
            ? settings.OutputFolder!
            : sourceDirectory;

        var relative = BuildRelativePath(settings.NamingScheme, tags, originalName, format)
                       ?? originalName;

        var candidate = Path.GetFullPath(Path.Combine(root, relative + "." + format));

        var directory = Path.GetDirectoryName(candidate)!;
        Directory.CreateDirectory(directory);

        var sameAsSource = string.Equals(candidate, Path.GetFullPath(inputPath), StringComparison.OrdinalIgnoreCase);

        if (sameAsSource)
        {
            candidate = Path.Combine(directory, $"{Path.GetFileNameWithoutExtension(candidate)} (převedeno).{format}");
        }

        var overwrite = settings.OverwriteExisting && !sameAsSource;
        return reservations.Reserve(candidate, overwrite);
    }

    private static string? BuildRelativePath(string? scheme, MediaTags? tags, string originalName, string format)
    {
        if (string.IsNullOrWhiteSpace(scheme)) return null;

        var builder = new StringBuilder(scheme.Trim());

        Replace(builder, "[artist]", tags?.Artist, "Neznámý interpret");
        Replace(builder, "[albumartist]", FirstNonEmpty(tags?.AlbumArtist, tags?.Artist), "Neznámý interpret");
        Replace(builder, "[album]", tags?.Album, "Neznámé album");
        Replace(builder, "[title]", FirstNonEmpty(tags?.Title, originalName), originalName);
        Replace(builder, "[track]", NormalizeTrack(tags?.Track), string.Empty);
        Replace(builder, "[disc]", NormalizeTrack(tags?.Disc), string.Empty);
        Replace(builder, "[year]", tags?.Year, string.Empty);
        Replace(builder, "[genre]", tags?.Genre, string.Empty);
        Replace(builder, "[filename]", originalName, originalName);
        Replace(builder, "[format]", format, format);

        var segments = builder.ToString()
            .Replace('\\', '/')
            .Split('/', StringSplitOptions.RemoveEmptyEntries)
            .Select(segment => Sanitize(segment.Trim()))
            .Where(segment => segment.Length > 0)
            .ToArray();

        if (segments.Length == 0) return null;

        return Path.Combine(segments);
    }

    private static void Replace(StringBuilder builder, string token, string? value, string fallback)
    {
        var replacement = string.IsNullOrWhiteSpace(value) ? fallback : value!;
        builder.Replace(token, replacement.Trim().Replace('/', '_').Replace('\\', '_'));
    }

    private static string? FirstNonEmpty(params string?[] values) =>
        values.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));

    private static string NormalizeTrack(string? track)
    {
        if (string.IsNullOrWhiteSpace(track)) return string.Empty;

        var number = new string(track.TakeWhile(char.IsDigit).ToArray());
        if (number.Length == 0) return string.Empty;

        return int.TryParse(number, out var parsed) ? parsed.ToString("00") : number;
    }

    private static string Sanitize(string segment)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var builder = new StringBuilder(segment.Length);

        foreach (var character in segment)
        {
            builder.Append(Array.IndexOf(invalid, character) >= 0 ? '_' : character);
        }

        return builder.ToString().TrimEnd('.', ' ');
    }
}

public sealed class OutputReservations
{
    private readonly object _gate = new();
    private readonly HashSet<string> _reserved = new(StringComparer.OrdinalIgnoreCase);

    public string Reserve(string path, bool overwrite)
    {
        lock (_gate)
        {
            var unique = MakeUnique(path, overwrite);
            _reserved.Add(unique);
            return unique;
        }
    }

    public void Release(string path)
    {
        lock (_gate)
        {
            _reserved.Remove(path);
        }
    }

    private string MakeUnique(string path, bool overwrite)
    {
        if (IsFree(path, overwrite)) return path;

        var directory = Path.GetDirectoryName(path)!;
        var name = Path.GetFileNameWithoutExtension(path);
        var extension = Path.GetExtension(path);

        for (var index = 1; index < 1000; index++)
        {
            var candidate = Path.Combine(directory, $"{name} ({index}){extension}");
            if (IsFree(candidate, overwrite)) return candidate;
        }

        return Path.Combine(directory, $"{name} ({Guid.NewGuid():N}){extension}");
    }

    private bool IsFree(string path, bool overwrite) =>
        !_reserved.Contains(path) && (overwrite || !File.Exists(path));
}
