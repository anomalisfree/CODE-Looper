# CODE Looper: notes for Claude

A multitrack looper for the Marshall CODE amps (USB audio + MIDI, PEDL-91009 footswitch). C# / .NET 9.
Today the app is Windows-only (WPF, NAudio WASAPI and MIDI); a macOS port is under way: see
[docs/dev/mac-port.md](docs/dev/mac-port.md). `CodeLooper.Core` is portable; audio and MIDI devices are in
`CodeLooper.Platform.Windows` and `CodeLooper.Platform.Mac`; `CodeLooper.Host` (the looper app without its window)
is shared by the WPF app and the Avalonia app `CodeLooper.Desktop`, which is being built (step 3).

## Working with the owner

- The owner writes in Russian: answer in Russian. The app's UI defaults to English, with a language picker.
- They own a CODE 50 and the CODE footswitch. Tune playing-dependent features (smart loop, timing) on synthetic,
  deliberately sloppy playing, not on their own takes.
- Commit or push only when asked. Never force-push. Never publish a release without their go-ahead.

## The amp is safe: keep it that way

- The looper sends the amp only reads (SysEx recall), Program Change and Control Change.
- The one write to preset memory (`72 02 nn` + 64 bytes, then PC nn) happens only when the player presses Store in
  the preset editor. Before the first store of a run all 100 slots are backed up; after the write the slot is read
  back and compared. Never trigger a store yourself, not even as a test.
- Checks against the real amp are silent (`--snapshot` sets `LooperHost.Silent`). Ask before sending any sound
  through the amp.
- Logs (Windows): `%APPDATA%\CodeLooper\midi-monitor.log` (what the amp sent), `%APPDATA%\CodeLooper\looper.log`.

## Changing the looper

- Keep every existing mode and default working exactly as before. Anything that changes how a take is recorded is a
  new option, off by default. Safety nets that do not change recording may be on by default, each with a switch.
- A default changes only when the owner decides so.

## Build and test

Windows:

```
dotnet build CodeLooper.sln -p:EnforceCodeStyleInBuild=true
dotnet test
```

macOS (the Windows projects compile there but cannot run; the tests run in full):

```
dotnet build CodeLooper.sln -p:EnableWindowsTargeting=true -p:EnforceCodeStyleInBuild=true
dotnet test tests/CodeLooper.Tests -c Release
dotnet test tests/CodeLooper.Desktop.Tests
```

In Debug on a slower Mac the 80-second case of `LoopFinderSpeedTests` can miss its time limit.

The Avalonia app: `dotnet run --project src/CodeLooper.Desktop`; silent pictures without a screen:
`dotnet run --project src/CodeLooper.Desktop -- --snapshot shots/en.png --lang en` (`--demo --amp` for silent loops
and a filled CODE panel; more in `Diagnostics/Snapshots.cs`); `--snapshot-editor shots/editor.png` for the preset
editor, `--guide shots/guide/en --lang en` for the guide's pictures with numbered callouts. Avalonia's build would send
build statistics to AvaloniaUI; `Directory.Build.targets` turns that off: keep it.
