# Porting CODE Looper to macOS

Status: **step 1 of the plan below is done** (16 December 2026): the CODE works with a Mac over one USB cable, see
[Step 1 results](#step-1-results). Nothing of the app runs on macOS yet. Next is step 2; its details are not yet
agreed with the owner.

## Goal

CODE Looper on macOS with the same features as on Windows: one USB cable to the CODE, loops played through the amp,
the CODE footswitch, presets per track, the preset editor, the tuner. The Windows release 1.1 stays as it is until
the new version passes the same checks and the owner has tried it with the amp.

## What is tied to Windows

The looper itself is portable: `src/CodeLooper.Core` holds ~6,500 portable lines (Looper, Analysis, Marshall protocol,
Session, Settings, Localization) that use no Windows API. What is not:

| Part | Where | macOS replacement |
|---|---|---|
| Audio in/out (WASAPI, shared or exclusive, event-driven threads) | `Core/Audio/WasapiDuplex.cs`, `AudioDevices.cs`, `NativeAudio.cs` (MMCSS via avrt.dll, QPC clock), `InputConverter.cs` | CoreAudio: PortAudio (see below) or direct AUHAL P/Invoke |
| MIDI ports (winmm via NAudio.Midi) | `Core/Midi/MidiPorts.cs` | CoreMIDI: DryWetMIDI, or direct P/Invoke |
| WAV files | `NAudio.Wave` in `Session/SessionStore.cs`, `PerformanceRecorder.cs`, `App/Services/SmartLoop.cs` | NAudio.Core's WAV reader/writer is portable; or a small own writer |
| UI (WPF) | `App/*.xaml` (~2,100 lines with code-behind), `Themes/Dark.xaml`, `Controls/*` (custom-drawn rings, tuner needle and strobe), `Diagnostics/*` (snapshots, guide pictures) | Avalonia 11 (XAML + the same MVVM; builds for macOS from any OS) |
| WPF types in view models | `System.Windows`, `Media`, `Threading`, `Data` in 5 view models; `Microsoft.Win32` file dialogs in `MainViewModel`, `PresetEditorWindow` | Avalonia dispatcher, brushes, storage provider |

All projects target `net9.0-windows` today; Core references NAudio.Wasapi.

## Proposed approach (not yet agreed with the owner in detail)

1. **Check the amp on a Mac first** with `tools/mac-probe` (below). Forum reports about the CODE on macOS are mixed:
   some see it as a USB audio interface and record, others see it but get no sound. Done: it works, see
   [Step 1 results](#step-1-results).
2. Split Core into a portable `net9.0` library plus platform back ends behind small interfaces (audio duplex, MIDI
   ports, device lists, real-time thread priority). Windows keeps WASAPI/NAudio unchanged.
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

## Setting up the Mac

- .NET 9 SDK: the installer from dotnet.microsoft.com, or `brew install --cask dotnet-sdk`.
- git comes with the Xcode command line tools (`xcode-select --install`).
- The CODE on USB, the footswitch in SWITCH mode, other audio apps (GarageBand, Logic) closed.
- If the CODE is paired with the Mac over Bluetooth, a second `CODE …` output appears; the probe picks the USB one.
