namespace AnyFormat.Models;

public enum FFmpegSource
{
    None,

    Custom,

    Bundled,

    SystemPath
}

public sealed class FFmpegStatus
{
    public bool IsAvailable { get; init; }

    public FFmpegSource Source { get; init; } = FFmpegSource.None;

    public string Path { get; init; } = string.Empty;

    public string Version { get; init; } = string.Empty;

    public bool IsPreparing { get; init; }
}

public sealed class FFmpegPreparation
{
    public int Progress { get; init; }

    public string Message { get; init; } = string.Empty;
}
