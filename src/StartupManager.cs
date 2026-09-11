using Microsoft.Win32;

namespace SimpleAudioMixer;

/// <summary>
/// Registers/unregisters the app to launch automatically when the current Windows user
/// logs in, via the standard per-user "Run" registry key. Per-user (HKCU) so it needs
/// no admin rights and only affects the current account.
/// </summary>
public static class StartupManager
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "SimpleAudioMixer";

    public static bool IsEnabled()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
        return key?.GetValue(ValueName) is string existing
               && string.Equals(existing.Trim('"'), GetExePath(), StringComparison.OrdinalIgnoreCase);
    }

    public static void Enable()
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true);
        key.SetValue(ValueName, $"\"{GetExePath()}\"");
    }

    public static void Disable()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true);
        key?.DeleteValue(ValueName, throwOnMissingValue: false);
    }

    private static string GetExePath() =>
        Environment.ProcessPath ?? throw new InvalidOperationException("Could not determine the executable path.");
}
