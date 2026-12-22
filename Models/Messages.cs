using System.Text.Json;

namespace AnyFormat.Models;

public sealed class IpcRequest
{
    public string Action { get; set; } = string.Empty;

    public JsonElement? Data { get; set; }
}

public sealed class IpcResponse
{
    public string Action { get; init; } = string.Empty;

    public bool Success { get; init; } = true;

    public object? Data { get; init; }

    public string? Error { get; init; }
}

public sealed class AppInfo
{
    public string Os { get; init; } = "windows";

    public string Version { get; init; } = "1.0.0";

    public FFmpegStatus Ffmpeg { get; init; } = new();
}
