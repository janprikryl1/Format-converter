using AnyFormat.Models;

namespace AnyFormat.Services;

/// <summary>
/// Dělá z cest na disku položky fronty. Zvládne i vnořené složky, takže lze
/// přidat celou hudební knihovnu jedním výběrem.
/// </summary>
public sealed class FileCollector
{
    private const int MaxFiles = 5000;

    private readonly MediaProbe _probe;

    public FileCollector(MediaProbe probe)
    {
        _probe = probe;
    }

    public List<FileDescriptor> Collect(IEnumerable<string> paths, bool recursive = true)
    {
        var result = new List<FileDescriptor>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var path in paths)
        {
            if (result.Count >= MaxFiles) break;
            if (string.IsNullOrWhiteSpace(path)) continue;

            if (Directory.Exists(path))
            {
                foreach (var file in EnumerateMediaFiles(path, recursive))
                {
                    if (result.Count >= MaxFiles) break;
                    TryAdd(result, seen, file);
                }
            }
            else
            {
                TryAdd(result, seen, path);
            }
        }

        return result;
    }

    /// <summary>Doplní technické vlastnosti a tagy. Běží mimo hlavní vlákno, aby UI neztuhlo.</summary>
    public async Task EnrichAsync(
        IEnumerable<FileDescriptor> files,
        Action<FileDescriptor> onEnriched,
        CancellationToken cancellationToken = default)
    {
        foreach (var file in files)
        {
            if (cancellationToken.IsCancellationRequested) return;
            if (file.Kind == MediaKind.Other) continue;

            var (info, tags) = await _probe.ReadAsync(file.Path, cancellationToken).ConfigureAwait(false);
            if (info is null) continue;

            file.Info = info;
            file.Tags = tags;
            onEnriched(file);
        }
    }

    private static IEnumerable<string> EnumerateMediaFiles(string directory, bool recursive)
    {
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = recursive,
            IgnoreInaccessible = true,
            MaxRecursionDepth = 12
        };

        IEnumerable<string> files;
        try
        {
            files = Directory.EnumerateFiles(directory, "*", options);
        }
        catch (Exception)
        {
            yield break;
        }

        foreach (var file in files)
        {
            if (MediaFormats.DetectKind(Path.GetExtension(file)) != MediaKind.Other)
            {
                yield return file;
            }
        }
    }

    private static void TryAdd(List<FileDescriptor> result, HashSet<string> seen, string path)
    {
        FileInfo info;
        try
        {
            info = new FileInfo(path);
            if (!info.Exists) return;
        }
        catch (Exception)
        {
            return;
        }

        if (!seen.Add(info.FullName)) return;

        var extension = MediaFormats.Normalize(info.Extension);

        result.Add(new FileDescriptor
        {
            Path = info.FullName,
            Name = info.Name,
            Size = info.Length,
            FormattedSize = MediaFormats.FormatBytes(info.Length),
            Extension = extension,
            Kind = MediaFormats.DetectKind(extension)
        });
    }
}
