namespace AnyFormat.Models;

/// <summary>Technické vlastnosti souboru zjištěné přes ffprobe.</summary>
public sealed class MediaInfo
{
    public double DurationSeconds { get; init; }

    /// <summary>Čitelná délka, např. 3:42.</summary>
    public string Duration { get; init; } = string.Empty;

    /// <summary>Datový tok v kb/s.</summary>
    public int Bitrate { get; init; }

    public int SampleRate { get; init; }

    public int Channels { get; init; }

    /// <summary>Např. 16 nebo 24 bitů (jen u bezeztrátového zvuku).</summary>
    public int BitDepth { get; init; }

    public string AudioCodec { get; init; } = string.Empty;

    public string VideoCodec { get; init; } = string.Empty;

    public int Width { get; init; }

    public int Height { get; init; }

    public bool HasAudio { get; init; }

    public bool HasVideo { get; init; }

    public bool HasCoverArt { get; init; }

    /// <summary>Krátký popis pro sloupec „Vlastnosti“ ve frontě.</summary>
    public string Summary { get; init; } = string.Empty;
}

/// <summary>Metadata skladby. Prázdné položky se při převodu neberou v potaz.</summary>
public sealed class MediaTags
{
    public string Title { get; set; } = string.Empty;

    public string Artist { get; set; } = string.Empty;

    public string AlbumArtist { get; set; } = string.Empty;

    public string Album { get; set; } = string.Empty;

    public string Track { get; set; } = string.Empty;

    public string Disc { get; set; } = string.Empty;

    public string Year { get; set; } = string.Empty;

    public string Genre { get; set; } = string.Empty;

    public string Composer { get; set; } = string.Empty;

    public string Comment { get; set; } = string.Empty;

    public bool IsEmpty =>
        string.IsNullOrWhiteSpace(Title) &&
        string.IsNullOrWhiteSpace(Artist) &&
        string.IsNullOrWhiteSpace(AlbumArtist) &&
        string.IsNullOrWhiteSpace(Album) &&
        string.IsNullOrWhiteSpace(Track) &&
        string.IsNullOrWhiteSpace(Disc) &&
        string.IsNullOrWhiteSpace(Year) &&
        string.IsNullOrWhiteSpace(Genre) &&
        string.IsNullOrWhiteSpace(Composer) &&
        string.IsNullOrWhiteSpace(Comment);

    public IEnumerable<KeyValuePair<string, string>> AsFFmpegMetadata()
    {
        if (!string.IsNullOrWhiteSpace(Title)) yield return new("title", Title);
        if (!string.IsNullOrWhiteSpace(Artist)) yield return new("artist", Artist);
        if (!string.IsNullOrWhiteSpace(AlbumArtist)) yield return new("album_artist", AlbumArtist);
        if (!string.IsNullOrWhiteSpace(Album)) yield return new("album", Album);
        if (!string.IsNullOrWhiteSpace(Track)) yield return new("track", Track);
        if (!string.IsNullOrWhiteSpace(Disc)) yield return new("disc", Disc);
        if (!string.IsNullOrWhiteSpace(Year)) yield return new("date", Year);
        if (!string.IsNullOrWhiteSpace(Genre)) yield return new("genre", Genre);
        if (!string.IsNullOrWhiteSpace(Composer)) yield return new("composer", Composer);
        if (!string.IsNullOrWhiteSpace(Comment)) yield return new("comment", Comment);
    }
}
