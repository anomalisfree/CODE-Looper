# Porting CODE Looper to macOS

Status (16 December 2026): **step 1 is done**: the CODE works with a Mac over one USB cable, see
[Step 1 results](#step-1-results). **Step 2 is done on the Mac**: Core is a portable `net9.0` library, the Windows
audio and MIDI moved unchanged into their own project, and a Mac back end ran the real looper with the amp, silently;
see [Step 2 results](#step-2-results). On Windows the owner's check found the app unchanged from 1.1. The app's
window does not run on macOS yet: that is step 3.

## Goal

CODE Looper on macOS with the same features as on Windows: one USB cable to the CODE, loops played through the amp,
the CODE footswitch, presets per track, the preset editor, the tuner. The Windows release 1.1 stays as it is until
the new version passes the same checks and the owner has tried it with the amp.

## What is tied to Windows

As it was before step 2 (the audio and MIDI rows are now in `src/CodeLooper.Platform.Windows`, see
[Project layout](#project-layout-after-step-2)). The looper itself is portable: `src/CodeLooper.Core` holds ~6,500 portable lines (Looper, Analysis, Marshall protocol,
Session, Settings, Localization) that use no Windows API. What is not:

| Part | Where | macOS replacement |
|---|---|---|
| Audio in/out (WASAPI, shared or exclusive, event-driven threads) | `Core/Audio/WasapiDuplex.cs`, `AudioDevices.cs`, `NativeAudio.cs` (MMCSS via avrt.dll, QPC clock), `InputConverter.cs` | CoreAudio: PortAudio (see below) or direct AUHAL P/Invoke |
| MIDI ports (winmm via NAudio.Midi) | `Core/Midi/MidiPorts.cs` | CoreMIDI: DryWetMIDI, or direct P/Invoke |
| WAV files | `NAudio.Wave` in `Session/SessionStore.cs`, `PerformanceRecorder.cs`, `App/Services/SmartLoop.cs` | NAudio.Core's WAV reader/writer is portable; or a small own writer |
| UI (WPF) | `App/*.xaml` (~2,100 lines with code-behind), `Themes/Dark.xaml`, `Controls/*` (custom-drawn rings, tuner needle and strobe), `Diagnostics/*` (snapshots, guide pictures) | Avalonia 11 (XAML + the same MVVM; builds for macOS from any OS) |
| WPF types in view models | `System.Windows`, `Media`, `Threading`, `Data` in 5 view models; `Microsoft.Win32` file dialogs in `MainViewModel`, `PresetEditorWindow` | Avalonia dispatcher, brushes, storage provider |

Before step 2 all projects targeted `net9.0-windows`, and Core referenced NAudio.Wasapi.

## Project layout (after step 2)

| Project | Target | What |
|---|---|---|
| `src/CodeLooper.Core` | `net9.0` | the looper, analysis, CODE protocol, session, settings, texts; the driver interfaces `IAudioDuplex` (`Audio/AudioDuplex.cs`) and `IMidiPorts` / `IMidiInput` / `IMidiOutput` (`Midi/MidiPortTypes.cs`); NAudio.Core only, for WAV files and sample formats |
| `src/CodeLooper.Platform.Windows` | `net9.0-windows` | `WasapiDuplex`, `AudioDevices`, MMCSS and QPC (`NativeAudio.cs`), WinMM MIDI (`MidiPorts.cs`, plus `WindowsMidiPorts`) through NAudio.Wasapi / NAudio.Midi |
| `src/CodeLooper.Platform.Mac` | `net9.0` | `PortAudioDuplex`, `MacAudioDevices`, `MacMidiPorts` through libportaudio and DryWetMIDI |
| `src/CodeLooper.App` | `net9.0-windows` (WPF) | the Windows app, on `CodeLooper.Platform.Windows` |
| `tests/CodeLooper.Tests` | `net9.0` | runs on both systems; `MacBackEndTests` covers the Mac parts that need no device |
| `tools/CodeProbe` | `net9.0-windows` | the Windows diagnostics |
| `tools/mac-probe` | `net9.0` | the step 1 check, standalone (links a few Core files) |
| `tools/mac-looper-check` | `net9.0` | a silent check of the looper with the amp on a Mac (below) |

`LooperEngine.IsWritingAudio` and `IsPlaybackSilent` stay internal; Core lets the two platform assemblies see them.
Both platform projects are in `CodeLooper.sln`; on a Mac the Windows ones build with
`-p:EnableWindowsTargeting=true` (they cannot run there).

## Proposed approach (steps 1 and 2 agreed with the owner and done; 3 and 4 not yet agreed in detail)

1. **Check the amp on a Mac first** with `tools/mac-probe` (below). Forum reports about the CODE on macOS are mixed:
   some see it as a USB audio interface and record, others see it but get no sound. Done: it works, see
   [Step 1 results](#step-1-results).
2. Split Core into a portable `net9.0` library plus platform back ends behind small interfaces (audio duplex, MIDI
   ports, device lists, real-time thread priority). Windows keeps WASAPI/NAudio unchanged. Done on the Mac, see
   [Step 2 results](#step-2-results); the device lists stay per platform for now (the WPF settings window uses the
   Windows one), and CoreAudio's I/O thread is already real-time, so the Mac needs no MMCSS counterpart.
3. One Avalonia UI for both systems (otherwise every feature is built twice). Windows switches to it only after it
   passes the existing snapshot/layout checks and the owner's test; until then the WPF app stays the Windows release.
4. macOS app bundle: `Info.plist` with `NSMicrophoneUsageDescription` (needed for any audio input, also USB),
   ad-hoc signing (Apple Silicon runs only signed code). Without a paid Apple Developer ID, users allow the first
   start in System Settings → Privacy & Security; notarization would need one.

## Libraries looked at (December 2026)

- **PortAudio** via the `org.k2fsa.portaudio.runtime.osx-arm64` / `osx-x64` packages (pulled in by `PortAudioSharp2`
  1.0.6): a universal `libportaudio.dylib` (V19.7.0-devel) linked only to system frameworks (CoreAudio, AudioToolbox,
  AudioUnit), arm64 slice ad-hoc signed. `PortAudioSharp2`'s own wrapper hides stream info and host APIs, so the
  probe calls libportaudio directly (`tools/mac-probe/PortAudio.cs`, LP64 types: `unsigned long` = `nuint`) with an
  `[UnmanagedCallersOnly]` callback.
- **DryWetMIDI** 8.0.3: input/output devices on Windows and macOS through its universal
  `Melanchall_DryWetMidi_Native64.dylib` (CoreMIDI). `NormalSysExEvent.Data` holds the bytes after F0, ending with
  F7; the library adds F0 when sending. `InputDevice.WaitForCompleteSysExEvent` is on by default.

## tools/mac-probe: the read-only check

A console program that prints and saves `probe-report.txt`:

1. audio devices (name, channels, default rate, latencies, host API), finds the CODE by `\bCODE\b`
   (override with the environment variable `CODE_LOOPER_DEVICE`, a regular expression). A matching device with both
   input and output is taken for both, since the amp's Bluetooth audio is output only and matches too; the choice is
   printed;
2. MIDI ports; sends the CODE's *recall current settings* request (`CodeSysEx.RecallCurrentSettings()`, the same read
   the looper sends on connect) and parses the reply with the looper's own `CodeSysEx`/`CodePreset` (linked source
   files). It sends nothing else to the amp;
3. footswitch: prints what arrives while the owner presses the buttons (each press toggles an effect on the amp, so
   each button is pressed twice);
4. an 8-second recording from the CODE through one duplex stream (output silent), trying buffers of 128, 256, then
   system-chosen frames; reports levels, buffer sizes, the longest gap between callbacks, over/underflows, and saves
   `probe-recording.wav`;
5. after an Enter, plays that recording back through the amp, then asks whether it was heard.

It is interactive (Enter, y/n), so the owner runs it in Terminal:

```
dotnet run -c Release --project tools/mac-probe -- "$PWD"
```

macOS asks the terminal app for microphone access the first time; without it the input is silent. A prebuilt copy
for both Mac kinds (self-contained, with `start.sh` that removes the quarantine mark and signs ad hoc) can be made
with `dotnet publish -c Release -r osx-arm64 --self-contained` (and `osx-x64`).

Checked so far: builds with no warnings (also with `-p:EnforceCodeStyleInBuild=true`); on Windows it ran end to end
against a silent virtual device (PortAudio MME, 128-frame buffer, 8 s with no over/underflows, WAV written, playback
path run); on a Mac with the CODE, see below.

## Step 1 results

16 December 2026: MacBook Pro with Apple M1, macOS 27.2.1, .NET 9.0.5 (arm64), the CODE 50 on USB with the CODE
footswitch; the owner ran the probe (version 1, then 2) from a terminal.

- **Audio.** CoreAudio shows the amp as `CODE`: 1 input channel, 2 output channels, 48 kHz by default. One duplex
  stream on it with a 128-frame buffer (2.7 ms): 8 s recorded with no over/underflows, longest gap between callbacks
  8.2 ms, PortAudio's stream latency 11.1 ms in / 12.8 ms out (the system's figures, not a measured round trip). The
  recording played back through the amp with no underflows, and the owner heard it. The terminal already had
  microphone access: the first run recorded signal.
- **The amp's Bluetooth audio.** With the CODE paired to the Mac over Bluetooth, CoreAudio also lists `CODE` plus a
  serial number: output only, 44.1 kHz, ~128 ms output latency. It matches `\bCODE\b` and came before the USB device,
  so probe version 1 recorded from USB and played through Bluetooth (stream latency 358 ms in / 132 ms out, longest
  gap 14.7 ms). Version 2 takes a matching device with both input and output and picked the USB `CODE` for both. The
  macOS back end must choose the same way and not offer the Bluetooth device as the amp's output.
- **MIDI.** CoreMIDI (through DryWetMIDI) shows one port `CODE` each way. The recall request was answered in about
  0.44 s with 75 bytes, which the looper's `CodeSysEx` parsed (the preset number and name were right). Nothing else
  was sent to the amp.
- **Footswitch** (SWITCH mode): buttons 1–3 send CC 75, 85 and 103 on channel 1, as on Windows, so the looper's
  standard footswitch scheme works unchanged. Button 4 sends nothing over USB, as on Windows.

Not checked yet: the real round-trip latency (it needs a sound through the amp, as the looper's calibration does),
runs longer than 8 s, 44.1 kHz, the prebuilt self-contained copy with `start.sh`, Intel Macs.

## Step 2 results

16 December 2026, on the same Mac.

**Windows, unchanged in behaviour.** `WasapiDuplex.cs`, `AudioDevices.cs`, `NativeAudio.cs` and `MidiPorts.cs` moved
with `git mv`. The only edits: `AudioOptions`, `AudioStats` and `AudioDeviceInfo` moved to Core as they were;
`WasapiDuplex` implements `IAudioDuplex`, `MidiInputPort` / `MidiOutputPort` implement `IMidiInput` / `IMidiOutput`;
`MidiDevices.Find` calls the same code in Core (`MidiNames.Find`); `CodeAmp` gets the ports in its constructor
(`new CodeAmp(new WindowsMidiPorts())` in `LooperHost` and `CodeProbe`) and `FindDevice` is no longer static. The
whole solution builds on the Mac with `-p:EnableWindowsTargeting=true -p:EnforceCodeStyleInBuild=true`, no warnings.
**Checked on Windows** (16 December 2026, Windows 11, the CODE 50 on USB with the footswitch):

- `dotnet build CodeLooper.sln -p:EnforceCodeStyleInBuild=true`: no errors, no warnings. `dotnet test`: 213 of 213
  passed (Debug, 1 min 58 s).
- The silent snapshots (`--snapshot --demo --tuner`) match those of the 1.1 release: 0.01–0.04 % of the pixels
  differ, all in the latency figures of the status line and the play heads of the loop rings.
- `CodeProbe devices` lists MIDI `CODE` in and out and the WASAPI devices `Cyfrowy interfejs audio (CODE)` (1 channel)
  and `Głośniki (CODE)` (2 channels), 48 kHz. `CodeProbe status` read the live settings through `WindowsMidiPorts`
  (only the read request was sent).
- The app (Release) opened the CODE for recording and playback (48 kHz, shared mode, 20 ms buffer) and read the live
  settings and all 100 presets. The owner then tried it with the amp and found nothing different from 1.1. The logs
  show two tracks recorded and looped, the footswitch (CC 75 record/play, CC 103 next track), the amp switched to
  each track's preset, stop all and play all; no errors. Each track change reads the live settings twice, about
  70 ms apart, exactly as in a 1.1 session.

**The Mac driver** (`PortAudioDuplex`): one PortAudio duplex stream, float samples; the stream's callback runs on
CoreAudio's real-time I/O thread and calls `LooperEngine.Process` directly. The input is made mono (the chosen
channel or the mix), the engine's stereo goes to the first two outputs (or their mix on a mono device). The buffer is
`AudioOptions.BufferMs` in frames (32 to 8,192). Latencies come from the callback's timestamps (when the first input
sample was captured, when the first output sample will be heard), with PortAudio's stream figures as a fallback, and
reach the engine by the same rules as with WASAPI. Device ids on the Mac are device names; `MacAudioDevices.Choose`
prefers the CODE with both input and output and keeps playback on the recording device (the Bluetooth lesson of step
1). Nothing may be thrown back into CoreAudio: an error stops the stream and is reported on another thread.

**Mac MIDI** (`MacMidiPorts`): DryWetMIDI events become the same `MidiMessage` values as `MidiMessage.FromShort` gives on
Windows (a Note On with velocity 0 is a Note Off; clock and active sensing are left out); SysEx is the whole message
F0 to F7 for the looper, and the bytes after F0 for DryWetMIDI.

**Tests.** All 213 pass on the Mac in Release (204 before, 9 new in `MacBackEndTests`: device choice with the Bluetooth
output listed first, MIDI translation both ways, SysEx framing with a recorded CODE reply). In Debug, with all tests
running in parallel, `LoopFinderSpeedTests` (80 s take) took 918 ms on this M1 against its 600 ms limit, the same
before the split; alone in Release it takes 209 ms.

**Silent check with the amp** (`tools/mac-looper-check`: the Mac back end with the real `LooperEngine` and `CodeAmp`,
master gain 0, the amp only read):

```
dotnet run -c Release --project tools/mac-looper-check -- [seconds] [--buffer-ms 20]
```

- CoreMIDI: connected to `CODE`, read the live settings and all 100 presets.
- CoreAudio: `CODE` for recording and playback, 48 kHz. Engine latencies with a 20 ms buffer (960 frames):
  25.9 ms in / 41.8 ms out (PortAudio's stream figures 23.1 / 42.1); with 3 ms (144 frames): 11.4 / 17.4 ms
  (12.1 / 14.1). 12 s each, no over/underflows, CPU about 1 %.
- Track 1 recorded a 4.006 s loop and played it; the looper's output was zeros throughout.

**Open for later steps:** managed code on the real-time thread (a garbage collection pause longer than the buffer
would be a dropout; the Mac's default buffer is for the owner to choose); what happens when the CODE is unplugged
while running (not tried); PortAudio reads the device list once per `Pa_Initialize`; no sound through the amp yet
(calibration, hearing a loop): that needs the owner.

## Setting up the Mac

- .NET 9 SDK: the installer from dotnet.microsoft.com, or `brew install --cask dotnet-sdk`.
- git comes with the Xcode command line tools (`xcode-select --install`).
- The CODE on USB, the footswitch in SWITCH mode, other audio apps (GarageBand, Logic) closed.
- If the CODE is paired with the Mac over Bluetooth, a second `CODE …` output appears; the probe picks the USB one.
