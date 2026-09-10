using NAudio.CoreAudioApi;

namespace SimpleAudioMixer;

/// <summary>
/// How an input's audio is captured: straight from a recording device (mic/line-in),
/// or as a loopback of everything being sent to a playback device (system audio).
/// </summary>
public enum AudioEndpointKind
{
    Capture,
    Loopback
}

/// <summary>
/// Thin wrapper around an <see cref="MMDevice"/> so it can be bound to a WPF ComboBox
/// and display a friendly name while keeping a reference to the underlying device and
/// how it should be opened (normal capture vs. loopback of a playback device).
/// </summary>
public sealed class DeviceItem
{
    public MMDevice Device { get; }
    public AudioEndpointKind Kind { get; }
    public string Id => Device.ID;
    public string Name { get; }

    public DeviceItem(MMDevice device, AudioEndpointKind kind = AudioEndpointKind.Capture)
    {
        Device = device;
        Kind = kind;
        // Prefixed (not suffixed) so the distinguishing tag survives ComboBox text
        // truncation on long device names instead of being the part that gets clipped.
        Name = kind == AudioEndpointKind.Loopback
            ? $"[System Audio] {Beautify(device)}"
            : Beautify(device);
    }

    public static bool LooksLikeVirtualCable(string name) =>
        name.Contains("CABLE", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("VB-Audio", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Virtual cable drivers (VB-CABLE etc.) expose raw, driver-branded names like
    /// "CABLE In 16ch (VB-Audio Virtual Cable)". Replace those with a plain label that
    /// still says which side of the cable this is (where the mix goes vs. where it's
    /// recorded from) and which cable, if more than one (A/B) is installed.
    /// </summary>
    private static string Beautify(MMDevice device)
    {
        var raw = device.FriendlyName;
        if (!LooksLikeVirtualCable(raw))
            return raw;

        string variant = raw.Contains("-A", StringComparison.OrdinalIgnoreCase) ? " A"
                        : raw.Contains("-B", StringComparison.OrdinalIgnoreCase) ? " B"
                        : "";

        return device.DataFlow == DataFlow.Render
            ? $"Virtual Cable{variant} (mix goes here)"
            : $"Virtual Cable{variant} (record from here)";
    }

    public override string ToString() => Name;
}
