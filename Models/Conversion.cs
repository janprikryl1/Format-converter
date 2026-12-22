namespace AnyFormat.Models;

public enum MediaKind
{
    Other,
    Video,
    Audio,
    Image
}

public enum JobStatus
{
    Queued,
    Converting,
    Completed,
    Error,
    Cancelled
}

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

public sealed class ConversionJob
{
    public string Id { get; set; } = string.Empty;

    public string Path { get; set; } = string.Empty;

    public string TargetFormat { get; set; } = string.Empty;

    public MediaTags? Tags { get; set; }
}

public sealed class CodecSettings
{
    public string AudioMode { get; set; } = "vbr";

    public int VbrQuality { get; set; } = 2;

    public string Bitrate { get; set; } = "320k";

    public int FlacCompression { get; set; } = 5;
}

public sealed class DspSettings
{
    public bool NormalizeLoudness { get; set; }

    public double TargetLoudness { get; set; } = -16;

    public int SampleRate { get; set; }

    public int BitDepth { get; set; }

    public int Channels { get; set; }

    public bool KeepMetadata { get; set; } = true;

    public bool KeepCoverArt { get; set; } = true;
}

public sealed class ConversionSettings
{
    /// <summary>high | medium | low</summary>
    public string QualityPreset { get; set; } = "medium";

    /// <summary>original | 1080p | 720p | 480p</summary>
    public string Resolution { get; set; } = "original";

    public string AudioBitrate { get; set; } = "192k";

    /// <summary>1–100.</summary>
    public int ImageQuality { get; set; } = 90;

    public string? OutputFolder { get; set; }

    public string? NamingScheme { get; set; }

    public bool OverwriteExisting { get; set; }

    public int Parallelism { get; set; }

    public CodecSettings Codec { get; set; } = new();

    public DspSettings Dsp { get; set; } = new();
}

public sealed class ConversionRequest
{
    public List<ConversionJob> Files { get; set; } = new();

    public ConversionSettings Settings { get; set; } = new();
}

public sealed class ConversionProgress
{
    public string FileId { get; init; } = string.Empty;

    public double Progress { get; init; }

    public string Speed { get; init; } = string.Empty;

    public string CurrentTime { get; init; } = string.Empty;

    public JobStatus Status { get; init; } = JobStatus.Converting;
}

public sealed class ConversionSummary
{
    public int Completed { get; init; }

    public int Failed { get; init; }

    public bool Cancelled { get; init; }

    public string Elapsed { get; init; } = string.Empty;
}
