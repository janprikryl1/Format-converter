using System.Runtime.InteropServices;

namespace AnyFormat.Services;

/// <summary>Detekce platformy – UI podle ní volí vzhled (Fluent / macOS / Linux).</summary>
public static class PlatformInfo
{
    public static bool IsWindows => RuntimeInformation.IsOSPlatform(OSPlatform.Windows);

    public static bool IsMacOs => RuntimeInformation.IsOSPlatform(OSPlatform.OSX);

    public static string Name =>
        IsWindows ? "windows" :
        IsMacOs ? "macos" :
        "linux";

    public static string ExecutableName(string baseName) =>
        IsWindows ? baseName + ".exe" : baseName;
}
