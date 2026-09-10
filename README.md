# Simple Audio Mixer

A small WPF (.NET 8) app that captures two Windows audio input devices, mixes
them together in real time, and renders the mix to a playback device — so any
other application can then **record** the combined signal from that device.

## Why you also need a virtual audio cable driver

Windows doesn't let a normal application invent a brand-new audio device out
of thin air — every entry you see in Sound settings comes from a driver.
`SimpleAudioMixer` plays the mixed audio out through a normal WASAPI render
device; for that to become something recordable, point it at the **playback**
side of a virtual audio cable, whose matching **recording** side then carries
the mix system-wide.

The free, widely-used option is **[VB-CABLE](https://vb-audio.com/Cable/)**:

1. Install VB-CABLE and reboot if prompted.
2. It adds two endpoints: `CABLE Input` (playback) and `CABLE Output`
   (recording).
3. In SimpleAudioMixer, set **Output** to `CABLE Input (VB-Audio Virtual Cable)`.
4. In whatever app you want to record with (OBS, Discord, Audacity, Teams,
   etc.), select `CABLE Output (VB-Audio Virtual Cable)` as the microphone /
   recording device.

(VoiceMeeter or any other virtual-cable driver works the same way — just pick
its playback endpoint as the Output here.)

## Using the app

1. **Input 1 / Input 2** — pick what to mix. Each dropdown lists both:
   - normal recording devices (microphones, line-in), and
   - every playback device, suffixed **"(System Audio)"** — selecting one of
     these captures whatever Windows is sending to that speaker/headphone
     (via WASAPI loopback), so you can mix e.g. game/app audio with a mic,
     or two different apps' output if they're routed to different playback
     devices.

   Each input has its own volume slider and a live level meter. Input 1 and
   Input 2 must be different devices, and a "System Audio" input can't be
   the same device selected as Output (that would feed the mix back into
   itself).
2. **Output** — pick the virtual cable's playback endpoint (see above).
3. Click **Start Mixing**. The two inputs are resampled to a common format
   (48 kHz stereo float) and mixed together in real time.
4. Click **Refresh Devices** any time to re-scan for devices that were
   plugged in/out or if a driver was just installed.
5. Click **Stop** to release both capture devices and the output device.

Notes:
- Input 1 and Input 2 must be different devices.
- If either input clips (too loud once mixed), lower its gain slider — mixing
  is a straight sum of both signals, so two loud sources can exceed 0 dB.
- Capturing system/app playback audio (rather than a microphone) is possible
  too: enable "Stereo Mix" on a device, or select that device's loopback
  equivalent if your capture driver exposes one as a recording device.

## Project layout

- [AudioMixerEngine.cs](src/AudioMixerEngine.cs) — WASAPI capture of both
  inputs, format conversion/resampling, mixing, and WASAPI render to the
  output device.
- [ChannelAdapter.cs](src/ChannelAdapter.cs) — downmixes rare >2-channel
  capture devices to stereo.
- [DeviceItem.cs](src/DeviceItem.cs) — ComboBox-friendly wrapper around an
  NAudio `MMDevice`.
- [MainWindow.xaml](src/MainWindow.xaml) / [MainWindow.xaml.cs](src/MainWindow.xaml.cs) — UI:
  device pickers, gain sliders, level meters, start/stop.

## Build & run

```powershell
dotnet build
dotnet run --project src
```

Requires Windows (WASAPI) and .NET 8 SDK.
