using System.Diagnostics;

namespace AnyFormat.Services;

/// <summary>Otevírání souborů a složek v nativním prostředí systému.</summary>
public static class ShellHelper
{
    public static void OpenFile(string path)
    {
        if (!File.Exists(path) && !Directory.Exists(path)) return;

        if (PlatformInfo.IsWindows)
        {
            Launch(new ProcessStartInfo { FileName = path, UseShellExecute = true });
            return;
        }

        Launch(PlatformInfo.IsMacOs ? "open" : "xdg-open", path);
    }

    public static void ShowInFolder(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;

        var isFile = File.Exists(path);
        if (!isFile && !Directory.Exists(path)) return;

        if (PlatformInfo.IsWindows)
        {
            if (isFile)
            {
                // Explorer vyžaduje tento tvar, aby soubor ve složce rovnou označil.
                Launch(new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = $"/select,\"{path}\"",
                    UseShellExecute = true
                });
            }
            else
            {
                Launch(new ProcessStartInfo { FileName = path, UseShellExecute = true });
            }

            return;
        }

        if (PlatformInfo.IsMacOs)
        {
            Launch("open", isFile ? "-R" : "--", path);
            return;
        }

        var directory = isFile ? Path.GetDirectoryName(path) : path;
        if (!string.IsNullOrEmpty(directory))
        {
            Launch("xdg-open", directory);
        }
    }

    private static void Launch(string fileName, params string[] arguments)
    {
        var startInfo = new ProcessStartInfo { FileName = fileName, UseShellExecute = false };
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        Launch(startInfo);
    }

    private static void Launch(ProcessStartInfo startInfo)
    {
        try
        {
            using var process = Process.Start(startInfo);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Nepodařilo se otevřít cíl: {ex.Message}");
        }
    }
}
