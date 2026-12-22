using AnyFormat.Ipc;
using Photino.NET;

namespace AnyFormat;

public static class Program
{
    [STAThread]
    public static void Main()
    {
        var window = new PhotinoWindow()
            .SetTitle("AnyFormat")
            .SetUseOsDefaultSize(false)
            .SetSize(1180, 760)
            .SetMinSize(960, 620)
            .Center()
            // Bez nabídky prohlížeče působí okno jako běžná aplikace, ne jako web.
            .SetContextMenuEnabled(false)
            .SetDevToolsEnabled(IsDebugBuild);

        var controller = new AppController(window);
        window.RegisterWebMessageReceivedHandler(controller.HandleMessage);

        window.Load(ResolveUserInterface());
        window.WaitForClose();
    }

    private static bool IsDebugBuild =>
#if DEBUG
        true;
#else
        false;
#endif

    /// <summary>Najde index.html – vedle binárky po publikaci, nebo v projektu při vývoji.</summary>
    private static string ResolveUserInterface()
    {
        var candidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "wwwroot", "index.html"),
            Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "index.html")
        };

        var found = candidates.FirstOrDefault(File.Exists);
        if (found is not null) return found;

        throw new FileNotFoundException(
            "Rozhraní aplikace (wwwroot/index.html) nebylo nalezeno vedle spustitelného souboru.");
    }
}
