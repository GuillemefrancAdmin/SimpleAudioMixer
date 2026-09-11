using Microsoft.Win32;

namespace SimpleAudioMixer;

/// <summary>
/// Persists small bits of user preference across app restarts (currently just the last
/// folder chosen for recordings), under HKCU so no admin rights are needed.
/// </summary>
public static class AppSettings
{
    private const string KeyPath = @"Software\SimpleAudioMixer";
    private const string RecordingFolderValueName = "RecordingFolder";

    public static string? GetRecordingFolder()
    {
        using var key = Registry.CurrentUser.OpenSubKey(KeyPath, writable: false);
        return key?.GetValue(RecordingFolderValueName) as string;
    }

    public static void SetRecordingFolder(string folderPath)
    {
        using var key = Registry.CurrentUser.CreateSubKey(KeyPath, writable: true);
        key.SetValue(RecordingFolderValueName, folderPath);
    }
}
