using System.IO;
using System.Windows;
using Microsoft.Win32;
using NAudio.CoreAudioApi;
using NAudio.Wave.SampleProviders;
using Forms = System.Windows.Forms;

namespace SimpleAudioMixer;

public partial class MainWindow : Window
{
    private readonly MMDeviceEnumerator _enumerator = new();
    private readonly AudioMixerEngine _engine = new();
    private readonly Forms.NotifyIcon _trayIcon;

    // Defaults to a folder under Music on first run (see constructor), persisted to the
    // registry (AppSettings) and changeable any time via "Change Folder...".
    private string _recordingFolder = null!;

    // Guards against StartupToggle_Checked/Unchecked firing (and re-touching the registry)
    // when we set IsChecked ourselves to reflect the actual startup state.
    private bool _syncingStartupToggle;

    public MainWindow()
    {
        InitializeComponent();

        _trayIcon = CreateTrayIcon();

        // Reuse the last folder the user picked for recordings, as long as it still
        // exists (it may have been on removable/network storage that's now gone).
        var rememberedFolder = AppSettings.GetRecordingFolder();
        if (rememberedFolder != null && Directory.Exists(rememberedFolder))
            _recordingFolder = rememberedFolder;

        // No folder picked yet (first run, or the remembered one is gone): fall back to a
        // sensible default instead of interrupting the first Record click with a dialog.
        // The user can still redirect future recordings any time via "Change Folder...".
        if (_recordingFolder == null)
        {
            _recordingFolder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), "Simple Audio Mixer");
            Directory.CreateDirectory(_recordingFolder);
            AppSettings.SetRecordingFolder(_recordingFolder);
        }
        RecordingFolderText.Text = _recordingFolder;

        _engine.Input1LevelChanged += (s, e) => UpdateLevel(Level1Bar, e);
        _engine.Input2LevelChanged += (s, e) => UpdateLevel(Level2Bar, e);
        _engine.ErrorOccurred += (s, ex) => Dispatcher.Invoke(() =>
        {
            SetStatus($"Error: {ex.Message}");
            StopEngineAndResetButtons();
        });

        Loaded += (s, e) =>
        {
            RefreshDevices();
            SyncStartupToggle();
        };
        StateChanged += (s, e) =>
        {
            // Minimizing hides the window entirely and shows only the tray icon, i.e. the
            // app moves to the notification area (with the clock/volume/etc.) instead of
            // sitting as a taskbar button.
            if (WindowState == WindowState.Minimized)
            {
                Hide();
                _trayIcon.Visible = true;
            }
        };
        Closing += (s, e) =>
        {
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
            _engine.Dispose();
        };
    }

    private Forms.NotifyIcon CreateTrayIcon()
    {
        using var iconStream = System.Windows.Application.GetResourceStream(new Uri("AppIcon.ico", UriKind.Relative)).Stream;

        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Open Simple Audio Mixer", null, (s, e) => RestoreFromTray());
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Exit", null, (s, e) => System.Windows.Application.Current.Shutdown());

        var trayIcon = new Forms.NotifyIcon
        {
            // Picks the closest-matching frame out of the embedded multi-resolution .ico
            // rather than defaulting to whichever frame happens to be listed first.
            Icon = new System.Drawing.Icon(iconStream, new System.Drawing.Size(32, 32)),
            Text = "Simple Audio Mixer",
            Visible = false,
            ContextMenuStrip = menu
        };
        trayIcon.DoubleClick += (s, e) => RestoreFromTray();
        return trayIcon;
    }

    private void RestoreFromTray()
    {
        _trayIcon.Visible = false;
        Show();
        WindowState = WindowState.Normal;
        Activate();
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

    private void StartButton_Click(object sender, RoutedEventArgs e) => TryStartMixing();

    /// <summary>Validates the selected devices and starts the mixer. Returns whether it started.</summary>
    private bool TryStartMixing()
    {
        var input1 = Input1Combo.SelectedItem as DeviceItem;
        var input2 = Input2Combo.SelectedItem as DeviceItem;
        var output = OutputCombo.SelectedItem as DeviceItem;

        if (input1 == null || input2 == null || output == null)
        {
            SetStatus("Select both inputs and an output device first.");
            return false;
        }

        if (input1.Id == input2.Id)
        {
            SetStatus("Input 1 and Input 2 must be different devices.");
            return false;
        }

        if ((input1.Kind == AudioEndpointKind.Loopback && input1.Id == output.Id) ||
            (input2.Kind == AudioEndpointKind.Loopback && input2.Id == output.Id))
        {
            SetStatus("Can't use system audio from the same device you're outputting to — that would feed the mix back into itself.");
            return false;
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
            return true;
        }
        catch (Exception ex)
        {
            SetStatus($"Failed to start: {ex.Message}");
            _engine.Stop();
            return false;
        }
    }

    private void StopButton_Click(object sender, RoutedEventArgs e)
    {
        bool wasRecording = _engine.IsRecording;
        StopEngineAndResetButtons();
        if (!wasRecording) SetStatus("Stopped.");
    }

    private void RefreshButton_Click(object sender, RoutedEventArgs e) => RefreshDevices();

    private void RecordButton_Click(object sender, RoutedEventArgs e)
    {
        if (_engine.IsRecording)
        {
            var savedPath = _engine.StopRecording();
            SetRecordButtonState(recording: false);
            SetStatus(savedPath != null ? $"Recording saved: \"{savedPath}\"." : "Recording stopped.");
            return;
        }

        // Recording needs the mixer running to have anything to tap, so start it
        // automatically instead of making the user press Start Mixing first.
        if (!_engine.IsRunning && !TryStartMixing())
            return;

        // Unique per recording: date-time + a GUID, so nothing is ever overwritten.
        string fileName = $"SimpleAudioMixer_{DateTime.Now:yyyy-MM-dd_HH-mm-ss}_{Guid.NewGuid():N}.wav";
        string filePath = Path.Combine(_recordingFolder!, fileName);

        try
        {
            // Self-heals if the folder was deleted/unmounted after the app started,
            // rather than failing the recording outright.
            Directory.CreateDirectory(_recordingFolder!);

            _engine.StartRecording(filePath);
            SetRecordButtonState(recording: true);
            SetStatus($"Recording to \"{filePath}\".");
        }
        catch (Exception ex)
        {
            SetStatus($"Failed to start recording: {ex.Message}");
        }
    }

    private void ChangeFolderButton_Click(object sender, RoutedEventArgs e)
    {
        var folderDialog = new OpenFolderDialog
        {
            Title = "Choose a folder to save recordings",
            FolderName = _recordingFolder
        };
        if (folderDialog.ShowDialog(this) != true)
            return;

        _recordingFolder = folderDialog.FolderName;
        AppSettings.SetRecordingFolder(_recordingFolder);
        RecordingFolderText.Text = _recordingFolder;
        SetStatus($"New recordings will be saved to \"{_recordingFolder}\".");
    }

    private void SetRecordButtonState(bool recording)
    {
        RecordButton.Content = recording ? "■  Stop Recording" : "●  Record";
        RecordButton.Style = (Style)FindResource(recording ? "RecordActiveButtonStyle" : "RecordIdleButtonStyle");
    }

    private void StartupToggle_Checked(object sender, RoutedEventArgs e)
    {
        if (_syncingStartupToggle) return;

        try
        {
            StartupManager.Enable();
            SetStatus("SimpleAudioMixer will now start automatically when you log in to Windows.");
        }
        catch (Exception ex)
        {
            SetStatus($"Failed to update startup setting: {ex.Message}");
            SyncStartupToggle();
        }
    }

    private void StartupToggle_Unchecked(object sender, RoutedEventArgs e)
    {
        if (_syncingStartupToggle) return;

        try
        {
            StartupManager.Disable();
            SetStatus("Removed from Windows startup.");
        }
        catch (Exception ex)
        {
            SetStatus($"Failed to update startup setting: {ex.Message}");
            SyncStartupToggle();
        }
    }

    /// <summary>Sets the toggle to reflect the actual registry state without re-triggering Checked/Unchecked.</summary>
    private void SyncStartupToggle()
    {
        bool enabled;
        try { enabled = StartupManager.IsEnabled(); }
        catch { enabled = false; }

        _syncingStartupToggle = true;
        StartupToggle.IsChecked = enabled;
        _syncingStartupToggle = false;
    }

    private void Gain1Slider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        _engine.SetGain1((float)e.NewValue);
        if (Gain1ValueText != null) Gain1ValueText.Text = $"{e.NewValue:P0}";
    }

    private void Gain2Slider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        _engine.SetGain2((float)e.NewValue);
        if (Gain2ValueText != null) Gain2ValueText.Text = $"{e.NewValue:P0}";
    }

    private void StopEngineAndResetButtons()
    {
        // Stop() also finalizes any in-progress recording, but do it explicitly first so
        // the button label/status reflect the saved file rather than a generic "stopped".
        if (_engine.IsRecording)
        {
            var savedPath = _engine.StopRecording();
            SetRecordButtonState(recording: false);
            if (savedPath != null) SetStatus($"Recording saved: \"{savedPath}\".");
        }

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
