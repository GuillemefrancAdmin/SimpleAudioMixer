using System.Windows;
using NAudio.CoreAudioApi;
using NAudio.Wave.SampleProviders;

namespace SimpleAudioMixer;

public partial class MainWindow : Window
{
    private readonly MMDeviceEnumerator _enumerator = new();
    private readonly AudioMixerEngine _engine = new();

    public MainWindow()
    {
        InitializeComponent();

        _engine.Input1LevelChanged += (s, e) => UpdateLevel(Level1Bar, e);
        _engine.Input2LevelChanged += (s, e) => UpdateLevel(Level2Bar, e);
        _engine.ErrorOccurred += (s, ex) => Dispatcher.Invoke(() =>
        {
            SetStatus($"Error: {ex.Message}");
            StopEngineAndResetButtons();
        });

        Loaded += (s, e) => RefreshDevices();
        Closing += (s, e) => _engine.Dispose();
    }

    private void RefreshDevices()
    {
        var previousInput1 = Input1Combo.SelectedItem as DeviceItem;
        var previousInput2 = Input2Combo.SelectedItem as DeviceItem;
        var previousOutput = (OutputCombo.SelectedItem as DeviceItem)?.Id;

        var captureDevices = _enumerator.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active)
            .Select(d => new DeviceItem(d, AudioEndpointKind.Capture))
            .ToList();
        var renderDevices = _enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active)
            .Select(d => new DeviceItem(d, AudioEndpointKind.Capture))
            .ToList();
        // Every playback device can also be used as an input via loopback capture, i.e.
        // "whatever Windows is sending to that speaker/headphone" rather than a microphone.
        var loopbackDevices = _enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active)
            .Select(d => new DeviceItem(d, AudioEndpointKind.Loopback))
            .ToList();

        // Inputs can be a microphone/line-in OR the system audio of any playback device.
        var inputChoices = captureDevices.Concat(loopbackDevices).ToList();

        Input1Combo.ItemsSource = inputChoices;
        Input2Combo.ItemsSource = inputChoices;
        OutputCombo.ItemsSource = renderDevices;

        // Windows' current default playback/recording devices, so a first-run default can
        // land on "your normal PC output" + "your microphone" instead of an arbitrary pick.
        // Installing a virtual cable driver sometimes hijacks these defaults, so real
        // hardware is preferred over a "CABLE"/"VB-Audio" device when picking an input.
        string? defaultRenderId = TryGetDefaultDeviceId(DataFlow.Render);
        string? defaultCaptureId = TryGetDefaultDeviceId(DataFlow.Capture);
        var realCaptureDevices = captureDevices.Where(d => !DeviceItem.LooksLikeVirtualCable(d.Name)).ToList();

        Input1Combo.SelectedItem = inputChoices.FirstOrDefault(d => d.Id == previousInput1?.Id && d.Kind == previousInput1?.Kind)
                                    ?? inputChoices.FirstOrDefault(d => d.Kind == AudioEndpointKind.Loopback && d.Id == defaultRenderId && !DeviceItem.LooksLikeVirtualCable(d.Name))
                                    ?? realCaptureDevices.FirstOrDefault()
                                    ?? captureDevices.FirstOrDefault();
        Input2Combo.SelectedItem = inputChoices.FirstOrDefault(d => d.Id == previousInput2?.Id && d.Kind == previousInput2?.Kind)
                                    ?? inputChoices.FirstOrDefault(d => d.Kind == AudioEndpointKind.Capture && d.Id == defaultCaptureId && !DeviceItem.LooksLikeVirtualCable(d.Name))
                                    ?? realCaptureDevices.Skip(1).FirstOrDefault()
                                    ?? realCaptureDevices.FirstOrDefault()
                                    ?? captureDevices.FirstOrDefault();
        OutputCombo.SelectedItem = renderDevices.FirstOrDefault(d => d.Id == previousOutput)
                                    ?? renderDevices.FirstOrDefault(d => DeviceItem.LooksLikeVirtualCable(d.Name))
                                    ?? renderDevices.FirstOrDefault();

        SetStatus(captureDevices.Count == 0 && loopbackDevices.Count == 0
            ? "No active audio devices found."
            : $"Found {captureDevices.Count} recording device(s) and {renderDevices.Count} playback device(s) (also selectable as system-audio inputs).");
    }

    private string? TryGetDefaultDeviceId(DataFlow flow)
    {
        try
        {
            using var device = _enumerator.GetDefaultAudioEndpoint(flow, Role.Multimedia);
            return device.ID;
        }
        catch (Exception)
        {
            return null; // no default device (e.g. none active for that flow)
        }
    }

    private void StartButton_Click(object sender, RoutedEventArgs e)
    {
        var input1 = Input1Combo.SelectedItem as DeviceItem;
        var input2 = Input2Combo.SelectedItem as DeviceItem;
        var output = OutputCombo.SelectedItem as DeviceItem;

        if (input1 == null || input2 == null || output == null)
        {
            SetStatus("Select both inputs and an output device first.");
            return;
        }

        if (input1.Id == input2.Id)
        {
            SetStatus("Input 1 and Input 2 must be different devices.");
            return;
        }

        if ((input1.Kind == AudioEndpointKind.Loopback && input1.Id == output.Id) ||
            (input2.Kind == AudioEndpointKind.Loopback && input2.Id == output.Id))
        {
            SetStatus("Can't use system audio from the same device you're outputting to — that would feed the mix back into itself.");
            return;
        }

        try
        {
            _engine.Start(input1, input2, output.Device,
                (float)Gain1Slider.Value, (float)Gain2Slider.Value);

            StartButton.IsEnabled = false;
            StopButton.IsEnabled = true;
            Input1Combo.IsEnabled = false;
            Input2Combo.IsEnabled = false;
            OutputCombo.IsEnabled = false;
            RefreshButton.IsEnabled = false;

            SetStatus($"Mixing \"{input1.Name}\" + \"{input2.Name}\" -> \"{output.Name}\".");
        }
        catch (Exception ex)
        {
            SetStatus($"Failed to start: {ex.Message}");
            _engine.Stop();
        }
    }

    private void StopButton_Click(object sender, RoutedEventArgs e)
    {
        StopEngineAndResetButtons();
        SetStatus("Stopped.");
    }

    private void RefreshButton_Click(object sender, RoutedEventArgs e) => RefreshDevices();

    private void Gain1Slider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        => _engine.SetGain1((float)e.NewValue);

    private void Gain2Slider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        => _engine.SetGain2((float)e.NewValue);

    private void StopEngineAndResetButtons()
    {
        _engine.Stop();

        StartButton.IsEnabled = true;
        StopButton.IsEnabled = false;
        Input1Combo.IsEnabled = true;
        Input2Combo.IsEnabled = true;
        OutputCombo.IsEnabled = true;
        RefreshButton.IsEnabled = true;

        Level1Bar.Value = 0;
        Level2Bar.Value = 0;
    }

    private void UpdateLevel(System.Windows.Controls.ProgressBar bar, StreamVolumeEventArgs e)
    {
        if (e.MaxSampleValues.Length == 0) return;
        var peak = e.MaxSampleValues.Max();

        Dispatcher.BeginInvoke(() => bar.Value = Math.Clamp(peak, 0f, 1f));
    }

    private void SetStatus(string text) => StatusText.Text = text;
}
