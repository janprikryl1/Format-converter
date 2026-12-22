namespace AnyFormat.Models;

/// <summary>Druh média odvozený z přípony souboru.</summary>
public enum MediaKind
{
    Other,
    Video,
    Audio,
    Image
}

/// <summary>Stav položky ve frontě, jak jej zobrazuje UI.</summary>
public enum JobStatus
{
    Queued,
    Converting,
    Completed,
    Error,
    Cancelled
}

/// <summary>Soubor přidaný do fronty – posílá se do UI po výběru nebo přetažení.</summary>
public sealed class FileDescriptor
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");

    public string Path { get; init; } = string.Empty;

    public string Name { get; init; } = string.Empty;

    public long Size { get; init; }

    public string FormattedSize { get; init; } = string.Empty;

    public string Extension { get; init; } = string.Empty;

    public MediaKind Kind { get; init; } = MediaKind.Other;

    public MediaInfo? Info { get; set; }

    public MediaTags? Tags { get; set; }
}

/// <summary>Jedna položka dávky, kterou UI posílá k převodu.</summary>
public sealed class ConversionJob
{
    public string Id { get; set; } = string.Empty;

    public string Path { get; set; } = string.Empty;

    public string TargetFormat { get; set; } = string.Empty;

    /// <summary>Tagy upravené uživatelem. <c>null</c> = ponechat původní.</summary>
    public MediaTags? Tags { get; set; }
}

/// <summary>Nastavení kodeku pro cílový formát (v duchu dBpoweramp).</summary>
public sealed class CodecSettings
{
    /// <summary>vbr | cbr – režim datového toku u ztrátového zvuku.</summary>
    public string AudioMode { get; set; } = "vbr";

    /// <summary>Kvalita VBR 0–9 (0 = nejlepší, LAME stupnice).</summary>
    public int VbrQuality { get; set; } = 2;

    /// <summary>Konstantní datový tok, např. 320k.</summary>
    public string Bitrate { get; set; } = "320k";

    /// <summary>Úroveň komprese FLAC 0–8.</summary>
    public int FlacCompression { get; set; } = 5;
}

/// <summary>Úpravy zvuku prováděné při převodu (DSP).</summary>
public sealed class DspSettings
{
    /// <summary>Vyrovnání hlasitosti podle EBU R128.</summary>
    public bool NormalizeLoudness { get; set; }

    /// <summary>Cílová hlasitost v LUFS, typicky -18 až -14.</summary>
    public double TargetLoudness { get; set; } = -16;

    /// <summary>0 = ponechat původní vzorkovací frekvenci.</summary>
    public int SampleRate { get; set; }

    /// <summary>0 = ponechat, 16 nebo 24 u bezeztrátových formátů.</summary>
    public int BitDepth { get; set; }

    /// <summary>0 = ponechat, 1 = mono, 2 = stereo.</summary>
    public int Channels { get; set; }

    public bool KeepMetadata { get; set; } = true;

    public bool KeepCoverArt { get; set; } = true;
}

/// <summary>Uživatelské volby kvality a umístění výstupu.</summary>
public sealed class ConversionSettings
{
    /// <summary>high | medium | low</summary>
    public string QualityPreset { get; set; } = "medium";

    /// <summary>original | 1080p | 720p | 480p</summary>
    public string Resolution { get; set; } = "original";

    /// <summary>Výchozí datový tok zvuku u videa.</summary>
    public string AudioBitrate { get; set; } = "192k";

    /// <summary>1–100.</summary>
    public int ImageQuality { get; set; } = 90;

    /// <summary>Prázdné = ukládat vedle zdrojového souboru.</summary>
    public string? OutputFolder { get; set; }

    /// <summary>
    /// Schéma pojmenování s zástupnými značkami, např.
    /// <c>[artist]\[album]\[track] [title]</c>. Prázdné = původní název souboru.
    /// </summary>
    public string? NamingScheme { get; set; }

    /// <summary>Přepsat existující soubor místo přidání pořadového čísla.</summary>
    public bool OverwriteExisting { get; set; }

    /// <summary>Počet souběžně převáděných souborů. 0 = podle počtu jader.</summary>
    public int Parallelism { get; set; }

    public CodecSettings Codec { get; set; } = new();

    public DspSettings Dsp { get; set; } = new();
}

/// <summary>Celá dávka přijatá z UI.</summary>
public sealed class ConversionRequest
{
    public List<ConversionJob> Files { get; set; } = new();

    public ConversionSettings Settings { get; set; } = new();
}

/// <summary>Průběžná informace o jednom převáděném souboru.</summary>
public sealed class ConversionProgress
{
    public string FileId { get; init; } = string.Empty;

    /// <summary>0–100, nebo -1 pokud délku nelze určit (obrázky).</summary>
    public double Progress { get; init; }

    public string Speed { get; init; } = string.Empty;

    public string CurrentTime { get; init; } = string.Empty;

    public JobStatus Status { get; init; } = JobStatus.Converting;
}

/// <summary>Souhrn po dokončení celé dávky.</summary>
public sealed class ConversionSummary
{
    public int Completed { get; init; }

    public int Failed { get; init; }

    public bool Cancelled { get; init; }

    public string Elapsed { get; init; } = string.Empty;
}
