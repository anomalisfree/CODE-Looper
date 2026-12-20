# CODE Looper — user guide

**English** · [Русский](ru.md) · [Українська](uk.md) · [Polski](pl.md) · [Deutsch](de.md) · [Français](fr.md) · [Español](es.md) · [Português (Brasil)](pt.md) · [Italiano](it.md) · [日本語](ja.md) · [中文 (简体)](zh.md)

CODE Looper is a multitrack looper for Windows and the Mac (preview) that works directly with a **Marshall CODE** amp over one USB cable: it records the guitar from the amp's USB input, plays the loops through the amp's speaker, takes commands from the CODE footswitch and switches the amp's presets and effects.

## What you need

* Windows 10 or 11 and the [.NET 9 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/9.0).
* Or, as a preview, a Mac with macOS 15 or newer: see “On the Mac (preview)” below.
* A Marshall CODE amp (tested on the CODE 50) and a USB cable. No driver is needed.
* Optional: the PEDL-91009 footswitch plugged into the amp, or any MIDI controller.

## Getting started

1. Download the program from the [Releases](https://github.com/anomalisfree/CODE-Looper/releases) page (or build it from the source, see the [README](../../README.md)), unpack it anywhere and run `CodeLooper.exe`.
2. Switch the amp on, connect it by USB and start the program. Close Marshall Gateway and any other program that uses the amp's MIDI port.
3. Look at the two lights at the top (5 in the picture below): the audio line (“48 kHz · shared …”) and “CODE: connected” should both be green.
4. The interface language is chosen in the list at the top right (3). It changes at once and is remembered.

## On the Mac (preview)

A preview for the Mac is on the [Releases](https://github.com/anomalisfree/CODE-Looper/releases) page: the same looper in a new window, which Windows gets too with version 2.0. The pictures in this guide are from Windows.

* You need macOS 15 Sequoia or newer. Take the `mac-arm64` zip for a Mac with Apple silicon (M1 or newer), `mac-x64` for an Intel Mac; open it and move **CODE Looper** to Applications.
* The app is not notarized by Apple, so the first time macOS refuses to open it: click **Done**, then open **System Settings → Privacy & Security** and click **Open Anyway**.
* Allow the microphone when macOS asks: that is how macOS sees the CODE's USB input. Without it the looper records silence.
* In the keys, Cmd takes the place of Ctrl. **Open**, **Save** and **Export WAV** are also in the **File** menu of the menu bar.
* The Mac has no exclusive mode; the **Buffer** is in **Settings** (20 ms by default).
* Settings, logs and preset backups are in `~/Library/Application Support/CodeLooper` instead of `%APPDATA%\CodeLooper`.
* **Keep the screen on** and **Bring the audio back after sleep** in **Settings** are both on: the screen stays on while the looper is open, and after the Mac sleeps the loops are stopped and the audio comes back by itself.

## The main window

![Main window](../images/en/main.png)

| # | What it is |
|---|---|
| 1 | **Open**, **Save** — sessions (every track as a WAV file); **Export WAV** — all tracks mixed into one stereo file. |
| 2 | **Calibrate** — measures the latency the program cannot see (see [Settings and calibration](#settings-and-calibration)). |
| 3 | **Settings** and the interface language. |
| 4 | Input and output meters; **GAIN** — input gain, **LOOPS** — the volume of all loops. |
| 5 | Status: the audio (sample rate, mode, latencies, CPU load) and the amp. |
| 6 | The tracks. |
| 7 | The CODE panel: the amp's current preset and effects. |
| 8 | Transport and recording modes. |
| 9 | Tabs: **Footswitch & MIDI**, **Timing**, **MIDI monitor**, **Audio**, **Log**, **Keys**. The looper's messages appear to the right of the tab names. |

## Your first loop

1. Put the footswitch into **SWITCH mode** (the amp's display shows the preset number). In PRESET mode its buttons change presets and are no use for the looper.
2. Press **button 1** (or **Space**): the selected track records. Play a phrase.
3. Press **button 1** again: the loop closes and plays on without a gap, and you are overdubbing on top of it at once. One more press ends the overdub and the loop just plays. (With the other button order, REC → PLAY → OVERDUB, the loop plays first and the next press starts an overdub.)
4. **Button 2** stops the track; pressed twice quickly it clears the track (undo brings it back).
5. **Button 3** goes to the next track: record the next part there.

The first loop sets the **cycle** and the tempo. Tracks with **SYNC** on get a length of whole cycles (×2, ×3 …) and play in time with it.

With **Smart loop** on (it is on by default) you do not have to press exactly in time: play the phrase **two times or more**, then close the take — the looper finds where the phrase repeated and keeps exactly one repetition.

## A track

![Track](../images/en/track.png)

| # | What it is |
|---|---|
| 1 | Track number, state (Empty, Recording, Playing, Overdub …) and loop length; “×2” — two cycles. |
| 2 | The loop ring shows where the loop is. Click a track to select it. |
| 3 | The main button shows what the next press does: **● RECORD**, **● OVERDUB**, **▶ PLAY**. |
| 4 | **DUB** overdub on/off, **■** stop (twice: clear), **↶** undo the last layer, **↷** redo it, **✕** clear the track. |
| 5 | **VOL** volume, **PAN** panorama, **FB** feedback: how much of the old layers stays with each overdub (100% — nothing fades). |
| 6 | **M** mute, **S** solo, **REV** reverse, **SYNC** length in whole cycles of the first loop. |
| 7 | The track's CODE preset (**⤓** takes the amp's current one): the amp switches to it when you record on the track or select it. Record the rhythm clean and the solo with drive without touching the amp. |

## Transport and recording modes

![Transport](../images/en/transport.png)

| # | What it is |
|---|---|
| 1 | **▶ ALL**, **■ ALL**, **⟲** all loops from the start, **✕ ALL**. |
| 2 | **TEMPO, BPM** and **BEATS PER CYCLE** (÷2, −, +, ×2); the dots show the beat, below — the cycle length. |
| 3 | **Recording length**: “at the press” or 1, 2, 4, 8, 16 bars — the take then ends by itself exactly on time. The first loop needs a fixed tempo for this. |
| 4 | **Start on sound**: after the press the track waits for your first note; the recording starts 5 ms before its attack. |
| 5 | **METRONOME**, beats per bar, the sound — Clicks, Rock, Pop, Shuffle, Ballad — and the volume. The drums are not recorded into loops (the amp's USB input carries only the guitar), but they are in the performance recording. |
| 6 | **Fixed tempo**: the first loop becomes whole bars of the set tempo. |
| 7 | **Count-in bar**: a bar of clicks before the first recording (only with a fixed tempo). |
| 8 | **Smart loop** and how evenly you play (“playing: …”) — see below. |
| 9 | **Quantize**: on tracks 2 and up recording starts and stops exactly on the cycle. |
| 10 | **BUTTON ORDER**: REC → OVERDUB → PLAY or REC → PLAY → OVERDUB. |
| 11 | **LOOP WHAT I PLAYED** (key **C**) — see below. |
| 12 | **PERFORMANCE** (key **P**): records everything you hear into a WAV file; **Folder** opens the folder with the recordings. |

Every switch has a line under it saying what it does; hover over it for details. The recording aids (3, 4) are off by default, so recording works as before until you switch them on.

## Smart loop

Press record, play a phrase two times or more and close the take (button 1, Stop or Overdub). The looper finds where the phrase repeated and leaves exactly one repetition:

* the cut is placed just before the attack of the note the phrase starts with, and the loop length is the exact distance between the repeats, so you need not press exactly on the beat;
* the loop plays on in time with what you were playing, even if you pressed early or late;
* the number of beats and the tempo are taken from the phrase; the metronome and the delay sync follow them.

If nothing repeated, you get an ordinary loop by your presses. If the looper got it wrong, press **Z** right after, before the first overdub: the loop by your presses comes back.

With a **fixed tempo** the loop stays a whole number of bars on the metronome grid: play a one-bar riff three times and one bar is kept. On SYNC tracks the same works with cycles instead of bars.

**How evenly you play.** The list “playing: …” under the switch says how strictly repeats are compared. It works for the smart loop and for “Loop what I just played”:

| Level | For whom |
|---|---|
| **even** (default) | notes within about ±15 ms of the beat; a repeat has to match on every 2-second stretch, not only on average |
| **loose** | very uneven playing (about ±18 ms); as in earlier versions |
| **very even** | about ±8 ms; the strictest, the second pass may drift from the first by no more than 60 ms |

A false loop is worse than a missed one — you have to notice it and undo it, while a missed one simply leaves the take as you pressed it. That is why “even” is the default. The **Timing** tab rates every take with the same words: if it says worse than “even”, choose “loose”.

### Loop what I just played

No need to press record beforehand: play a phrase a few times and press **C** (or the button). The looper finds the phrase in the last seconds of your playing (up to 12 s per phrase) and makes a loop of it on the selected or the first free track. The loop plays on in time at once. If loops are already playing, the last whole cycles on their grid are taken. This action can also be put on a footswitch or MIDI button.

## The CODE panel

![CODE panel](../images/en/amp.png)

| # | What it is |
|---|---|
| 1 | The current preset: number, name, amp model, power amp and cabinet. |
| 2 | **◀ ▶** and the list switch presets (also **PageUp / PageDown**). |
| 3 | **✎ PRESET EDITOR** (key **E**) — see below. |
| 4 | The preset's knobs. |
| 5 | Effects: a click switches the block on or off on the amp. |
| 6 | **Follow the loop tempo**: the CODE delay time follows the loop's tempo; choose the note value (“Note”). |
| 7 | **Switch the amp to the track's preset**: the amp switches to the track's preset when you record on the track or select it. |
| 8 | **⟳** reconnects to the amp and reads its presets again. |

The looper changes the sound “live”, like the knobs on the amp. It writes to the amp's memory **only** when you store a preset in the editor.

## Preset editor

![Preset editor](../images/en/editor.png)

| # | What it is |
|---|---|
| 1 | **AMP**: the amp's 100 slots (▶ — the one sounding now); choosing a slot switches the amp to it. **FILE**: the presets of an opened file. |
| 2 | Preset name and where it comes from; “● changed, not saved” when there are unstored changes. |
| 3 | **Live on the amp**: every change sounds on the amp at once; nothing is written into a slot. |
| 4 | **💾 To file…** — save the preset as `.codepreset` (readable JSON) or `.syx`. |
| 5 | **⇧ TO THE AMP…** — store the preset in a slot of the amp. Before the first store all 100 presets are backed up to `%APPDATA%\CodeLooper\code-backups`; after storing, the slot is read back and compared byte by byte. |
| 6 | The signal chain: a click on a block shows its controls, its light switches it on and off. |
| 7 | The amp: model, Gain, Bass, Middle, Treble, Volume, Gate, power amp (Presence, Resonance) and cabinet. |
| 8 | The effects: type and every control under its real name; the delay has **TAP**. |
| 9 | **⟳ Read all from the amp**, **⇩ Save all 100 to a file…**, **📂 Open a preset file…** (`.codepreset`, `.codebank`, `.syx`). A whole file can be stored back into the amp — that is how a backup is restored. |

Knobs: drag up and down (with **Shift** for fine steps), the mouse wheel, the arrow keys; a double click sets the middle value. The editor is not modal: the looper and the footswitch keep working while it is open.

## Tuner

![Tuner](../images/en/tuner.png)

Press **Tuner** at the top, the **T** key, or a footswitch button you assign to “Tuner (open / close)”. The tuner opens over the tracks; **T**, **Esc** or **✕** closes it. The loops keep playing, and nothing is sent to the amp.

| # | What it is |
|---|---|
| 1 | The note to tune to, with its octave; under it the string, the pitch in Hz and how far off it is in cents (¢, a hundredth of a semitone). |
| 2 | The needle: left of the middle is flat, right is sharp; the green zone is ±2 cents. Under it the strobe: its stripes drift the way the string is off, faster the further it is, and stand still when it is in tune, so it shows even a fraction of a cent. |
| 3 | The strings of the tuning: the one you are tuning is framed, and a string that has stayed in tune for half a second gets a ✓. |
| 4 | The tuning: Chromatic (any note), Standard, Drop D, Half step down, Whole step down, Drop C, DADGAD, Open G, Open D, 7-string. In a tuning the tuner names the nearest string, even when it is a whole tone away; chromatic shows any note. |
| 5 | Concert pitch **A4**: **−** / **+** from 410 to 470 Hz; a double click brings back 440. |
| 6 | Note names: C D E or Do Re Mi. |
| 7 | Closes the tuner. |

The tuner hears the sound the amp sends over USB, after its own amp model and effects. It measures to a fraction of a cent on clean and distorted presets alike, but chorus, flanger, vibrato and pitch effects make the needle wander: for tuning, choose a clean preset or switch those effects off. Play one string at a time and let it ring. A hard pick leaves the string sharp for a second or two (the low E by up to 30 cents): the tuner calls it in tune only once its pitch holds still, so pick gently, or tune to the pitch it settles at.

## Footswitch & MIDI

![Footswitch & MIDI](../images/en/footswitch.png)

| # | What it is |
|---|---|
| 1 | The bindings: which button or MIDI message does what. |
| 2 | **Default: CODE footswitch (SWITCH mode)** brings back the standard set below. |
| 3 | A new binding: choose the action and the track, then **Assign: press a button…** and press the button on the footswitch or controller. |

The standard set, for the footswitch in **SWITCH mode**:

| Button | Effect on it (by default) | MIDI from the CODE | Looper action |
|---|---|---|---|
| 1 | Pedal | CC 75 | Record / Overdub / Play |
| 2 | Mod | CC 85 | Stop (twice quickly — clear the track) |
| 3 | Delay | CC 103 | Next track (and its CODE preset) |
| — | Reverb, if put on a button | CC 108 | Undo / Redo |

The fourth button sends nothing over USB: it changes the bank and leaves SWITCH mode.

The looper recognises a button by the effect it switches. Because the press also switches that effect on the amp, the looper switches it straight back (“Put the CODE effect back”, can be turned off per binding); the effect may blink for a few milliseconds. If your preset has other effects on the buttons, assign them with **Assign: press a button…**. The **MIDI monitor** tab shows everything the amp sends.

## Timing

![Timing](../images/en/timing.png)

After every take (a first loop or an overdub) the looper works out how evenly it was played.

| # | What it is |
|---|---|
| 1 | The takes (the last 30 until the program is closed). |
| 2 | **±N ms** — how far the notes typically are from the beat: up to 8 ms “very even”, up to 15 “even”, up to 25 “a little uneven”, up to 40 “uneven”, further “very uneven”. Below: whether you rush or drag, whether the tempo drifts, whether the first beat of a bar or the notes between the beats are early or late. |
| 3 | Each dot is a note: up — late, down — early; the colour shows how far from the beat. The blue line is your own beat; if it slopes, the tempo drifts. |

The beat is the metronome or the loops you played along with; without them the notes are compared with your own tempo. Takes shorter than 2.5 s or with fewer than 8 notes are not rated. The analysis runs in the background and changes nothing in the loops; it can be turned off in the settings.

## Settings and calibration

![Settings](../images/en/settings.png)

* **Input (guitar recording)** and **Output (loop playback)** — the CODE's USB audio (Windows calls it “Digital Audio Interface (CODE)” or similar).
* **WASAPI mode**: **Shared** or **Exclusive**. The lowest latency is Exclusive with a 3–5 ms **Buffer** (on the CODE 50: input ≈2 ms, output ≈3 ms); other programs then cannot play through the CODE.
* **Latency correction, ms** is set by the calibration; **Software input monitoring** is usually not needed — the CODE sounds by itself.
* **Tracks** (up to 8), **Max loop length** (up to 8 min), **Undo levels**.
* **Stop twice clears the track**, **Autosave loops**, **Check the timing of each take** — on by default.
* **CODE MIDI port**, **CODE MIDI channel**, **Footswitch latency, ms**, **Extra MIDI controller**.

![Calibration](../images/en/calibration.png)

The program measures the USB latency itself; only the delay of the converters inside the amp is invisible to Windows. Press **Calibrate**, mute the strings with the palm of your fretting hand, press **Start** and hit the strings in time with the 14 loud clicks. Then press **Apply**. The correction is remembered for every device and mode separately.

## Sessions, recordings, autosave

* **Save** writes every track as a WAV file (32-bit float) plus `session.json` (tempo, volumes, CODE presets) to `Documents\CODE Looper\Sessions`. **Open** loads a session.
* **Export WAV** mixes all tracks into one stereo WAV file.
* **PERFORMANCE** (**P**) records everything that sounds — the guitar with the loops and drums — into a 24-bit WAV file in `Documents\CODE Looper\Recordings`. Metronome clicks are not recorded.
* **Autosave**: the loops are saved in the background. After a crash or an accidental close a line above the tabs offers them back: **Restore** or **Hide**.
* **Clearing can be undone**: **Z** brings a cleared track back with its layers, until something new is recorded on it.

## Keys

| Key | Action |
|---|---|
| Space | record / play / overdub |
| O | overdub on/off |
| S / Shift+S | stop the track / stop all |
| Enter | play / stop all |
| R | all loops from the start |
| C | loop what I played |
| Z, Y (Ctrl+Z, Ctrl+Y) | undo layer / redo layer |
| Delete / Shift+Delete | clear the track / clear all |
| 1…8 / Shift+1…8 | select a track / record on track N |
| ← → Tab | neighbouring track |
| PageUp / PageDown | CODE preset |
| M | metronome |
| P | record the performance |
| T | tuner (Esc closes it) |
| E | CODE preset editor |
| Ctrl+S / Ctrl+O | Save / Open |

## If something does not work

* **“CODE: not connected”** — check the USB cable, close Marshall Gateway and other programs that use the amp's MIDI port, press **⟳** in the CODE panel.
* **No sound or an audio error** — in the settings choose the CODE as input and output; try **Shared** mode; **Audio** tab → **Restart audio**.
* **The loops are not in time with your playing** — run the calibration.
* **The footswitch does nothing** — put it into SWITCH mode; watch the **MIDI monitor** tab; press **Default: CODE footswitch (SWITCH mode)**.
* **The smart loop cut the wrong piece** — press **Z** at once; if it happens often, choose a stricter level in “playing: …”; if real repeats are missed, a looser one.
* **Logs** for a bug report: `%APPDATA%\CodeLooper\looper.log` (commands and every smart loop decision), `midi-monitor.log`, `error.log`; the last smart-loop takes are kept in `%APPDATA%\CodeLooper\smart-takes`.
