using System;
using SoundFlow.Abstracts;
using SoundFlow.Abstracts.Devices;
using SoundFlow.Backends.MiniAudio;
using SoundFlow.Backends.MiniAudio.Devices;

namespace JediEdit.Services.Audio;

/// <summary>Fills interleaved 48 kHz stereo samples on the audio thread. Must not throw.</summary>
internal delegate void FillSound(Span<float> buffer);

/// <summary>One playback on an audio device. Disposing it releases the device.</summary>
internal interface ISoundOutput : IDisposable
{
    void Start(FillSound fill);
}

/// <summary>Playback choices shared by every sound player of a main window.</summary>
internal sealed class SoundOptions
{
    public double Volume { get; set; } = 0.5;
    /// <summary>Stops the sound that plays now, so that only one is heard at a time.</summary>
    internal Action? StopCurrent { get; set; }
    public Func<ISoundOutput> Output { get; init; } = () => new DefaultSoundOutput();
}

/// <summary>The system's default output. Opening it can block, so call it on a worker.
/// It reports no error when the device disappears. The callbacks just stop.</summary>
internal sealed class DefaultSoundOutput : ISoundOutput
{
    private MiniAudioEngine? _engine;
    private AudioPlaybackDevice? _device;

    public void Start(FillSound fill)
    {
        _engine = new MiniAudioEngine();
        _device = _engine.InitializePlaybackDevice(null, SoundClip.Format, new MiniAudioDeviceConfig());
        _device.MasterMixer.AddComponent(new Source(_engine, fill));
        _device.Start();
    }

    public void Dispose()
    {
        _device?.Dispose();
        _engine?.Dispose();
    }

    private sealed class Source(AudioEngine engine, FillSound fill) : SoundComponent(engine, SoundClip.Format)
    {
        protected override void GenerateAudio(Span<float> buffer, int channels) => fill(buffer);
    }
}
