# CODE Looper — Anleitung

[English](en.md) · [Русский](ru.md) · [Українська](uk.md) · [Polski](pl.md) · **Deutsch** · [Français](fr.md) · [Español](es.md) · [Português (Brasil)](pt.md) · [Italiano](it.md) · [日本語](ja.md) · [中文 (简体)](zh.md)

CODE Looper ist ein Mehrspur-Looper für Windows und den Mac (Vorschau), der direkt mit einem **Marshall CODE** über ein einziges USB-Kabel arbeitet: Er nimmt die Gitarre vom USB-Eingang des Amps auf, spielt die Loops über dessen Lautsprecher ab, nimmt Befehle vom CODE-Fußschalter entgegen und schaltet Presets und Effekte des Amps.

## Was du brauchst

* Windows 10 oder 11 und die [.NET 9 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/9.0).
* Oder, als Vorschau, einen Mac mit macOS 15 oder neuer: siehe „Auf dem Mac (Vorschau)“ weiter unten.
* Einen Marshall CODE (getestet mit dem CODE 50) und ein USB-Kabel. Ein Treiber ist nicht nötig.
* Optional: den Fußschalter PEDL-91009 am Amp oder einen beliebigen MIDI-Controller.

## Erste Schritte

1. Lade das Programm auf der Seite [Releases](https://github.com/anomalisfree/CODE-Looper/releases) herunter (oder baue es aus dem Quellcode, siehe [README](../../README.md)), entpacke es in einen beliebigen Ordner und starte `CodeLooper.exe`.
2. Schalte den Amp ein, verbinde ihn per USB und starte das Programm. Schließe Marshall Gateway und andere Programme, die den MIDI-Port des Amps belegen.
3. Achte auf die zwei Punkte oben (5 im Bild unten): Die Audiozeile („48 kHz · geteilt …“) und „CODE: verbunden“ sollten grün leuchten.
4. Die Sprache der Oberfläche wählst du in der Liste oben rechts (3). Sie wechselt sofort und wird gespeichert.

## Auf dem Mac (Vorschau)

Eine Vorschau für den Mac gibt es auf der Seite [Releases](https://github.com/anomalisfree/CODE-Looper/releases): derselbe Looper in einem neuen Fenster, das mit Version 2.0 auch Windows bekommt. Die Bilder in dieser Anleitung stammen von Windows.

* Du brauchst macOS 15 Sequoia oder neuer. Für einen Mac mit Apple Silicon (M1 oder neuer) nimm das Archiv `mac-arm64`, für einen Intel-Mac `mac-x64`; öffne es und ziehe **CODE Looper** in den Ordner „Programme“.
* Die App ist nicht von Apple notarisiert, daher verweigert macOS beim ersten Mal das Öffnen: Schließe die Meldung, öffne **Systemeinstellungen → Datenschutz & Sicherheit** und klicke auf **Dennoch öffnen**.
* Erlaube das Mikrofon, wenn macOS fragt: So sieht macOS den USB-Eingang des CODE. Ohne diese Erlaubnis nimmt der Looper nur Stille auf.
* Bei den Tastenkürzeln tritt Cmd an die Stelle von Ctrl. **Öffnen**, **Speichern** und **WAV-Export** stehen auch im Menü **Ablage** der Menüleiste.
* Einen exklusiven Modus gibt es auf dem Mac nicht; den **Puffer** stellst du im Fenster **Einstellungen** ein (standardmäßig 20 ms).
* Einstellungen, Logs und Preset-Backups liegen in `~/Library/Application Support/CodeLooper` statt in `%APPDATA%\CodeLooper`.
* **Bildschirm anlassen** und **Audio nach dem Ruhezustand zurückholen** im Fenster **Einstellungen** sind eingeschaltet: Solange der Looper offen ist, bleibt der Bildschirm an, und nach dem Ruhezustand des Mac sind die Loops gestoppt und das Audio kommt von selbst zurück.

## Das Hauptfenster

![Hauptfenster](../images/de/main.png)

| Nr. | Was es ist |
|---|---|
| 1 | **Öffnen**, **Speichern** — Sessions (jede Spur als WAV-Datei); **WAV-Export** — alle Spuren in eine Stereodatei gemischt. |
| 2 | **Kalibrieren** — misst die Latenz, die das Programm selbst nicht sieht (siehe „Einstellungen und Kalibrierung“). |
| 3 | **Einstellungen** und die Sprache der Oberfläche. |
| 4 | Ein- und Ausgangsanzeigen; **GAIN** — Eingangsverstärkung, **LOOPS** — Lautstärke aller Loops. |
| 5 | Status: Audio (Abtastrate, Modus, Latenzen, CPU-Last) und der Amp. |
| 6 | Die Spuren. |
| 7 | Das CODE-Feld: aktuelles Preset des Amps und seine Effekte. |
| 8 | Transport und Aufnahmemodi. |
| 9 | Reiter: **Fußschalter & MIDI**, **Timing**, **MIDI-Monitor**, **Audio**, **Protokoll**, **Tasten**. Rechts neben den Reitern erscheinen die Meldungen des Loopers. |

## Dein erster Loop

1. Schalte den Fußschalter in den **SWITCH-Modus** (das Display des Amps zeigt die Preset-Nummer). Im PRESET-Modus wechseln seine Tasten die Presets und taugen nicht für den Looper.
2. Drücke **Taste 1** (oder die **Leertaste**): Die gewählte Spur nimmt auf. Spiele eine Phrase.
3. Drücke **Taste 1** noch einmal: Der Loop schließt sich und spielt ohne Lücke weiter, und du nimmst sofort einen Overdub darüber auf. Ein weiterer Druck beendet den Overdub, und der Loop spielt einfach. (Mit der anderen Tastenreihenfolge, AUF → PLAY → OVERDUB, spielt der Loop zuerst, und der nächste Druck startet den Overdub.)
4. **Taste 2** stoppt die Spur; zweimal schnell gedrückt löscht sie die Spur (Rückgängig holt sie zurück).
5. **Taste 3** geht zur nächsten Spur: Nimm dort den nächsten Part auf.

Der erste Loop legt den **Zyklus** und das Tempo fest. Spuren mit **SYNC** bekommen eine Länge aus ganzen Zyklen (×2, ×3 …) und spielen im Takt dazu.

Mit **Smart Loop** (standardmäßig an) musst du nicht genau im Takt drücken: Spiele die Phrase **zweimal oder öfter** und schließe die Aufnahme — der Looper findet, wo sich die Phrase wiederholt hat, und behält genau eine Wiederholung.

## Eine Spur

![Spur](../images/de/track.png)

| Nr. | Was es ist |
|---|---|
| 1 | Spurnummer, Zustand (Leer, Aufnahme, Wiedergabe, Overdub …) und Looplänge; „×2“ — zwei Zyklen. |
| 2 | Der Ring zeigt, wo der Loop gerade ist. Ein Klick auf die Spur wählt sie aus. |
| 3 | Die große Taste zeigt, was der nächste Druck tut: **● AUFNAHME**, **● OVERDUB**, **▶ PLAY**. |
| 4 | **DUB** Overdub ein/aus, **■** Stopp (zweimal: löschen), **↶** letzte Schicht rückgängig, **↷** wiederherstellen, **✕** Spur löschen. |
| 5 | **VOL** Lautstärke, **PAN** Panorama, **FB** Feedback: wie viel der alten Schichten bei jedem Overdub bleibt (100 % — nichts klingt aus). |
| 6 | **M** stumm, **S** solo, **REV** rückwärts, **SYNC** Länge in ganzen Zyklen des ersten Loops. |
| 7 | Das CODE-Preset der Spur (**⤓** übernimmt das aktuelle Preset des Amps): Der Amp schaltet darauf um, wenn du auf der Spur aufnimmst oder sie auswählst. So nimmst du den Rhythmus clean und das Solo verzerrt auf, ohne den Amp anzufassen. |

## Transport und Aufnahmemodi

![Transport](../images/de/transport.png)

| Nr. | Was es ist |
|---|---|
| 1 | **▶ ALLE**, **■ ALLE**, **⟲** alle Loops von vorn, **✕ ALLE**. |
| 2 | **TEMPO, BPM** und **SCHLÄGE PRO ZYKLUS** (÷2, −, +, ×2); die Punkte zeigen den Schlag, darunter die Zykluslänge. |
| 3 | **Aufnahmelänge**: „beim Drücken“ oder 1, 2, 4, 8, 16 Takte — dann endet die Aufnahme von selbst, genau rechtzeitig. Der erste Loop braucht dafür ein festes Tempo. |
| 4 | **Start beim ersten Ton**: Nach dem Druck wartet die Spur auf deine erste Note; die Aufnahme beginnt 5 ms vor ihrem Anschlag. |
| 5 | **METRONOM**, Schläge pro Takt, Klang — Klicks, Rock, Pop, Shuffle, Ballade — und Lautstärke. Das Schlagzeug landet nicht in den Loops (der USB-Eingang des Amps überträgt nur die Gitarre), aber in der Auftrittsaufnahme. |
| 6 | **Festes Tempo**: Der erste Loop wird eine ganze Zahl von Takten im eingestellten Tempo. |
| 7 | **Einzähltakt**: ein Takt Klicks vor der ersten Aufnahme (nur mit festem Tempo). |
| 8 | **Smart Loop** und wie gleichmäßig du spielst („Spiel: …“) — siehe unten. |
| 9 | **Quantisieren**: Ab Spur 2 beginnt und endet die Aufnahme genau auf dem Zyklus. |
| 10 | **TASTENFOLGE**: AUF → OVERDUB → PLAY oder AUF → PLAY → OVERDUB. |
| 11 | **LOOP AUS GESPIELTEM** (Taste **C**) — siehe unten. |
| 12 | **AUFTRITT** (Taste **P**): nimmt alles, was du hörst, als WAV-Datei auf; **Ordner** öffnet den Ordner mit den Aufnahmen. |

Unter jedem Schalter steht, was er tut; Details zeigt der Tooltip. Die Aufnahmehilfen (3, 4) sind standardmäßig aus: Solange du sie nicht einschaltest, nimmt der Looper wie bisher auf.

## Smart Loop

Starte die Aufnahme, spiele eine Phrase zweimal oder öfter und schließe die Aufnahme (Taste 1, Stopp oder Overdub). Der Looper findet, wo sich die Phrase wiederholt hat, und lässt genau eine Wiederholung übrig:

* geschnitten wird direkt vor dem Anschlag der Note, mit der die Phrase beginnt, und die Looplänge ist der genaue Abstand zwischen den Wiederholungen — du musst also nicht genau auf dem Schlag drücken;
* der Loop spielt im Takt dessen weiter, was du gespielt hast, auch wenn du zu früh oder zu spät gedrückt hast;
* aus der Phrase ergeben sich Schlagzahl und Tempo; danach richten sich Metronom und Delay-Sync.

Hat sich nichts wiederholt, entsteht ein gewöhnlicher Loop nach deinen Tastendrücken. Hat sich der Looper geirrt, drücke gleich danach **Z**, vor dem ersten Overdub: Der Loop nach deinen Tastendrücken kommt zurück.

Mit **festem Tempo** bleibt der Loop eine ganze Zahl von Takten auf dem Metronomraster: Spiele ein eintaktiges Riff dreimal, und ein Takt bleibt übrig. Auf SYNC-Spuren funktioniert es genauso, nur mit Zyklen statt Takten.

**Wie gleichmäßig du spielst.** Die Liste „Spiel: …“ unter dem Schalter legt fest, wie streng Wiederholungen verglichen werden. Sie gilt für den Smart Loop und für „Loop aus Gespieltem“:

| Stufe | Für wen |
|---|---|
| **gleichmäßig** (Standard) | Noten etwa ±15 ms um den Schlag; eine Wiederholung muss auf jedem 2-Sekunden-Abschnitt passen, nicht nur im Mittel |
| **locker** | sehr ungleichmäßiges Spiel (etwa ±18 ms); wie in früheren Versionen |
| **sehr gleichmäßig** | etwa ±8 ms; am strengsten, der zweite Durchgang darf höchstens 60 ms vom ersten abweichen |

Ein falscher Loop ist schlimmer als ein verpasster: Du musst ihn bemerken und rückgängig machen, während ein verpasster die Aufnahme einfach so lässt, wie du gedrückt hast. Darum ist „gleichmäßig“ der Standard. Der Reiter **Timing** bewertet jede Aufnahme mit denselben Worten: Steht dort etwas Schlechteres als „gleichmäßig“, wähle „locker“.

### Loop aus Gespieltem

Du musst die Aufnahme nicht vorher starten: Spiele eine Phrase ein paarmal und drücke **C** (oder die Taste). Der Looper findet die Phrase in den letzten Sekunden deines Spiels (bis zu 12 s pro Phrase) und macht daraus einen Loop auf der gewählten oder der ersten freien Spur. Der Loop spielt sofort im Takt weiter. Laufen schon Loops, werden die letzten ganzen Zyklen auf ihrem Raster genommen. Diese Aktion lässt sich auch auf eine Fußschalter- oder MIDI-Taste legen.

## Das CODE-Feld

![CODE-Feld](../images/de/amp.png)

| Nr. | Was es ist |
|---|---|
| 1 | Das aktuelle Preset: Nummer, Name, Amp-Modell, Endstufe und Box. |
| 2 | **◀ ▶** und die Liste wechseln die Presets (auch **Bild↑ / Bild↓**). |
| 3 | **✎ PRESET-EDITOR** (Taste **E**) — siehe unten. |
| 4 | Die Regler des Presets. |
| 5 | Effekte: Ein Klick schaltet den Block am Amp ein oder aus. |
| 6 | **Dem Loop-Tempo folgen**: Die Delay-Zeit des CODE folgt dem Tempo des Loops; wähle den Notenwert („Note“). |
| 7 | **Amp auf das Preset der Spur umschalten**: Der Amp schaltet auf das Preset der Spur, wenn du darauf aufnimmst oder sie auswählst. |
| 8 | **⟳** verbindet neu mit dem Amp und liest seine Presets neu ein. |

Der Looper ändert den Klang „live“, wie die Regler am Amp. In den Speicher des Amps schreibt er **nur**, wenn du im Editor ein Preset speicherst.

## Preset-Editor

![Preset-Editor](../images/de/editor.png)

| Nr. | Was es ist |
|---|---|
| 1 | **AMP**: die 100 Speicherplätze des Amps (▶ — der gerade klingende); ein Klick schaltet den Amp darauf um. **DATEI**: die Presets einer geöffneten Datei. |
| 2 | Name des Presets und woher es stammt; „● geändert, nicht gespeichert“, wenn es ungespeicherte Änderungen gibt. |
| 3 | **Live am Amp**: Jede Änderung klingt sofort am Amp; in einen Speicherplatz wird nichts geschrieben. |
| 4 | **💾 In Datei…** — das Preset als `.codepreset` (lesbares JSON) oder `.syx` speichern. |
| 5 | **⇧ IN DEN AMP…** — das Preset in einen Speicherplatz des Amps schreiben. Vor dem ersten Speichern werden alle 100 Presets in `%APPDATA%\CodeLooper\code-backups` gesichert; danach wird der Platz zurückgelesen und Byte für Byte verglichen. |
| 6 | Die Signalkette: Ein Klick auf einen Block zeigt seine Regler, sein Lämpchen schaltet ihn ein und aus. |
| 7 | Der Amp: Modell, Gain, Bass, Middle, Treble, Volume, Gate, Endstufe (Presence, Resonance) und Box. |
| 8 | Die Effekte: Typ und alle Parameter mit ihren echten Namen; das Delay hat **TAP**. |
| 9 | **⟳ Alles aus dem Amp lesen**, **⇩ Alle 100 in eine Datei speichern…**, **📂 Preset-Datei öffnen…** (`.codepreset`, `.codebank`, `.syx`). Eine ganze Datei lässt sich zurück in den Amp schreiben — so stellst du eine Sicherung wieder her. |

Regler: nach oben und unten ziehen (mit **Umschalt** feiner), Mausrad, Pfeiltasten; ein Doppelklick setzt den Mittelwert. Das Fenster ist nicht modal: Looper und Fußschalter arbeiten weiter, solange es offen ist.

## Stimmgerät

![Stimmgerät](../images/de/tuner.png)

Drücken Sie oben **Stimmgerät**, die Taste **T** oder einen Fußschalter-Taster, dem Sie „Stimmgerät (öffnen / schließen)“ zugewiesen haben. Das Stimmgerät öffnet sich über den Spuren; **T**, **Esc** oder **✕** schließen es. Die Loops spielen weiter, und an den Amp wird nichts gesendet.

| Nr. | Was es ist |
|---|---|
| 1 | Der Zielton mit Oktave; darunter die Saite, die Frequenz in Hz und die Abweichung in Cent (¢, ein Hundertstel Halbton). |
| 2 | Die Nadel: links der Mitte zu tief, rechts zu hoch; die grüne Zone ist ±2 Cent. Darunter das Stroboskop: Seine Streifen laufen in Richtung der Abweichung, umso schneller, je weiter die Saite daneben liegt, und stehen still, wenn sie stimmt – so sieht man sogar Bruchteile eines Cents. |
| 3 | Die Saiten der Stimmung: Die gerade gestimmte ist umrahmt, und eine Saite, die eine halbe Sekunde lang gestimmt war, bekommt ein ✓. |
| 4 | Die Stimmung: Chromatisch (jeder Ton), Standard, Drop D, Halbton tiefer, Ganzton tiefer, Drop C, DADGAD, Open G, Open D, 7-Saiter. In einer Stimmung nennt das Stimmgerät die nächste Saite, auch wenn sie einen Ganzton entfernt ist; chromatisch zeigt jeden Ton. |
| 5 | Kammerton **A4**: **−** / **+** von 410 bis 470 Hz; ein Doppelklick stellt 440 wieder her. |
| 6 | Notennamen: C D E oder Do Re Mi. |
| 7 | Schließt das Stimmgerät. |

Das Stimmgerät hört den Klang, den der Amp über USB schickt – nach seinem Verstärkermodell und den Effekten. Auf cleanen und verzerrten Presets misst es gleich genau, auf Bruchteile eines Cents, aber Chorus, Flanger, Vibrato und Pitch-Effekte lassen die Nadel wandern: Wählen Sie zum Stimmen ein cleanes Preset oder schalten Sie diese Effekte aus. Schlagen Sie eine Saite nach der anderen an und lassen Sie sie klingen. Ein harter Anschlag lässt die Saite ein, zwei Sekunden lang zu hoch klingen (die tiefe E-Saite um bis zu 30 Cent): Das Stimmgerät nennt sie erst gestimmt, wenn die Tonhöhe stillsteht – schlagen Sie also sanft an oder stimmen Sie auf die Höhe, bei der sie zur Ruhe kommt.

## Fußschalter & MIDI

![Fußschalter & MIDI](../images/de/footswitch.png)

| Nr. | Was es ist |
|---|---|
| 1 | Die Zuweisungen: welche Taste oder MIDI-Nachricht was tut. |
| 2 | **Standard: CODE-Fußschalter (SWITCH-Modus)** stellt die Standardbelegung unten wieder her. |
| 3 | Neue Zuweisung: Aktion und Spur wählen, dann **Zuweisen: Taster drücken…** und die Taste am Fußschalter oder Controller drücken. |

Die Standardbelegung für den Fußschalter im **SWITCH-Modus**:

| Taste | Effekt darauf (Standard) | MIDI vom CODE | Looper-Aktion |
|---|---|---|---|
| 1 | Pedal | CC 75 | Aufnahme / Overdub / Wiedergabe |
| 2 | Mod | CC 85 | Stopp (zweimal schnell — Spur löschen) |
| 3 | Delay | CC 103 | Nächste Spur (und ihr CODE-Preset) |
| — | Reverb, falls auf eine Taste gelegt | CC 108 | Rückgängig / Wiederherstellen |

Die vierte Taste sendet nichts über USB: Sie wechselt die Bank und verlässt den SWITCH-Modus.

Der Looper erkennt eine Taste an dem Effekt, den sie schaltet. Weil der Druck diesen Effekt auch am Amp schaltet, schaltet ihn der Looper sofort zurück („CODE-Effekt zurücksetzen“, pro Zuweisung abschaltbar); der Effekt kann für ein paar Millisekunden aufblitzen. Liegen in deinem Preset andere Effekte auf den Tasten, weise sie mit **Zuweisen: Taster drücken…** zu. Der Reiter **MIDI-Monitor** zeigt alles, was der Amp sendet.

## Timing

![Timing](../images/de/timing.png)

Nach jeder Aufnahme (erster Loop oder Overdub) prüft der Looper, wie gleichmäßig gespielt wurde.

| Nr. | Was es ist |
|---|---|
| 1 | Die Aufnahmen (die letzten 30, bis das Programm geschlossen wird). |
| 2 | **±N ms** — wie weit die Noten typischerweise vom Schlag liegen: bis 8 ms „sehr gleichmäßig“, bis 15 „gleichmäßig“, bis 25 „etwas ungleichmäßig“, bis 40 „ungleichmäßig“, darüber „sehr ungleichmäßig“. Darunter: ob du eilst oder schleppst, ob das Tempo wegläuft, ob die Eins des Takts und die Noten zwischen den Schlägen früh oder spät kommen. |
| 3 | Jeder Punkt ist eine Note: oben — spät, unten — früh; die Farbe zeigt den Abstand zum Schlag. Die blaue Linie ist dein eigener Schlag; ist sie geneigt, läuft das Tempo weg. |

Der Schlag ist das Metronom oder die Loops, zu denen du gespielt hast; ohne sie werden die Noten mit deinem eigenen Tempo verglichen. Aufnahmen unter 2,5 s oder mit weniger als 8 Noten werden nicht bewertet. Die Analyse läuft im Hintergrund und ändert nichts an den Loops; sie lässt sich in den Einstellungen abschalten.

## Einstellungen und Kalibrierung

![Einstellungen](../images/de/settings.png)

* **Eingang (Gitarrenaufnahme)** und **Ausgang (Loop-Wiedergabe)** — das USB-Audio des Amps (Windows nennt es „Digitale Audioschnittstelle (CODE)“ oder ähnlich).
* **WASAPI-Modus**: **Gemeinsam** oder **Exklusiv**. Die geringste Latenz bietet der exklusive Modus mit 3–5 ms **Puffer** (am CODE 50: Eingang ≈2 ms, Ausgang ≈3 ms); andere Programme können dann nicht über den CODE spielen.
* **Latenzkorrektur, ms** setzt die Kalibrierung; **Software-Eingangsmonitoring** braucht man meist nicht — der CODE klingt selbst.
* **Spuren** (bis 8), **Max. Looplänge** (bis 8 min), **Rückgängig-Stufen**.
* **Zweimal Stopp löscht die Spur**, **Loops automatisch speichern**, **Timing jeder Aufnahme prüfen** — standardmäßig an.
* **CODE-MIDI-Port**, **CODE-MIDI-Kanal**, **Fußschalter-Latenz, ms**, **Zusätzlicher MIDI-Controller**.

![Kalibrierung](../images/de/calibration.png)

Die USB-Latenz misst das Programm selbst; nur die Verzögerung der Wandler im Amp sieht Windows nicht. Drücke **Kalibrieren**, dämpfe die Saiten mit der Greifhand, drücke **Start** und schlage die Saiten im Takt der 14 lauten Klicks an. Dann **Übernehmen**. Die Korrektur wird für jedes Gerät und jeden Modus getrennt gespeichert.

## Sessions, Aufnahmen, automatisches Speichern

* **Speichern** schreibt jede Spur als WAV (32-bit float) plus `session.json` (Tempo, Lautstärken, CODE-Presets) nach `Dokumente\CODE Looper\Sessions`. **Öffnen** lädt eine Session.
* **WAV-Export** mischt alle Spuren in eine Stereo-WAV-Datei.
* **AUFTRITT** (**P**) nimmt alles auf, was klingt — die Gitarre mit Loops und Schlagzeug — als 24-Bit-WAV nach `Dokumente\CODE Looper\Recordings`. Metronomklicks werden nicht aufgenommen.
* **Automatisches Speichern**: Die Loops werden im Hintergrund gesichert. Nach einem Absturz oder versehentlichen Schließen bietet eine Zeile über den Reitern an, sie zurückzuholen: **Wiederherstellen** oder **Ausblenden**.
* **Löschen lässt sich rückgängig machen**: **Z** holt eine gelöschte Spur samt Schichten zurück, solange darauf nichts Neues aufgenommen wurde.

## Tasten

| Taste | Aktion |
|---|---|
| Leertaste | Aufnahme / Wiedergabe / Overdub |
| O | Overdub ein/aus |
| S / Shift+S | Spur stoppen / alle stoppen |
| Enter | alle abspielen / stoppen |
| R | alle Loops von vorn |
| C | Loop aus Gespieltem |
| Z, Y (Ctrl+Z, Ctrl+Y) | Schicht rückgängig / Schicht wiederherstellen |
| Entf / Shift+Entf | Spur löschen / alles löschen |
| 1…8 / Shift+1…8 | Spur auswählen / Aufnahme auf Spur N |
| ← → Tab | Nachbarspur |
| Bild↑ / Bild↓ | CODE-Preset |
| M | Metronom |
| P | Auftritt aufnehmen |
| T | Stimmgerät (Esc schließt es) |
| E | CODE-Preset-Editor |
| Ctrl+S / Ctrl+O | Speichern / Öffnen |

## Wenn etwas nicht funktioniert

* **„CODE: nicht verbunden“** — prüfe das USB-Kabel, schließe Marshall Gateway und andere Programme, die den MIDI-Port des Amps belegen, drücke **⟳** im CODE-Feld.
* **Kein Ton oder ein Audiofehler** — wähle in den Einstellungen den CODE als Ein- und Ausgang; versuche den Modus **Gemeinsam**; Reiter **Audio** → **Audio neu starten**.
* **Die Loops sind nicht im Takt mit deinem Spiel** — führe die Kalibrierung durch.
* **Der Fußschalter tut nichts** — schalte ihn in den SWITCH-Modus; beobachte den Reiter **MIDI-Monitor**; drücke **Standard: CODE-Fußschalter (SWITCH-Modus)**.
* **Der Smart Loop hat das falsche Stück geschnitten** — drücke sofort **Z**; passiert das oft, wähle in „Spiel: …“ eine strengere Stufe; werden echte Wiederholungen verpasst, eine lockerere.
* **Protokolle** für einen Fehlerbericht: `%APPDATA%\CodeLooper\looper.log` (Befehle und jede Smart-Loop-Entscheidung), `midi-monitor.log`, `error.log`; die letzten Smart-Loop-Aufnahmen liegen in `%APPDATA%\CodeLooper\smart-takes`.
