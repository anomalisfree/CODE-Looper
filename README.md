# CODE Looper

**A multitrack looper for Windows and the Mac (preview) that plays through a Marshall CODE amp over a single USB cable.**

It records your guitar from the amp's USB input, plays the loops back through the amp's speaker, takes commands from the CODE footswitch and switches the amp's presets and effects as you go. No audio interface, no driver, no extra cables.

![CODE Looper main window](docs/images/en/main.png)

**User guide with pictures:**
[English](docs/guide/en.md) ·
[Русский](docs/guide/ru.md) ·
[Українська](docs/guide/uk.md) ·
[Polski](docs/guide/pl.md) ·
[Deutsch](docs/guide/de.md) ·
[Français](docs/guide/fr.md) ·
[Español](docs/guide/es.md) ·
[Português (Brasil)](docs/guide/pt.md) ·
[Italiano](docs/guide/it.md) ·
[日本語](docs/guide/ja.md) ·
[中文 (简体)](docs/guide/zh.md)

## Features

**Looping**
* 4 tracks (up to 8), loops up to 2 minutes (up to 8). The first loop sets the cycle and tempo; tracks with **SYNC** become whole multiples of it and stay in time.
* Record, overdub and play with one button, in the order you prefer: REC → OVERDUB → PLAY or REC → PLAY → OVERDUB.
* Undo and redo of every layer on every track, even during an overdub. Clearing a track can be undone too.
* Volume, pan, feedback (old layers fade with each overdub), mute, solo, reverse.
* Seamless loops: a 10 ms crossfade at the seam, smooth level changes, no clicks.

**Timing help**
* **Smart loop** (on by default): play a phrase twice or more and close the take. The looper finds where the phrase repeated and keeps exactly one pass, cut just before the first note. You don't have to hit the button on the beat. A strictness setting matches how evenly you play.
* **Loop what I just played** (key **C**): no need to press record first. Play a phrase a few times, press C, and it becomes a loop that carries on in time.
* Metronome with clicks or simple drum grooves (rock, pop, shuffle, ballad), fixed tempo, count-in, quantized recording, fixed record length (1–16 bars) and start-on-first-note. All recording aids are off by default.
* A **timing** report after each take: how far your notes land from the beat, whether you rush or drag, and a plot of every note.
* A **guitar tuner** (key **T**, or a footswitch button): accurate to a fraction of a cent on clean and distorted presets alike, with a needle, a strobe, the strings of the tuning ticked off as you go, ten tunings (chromatic, standard, drop D, half and whole step down, drop C, DADGAD, open G, open D, 7-string) and an adjustable A4. The loops keep playing while you tune.

**The amp**
* Preset switching, effect blocks on and off, delay time synced to the loop tempo.
* A CODE preset per track: the amp switches when you record on a track or select it, so you can record the rhythm part clean and the solo with gain without touching the amp.
* A full **preset editor**: all 100 slots, the signal chain, every amp and effect parameter under its real name, live editing, files (`.codepreset`, `.codebank`, `.syx`) and backups.
* The CODE footswitch (PEDL-91009) in SWITCH mode drives the looper; any MIDI controller can be assigned too.

**Sessions**
* Save and open sessions (one WAV per track plus `session.json`), export a stereo mixdown, record your whole **performance** (guitar, loops and drums) to a 24-bit WAV.
* Autosave in the background with an offer to restore after a crash.
* Interface in 11 languages, switched on the fly.

## Your amp is safe

The looper and the editor change the sound live, the way the amp's own knobs do. The program writes to the amp's memory **only** when you store a preset in the editor yourself. Before the first write, all 100 presets are backed up to `%APPDATA%\CodeLooper\code-backups` (on the Mac `~/Library/Application Support/CodeLooper/code-backups`); after each write the slot is read back and compared byte by byte.

## Requirements

* Windows 10 or 11 (x64) and the [.NET 9 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/9.0) (the .NET 9 SDK includes it),
* or, as a preview, a Mac with macOS 15 Sequoia or newer: Apple silicon, or Intel (not yet tried on an Intel Mac). The Mac app carries its own .NET.
* A Marshall CODE amp (tested on the CODE 50) and a USB cable. Optional: the PEDL-91009 footswitch or any MIDI controller.

## Getting it

**Windows:** take the [latest release](https://github.com/anomalisfree/CODE-Looper/releases/latest), unzip it anywhere and run `CodeLooper.exe`.

**Mac (preview):** take the newest `mac-arm64` zip (Apple silicon) or `mac-x64` zip (Intel) from [Releases](https://github.com/anomalisfree/CODE-Looper/releases), open it and move **CODE Looper** to Applications. The app is not notarized by Apple, so macOS refuses to open it the first time: click **Done**, then **System Settings → Privacy & Security → Open Anyway**. Allow the microphone when macOS asks: that is the CODE's USB input. On the Mac, Cmd takes the place of Ctrl.

**Build from source** with the [.NET 9 SDK](https://dotnet.microsoft.com/download/dotnet/9.0):

```powershell
git clone https://github.com/anomalisfree/CODE-Looper.git
cd CODE-Looper
dotnet run --project src\CodeLooper.App -c Release
```

To get a folder you can copy to another computer:

```powershell
dotnet publish src\CodeLooper.App -c Release -o dist
```

On the Mac the app is the new window (`src/CodeLooper.Desktop`, Avalonia), which Windows gets too with 2.0:

```bash
dotnet run --project src/CodeLooper.Desktop -c Release
tools/mac-app/make-app.sh          # dist/osx-arm64/CODE Looper.app and its zip; --rid osx-x64 for Intel
```

## Quick start

1. Switch the amp on, connect it by USB and start the program. Close Marshall Gateway and anything else that holds the amp's MIDI port.
2. Both dots at the top should be green: the audio line (“48 kHz · shared …”) and “CODE: connected”.
3. Put the footswitch in **SWITCH mode** (the amp's display shows the preset number).
4. **Button 1** (or Space) records; press it again to close the loop and overdub; once more to just play.
5. **Button 2** stops the track (twice quickly clears it), **button 3** moves to the next track.
6. Press **Calibrate** once so the loops line up exactly with your playing.

The [user guide](docs/guide/en.md) explains every control with pictures.

## How it works

* **Audio.** The CODE is a USB audio device (48 kHz). On Windows the looper uses WASAPI in shared or exclusive mode; exclusive mode with a 3–5 ms buffer gives about 2 ms in and 3 ms out on the CODE 50. On the Mac it uses CoreAudio through PortAudio, one stream for the input and the output, with a 20 ms buffer by default.
* **What the USB input carries.** Tested on the CODE 50: the processed sound, i.e. the amp model with the preset's effects (without Bluetooth/MP3 music). Each loop therefore keeps the tone it was recorded with: record a rhythm part with gain, switch to a clean preset and play over it.
* **Timing.** Button presses are converted to “musical time” with the input and output latency taken into account; both are measured continuously from the hardware timestamps. Calibration measures what Windows can't see: the converters inside the amp.
* **Tuner.** YIN on the newest 40 ms of the input finds the period (the first deep dip of the normalised difference, so a low string with a weak fundamental stays in its octave); a second pass filters the sound down to its fundamental and measures the period over as many periods as fit, which cancels the pull of a real string's slightly sharp overtones, comparing a tenth of a second of sound so the beating of the mains hum against the low strings averages out. Readings are steadied by a Kalman filter that weighs each by how cleanly the fundamental repeats (it settles to a fraction of a cent while the string rings and follows a turning peg); the attack of a string picked again while it rings is left out, the in-tune state and the note named have a little hysteresis, and a new note counts once two readings agree (three while another note rings).
* **Smart loop.** The take is reduced to 10 ms frames of band loudness, note onsets and pitch classes, so chords strummed alike still differ. Self-similarity proposes phrase lengths; each one is checked block by block, letting the later pass drift by up to ±160 ms, and (by default) a repeat must match on every 2-second stretch, not only on average. The cut is placed just before a note attack and aligned between passes to the sample, and the loop keeps the phase you were playing in.
* **Footswitch.** In SWITCH mode the CODE sends the CC of the effect on each button (Pedal CC 75, Mod CC 85, Delay CC 103, Reverb CC 108). The looper maps those to its actions and switches the effect straight back.

### CODE MIDI and SysEx notes

Verified on a real CODE 50:

* The MIDI port is called `CODE`. The amp accepts Program Change 0–99 and the Control Changes from Marshall's table (CC 75 Pedal on/off, 85 Mod, 103 Delay, 108 Reverb, 31/63 delay time MSB/LSB, and so on).
* SysEx header `F0 00 21 15 7F 7F 7F`. The location bytes are **swapped compared to the documentation**: `72 01 nn` reads stored preset nn, `73 01 00` reads the current (live) settings. Replies: `… 72 03 nn` / `… 73 03 <active preset>`.
* The data block in a reply is 64 bytes (62 in the documentation): name (18 bytes), Gain, Bass, Middle, Treble, Volume, the Pedal/Amp/Gate/Mod/Delay/Reverb/Power Amp/Cab blocks, Resonance, Presence.
* All 100 presets read in about one second.
* Storing a slot (only from the editor, on your command): `F0 00 21 15 7F 7F 7F 72 02 nn` + 64 bytes + `F7`, then Program Change nn, as other CODE editors do. Bytes 58–63 are sent as `0C 0D 1A 1B 1C 1D`, which is what the amp sends with its live settings and what working editors send. Stored presets come back with `03 04 01 02 03 04` there, so those bytes are not compared when verifying.
* CCs missing from Marshall's table, as used by CODE editors: 70 Gain, 73 Treble, 67 Presence, 66 Resonance. The editor checks whether the amp applied them live by reading the live settings back.

## Project layout

```
src/CodeLooper.Core               looper engine, CODE protocol (MIDI/SysEx), sessions, loop finding, timing analysis, tuner
src/CodeLooper.Platform.Windows   WASAPI audio and Windows MIDI
src/CodeLooper.Platform.Mac       CoreAudio through PortAudio, CoreMIDI through DryWetMIDI, the screen and sleep
src/CodeLooper.Host               the looper app without its window, shared by both windows
src/CodeLooper.App                the WPF window, the Windows release until 2.0
src/CodeLooper.Desktop            the Avalonia window for the Mac and Windows; Diagnostics/ holds the sandbox runs
                                  for layout checks and guide pictures
tools/CodeProbe                   console diagnostics: devices, presets, MIDI monitor, latency test
tools/mac-app                     builds CODE Looper.app and its zip
tools/guide                       scripts that build the user guide and its pictures
tests/CodeLooper.Tests            xUnit tests: sync accuracy, undo, calibration, protocol, sessions, smart loop on sloppy
                                  playing, recording aids, autosave, drums, performance recording, timing analysis, tuner,
                                  preset files, translations, the Mac back end
tests/CodeLooper.Desktop.Tests    the Avalonia window: layouts in 11 languages, tabs, tuner, preset editor, dialogs, sleep
docs/guide, docs/images           the user guide in 11 languages and its pictures
docs/dev/mac-port.md              how the Mac port was done, step by step
```

## Development

```powershell
dotnet build CodeLooper.sln
dotnet test CodeLooper.sln
```

The tests need no amp and make no sound.

`CodeProbe` helps when something doesn't respond, for example to see what the footswitch sends for 30 seconds:

```powershell
dotnet run --project tools\CodeProbe -- monitor 30
```

**Logs** live in `%APPDATA%\CodeLooper` (on the Mac `~/Library/Application Support/CodeLooper`): `looper.log` (commands, latencies and every smart-loop decision, always in English), `midi-monitor.log`, `error.log`; recent smart-loop takes are kept in `smart-takes`.

**Translations** are in `src/CodeLooper.Core/Lang/<code>.json`; a missing string falls back to English, and a test checks that every file has every key.

**The user guide** is built from templates in `tools/guide/templates`. In a template, `[[key]]` becomes the app's own text for that key in each language, so the guide always names buttons exactly as the app does. The pictures are taken from the app itself, running in a sandbox with demo loops: nothing is heard, the amp is left alone and no settings are saved. To rebuild after a change (needs Python 3 and, for smaller PNGs, `pip install pillow`):

```powershell
python tools\guide\make_guide.py
python tools\guide\make_pictures.py
```

## License

[MIT](LICENSE).

CODE Looper is an independent project. It is not affiliated with, endorsed by or supported by Marshall Amplification. Marshall and CODE are trademarks of their respective owners.
