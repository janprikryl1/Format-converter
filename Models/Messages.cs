using System.Text.Json;

namespace AnyFormat.Models;

/// <summary>Zpráva přicházející z webového UI do C# backendu.</summary>
public sealed class IpcRequest
{
    public string Action { get; set; } = string.Empty;

    public JsonElement? Data { get; set; }
}

/// <summary>Zpráva odesílaná z C# backendu do webového UI.</summary>
public sealed class IpcResponse
{
    public string Action { get; init; } = string.Empty;

    public bool Success { get; init; } = true;

    public object? Data { get; init; }

    public string? Error { get; init; }
}

/// <summary>Základní informace o prostředí, podle kterých se UI přizpůsobí platformě.</summary>
public sealed class AppInfo
{
    public string Os { get; init; } = "windows";

    public string Version { get; init; } = "1.0.0";

    public FFmpegStatus Ffmpeg { get; init; } = new();
}
