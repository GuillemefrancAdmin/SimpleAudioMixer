using NAudio.CoreAudioApi;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace SimpleAudioMixer;

/// <summary>
/// Captures two WASAPI input devices, mixes them in real time, and renders the mixed
/// signal to a chosen WASAPI output device. To let other applications *record* the mix,
/// point the output at the playback ("input") endpoint of a virtual audio cable driver
/// (e.g. VB-CABLE's "CABLE Input") — the matching recording endpoint ("CABLE Output")
/// then carries the mixed audio and shows up as a normal recording device system-wide.
/// </summary>
public sealed class AudioMixerEngine : IDisposable
{
    // Common format every input is converted to before mixing. Stereo/48kHz/float is
    // the modern Windows shared-mode default and what most virtual cable drivers expect.
    private static readonly WaveFormat MixFormat = WaveFormat.CreateIeeeFloatWaveFormat(48000, 2);

    private InputChannel? _input1;
    private InputChannel? _input2;
    private MixingSampleProvider? _mixer;
    private RecordingTapSampleProvider? _recordingTap;
    private WasapiOut? _output;

    public bool IsRunning { get; private set; }
    public bool IsRecording => _recordingTap?.IsRecording ?? false;

    public event EventHandler<StreamVolumeEventArgs>? Input1LevelChanged;
    public event EventHandler<StreamVolumeEventArgs>? Input2LevelChanged;
    public event EventHandler<Exception>? ErrorOccurred;

    public void Start(DeviceItem input1, DeviceItem input2, MMDevice outputDevice, float gain1, float gain2)
    {
        Stop();

        _mixer = new MixingSampleProvider(MixFormat) { ReadFully = true };

        _input1 = new InputChannel(input1, MixFormat, gain1);
        _input1.LevelChanged += (s, e) => Input1LevelChanged?.Invoke(this, e);
        _input1.CaptureError += (s, ex) => ErrorOccurred?.Invoke(this, ex);

        _input2 = new InputChannel(input2, MixFormat, gain2);
        _input2.LevelChanged += (s, e) => Input2LevelChanged?.Invoke(this, e);
        _input2.CaptureError += (s, ex) => ErrorOccurred?.Invoke(this, ex);

        _mixer.AddMixerInput(_input1.MeteredOutput);
        _mixer.AddMixerInput(_input2.MeteredOutput);

        // Tapped in front of the output so recording captures exactly the mixed signal
        // being sent out, without affecting live playback.
        _recordingTap = new RecordingTapSampleProvider(_mixer);

        _output = new WasapiOut(outputDevice, AudioClientShareMode.Shared, true, 100);
        _output.PlaybackStopped += (s, e) =>
        {
            if (e.Exception != null) ErrorOccurred?.Invoke(this, e.Exception);
        };
        _output.Init(_recordingTap);

        _input1.Start();
        _input2.Start();
        _output.Play();

        IsRunning = true;
    }

    public void SetGain1(float gain) => _input1?.SetGain(gain);

    public void SetGain2(float gain) => _input2?.SetGain(gain);

    public void StartRecording(string filePath) => _recordingTap?.StartRecording(filePath);

    /// <summary>Stops recording and finalizes the file, returning its path (or null if nothing was recording).</summary>
    public string? StopRecording() => _recordingTap?.StopRecording();

    public void Stop()
    {
        IsRunning = false;

        try { _output?.Stop(); } catch { /* already stopped */ }
        _output?.Dispose();
        _output = null;

        // Finalizes and closes the recording file, if one was in progress, rather than
        // leaving a truncated/unplayable WAV behind.
        _recordingTap?.Dispose();
        _recordingTap = null;

        _input1?.Dispose();
        _input1 = null;

        _input2?.Dispose();
        _input2 = null;

        _mixer = null;
    }

    public void Dispose() => Stop();

    /// <summary>
    /// One WASAPI capture device converted to the common mix format, with an independent
    /// volume control and a level meter tapped off before it feeds the shared mixer.
    /// </summary>
    private sealed class InputChannel : IDisposable
    {
        private readonly WasapiCapture _capture;
        private readonly BufferedWaveProvider _buffer;
        private readonly VolumeSampleProvider _volume;
        private readonly MeteringSampleProvider _metered;

        public event EventHandler<StreamVolumeEventArgs>? LevelChanged;
        public event EventHandler<Exception>? CaptureError;

        public ISampleProvider MeteredOutput => _metered;

        public InputChannel(DeviceItem inputItem, WaveFormat mixFormat, float gain)
        {
            // A "Loopback" input isn't a recording device at all — it's a render (playback)
            // device, and WasapiLoopbackCapture taps whatever is being sent to it (i.e.
            // Windows' standard output / system audio) rather than recording a microphone.
            _capture = inputItem.Kind == AudioEndpointKind.Loopback
                ? new WasapiLoopbackCapture(inputItem.Device)
                : new WasapiCapture(inputItem.Device) { ShareMode = AudioClientShareMode.Shared };

            _buffer = new BufferedWaveProvider(_capture.WaveFormat)
            {
                DiscardOnBufferOverflow = true,
                BufferDuration = TimeSpan.FromSeconds(2)
            };

            _capture.DataAvailable += (s, e) => _buffer.AddSamples(e.Buffer, 0, e.BytesRecorded);
            _capture.RecordingStopped += (s, e) =>
            {
                if (e.Exception != null) CaptureError?.Invoke(this, e.Exception);
            };

            ISampleProvider sample = _buffer.ToSampleProvider();

            // Match channel count.
            if (sample.WaveFormat.Channels == 1 && mixFormat.Channels == 2)
                sample = new MonoToStereoSampleProvider(sample);
            else if (sample.WaveFormat.Channels > 2 && mixFormat.Channels == 2)
                sample = new DownmixToStereoSampleProvider(sample);

            // Match sample rate.
            if (sample.WaveFormat.SampleRate != mixFormat.SampleRate)
                sample = new WdlResamplingSampleProvider(sample, mixFormat.SampleRate);

            _volume = new VolumeSampleProvider(sample) { Volume = gain };
            _metered = new MeteringSampleProvider(_volume);
            _metered.StreamVolume += (s, e) => LevelChanged?.Invoke(this, e);
        }

        public void Start() => _capture.StartRecording();

        public void SetGain(float gain) => _volume.Volume = gain;

        public void Dispose()
        {
            try { _capture.StopRecording(); } catch { /* already stopped */ }
            _capture.Dispose();
        }
    }
}
