# Porting CODE Looper to macOS

Status: **step 1 of the plan below.** Nothing of the app runs on macOS yet; the read-only check in
`tools/mac-probe` is ready but has not been run on a Mac or with the amp yet.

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
   some see it as a USB audio interface and record, others see it but get no sound.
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
   (override with the environment variable `CODE_LOOPER_DEVICE`, a regular expression);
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

Checked so far: builds with no warnings; on Windows it ran end to end against a silent virtual device
(PortAudio MME, 128-frame buffer, 8 s with no over/underflows, WAV written, playback path run). Not yet run on a Mac,
and not yet with the CODE (it was not plugged into the Windows PC at the time).

## Setting up the Mac

- .NET 9 SDK: the installer from dotnet.microsoft.com, or `brew install --cask dotnet-sdk`.
- git comes with the Xcode command line tools (`xcode-select --install`).
- The CODE on USB, the footswitch in SWITCH mode, other audio apps (GarageBand, Logic) closed.
