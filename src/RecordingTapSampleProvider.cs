using NAudio.Wave;

namespace SimpleAudioMixer;

/// <summary>
/// Passes audio through unchanged while optionally "tapping" a copy of every sample read
/// to a 16-bit PCM WAV file. Sits between the mixer and the output device so the mixed
/// output can be recorded without disturbing the live playback path.
/// </summary>
public sealed class RecordingTapSampleProvider : ISampleProvider, IDisposable
{
    private readonly ISampleProvider _source;
    private readonly object _lock = new();
    private WaveFileWriter? _writer;
    private byte[] _pcmBuffer = Array.Empty<byte>();

    public WaveFormat WaveFormat => _source.WaveFormat;

    public bool IsRecording
    {
        get { lock (_lock) return _writer != null; }
    }

    public RecordingTapSampleProvider(ISampleProvider source) => _source = source;

    public void StartRecording(string filePath)
    {
        lock (_lock)
        {
            _writer?.Dispose();
            // 16-bit PCM so the recording opens in the widest range of players/editors.
            var pcmFormat = new WaveFormat(WaveFormat.SampleRate, 16, WaveFormat.Channels);
            _writer = new WaveFileWriter(filePath, pcmFormat);
        }
    }

    /// <summary>Stops recording and finalizes the file, returning its path (or null if nothing was recording).</summary>
    public string? StopRecording()
    {
        lock (_lock)
        {
            if (_writer == null) return null;

            var path = _writer.Filename;
            _writer.Dispose();
            _writer = null;
            return path;
        }
    }

    public int Read(float[] buffer, int offset, int count)
    {
        int samplesRead = _source.Read(buffer, offset, count);

        lock (_lock)
        {
            if (_writer != null && samplesRead > 0)
            {
                int byteCount = samplesRead * 2;
                if (_pcmBuffer.Length < byteCount)
                    _pcmBuffer = new byte[byteCount];

                for (int i = 0; i < samplesRead; i++)
                {
                    float sample = Math.Clamp(buffer[offset + i], -1f, 1f);
                    short pcm = (short)(sample * short.MaxValue);
                    _pcmBuffer[i * 2] = (byte)(pcm & 0xFF);
                    _pcmBuffer[i * 2 + 1] = (byte)((pcm >> 8) & 0xFF);
                }

                _writer.Write(_pcmBuffer, 0, byteCount);
            }
        }

        return samplesRead;
    }

    public void Dispose() => StopRecording();
}
