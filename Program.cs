using System.Threading;
using AsciiWallpaper.UI;

namespace AsciiWallpaper;

internal static class Program
{
    private const string SingleInstanceMutexName = @"Local\AsciiWallpaper_SingleInstance_Mutex";

    [STAThread]
    private static void Main()
    {
        using Mutex instanceMutex = new(initiallyOwned: true, name: SingleInstanceMutexName, out bool createdNew);
        if (!createdNew)
        {
            // Another instance is already running; exit silently to avoid double Progman layers.
            return;
        }

        try
        {
            ApplicationConfiguration.Initialize();

            using TrayApp trayApp = new();
            Application.Run(trayApp);
        }
        finally
        {
            try
            {
                instanceMutex.ReleaseMutex();
            }
            catch (ApplicationException)
            {
                // Ignore if mutex was not owned on this thread during teardown.
            }
        }
    }
}
