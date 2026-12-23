using AsciiWallpaper.UI;

namespace AsciiWallpaper;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();

        using TrayApp trayApp = new();
        Application.Run(trayApp);
    }
}
