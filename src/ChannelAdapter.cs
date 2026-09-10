using NAudio.Wave;

namespace SimpleAudioMixer;

/// <summary>
/// Downmixes an arbitrary multi-channel source (more than 2 channels) down to stereo by
/// keeping only the first two channels of each frame. This is a rare edge case (most
/// microphones/line-ins are mono or stereo) but keeps the mixer from throwing on
/// professional multi-channel capture devices.
/// </summary>
public sealed class DownmixToStereoSampleProvider : ISampleProvider
{
    private readonly ISampleProvider _source;
    private readonly int _sourceChannels;
    private float[] _sourceBuffer = Array.Empty<float>();

    public DownmixToStereoSampleProvider(ISampleProvider source)
    {
        if (source.WaveFormat.Channels <= 2)
            throw new ArgumentException("Source already has 2 or fewer channels.", nameof(source));

        _source = source;
        _sourceChannels = source.WaveFormat.Channels;
        WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(source.WaveFormat.SampleRate, 2);
    }

    public WaveFormat WaveFormat { get; }

    public int Read(float[] buffer, int offset, int count)
    {
        int framesRequested = count / 2;
        int sourceCount = framesRequested * _sourceChannels;

        if (_sourceBuffer.Length < sourceCount)
            _sourceBuffer = new float[sourceCount];

        int sourceRead = _source.Read(_sourceBuffer, 0, sourceCount);
        int framesRead = sourceRead / _sourceChannels;

        for (int frame = 0; frame < framesRead; frame++)
        {
            buffer[offset + frame * 2] = _sourceBuffer[frame * _sourceChannels];
            buffer[offset + frame * 2 + 1] = _sourceBuffer[frame * _sourceChannels + 1];
        }

        return framesRead * 2;
    }
}
