# Porting CODE Looper to macOS

Status (20 December 2026): **step 1 is done**: the CODE works with a Mac over one USB cable, see
[Step 1 results](#step-1-results). **Step 2 is done**: Core is a portable `net9.0` library, the Windows audio and
MIDI moved unchanged into their own project, and a Mac back end ran the real looper with the amp, silently; see
[Step 2 results](#step-2-results). On Windows the owner's check found the app unchanged from 1.1. **Step 3, the
Avalonia UI, is built** (its plan: [Step 3 plan](#step-3-plan-the-avalonia-ui)): parts 1 to 7, the main window,
settings and calibration, the tabs and the tuner, the preset editor, the developer runs, and the screen, sleep and
one copy; see [Step 3 progress](#step-3-progress). The owner played on it on the Mac with the CODE and the
footswitch from 16 to 18 December 2026 (the journal shows about a hundred takes and stops, next track, clear, undo,
play all, 20 smart loops, the timing analysis, autosave and a performance recording), and the tuner was fixed on
a real guitar ([The tuner on a real guitar](#the-tuner-on-a-real-guitar)). On Windows the WPF app on the shared
host and the Avalonia app both ran with the amp (20 December 2026, [Step 3 on Windows](#step-3-on-windows)). What
is still to try with the amp is under "Not checked yet" in each part; part 7 is not confirmed with the amp yet.
The WPF app stays the Windows release until the switch to the Avalonia UI (1.1.1, from `main`, 20 December 2026).
**Step 4, the app bundle, is built** (`tools/mac-app/make-app.sh`, 20 December 2026; [Step 4: the app
bundle](#step-4-the-app-bundle)), and **2.0.0-preview.1 for the Mac is released** (20 December 2026, the owner's
decision, before a run of the `.app` with the CODE). How releases are made: [releasing.md](releasing.md).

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
| UI (WPF) | `App/*.xaml` (~2,100 lines with code-behind), `Themes/Dark.xaml`, `Controls/*` (custom-drawn rings, tuner needle and strobe), `Diagnostics/*` (snapshots, guide pictures) | Avalonia 12 (XAML + the same MVVM; builds for macOS from any OS) |
| WPF types in view models | `System.Windows`, `Media`, `Threading`, `Data` in 5 view models; `Microsoft.Win32` file dialogs in `MainViewModel`, `PresetEditorWindow` | Avalonia dispatcher, brushes, storage provider |

Before step 2 all projects targeted `net9.0-windows`, and Core referenced NAudio.Wasapi.

## Project layout (after step 2, with step 3 part 1)

| Project | Target | What |
|---|---|---|
| `src/CodeLooper.Core` | `net9.0` | the looper, analysis, CODE protocol, session, settings, texts; the driver interfaces `IAudioDuplex` (`Audio/AudioDuplex.cs`) and `IMidiPorts` / `IMidiInput` / `IMidiOutput` (`Midi/MidiPortTypes.cs`); NAudio.Core only, for WAV files and sample formats |
| `src/CodeLooper.Platform.Windows` | `net9.0-windows` | `WasapiDuplex`, `AudioDevices`, MMCSS and QPC (`NativeAudio.cs`), WinMM MIDI (`MidiPorts.cs`, plus `WindowsMidiPorts`) through NAudio.Wasapi / NAudio.Midi |
| `src/CodeLooper.Platform.Mac` | `net9.0` | `PortAudioDuplex`, `MacAudioDevices`, `MacMidiPorts` through libportaudio and DryWetMIDI |
| `src/CodeLooper.Host` | `net9.0` | (step 3) `LooperHost`, `SmartLoop`, `TakeWatcher`, `PresetBackup`, namespace `CodeLooper.Services`; the devices come from an `IPlatform` (`Core/Platform.cs`): `WindowsPlatform` in Platform.Windows, `MacPlatform` in Platform.Mac |
| `src/CodeLooper.App` | `net9.0-windows` (WPF) | the Windows app, on `CodeLooper.Host` with `WindowsPlatform` |
| `src/CodeLooper.Desktop` | `net9.0` (`net9.0-windows` when built on Windows) | (step 3) the Avalonia app, on `CodeLooper.Host` with the platform it is built for |
| `tests/CodeLooper.Tests` | `net9.0` | runs on both systems; `MacBackEndTests` covers the Mac parts that need no device |
| `tests/CodeLooper.Desktop.Tests` | `net9.0` (as Desktop) | (step 3) the Avalonia window without a screen (Avalonia.Headless, drawn by Skia) on fake devices; xunit v3, which Avalonia.Headless.XUnit needs |
| `tools/CodeProbe` | `net9.0-windows` | the Windows diagnostics |
| `tools/mac-probe` | `net9.0` | the step 1 check, standalone (links a few Core files) |
| `tools/mac-looper-check` | `net9.0` | a silent check of the looper with the amp on a Mac (below) |

`LooperEngine.IsWritingAudio` and `IsPlaybackSilent` stay internal; Core lets the two platform assemblies see them.
Both platform projects are in `CodeLooper.sln`; on a Mac the Windows ones build with
`-p:EnableWindowsTargeting=true` (they cannot run there).

## Approach (steps 1 to 3 agreed with the owner, 1 and 2 done; 4 not yet agreed in detail)

1. **Check the amp on a Mac first** with `tools/mac-probe` (below). Forum reports about the CODE on macOS are mixed:
   some see it as a USB audio interface and record, others see it but get no sound. Done: it works, see
   [Step 1 results](#step-1-results).
2. Split Core into a portable `net9.0` library plus platform back ends behind small interfaces (audio duplex, MIDI
   ports, device lists, real-time thread priority). Windows keeps WASAPI/NAudio unchanged. Done on the Mac, see
   [Step 2 results](#step-2-results); the device lists stay per platform for now (the WPF settings window uses the
   Windows one), and CoreAudio's I/O thread is already real-time, so the Mac needs no MMCSS counterpart.
3. One Avalonia UI for both systems (otherwise every feature is built twice). Windows switches to it only after it
   passes the existing snapshot/layout checks and the owner's test; until then the WPF app stays the Windows release.
   Agreed in detail: see [Step 3 plan](#step-3-plan-the-avalonia-ui).
4. macOS app bundle: `Info.plist` with `NSMicrophoneUsageDescription` (needed for any audio input, also USB),
   ad-hoc signing (Apple Silicon runs only signed code). Without a paid Apple Developer ID, users allow the first
   start in System Settings → Privacy & Security; notarization would need one. Built: see
   [Step 4: the app bundle](#step-4-the-app-bundle).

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
(calibration, hearing a loop): that needs the owner. The owner's decisions on these are in the
[Step 3 plan](#step-3-plan-the-avalonia-ui).

## Step 3 plan: the Avalonia UI

Agreed with the owner on 16 December 2026. Avalonia 12 (12.2.2 is the current release); the WPF app is about
8,000 lines: 4 windows, 5 custom-drawn controls, the dark theme, 5 view models, the snapshot and guide-picture runs.

**Projects.** One UI for Windows and the Mac from the start; the Mac runs it first, Windows keeps the WPF app until
the switch.

| Project | Target | What |
|---|---|---|
| `src/CodeLooper.Host` (new) | `net9.0` | `LooperHost`, `SmartLoop`, `TakeWatcher`, `PresetBackup`, moved from the WPF app; the audio stream, device lists and MIDI ports come from a small platform interface |
| `src/CodeLooper.Desktop` (new) | `net9.0`, Avalonia | the windows, the custom-drawn controls, the theme and the view models; builds for macOS and Windows |
| `src/CodeLooper.App` | `net9.0-windows`, WPF | the Windows release until the switch, moved onto `CodeLooper.Host` |

Moving the host is the only change step 3 makes to the WPF app, and a mechanical one like step 2 (`LooperHost` gets
its `IAudioDuplex` from the platform instead of creating `WasapiDuplex`); the Windows check of step 2 is repeated
after it.

**View models.** The WPF ones are frozen (bug fixes only). `Desktop` gets copies that do not depend on any UI
framework: a state ("recording", "playing", "overdub", "dimmed") instead of a brush, the theme picks the colour; a
small UI-thread and timer interface instead of `Dispatcher`; one dialog service for messages, questions, opening and
saving files and showing a folder (Finder on the Mac; dialogs of our own, in the dark theme); plain `bool` instead
of `Visibility`. The two copies live only until the switch: then the WPF project is deleted. (The alternative,
reworking the shared view models and plugging them into WPF too, was turned down: every change would also have to
be checked in WPF, which is deleted anyway.)

**Custom-drawn controls** (`LoopRing`, `TunerMeter`, `Knob`, `TimingPlot`, `BeatIndicator`): Avalonia draws almost
the same way (`Render(DrawingContext)`, `Pen`, `StreamGeometry`, `FormattedText`), so they move one to one:
`DependencyProperty` becomes a `StyledProperty` that re-renders, the per-frame updates of the tuner and the play
heads (`CompositionTarget.Rendering`) use Avalonia's `RequestAnimationFrame`. The drawing maths is not changed; each
control is compared with the WPF one in a snapshot of the same state.

**Order.** Each part ends with the owner's check and a commit on their word.

1. Skeleton: the app starts on the Mac; the theme (`Dark.xaml` into Avalonia styles, which have no triggers); the
   `{l:T …}` texts; the shared `Host`, with the Windows check repeated; the snapshot runs.
2. Main window, core: tracks with rings, transport, amp panel, status line, keys (Cmd instead of Ctrl on the Mac,
   the app menu). Then the looper can be played on the Mac; the first try with sound through the amp is with the
   owner.
3. Settings and calibration: devices from `MacAudioDevices`, the buffer; there is no exclusive mode on the Mac.
   Calibration sends clicks through the amp: only with the owner.
4. Main window, tabs: footswitch and MIDI with button assignments, timing, MIDI monitor, audio, log, keys, tuner.
5. Preset editor, last: the only path that writes to the amp. The Store logic (backup of all 100 slots, read-back)
   moves as it is; only the owner presses Store.
6. Developer runs: `--snapshot`, `--snapshot-editor`, `--guide`.

**Checks.** The 213 tests stay; the UI-free view models can be tested too. Avalonia.Headless opens the windows with
the demo data (`DemoData`) inside `dotnet test`, on both systems, and runs the `LayoutChecks` checks in all 11
languages: no clipped text, the transport row does not jump, elements found by `AutomationId`. The `--snapshot …`
flags stay; the new UI is compared by pixels, with a tolerance, with reference pictures of its own. It cannot match
WPF 1.1 pixel for pixel (text is drawn differently): side-by-side pictures are for the owner's eye. With the amp the
owner checks each window; sound through the amp only on their yes.

**The Windows switch.** 1.1 is tagged `v1.1.0`; a Windows fix needed before the switch goes on a branch from that
tag, untouched by step 3. (Changed by the owner on 20 December 2026: steps 1 to 3 were merged into `main`, and
1.1.1, the WPF app with the tuner fix, is released from `main`, on the shared host the owner had tried with the amp
on Windows. The Mac gets a "2.0 preview" after step 4.) Until the switch the new UI builds for Windows beside WPF as a trial build, on the same
WASAPI back end as 1.1. Windows switches when all 1.1 features are there, the layout checks pass in 11 languages,
1.1's settings file is read unchanged from the same folder, exclusive mode works, latencies and dropouts are no
worse, and the owner has tried it with the amp on Windows. The first release for both systems is 2.0; the WPF
project is deleted after it.

**Mac details.** The settings go to `~/Library/Application Support/CodeLooper` (where .NET puts `ApplicationData`
on macOS). Segoe UI and Cascadia Mono are not on the Mac: the system font there, and Cascadia Mono (SIL Open Font
License) bundled with the app.

**The step 2 open points, decided by the owner:**

- Default buffer on the Mac: 20 ms, as on Windows; smaller buffers in the settings. Final after a long run.
- The CODE unplugged while running: as on Windows. Watch that the stream keeps calling back; when it stops, show the
  error and wait for the player's restart. No automatic reconnect for now. To test it the owner pulls the cable
  during a silent run (safe for the amp). Done in the driver (`CallbackWatch`, see
  [GC pauses](#garbage-collection-pauses-on-the-audio-thread)); not tried with the cable yet.
- Garbage collection pauses on the real-time thread: measure first (30 minutes silent with memory pressure at 20,
  10 and 3 ms, counting dropouts), decide after the figures. See [GC pauses](#garbage-collection-pauses-on-the-audio-thread).

## Step 3 progress

**Part 1, the skeleton** (16 December 2026). The owner ran it on the Mac with the CODE: the window as described
below, the status of the audio and the amp, the language list switches the texts and the next start keeps the
choice; the journal shows the CODE opened for recording and playback (48 kHz, 20 ms) and no errors. Checked on
Windows on 20 December 2026: see [Step 3 on Windows](#step-3-on-windows).

- **The shared host.** `LooperHost` and its helpers moved unchanged from the WPF app into `src/CodeLooper.Host`
  (namespace `CodeLooper.Services`). The only differences: the host takes an `IPlatform` and asks it for the audio
  stream (`OpenAudio`, on Windows `new WasapiDuplex(options)` as before) and the MIDI ports (on Windows
  `WindowsMidiPorts`, as before, also for the extra MIDI input); `LooperHost.Audio` is an `IAudioDuplex`. In the WPF
  app only the `using` lines changed and `new LooperHost(new WindowsPlatform(), sandbox)`. To check on Windows: the
  same as for step 2 (build, tests, snapshots, a try with the amp).
- **The Avalonia app** (`src/CodeLooper.Desktop`, Avalonia 12.2.2 with its Fluent theme set to the WPF colours):
  so far the header of the main window: the title, the language list (texts in all 11 languages through
  `{l:T key}`, as in WPF) and the status of the audio and the amp, with the same texts and logic as the WPF window
  (`ViewModels/MainViewModel.cs` is the UI-free copy, growing part by part; `StatusLevel` instead of brushes,
  `IUiThread` instead of the dispatcher, the theme's `StateBrushes` pick the colours). The theme
  (`Themes/Palette.axaml`, `Themes/Dark.axaml`) has the window, texts, cards, buttons, combo boxes and tooltips;
  WPF's keyed styles are classes there (`Classes="Muted"`). The other controls follow with the windows that use them.
  Run on the Mac: `dotnet run --project src/CodeLooper.Desktop`. Like the WPF app it opens the CODE for audio and
  reads the amp; the footswitch already works through the host (a recorded loop plays through the amp), but there
  is nothing else on the window yet.
- **Pictures** (`Diagnostics/Snapshots.cs`): `dotnet run --project src/CodeLooper.Desktop -- --snapshot shots/en.png
  [--lang en] [--scale 2]`, a silent sandbox run as in WPF (system default devices, the amp left alone, nothing
  saved). It draws with Skia without a screen (Avalonia.Headless), so it also works where no window can be opened:
  Claude's shell on the Mac cannot reach the screen (Avalonia stops with "not able to start the RenderTimer",
  -6661).
- **Tests** (`tests/CodeLooper.Desktop.Tests`, 14): the status of fake devices (and amber after a dropout), the
  texts following a language change (`{l:T}` bindings and the view model's texts), the header fitting in all 11
  languages (no text cut, the status clear of the language list), pictures on the theme's background at the asked
  scale.
- **Avalonia's build statistics.** Avalonia's build task sends statistics about each build (project name, versions,
  settings) to AvaloniaUI. `Directory.Build.targets` replaces that target with an empty one, so building CODE Looper
  sends nothing; checked with `dotnet msbuild -pp` (our empty target comes after the package's).
- **Fonts.** The monospaced texts use Cascadia Mono where it is installed, else Menlo (always on a Mac). Bundling
  Cascadia Mono (SIL Open Font License, from Microsoft's GitHub releases) needs the owner's go-ahead to download it.
- A pitfall: inside `CodeLooper.*` namespaces the Core namespace `CodeLooper.Control` hides Avalonia's `Control`
  type; write `Avalonia.Controls.Control`.

**Part 2, the main window's core** (16 December 2026, built and tested without the amp; the owner played on it on
the Mac with the CODE from 16 to 18 December).

- **What is there:** the whole main window of WPF 1.1 except what later parts bring. The header (input and output
  meters, input gain and loop volume, the status, Open, Save, Export WAV, the language list); the tracks (ring,
  state and length, Rec/Play, DUB, stop, undo, redo, clear, level, volume, pan, feedback, M/S/REV/SYNC, the track's
  CODE preset with ⤓); the CODE panel (preset number, name, amp and cabinet, the preset list with ◀ ▶, the knobs as
  bars, the effects on and off, delay in loop tempo, track presets); the whole transport; the offer to restore the
  last loops and the looper's notices. Still missing then: the Calibrate, Settings and Preset editor buttons with
  their windows (parts 3 and 5), the tabs at the bottom and the tuner (part 4).
- **View models:** `MainViewModel`, `TrackViewModel`, `PracticeViewModel` and `TextOption` are now whole copies of
  the WPF ones, without WPF: colours are a `Tone` that the theme turns into a brush, and dialogs go through
  `IDialogs` (`ViewModels/Ui.cs`: a message, a yes/no question, save or open a file, show a folder). On the screen
  `Views/AvaloniaDialogs.cs`: messages and questions in a small window of the app's own (new texts `common.ok`,
  `common.yes`, `common.no` in all 11 languages), the file dialogs and Finder from the system.
- **Keys** as in the WPF window (`MainWindow.axaml.cs`): digits select a track, Shift+digit records it, Space,
  O, S, Shift+S, Z, Y, Delete, Shift+Delete, Enter, R, C, M, P, the arrows, Tab, Page Up/Down. On the Mac Cmd stands
  for Ctrl: Cmd+S saves, Cmd+O opens. A held key acts once (Avalonia does not mark repeats: the window remembers
  which keys are down). Enter or Escape in the tempo box takes the text and gives the keys back to the looper; a
  list that is open keeps its keys. T and E come with the tuner and the editor. The Mac's menu bar has a File menu
  (Open, Save, Export WAV); Quit is in the app menu.
- **A click on a track card** selects the track, as in WPF; a click on one of its buttons or sliders is theirs only.
- **On purpose different from WPF 1.1** (layout only):
  - The captions IN, OUT, GAIN, LOOPS take the width of the longest word. WPF cuts them at a fixed width in five
    languages ("ENTRAD", "GANANCI" in the Spanish guide picture; also French, Portuguese, Polish, Russian).
  - Avalonia cuts a text at its line, WPF does not: the accent of a capital (METRÓNOMO, ACTUACIÓN) was lost. The
    theme switches that off for all texts.
  - Kept as WPF shows it: the texts of Rec/Play and of the transport buttons are white. The WPF window asks for the
    state's colour there, but its text style overrides it; colouring them is a one-line change if the owner wants it.
- **Pictures:** `--snapshot` now also takes `--demo` (three silent loops; with `--demo-wait` / `--demo-bars` track 4
  records), `--amp` (the CODE panel with made-up presets), `--offer` (the restore offer) and `--relang de` (a live
  language switch, second picture, the track presets compared), and writes a report next to the picture with the
  transport's rows (2, also while the performance recording shows "1:02:03"). `DemoData` is a copy of the WPF one.
- **Tests** (`tests/CodeLooper.Desktop.Tests`, 36; the fake audio now runs the real engine on silence when a test
  asks): track states and rings; a click on a card; the keys (selection, Shift+digit, Space through REC → OVERDUB →
  PLAY, stop, clear, a held key, Cmd+S and Cmd+O, the tempo box); Clear all asks only when there is a loop; the
  message window's buttons; the CODE panel; a language switch keeps the track presets; and in all 11 languages the
  whole window with loops, the CODE panel and the offer: no text cut or rising out of its line, nothing out of its
  card, the transport in two rows also with the hour-long performance text.
- **Not checked yet:** showing a folder in Finder, and the menu bar. The Mac's save panel was used from the preset
  editor (part 5).

**Part 3, settings and calibration** (16 December 2026, built and tested without the amp).

- **Settings** (`Views/SettingsWindow.axaml`, `ViewModels/SettingsViewModel.cs`), from the header and the Audio tab,
  as in WPF 1.1: language; input and output device, buffer (3 to 50 ms), input channel, latency correction,
  software monitoring; tracks, loop length, undo levels, the three switches; the CODE's MIDI port and channel,
  footswitch latency, the extra controller. Apply restarts only what changed (the audio for devices, buffer,
  channel and the looper's sizes, which delete the loops after a question; the CODE's MIDI; the extra controller).
  The logic moved from the WPF window's code into a view model, so the tests can drive it.
- **Device lists** come from the platform now (`IPlatform.CaptureDevices`, `RenderDevices`, `HasExclusiveMode`;
  the Mac's from `MacAudioDevices`, Windows' from `AudioDevices`), as the step 3 plan says; the WPF app does not
  use them. On the Mac the WASAPI row is not shown and the note under the audio is about the buffer (new text
  `settings.bufferNote`, 11 languages). Two things differ from WPF on purpose:
  - A device the player did not touch is not written to the settings. WPF writes the device it found, so opening
    the settings once without the CODE plugged in would keep the Mac on its microphone afterwards.
  - The device shown at first is the saved one, else the one the audio runs on (WPF: the saved one, else one named
    CODE), so the list shows what plays.
- **Calibration** (`Views/CalibrationWindow.axaml`, `ViewModels/CalibrationViewModel.cs`), as in WPF: 2 count-in
  clicks and 14 to hit, progress, hits found, the offset, Apply, Reset, Again; closing calls a run off. The intro
  says macOS where WPF says Windows (new text `cal.introMac`). Start plays clicks through the amp: only the owner
  presses it.
- **Dialogs over dialogs:** a question from the settings (fewer tracks delete the loops) opens over the settings
  window, not behind it.
- **Pictures:** `--dialogs` adds the settings and the calibration after a made-up run (14 hits, +6.4 ms); nothing
  is applied and no click is played.
- **Tests** (21 more, 88 in all; the fake platform has two made-up devices each way and can loop its output back
  into its input): Cancel changes nothing; a new buffer restarts the audio with it and leaves an untouched device
  unsaved; another input brings its channels; the WASAPI row only where the platform has it; fewer tracks ask, No
  keeps the loops and the window, Yes rebuilds 2 tracks; offset, footswitch latency and switches apply without a
  restart; the language; calibration with the output coming back 25 ms late finds 24 to 26 ms, all hits, Apply
  takes it and a second run finds about 0; it refuses while recording or with the audio off; silence gives no
  result; closing stops the clicks; both windows (the settings also with the WASAPI row) in 11 languages.
- **Found on the way:** with the Mac's lid closed the built-in microphone stops delivering. The stream opened and
  the stream watch of part 2 reported "the device no longer responds" a second later, as it should.
- **Not checked yet:** the real device lists with the CODE plugged in, and a calibration with the amp and a guitar
  (with the owner: it plays clicks through the amp).

**Part 4, the tabs and the tuner** (16 December 2026, built and tested without the amp; the tuner then used on the
Mac with a guitar).

- **The tabs at the bottom**, as in WPF 1.1, with the looper's notice on the right of the tab row:
  - *Footswitch & MIDI*: the button assignments (Delete or the Mac's delete key removes the selected one; the
    standard CODE scheme comes back with one button) and a new assignment: action, track, "put the CODE effect
    back", Assign, then a press on the footswitch. Cancel stops the waiting.
  - *Timing*: the takes with their spread, and the selected one in detail: summary, lines, legend and the plot of
    every note (`Controls/TimingPlot.cs`, moved one to one).
  - *MIDI monitor* with Clear, *Log*, and *Audio*: the stream's state and figures and **Restart audio**, the way
    back after a lost device (the stream watch of part 2 reports it). Calibrate and Settings come with part 3.
  - *Keys*: the key list, with the Mac's names: Cmd+Z, Cmd+Y, delete, Shift+delete (`Views/KeyNames.cs`). The line
    for E is left out until the preset editor exists (part 5 adds it).
- **The tuner** over the tracks, as in WPF: the Tuner button in the header, T (not Cmd+T), a footswitch
  assignment; Escape or ✕ closes it. The note with its octave, string, pitch and cents; the meter with needle and
  strobe (`Controls/TunerMeter.cs`, moved one to one, driven by the window's frames); flat, sharp, in tune; the
  strings of the tuning with a tick once tuned; the tuning list, A4 from 410 to 470 Hz (a double click goes back to
  440) and C D E or Do Re Mi. `TunerViewModel` is a copy of the WPF one with a `Tone` (new: `Text`) for each colour.
  It only reads the input the looper keeps anyway; the loops play on, the amp is not touched.
- **Layout:** the track list of a new assignment widens to its text: at 150 pixels "Traccia selezionata" and
  "Выбранная дорожка" were cut (the tests found it).
- **Pictures:** `--timing` (made-up takes, a picture of the timing tab), `--tuner` (the tuner with a made-up
  reading in standard tuning, chromatic and seven strings), `--tab N` (a tab open in the main picture).
- **Tests** (31 more, 67 in all; the helpers moved to `TestWindow.cs`, and the fake audio can feed a made-up
  input): Restart audio after a lost device gives a running stream and the looper records again; removing an
  assignment with delete leaves the tracks alone, the standard scheme comes back; learning starts and is cancelled;
  the timing list, its detail and plot follow the selection; the MIDI monitor clears, the log shows; the keys tab
  names Cmd on the Mac; T, Escape, the button and Cmd+T for the tuner; a made-up A string 10 cents flat through the
  input reads as A2, string 5, about −10 ¢, flat, with the A string marked; the strings' marks; and in all 11
  languages every tab (with takes) and the tuner in three tunings: no text cut, nothing out of its card, the tab
  headers in one row.
- **Not checked yet:** a real footswitch learning an assignment, and a real lost device brought back with Restart
  audio (the cable test is with the owner; since part 7 the journal records the audio error and the restart). The
  tuner on a real guitar: see [The tuner on a real guitar](#the-tuner-on-a-real-guitar).

**Part 5, the preset editor** (17 December 2026, built and tested on a CODE in memory; not yet run with the amp).

- **The window** (`Views/PresetEditorWindow.axaml`, `ViewModels/PresetEditorViewModel.cs`), as in WPF 1.1: the
  amp's 100 slots or a file's presets on the left (Read all, Save all 100 to a file, Open a preset file), the name,
  Live on the amp, Undo changes, To file, To the amp; the chain (a click on a block shows its card, its light
  switches it); the gold amp panel and the four effect cards (4 columns from 1150 pixels, else 2), TAP; the status
  with a link to the backups. The knobs (`Controls/Knob.cs`) are moved one to one: drag up and down (Shift finer),
  wheel, arrows, Page Up/Down, Home/End, a double click for the middle. Opened with the Preset editor button under
  the CODE panel or E, one window at a time.
- **Writing to the amp is as in WPF, unchanged:** edits play live as Control Changes; the amp's memory is written
  only by the store panel's Store button: before the first store of a run all 100 slots go to a backup, before each
  store the slot itself, after it the slot is read back and compared. The code under it is the shared host's
  (`CodeAmp.StorePresetAsync`, `PresetBackup`); `PresetBackup` only takes a folder now, for the tests.
- **Differences from WPF, on purpose:**
  - Questions are the app's own async ones, without a title; files go through the system's dialogs (types from the
    WPF filters, `AvaloniaDialogs.Types`).
  - The check of the four panel controls after an edit runs as a delayed task, not a timer; a newer edit cancels it.
  - Two guards more: a type list that empties (index −1) sends nothing; Store does nothing while the panel is closed.
  - A knob never corrects a bound value, so a value that arrives before its range cannot be written back to the amp;
    only the control that is shown for a parameter (knob or choice list) is built.
  - Closing with unsaved changes asks only when the player closes the window itself.
  - Paths show the home folder as "~" (no user name in pictures); ▶ is drawn as text, not as the blue emoji.
  - Long button texts under the list take a second line (French and Polish did not fit in one).
- **Pictures:** `--editor` adds the editor with made-up presets, without an amp: `-editor.png` (1500×900, with a
  report of texts that do not fit), `-editor-small.png` (1180×720, Delay highlighted), `-editor-store.png` (the
  store panel open; nothing is stored).
- **Tests** (30 more, 121 in all) on `FakeCode`, a CODE in memory that answers recalls and keeps what is stored;
  backups go to a folder of the test. E and the button open one editor that only reads; a knob dragged, an effect
  switched and a reverb type chosen send one Control Change each and store nothing; another slot from the list sends
  a Program Change only (no control written back); a knob turned on the amp shows in the editor; Store writes once,
  only from the panel's button, after reading all 100 slots and the slot, then reads it back, and the backup holds
  the slot as it was; Cancel and Store with the panel closed write nothing; with a slot that does not answer the
  backup fails and nothing is written; a slot that reads back otherwise is reported; closing with changes asks; the
  backups link; the save panel's file names; the editor at two sizes and with the store panel in all 11 languages.
- **Found on the way:** the made-up amp's answers went into the player's real `midi-monitor.log`. A sandbox run
  (tests, pictures) now keeps out of it, as it already kept out of `looper.log`; a test checks the file is untouched.
  With the owner's amp, Save all 100 to a file made `CODE-2026-12-18.codebank.codebank`: the Mac's save panel knows
  .wav but not the looper's own extensions (an app run without a bundle declares no types) and adds them to a name
  that has them. On the Mac the name is now offered without them, and the chosen path gets its extension once.
- **Used on the Mac with the amp** (18 December 2026): all 100 presets saved to a file through the save panel
  (the doubled extension it showed is fixed above).
- **Not checked yet:** live edits on the amp, a store (only by the owner's hand), and opening a file on the Mac.

**Part 6, the developer runs** (18 December 2026). The WPF app's three runs, drawn without a screen
(Avalonia.Headless with Skia), so they also work over a remote shell; silent, the amp left alone, nothing saved:

- `--snapshot shots/en.png` with its flags, as before (`Diagnostics/Snapshots.cs`; `--editor` adds the editor).
- `--snapshot-editor shots/editor.png`: the preset editor alone, as in WPF: `editor.png` (1500×900, with a report of
  texts that do not fit), `editor-small.png` (1180×720, Delay picked), `editor-store.png` (the store panel open;
  nothing is stored). The editor gets no amp.
- `--guide shots/guide/en --lang en [--scale 1.5]` (`Diagnostics/GuidePictures.cs`): the guide's ten pictures with
  the WPF guide's numbered callouts (main, track, transport, amp, footswitch, timing, tuner, settings, calibration,
  editor) and `guide-pictures.txt`, which names any callout whose element is missing. The elements are found by the
  same `AutomationId`s as in WPF. The settings show the CODE as the only audio device and MIDI port, not the
  computer's own; the guide's platform opens no MIDI port at all, so a CODE that is plugged in is not touched. The
  pictures of `docs/images` stay the WPF ones until the Windows switch.
- Same as WPF on purpose: the editor's hint line sits under the frame of the effects (callout 8). Better than WPF:
  the Russian transport shows "4 доли" whole where WPF cuts it.
- Not ported: `--clicktest` (WPF's emulated clicks); the headless tests click through the real input instead.
- **Tests** (12 more, 133 in all): the guide in all 11 languages on the test's fake devices: every numbered part is
  found (9, 7, 12, 8, 3, 3, 7 and 9 callouts), all ten pictures are written, the dialogs and the editor close again;
  the guide's platform shows the CODE and refuses to open a MIDI port.
- **Still open from the plan's checks:** comparing the new UI by pixels with reference pictures of its own, with a
  tolerance. The text checks in 11 languages run; reference pictures would be per system (the Mac's and Windows'
  fonts differ) and need the owner's word on where they live.

**Part 7, the screen, sleep and a second copy** (18 December 2026; built and tested, not confirmed with the amp
yet).
The owner's choices: the screen stays on while the looper is open; after a sleep the audio comes back by itself with
the loops kept but stopped; a second copy does not start.

- **The screen** (`AppSettings.KeepScreenOn`, on, switch "Keep the screen on"): `IPlatform.KeepScreenOn` holds an
  IOKit assertion `PreventUserIdleDisplaySleep` on the Mac (`Platform.Mac/MacPower.cs`; `pmset -g assertions` lists
  it as "CODE Looper is open"), `SetThreadExecutionState` on Windows (taken and let go on the UI thread). The display
  and so the computer do not doze off; closing the lid still puts it to sleep. Let go when the switch is turned off
  and when the looper closes; not taken in the silent developer runs. Apple's header says nothing about the screen
  saver: whether one set in System Settings still starts is not checked yet.
- **Before sleep** (the Mac only): `IPlatform.OnWillSleep` listens to IOKit's system power notices on a thread of its
  own (`MacSleepNotice.cs`). On "will sleep" the looper posts StopAll and silences the metronome while the audio
  still runs, waits 100 ms for the audio thread, then lets the Mac go (always, even if something failed: else it
  would wait half a minute). A take being recorded ends there, as a stopped loop.
- **After sleep** (`AppSettings.RecoverAfterSleep`, on, switch "Bring the audio back after sleep";
  `ViewModels/MainViewModel.Power.cs`, `SleepWatch.cs`): four times a second the window's frames compare the
  platform's time asleep (`IPlatform.TimeAsleep`: `CLOCK_MONOTONIC_RAW − CLOCK_UPTIME_RAW` on the Mac,
  `GetTickCount64 − QueryUnbiasedInterruptTime` on Windows; setting the clock does not move it). Two seconds or
  more is a sleep: StopAll again (on Windows the first time), the metronome switched off, the log and the notice say
  how long it slept. Two seconds later the dead stream is closed and, once the devices it ran on are listed again,
  the audio is opened on them (the same engine: the loops stay); this repeats every two seconds until a stream has
  run for two seconds (the callback watch reports a dead one within a second), then "The audio is back", and the
  CODE's MIDI (the footswitch) and an extra MIDI input are connected again (reads only). After 30 seconds without
  the devices it gives up and asks for Restart audio; it never falls back to the Mac's own speakers (another rate
  would cost the loops). A lost device without a sleep still waits for Restart audio, as before. The switch off:
  the old behaviour.
- **One copy** (`App.axaml.cs`, `SingleInstance`): the named mutex `Local\CodeLooper.SingleInstance`, the WPF app's
  name. A second copy shows "CODE Looper is running already" (`app.alreadyRunning`) in a window of its own and ends
  when it closes. Checked on the Mac between two processes: the second is refused, and a copy killed with `kill -9`
  leaves the lock free. The developer runs are not counted.
- Texts in 11 languages: the two switches with hints, "slept", "back", "not back".
- **Tests** (16 more: 146 and 236 in all): the screen held, let go by the switch and on close, not in a silent run; the stop before
  sleep from another thread; after a sleep the loops stopped, the take ended, the same engine on a new stream,
  waiting while the devices are missing, a stream that dies again opened again, giving up after 30 s and Restart
  audio still working, the switch off changing nothing; naps under two seconds not counted; the lock between
  threads and after a thread that ended holding it; the second copy's window. On the real Mac: the assertion
  appears in `pmset` and goes, the time asleep does not grow while awake, the sleep notice starts and stops.
- **The journal** (20 December 2026; `looper.log`, so that a check can be read afterwards; English, like the
  journal's other diagnostic lines): `Screen: kept on while the looper is open.` or `let go`; on the Mac
  `Sleep: the computer goes to sleep; all loops and the metronome stopped.`, on Windows at the start `Sleep: the
  system does not say before it sleeps; …`; then `Sleep: the computer slept 1500 s; … the audio comes back on
  “CODE” → “CODE”.`, each try (`Sleep: try 1, … is not listed yet.` or `… the audio opened; it must run two
  seconds.`, after the usual `Audio:` line), `Sleep: the audio is back, 3.1 s after the wake, try 1.` or `… did not
  come back within 30 s (14 tries) …`, and whether the CODE's MIDI connected again. An audio error (a lost device)
  and `Restart audio (the player).` are written too, in both apps' journal for the error. With the switch off the
  journal says so. A second copy writes nothing: the first one holds the file. The power tests check these lines
  (one more test, 147 Desktop tests).
- **Not checked yet:** a real sleep with the CODE (close the lid while loops play, open it), the screen saver, a
  second copy started by hand, a sleep on Windows.

### Step 3 on Windows

20 December 2026, Windows 11, the CODE 50 on USB with the footswitch; the branch at `d8442aa` (part 7 and the test
fix below).

- `dotnet build CodeLooper.sln -p:EnforceCodeStyleInBuild=true`: no errors, no warnings. Tests: `CodeLooper.Tests`
  236 of 236, `CodeLooper.Desktop.Tests` 146 of 146. Two Desktop tests had assumed macOS and failed on Windows
  (`d8442aa` fixes the tests only): the calibration intro says Windows there, and the guide report's lines end with
  `\r\n` (`AppendLine`), which `$` in a multiline regex does not match.
- The WPF window's silent snapshots (`--snapshot --demo --tuner`) match the 1.1 release: 0.01–0.02 % of the pixels
  differ, all in the latency figures and the play heads. `CodeProbe status` reads the amp through `WindowsMidiPorts`.
- **The WPF app on the shared host**, with the amp (the owner's try, about 9 minutes): the CODE opened for recording
  and playback (48 kHz, shared mode, 20 ms), the live settings and all 100 presets read; two tracks recorded and
  looped, the smart loop (a 5.93 s phrase played twice), "loop what I played", undo and clear, stop all, the track
  presets switching the amp, live edits in the preset editor (nothing stored). No errors. The footswitch was not
  pressed in this run; it was in the Avalonia run, on the same host.
- **The Avalonia app on Windows** (the trial build, Release, after the WPF run): it read 1.1's settings file as it
  was (devices, buffer, language, and the fixed tempo and count-in the owner had just switched on in WPF). The CODE
  opened as in WPF (48 kHz, shared, 20 ms), all 100 presets read. The footswitch: CC 75 record and play, CC 85
  stop (a second press clears), CC 103 next track, each with the CODE effect put back (the live settings read
  again). The smart loop (5.78 s, twice), two tracks, a performance recording (24.2 s, no dropped frames, nothing
  clipped), a session saved through the system's dialog. No errors, nothing written to the amp. On closing, the
  settings file differed only in what the owner changed (the fixed tempo off, the last session's folder).
- The owner found nothing wrong in either app. Not in the journals (they do not record it): the tuner, the
  Avalonia preset editor, exclusive mode, Restart audio, the cable pulled, a sleep, a second copy. (Since then the
  journal records a sleep, an audio error and Restart audio: see part 7.)

### The tuner on a real guitar

The first live check (17 December 2026): all well, only the tuner "wobbles, hard to catch the note". The Mac port adds
nothing to it: the Avalonia meter and view model match WPF's, the window passes the input on unchanged (a test runs
a synthetic string through the looper's input and the window: steadier than the tuner fed directly), and the input
latency did not move once in 90 silent seconds. The cause was in the shared tuner, so Windows gets the fix too. The
owner recorded six open strings through preset 30 "DSL Clean" (amp CL DSL, the 1960X cabinet; the input silent, the
amp untouched); the recording showed what a guitar through the CODE does, and `tests/CodeLooper.Tests/
GuitarThroughTheCode.cs` now does the same synthetically (the tuning was done on it, the recording only checked it):

- **The low E read as D3 +200.** The cabinet leaves its fundamental 10 dB under its octave and it dies faster (30 dB
  under after three seconds), so the detector found E3. It now also measures the pitch an octave down when the sound
  repeats far more exactly there (`PitchReading.Below`), and the tuner takes it when the reading is the octave of the
  string ringing or of an open string, or leaps an octave without a pick. On the recording: 74 → 0 octave readings.
- **A hard pick glides.** The low E stays up to 30 cents sharp for a second or two, the other strings 3…10 cents. It
  was called in tune on the way through; now only once the pitch holds still (3 ¢/s over 0.3 s) and the needle is
  sure of it, 0.3 s after the pick at the earliest. A pick clears the tick at once.
- **The first reading of a note was junk** (7…10 cents off, from the pick): a new note now waits for a clear reading
  (or 0.2 s of agreeing ones) and starts from all of them weighed; the attack counts as ±6 cents at best.
- **A finger stopping the string** before the next pick sent the needle 15…30 cents sharp. A fast stop (the level
  halving within three readings) takes back the last four readings, and the held needle shows where it was; a slow
  one is caught by the readings that run sharp while the level falls 3 dB.
- **A bug found by the new tests:** the tuner looked back 0.3 s through its last 16 readings to tell a steady string;
  at the window's 60 readings a second that is 0.27 s, so in the app it never called a string in tune.

On the synthetic guitar (one string at a time, a string tuned up with fast and slow stops, across the strings, soft,
in tune): wrong notes 0 % (before up to 83 %), the needle within 4.2 ¢ of the pitch from 0.35 s after a pick (before
up to 19 ¢), a stop moves it ≤ 3.5 ¢ (before up to 31), no tick on a string more than 4 ¢ off (before up to 43 in a
run), at 30 and 60 readings a second. The guide (11 languages) now says that a hard pick leaves the string sharp for a moment.

### Garbage collection pauses on the audio thread

On the Mac the looper runs inside CoreAudio's I/O callback: while the .NET garbage collector has the threads stopped,
a callback that is in managed code, or enters it, waits. If the wait is longer than the time left before the
converter needs the buffer, CoreAudio skips a cycle: a dropout.

`tools/mac-looper-check` measures it (the real engine and amp, silent, as above):
`--gc-load MB/s` allocates on another thread (short-lived texts and lists at that rate; a long-lived graph of
200,000 objects of which `--gc-churn` per second are replaced, 200 by default; mid-sized buffers; now and then a
large array), and the driver reports per callback (`PortAudioDuplex.TakeCallbackTimes`) the longest gap between
callbacks, the longest callback, the longest wait between CoreAudio's call and the first managed line, the shortest
time left before the output is due, and **jumps in the output timestamps**. Every collector pause comes from the
runtime's own events.

Found while building it:

- **PortAudio's flags miss the dropouts on the Mac.** With heavy load the output time jumped by a whole buffer (a
  skipped cycle) while PortAudio raised no underflow flag. The timestamp jumps catch them; the driver should count
  them as dropouts in its `Stats` (not done yet: it changes what the status line shows on the Mac).
- **The first recording takes 8 ms on the audio thread** (the first callback after record starts, and the one that
  closes the loop): code compiled on first use. Harmless at 20 ms, a likely click at 3 ms; ReadyToRun or a warm-up
  at start would remove it.
- Heavy load (125 MB/s, a quarter of the long-lived graph replaced every second) gives pauses of 20–46 ms and
  dropouts even at 20 ms. App-like load (5–20 MB/s, 200 objects/s) gives pauses of 2–4 ms, rarely up to 13 ms.

**The long runs** (16 December 2026; 20 MB/s, 200 objects/s; the MacBook on battery). Each was cut short when the
lid was closed and the Mac went to sleep, so these are the minutes before that:

| Buffer | Minutes | Dropouts | Longest gap | Longest callback | Longest wait to enter | Least time left | Collector pauses |
|---|---|---|---|---|---|---|---|
| 20 ms | 18½ | 0 | 23.8 ms | 8.2 ms at record start, then ≤ 0.8 ms | 3.8 ms | 33.8 ms (38 ms after the first minute) | ~188 a minute; the longest of a minute 3.8–4.5 ms, once 9.4 ms |
| 10 ms | 11 | 0 | 13.6 ms | 4.4 ms at loop close, once 3.2 ms, else ≤ 0.2 ms | 3.6 ms | 17.6 ms | the longest of a minute 3.9–4.4 ms |
| 3 ms | not run yet | | | | | | |

So far: with an app-like load the collector holds the audio thread for about 4 ms, rarely up to 9 ms; at 20 and 10 ms
that fits easily in the 38 and 18 ms left before the output is due. At 3 ms only a few milliseconds are left, so
the 3 ms run decides whether anything needs doing. To finish: the 10 ms run in full and the 3 ms run, with the CODE,
the lid open (`caffeinate -i` does not keep a closed MacBook awake), best on power.

**The Mac's sleep kills the stream.** When the Mac slept, the stream stopped calling back and did not start again
after it woke, although the CODE was still there (a new process opened it at once); PortAudio reported nothing and
the engine still said "playing". The driver now watches the callbacks (`Audio/CallbackWatch.cs`, checked every
250 ms): none for a second (or ten buffers, when they are longer) and it reports the audio error "Audio stopped: the
device no longer responds (unplugged, switched off, or the computer was asleep)" (`audio.deviceLost`, 11
languages), stops the engine's audio and waits for the player to restart it: the owner's decision for an unplugged
CODE, which looks the same to the driver. `Stopwatch` on the Mac stands still while it sleeps, so only the time
awake counts. `tools/mac-looper-check` reported such a run as "all fine" before; it now reports the error. Since part 7 the
Avalonia app brings the audio back by itself after a sleep (above).

## Step 4: the app bundle

20 December 2026, the owner's go-ahead for a Mac build. `tools/mac-app/make-app.sh [--rid osx-arm64|osx-x64]
[--version 2.0.0-preview.1]` makes `dist/<rid>/CODE Looper.app` and `dist/CodeLooper-<version>-mac-<arm64|x64>.zip`
(`dist/` is not in git); the version defaults to the Desktop project's.

- **Its own .NET, one file.** `dotnet publish` self-contained (nothing to install) with `PublishSingleFile` and the
  debug symbols embedded (line numbers in `error.log`). `Contents/MacOS` then holds only code: `CodeLooper` (the app,
  92 MB) and the native libraries of PortAudio, DryWetMIDI, Skia, HarfBuzz and Avalonia. Loose `.dll` files there
  would carry their signatures in extended attributes, which some unzip tools drop, and macOS then calls the app
  damaged and offers no way to open it. DryWetMIDI's Windows libraries are left out.
- **`Info.plist`** (`tools/mac-app/Info.plist`): CODE Looper, `io.github.anomalisfree.codelooper`, the music
  category; `NSMicrophoneUsageDescription` (macOS counts the CODE's USB input as a microphone and ends an app without
  this text when the input opens) and `NSDocumentsFolderUsageDescription` (sessions, recordings and presets go to
  `Documents/CODE Looper`). The version is the project's without its `-preview` part. The oldest macOS is the newest
  any of the binaries asks for: **15.0**, from DryWetMIDI's native library (the others ask for 11 or 12).
- **Signed ad hoc**, without the hardened runtime (which would need entitlements for the JIT and the microphone).
  Without a paid Apple Developer ID there is no notarization: macOS blocks a downloaded copy until the user allows
  it in System Settings → Privacy & Security → Open Anyway. The zip is made with `ditto`.
- **Checked here** (osx-arm64, 2.0.0-preview.1: a 41 MB zip, 107 MB unpacked): the signature verifies, also after
  unzipping with `ditto` and with `unzip`; Gatekeeper rejects it, as expected without notarization. Started from
  the bundle without a screen: the guide's 11 pictures in Russian, and a silent snapshot on the system's devices
  (the audio opened at 48 kHz; the CODE was not connected). PortAudio, Skia and HarfBuzz loaded from the bundle and
  nothing from the installed .NET. DryWetMIDI's library loads only with MIDI ports open, so the run with the CODE
  checks it.
- **The owner's run** (20 December 2026): the `.app` opened from Finder and, in the owner's words, everything works.
  The journal shows the start (the screen kept on), the audio on the MacBook's own microphone and speakers (the CODE
  was not connected) and a performance recording written to `Documents/CODE Looper/Recordings`, so the
  microphone and Documents permissions work from the bundle.
  Two more runs that evening (20:00 and 20:01: play all, clear, takes, a smart loop) were on the MacBook's devices
  too, and `midi-monitor.log` was last written on 18 December: the CODE was not found in them.
- **Released** on the owner's word (20 December 2026): `v2.0.0-preview.1` on `65c037b`, a pre-release (1.1.0 stays
  Latest), with `CodeLooper-2.0.0-preview.1-mac-arm64.zip` (43 MB) and `…-mac-x64.zip` (45 MB, for Intel Macs);
  GitHub's sha256 of each matches the local file. The Intel build was checked here under Rosetta only: the guide's
  pictures in German and a silent snapshot (the audio opened; its status turned amber, a dropout at the start under
  the emulation). The README and the guide (11 languages, a section "On the Mac (preview)") tell how to get it.
- **Still to check with the `.app`**: the CODE and the footswitch (DryWetMIDI's library), the app menu (its name now
  comes from the bundle), sleep and a second copy, a copy downloaded from GitHub (Open Anyway), an Intel Mac.
- Not done: an icon (macOS shows a blank one), Cascadia Mono.

## Setting up the Mac

- .NET 9 SDK: the installer from dotnet.microsoft.com, or `brew install --cask dotnet-sdk`.
- git comes with the Xcode command line tools (`xcode-select --install`).
- The CODE on USB, the footswitch in SWITCH mode, other audio apps (GarageBand, Logic) closed.
- If the CODE is paired with the Mac over Bluetooth, a second `CODE …` output appears; the probe picks the USB one.
