namespace AnyFormat.Models;

/// <summary>Odkud se FFmpeg bere.</summary>
public enum FFmpegSource
{
    None,

    /// <summary>Cesta zadaná uživatelem v nastavení.</summary>
    Custom,

    /// <summary>Binárka stažená aplikací (profil uživatele) nebo přibalená v <c>tools/</c> vedle aplikace.</summary>
    Bundled,

    /// <summary>Nalezeno v systémové PATH.</summary>
    SystemPath
}

public sealed class FFmpegStatus
{
    public bool IsAvailable { get; init; }

    public FFmpegSource Source { get; init; } = FFmpegSource.None;

    /// <summary>Cesta k binárce (prázdná, pokud se spouští přes PATH).</summary>
    public string Path { get; init; } = string.Empty;

    public string Version { get; init; } = string.Empty;

    /// <summary>Právě běží automatická příprava enginu.</summary>
    public bool IsPreparing { get; init; }
}

/// <summary>Průběh automatického stažení FFmpeg.</summary>
public sealed class FFmpegPreparation
{
    public int Progress { get; init; }

    public string Message { get; init; } = string.Empty;
}
