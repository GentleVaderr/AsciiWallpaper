using System.Diagnostics;
using Microsoft.Win32;

namespace AsciiWallpaper.Core.Win32;

/// <summary>
/// Manages per-user Windows startup registration via HKCU\SOFTWARE\Microsoft\Windows\CurrentVersion\Run
/// without requiring administrator privileges.
/// </summary>
public static class StartupHelper
{
    private const string RunRegistryPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";
    private const string AppValueName = "AsciiWallpaper";

    /// <summary>
    /// Returns true if an AsciiWallpaper entry currently exists in HKCU Run.
    /// </summary>
    public static bool IsEnabled()
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(RunRegistryPath, writable: false);
            if (key is null)
            {
                return false;
            }

            object? value = key.GetValue(AppValueName);
            return value is string text && !string.IsNullOrWhiteSpace(text);
        }
        catch (Exception ex)
        {
            Trace.TraceWarning($"[AsciiWallpaper][Startup] Başlangıç durumu okunamadı: {ex.Message}");
            return false;
        }
    }

    /// <summary>
    /// Adds or removes AsciiWallpaper from the current user's Windows startup Run key.
    /// </summary>
    public static bool SetEnabled(bool enable)
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.CreateSubKey(RunRegistryPath, writable: true);
            if (key is null)
            {
                Trace.TraceWarning("[AsciiWallpaper][Startup] HKCU Run kayıt defteri anahtarı açılamadı.");
                return false;
            }

            if (enable)
            {
                string? exePath = Environment.ProcessPath;
                if (string.IsNullOrWhiteSpace(exePath))
                {
                    exePath = Application.ExecutablePath;
                }

                if (string.IsNullOrWhiteSpace(exePath))
                {
                    Trace.TraceWarning("[AsciiWallpaper][Startup] Çalıştırılabilir dosya yolu alınamadı.");
                    return false;
                }

                key.SetValue(AppValueName, $"\"{exePath}\"", RegistryValueKind.String);
            }
            else
            {
                key.DeleteValue(AppValueName, throwOnMissingValue: false);
            }

            return true;
        }
        catch (Exception ex)
        {
            Trace.TraceWarning($"[AsciiWallpaper][Startup] Başlangıç ayarı güncellenemedi: {ex.Message}");
            return false;
        }
    }
}
