# CODE Looper — instrukcja

CODE Looper to wielościeżkowy looper dla Windows i Maca (wersja zapoznawcza), który współpracuje bezpośrednio ze wzmacniaczem **Marshall CODE** przez jeden kabel USB: nagrywa gitarę z wejścia USB wzmacniacza, odtwarza pętle przez jego głośnik, przyjmuje polecenia z przełącznika nożnego CODE i przełącza presety oraz efekty wzmacniacza.

## Czego potrzebujesz

* Windows 10 lub 11 i [.NET 9 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/9.0).
* Albo, w wersji zapoznawczej, Mac z macOS 15 lub nowszym: zob. „Na Macu (wersja zapoznawcza)” niżej.
* Wzmacniacz Marshall CODE (sprawdzone na CODE 50) i kabel USB. Sterownik nie jest potrzebny.
* Opcjonalnie: przełącznik nożny PEDL-91009 podłączony do wzmacniacza albo dowolny kontroler MIDI.

## Pierwsze kroki

1. Pobierz program ze strony [Releases](https://github.com/anomalisfree/CODE-Looper/releases) (albo zbuduj go ze źródeł, zob. [README](../../README.md)), rozpakuj w dowolnym folderze i uruchom `CodeLooper.exe`.
2. Włącz wzmacniacz, podłącz go przez USB i uruchom program. Zamknij Marshall Gateway i inne programy, które używają portu MIDI wzmacniacza.
3. Spójrz na dwie kropki u góry (5 na obrazku poniżej): wiersz dźwięku („48 kHz · współdzielony …”) i „CODE: połączony” powinny świecić na zielono.
4. Język interfejsu wybiera się na liście w prawym górnym rogu (3). Zmienia się od razu i jest zapamiętywany.

## Na Macu (wersja zapoznawcza)

Wersja zapoznawcza dla Maca jest na stronie [Releases](https://github.com/anomalisfree/CODE-Looper/releases): ten sam looper w nowym oknie, które Windows dostanie razem z wersją 2.0. Obrazki w tym przewodniku pochodzą z Windows.

* Potrzebny jest macOS 15 Sequoia lub nowszy. Dla Maca z Apple silicon (M1 lub nowszy) pobierz archiwum `mac-arm64`, dla Maca z procesorem Intel — `mac-x64`; otwórz je i przenieś **CODE Looper** do folderu Aplikacje.
* Aplikacja nie jest notaryzowana przez Apple, więc za pierwszym razem macOS odmówi jej otwarcia: zamknij komunikat, otwórz **Ustawienia systemowe → Prywatność i ochrona** i kliknij **Otwórz mimo to**.
* Gdy macOS zapyta o mikrofon, zezwól: tak macOS widzi wejście USB wzmacniacza CODE. Bez tego looper nagrywa ciszę.
* W skrótach klawiszowych Cmd zastępuje Ctrl. **[[main.open]]**, **[[main.save]]** i **[[main.export]]** są też w menu **[[menu.file]]** na pasku menu.
* Na Macu nie ma trybu wyłącznego; **[[settings.buffer]]** ustawia się w oknie **[[main.settings]]** (domyślnie 20 ms).
* Ustawienia, logi i kopie zapasowe presetów są w `~/Library/Application Support/CodeLooper` zamiast w `%APPDATA%\CodeLooper`.
* **[[settings.screenOn]]** i **[[settings.afterSleep]]** w oknie **[[main.settings]]** są włączone: póki looper jest otwarty, ekran nie gaśnie, a po uśpieniu Maca pętle są zatrzymane i dźwięk wraca sam.

## Okno główne

![Okno główne](../images/%LANG%/main.png)

| Nr | Co to jest |
|---|---|
| 1 | **[[main.open]]**, **[[main.save]]** — sesje (każda ścieżka to plik WAV); **[[main.export]]** — wszystkie ścieżki zmiksowane do jednego pliku stereo. |
| 2 | **[[main.calibrate]]** — mierzy opóźnienie, którego program sam nie widzi (zob. „Ustawienia i kalibracja”). |
| 3 | **[[main.settings]]** i język interfejsu. |
| 4 | Wskaźniki wejścia i wyjścia; **[[main.gain]]** — wzmocnienie wejścia, **[[main.loops]]** — głośność wszystkich pętli. |
| 5 | Stan: dźwięk (częstotliwość, tryb, opóźnienia, obciążenie procesora) i wzmacniacz. |
| 6 | Ścieżki. |
| 7 | Panel CODE: bieżący preset wzmacniacza i efekty. |
| 8 | Transport i tryby nagrywania. |
| 9 | Karty: **[[tabs.footswitch]]**, **[[tabs.timing]]**, **[[tabs.midi]]**, **[[tabs.audio]]**, **[[tabs.log]]**, **[[tabs.keys]]**. Na prawo od nazw kart pojawiają się komunikaty loopera. |

## Pierwsza pętla

1. Przełącz przełącznik nożny w **tryb SWITCH** (na wyświetlaczu wzmacniacza numer presetu). W trybie PRESET jego przyciski zmieniają presety i do loopera się nie nadają.
2. Naciśnij **przycisk 1** (albo **spację**): wybrana ścieżka nagrywa. Zagraj frazę.
3. Naciśnij **przycisk 1** jeszcze raz: pętla się zamyka i gra bez przerwy, a ty od razu nagrywasz na nią overdub. Kolejne naciśnięcie kończy overdub i pętla po prostu gra. (Przy drugiej kolejności przycisku, [[flow.playFirst]], pętla najpierw gra, a następne naciśnięcie zaczyna overdub.)
4. **Przycisk 2** zatrzymuje ścieżkę; dwa szybkie naciśnięcia ją czyszczą (cofnięcie ją przywraca).
5. **Przycisk 3** przechodzi do następnej ścieżki: nagraj na niej kolejną partię.

Pierwsza pętla wyznacza **cykl** i tempo. Ścieżki z włączonym **SYNC** dostają długość w całych cyklach (×2, ×3 …) i grają z nim w rytmie.

Gdy włączona jest **[[opt.smartLoop]]** (domyślnie jest włączona), nie trzeba naciskać dokładnie w rytm: zagraj frazę **dwa razy lub więcej** i zamknij nagranie — looper znajdzie, gdzie fraza się powtórzyła, i zostawi dokładnie jedno powtórzenie.

## Ścieżka

![Ścieżka](../images/%LANG%/track.png)

| Nr | Co to jest |
|---|---|
| 1 | Numer ścieżki, stan ([[state.empty]], [[state.recording]], [[state.playing]], [[state.overdubbing]] …) i długość pętli; „×2” — dwa cykle. |
| 2 | Pierścień pokazuje, gdzie jest pętla. Kliknięcie ścieżki ją wybiera. |
| 3 | Duży przycisk pokazuje, co zrobi następne naciśnięcie: **[[btn.record]]**, **[[btn.overdub]]**, **[[btn.play]]**. |
| 4 | **DUB** — overdub wł./wył., **■** — stop (dwa razy: wyczyść), **↶** — cofnij ostatnią warstwę, **↷** — przywróć ją, **✕** — wyczyść ścieżkę. |
| 5 | **[[track.vol]]** — głośność, **[[track.pan]]** — panorama, **FB** — sprzężenie: ile starych warstw zostaje przy każdym overdubie (100% — nic nie wygasa). |
| 6 | **M** — wycisz, **S** — solo, **REV** — odwrotnie, **SYNC** — długość w całych cyklach pierwszej pętli. |
| 7 | Preset CODE ścieżki (**⤓** bierze bieżący preset wzmacniacza): wzmacniacz przełącza się na niego, gdy nagrywasz na ścieżce lub ją wybierasz. Rytm można nagrać na czystym brzmieniu, a solo na przesterze, nie dotykając wzmacniacza. |

## Transport i tryby nagrywania

![Transport](../images/%LANG%/transport.png)

| Nr | Co to jest |
|---|---|
| 1 | **[[transport.playAll]]**, **[[transport.stopAll]]**, **⟲** — wszystkie pętle od początku, **[[transport.clearAll]]**. |
| 2 | **[[transport.tempo]]** i **[[transport.beatsPerCycle]]** (÷2, −, +, ×2); kropki pokazują miarę, niżej — długość cyklu. |
| 3 | **[[opt.recordLength]]**: „[[opt.byPress]]” albo 1, 2, 4, 8, 16 taktów — wtedy nagranie kończy się samo, dokładnie na czas. Pierwsza pętla wymaga do tego stałego tempa. |
| 4 | **[[opt.startOnSound]]**: po naciśnięciu ścieżka czeka na pierwszą nutę; nagranie zaczyna się 5 ms przed jej atakiem. |
| 5 | **[[transport.metronome]]**, miar w takcie, dźwięk — [[metro.click]], [[metro.rock]], [[metro.pop]], [[metro.shuffle]], [[metro.ballad]] — i głośność. Perkusja nie trafia do pętli (wejście USB wzmacniacza przenosi tylko gitarę), ale trafia do nagrania występu. |
| 6 | **[[opt.fixedTempo]]**: pierwsza pętla staje się całą liczbą taktów ustawionego tempa. |
| 7 | **[[opt.countIn]]**: takt kliknięć przed pierwszym nagraniem (tylko przy stałym tempie). |
| 8 | **[[opt.smartLoop]]** i to, jak równo grasz („[[opt.accuracy]] …”) — zob. niżej. |
| 9 | **[[opt.quantize]]**: na ścieżkach od drugiej nagranie zaczyna się i kończy dokładnie na cyklu. |
| 10 | **[[transport.flow]]**: [[flow.dubFirst]] albo [[flow.playFirst]]. |
| 11 | **[[transport.capture]]** (klawisz **C**) — zob. niżej. |
| 12 | **[[perf.caption]]** (klawisz **P**): nagrywa wszystko, co słyszysz, do pliku WAV; **[[perf.folder]]** otwiera folder z nagraniami. |

Pod każdym przełącznikiem jest napisane, co robi; szczegóły — w podpowiedzi. Pomocniki nagrywania (3, 4) są domyślnie wyłączone: dopóki ich nie włączysz, nagrywanie działa jak dawniej.

## Inteligentna pętla

Naciśnij nagrywanie, zagraj frazę dwa razy lub więcej i zamknij nagranie (przycisk 1, Stop albo Overdub). Looper znajdzie, gdzie fraza się powtórzyła, i zostawi dokładnie jedno powtórzenie:

* cięcie wypada tuż przed atakiem nuty, od której zaczyna się fraza, a długość pętli to dokładna odległość między powtórzeniami, więc nie trzeba naciskać dokładnie na miarę;
* pętla gra dalej w rytm tego, co grałeś, nawet jeśli nacisnąłeś za wcześnie lub za późno;
* z frazy wynika liczba miar i tempo; według nich działają metronom i synchronizacja delaya.

Jeśli nic się nie powtórzyło, powstaje zwykła pętla według naciśnięć. Jeśli looper się pomylił, naciśnij **Z** od razu, przed pierwszym overdubem: wróci pętla według naciśnięć.

Przy **stałym tempie** pętla pozostaje całą liczbą taktów na siatce metronomu: zagraj jednotaktowy riff trzy razy, a zostanie jeden takt. Na ścieżkach SYNC tak samo, tylko zamiast taktów cykle.

**Jak równo grasz.** Lista „[[opt.accuracy]] …” pod przełącznikiem określa, jak ściśle porównywane są powtórzenia. Działa dla inteligentnej pętli i dla „[[action.captureRecent]]”:

| Poziom | Dla kogo |
|---|---|
| **[[accuracy.steady]]** (domyślnie) | nuty w granicach około ±15 ms od miary; powtórzenie musi pasować na każdym 2-sekundowym odcinku, nie tylko średnio |
| **[[accuracy.loose]]** | bardzo nierówna gra (około ±18 ms); jak w poprzednich wersjach |
| **[[accuracy.tight]]** | około ±8 ms; najbardziej ścisły, drugie przejście może odbiec od pierwszego najwyżej o 60 ms |

Fałszywa pętla jest gorsza od przeoczonej: trzeba ją zauważyć i cofnąć, a przeoczona po prostu zostawia nagranie tak, jak nacisnąłeś. Dlatego domyślnie ustawione jest „[[accuracy.steady]]”. Karta **[[tabs.timing]]** ocenia każde nagranie tymi samymi słowami: jeśli wychodzi gorzej niż „[[accuracy.steady]]”, wybierz „[[accuracy.loose]]”.

### [[action.captureRecent]]

Nie trzeba wcześniej naciskać nagrywania: zagraj frazę kilka razy i naciśnij **C** (albo przycisk). Looper znajdzie frazę w ostatnich sekundach gry (do 12 s na frazę) i zrobi z niej pętlę na wybranej lub pierwszej wolnej ścieżce. Pętla od razu gra dalej w rytmie. Jeśli pętle już grają, brane są ostatnie całe cykle według ich siatki. Tę akcję można też przypisać do przycisku przełącznika nożnego lub kontrolera MIDI.

## Panel CODE

![Panel CODE](../images/%LANG%/amp.png)

| Nr | Co to jest |
|---|---|
| 1 | Bieżący preset: numer, nazwa, model wzmacniacza, końcówka mocy i kolumna. |
| 2 | **◀ ▶** i lista przełączają presety (także **PageUp / PageDown**). |
| 3 | **[[code.editor]]** (klawisz **E**) — zob. niżej. |
| 4 | Pokrętła presetu. |
| 5 | Efekty: kliknięcie włącza lub wyłącza blok na wzmacniaczu. |
| 6 | **[[code.delaySync]]**: czas delaya CODE podąża za tempem pętli; wybierz wartość nuty („[[code.delayNote]]”). |
| 7 | **[[code.trackPresets]]**: wzmacniacz przełącza się na preset ścieżki, gdy na niej nagrywasz lub ją wybierasz. |
| 8 | **⟳** — połącz ponownie ze wzmacniaczem i odczytaj jego presety od nowa. |

Looper zmienia brzmienie „na żywo”, jak pokrętła na panelu. Do pamięci wzmacniacza zapisuje **tylko** wtedy, gdy zapisujesz preset w edytorze.

## Edytor presetów

![Edytor presetów](../images/%LANG%/editor.png)

| Nr | Co to jest |
|---|---|
| 1 | **[[editor.tabAmp]]**: 100 slotów wzmacniacza (▶ — ten, który teraz brzmi); wybór slotu przełącza na niego wzmacniacz. **[[editor.tabFile]]**: presety otwartego pliku. |
| 2 | Nazwa presetu i skąd pochodzi; „[[editor.dirty]]”, gdy są niezapisane zmiany. |
| 3 | **[[editor.live]]**: każda zmiana od razu brzmi na wzmacniaczu; nic nie jest zapisywane w slocie. |
| 4 | **[[editor.saveFile]]** — zapisz preset jako `.codepreset` (czytelny JSON) lub `.syx`. |
| 5 | **[[editor.store]]** — zapisz preset w slocie wzmacniacza. Przed pierwszym zapisem wszystkie 100 presetów trafia do kopii w `%APPDATA%\CodeLooper\code-backups`; po zapisie slot jest odczytywany i porównywany bajt po bajcie. |
| 6 | Łańcuch sygnału: kliknięcie bloku pokazuje jego pokrętła, lampka go włącza i wyłącza. |
| 7 | Wzmacniacz: model, Gain, Bass, Middle, Treble, Volume, Gate, końcówka mocy (Presence, Resonance) i kolumna. |
| 8 | Efekty: typ i wszystkie parametry pod prawdziwymi nazwami; delay ma **TAP**. |
| 9 | **[[editor.readAll]]**, **[[editor.exportAll]]**, **[[editor.openFile]]** (`.codepreset`, `.codebank`, `.syx`). Cały plik można zapisać z powrotem do wzmacniacza — tak przywraca się kopię zapasową. |

Pokrętła: przeciągaj w górę i w dół (z **Shift** — dokładniej), kółko myszy, strzałki; dwuklik ustawia wartość środkową. Okno nie jest modalne: looper i przełącznik nożny działają, gdy jest otwarte.

## [[main.tuner]]

![Tuner](../images/%LANG%/tuner.png)

Naciśnij **[[main.tuner]]** u góry, klawisz **T** albo przycisk footswitcha z przypisanym „[[action.tuner]]”. Tuner otwiera się nad ścieżkami; **T**, **Esc** lub **✕** go zamyka. Pętle grają dalej, a do wzmacniacza nic nie jest wysyłane.

| Nr | Co to jest |
|---|---|
| 1 | Dźwięk, do którego stroisz, z oktawą; pod nim struna, częstotliwość w hercach i odchyłka w centach (¢, setna część półtonu). |
| 2 | Wskazówka: na lewo od środka — za nisko, na prawo — za wysoko; zielona strefa to ±2 centy. Pod nią stroboskop: paski przesuwają się w stronę odchyłki, tym szybciej, im bardziej struna jest rozstrojona, i stoją w miejscu, gdy jest nastrojona. Widać więc nawet ułamek centa. |
| 3 | Struny stroju: strojona jest w ramce, a struna, która utrzymała strój przez pół sekundy, dostaje ✓. |
| 4 | Strój: [[tuner.t.chromatic]], [[tuner.t.standard]], [[tuner.t.dropD]], [[tuner.t.halfDown]], [[tuner.t.fullDown]], [[tuner.t.dropC]], DADGAD, [[tuner.t.openG]], [[tuner.t.openD]], [[tuner.t.sevenString]]. W stroju tuner podaje najbliższą strunę, nawet gdy brakuje do niej całego tonu; chromatyczny pokazuje każdy dźwięk. |
| 5 | Strój koncertowy **A4**: **−** / **+** od 410 do 470 Hz; dwuklik przywraca 440. |
| 6 | Nazwy dźwięków: C D E albo do-re-mi. |
| 7 | Zamyka tuner. |

Tuner słyszy dźwięk, który wzmacniacz wysyła przez USB — już po modelu wzmacniacza i efektach. Na czystych i przesterowanych presetach mierzy tak samo, z dokładnością do ułamka centa, ale chorus, flanger, vibrato i efekty zmieniające wysokość sprawiają, że wskazówka się waha: do strojenia wybierz czysty preset albo wyłącz te efekty. Graj po jednej strunie i pozwól jej wybrzmieć. Mocne uderzenie na sekundę lub dwie podwyższa strunę (niską E nawet o 30 centów): tuner uznaje ją za nastrojoną dopiero wtedy, gdy wysokość przestaje pływać, więc uderzaj delikatnie albo strój według wysokości, na której się ustali.

## [[tabs.footswitch]]

![Przełącznik nożny i MIDI](../images/%LANG%/footswitch.png)

| Nr | Co to jest |
|---|---|
| 1 | Przypisania: który przycisk lub komunikat MIDI co robi. |
| 2 | **[[foot.standard]]** przywraca standardowy zestaw (poniżej). |
| 3 | Nowe przypisanie: wybierz akcję i ścieżkę, potem **[[foot.learn]]** i naciśnij przycisk przełącznika lub kontrolera. |

Standardowy zestaw dla przełącznika nożnego w **trybie SWITCH**:

| Przycisk | Efekt na nim (domyślnie) | MIDI z CODE | Akcja loopera |
|---|---|---|---|
| 1 | Pedal | CC 75 | [[action.recPlay]] |
| 2 | Mod | CC 85 | [[action.stop]] (dwa razy szybko — wyczyść ścieżkę) |
| 3 | Delay | CC 103 | [[action.nextTrack]] (i jej preset CODE) |
| — | Reverb, jeśli jest na przycisku | CC 108 | [[action.undoRedo]] |

Czwarty przycisk nic nie wysyła przez USB: zmienia bank i wychodzi z trybu SWITCH.

Looper rozpoznaje przycisk po efekcie, który przełącza. Naciśnięcie przełącza też ten efekt na wzmacniaczu, więc looper od razu przełącza go z powrotem („[[foot.revert]]”, można wyłączyć dla każdego przypisania); efekt może mignąć na kilka milisekund. Jeśli w twoim presecie przyciski mają inne efekty, przypisz je przez **[[foot.learn]]**. Karta **[[tabs.midi]]** pokazuje wszystko, co wysyła wzmacniacz.

## [[tabs.timing]]

![Równość gry](../images/%LANG%/timing.png)

Po każdym nagraniu (pierwszej pętli lub overdubie) looper sprawdza, jak równo zostało zagrane.

| Nr | Co to jest |
|---|---|
| 1 | Nagrania (ostatnie 30, do zamknięcia programu). |
| 2 | **±N ms** — jak daleko nuty zwykle odchodzą od miary: do 8 ms „[[timing.v1]]”, do 15 „[[timing.v2]]”, do 25 „[[timing.v3]]”, do 40 „[[timing.v4]]”, dalej „[[timing.v5]]”. Niżej: czy się spieszysz, czy spóźniasz, czy tempo ucieka, czy pierwsza miara taktu i nuty między miarami wypadają wcześniej czy później. |
| 3 | Każda kropka to nuta: wyżej — po mierze, niżej — przed nią; kolor pokazuje, jak daleko od miary. Niebieska linia to twoja własna miara; jeśli jest nachylona, tempo ucieka. |

Miara to metronom albo pętle, do których grałeś; bez nich nuty porównuje się z twoim własnym tempem. Nagrania krótsze niż 2,5 s lub z mniej niż 8 nutami nie są oceniane. Analiza działa w tle i niczego nie zmienia w pętlach; można ją wyłączyć w ustawieniach.

## Ustawienia i kalibracja

![Ustawienia](../images/%LANG%/settings.png)

* **[[settings.input]]** i **[[settings.output]]** — dźwięk USB wzmacniacza (Windows nazywa go „Cyfrowy interfejs audio (CODE)” lub podobnie).
* **[[settings.wasapi]]**: **[[settings.shared]]** albo **[[settings.exclusive]]**. Najmniejsze opóźnienie daje tryb wyłączny z **buforem** 3–5 ms (na CODE 50: wejście ≈2 ms, wyjście ≈3 ms); inne programy nie mogą wtedy grać przez CODE.
* **[[settings.offset]]** ustawia kalibracja; **[[settings.monitor]]** zwykle nie jest potrzebny — CODE gra sam.
* **[[settings.tracks]]** (do 8), **[[settings.maxLoop]]** (do 8 min), **[[settings.undo]]**.
* **[[settings.doubleStop]]**, **[[settings.autosave]]**, **[[settings.timing]]** — domyślnie włączone.
* **[[settings.midiPort]]**, **[[settings.midiChannel]]**, **[[settings.footLatency]]**, **[[settings.extraMidi]]**.

![Kalibracja](../images/%LANG%/calibration.png)

Opóźnienie USB program mierzy sam; Windows nie widzi tylko opóźnienia przetworników wewnątrz wzmacniacza. Naciśnij **[[main.calibrate]]**, wycisz struny dłonią ręki na gryfie, naciśnij **[[cal.start]]** i uderzaj w struny w rytm 14 głośnych kliknięć. Potem naciśnij **[[common.apply]]**. Poprawka jest zapamiętywana osobno dla każdego urządzenia i trybu.

## Sesje, nagrania, autozapis

* **[[main.save]]** zapisuje każdą ścieżkę jako WAV (32-bit float) oraz `session.json` (tempo, głośności, presety CODE) w `Dokumenty\CODE Looper\Sessions`. **[[main.open]]** wczytuje sesję.
* **[[main.export]]** miksuje wszystkie ścieżki do jednego pliku WAV stereo.
* **[[perf.caption]]** (**P**) nagrywa wszystko, co brzmi — gitarę razem z pętlami i perkusją — do pliku WAV 24 bit w `Dokumenty\CODE Looper\Recordings`. Kliknięcia metronomu nie są nagrywane.
* **Autozapis**: pętle zapisują się w tle. Po awarii lub przypadkowym zamknięciu nad kartami pojawia się wiersz, który proponuje je przywrócić: **[[autosave.restore]]** albo **[[autosave.hide]]**.
* **Czyszczenie można cofnąć**: **Z** przywraca wyczyszczoną ścieżkę z warstwami, dopóki nie nagrasz na niej czegoś nowego.

## Klawisze

| Klawisz | Akcja |
|---|---|
| Spacja | [[keys.recPlay]] |
| O | [[keys.overdub]] |
| S / Shift+S | [[keys.stopTrack]] / [[keys.stopAll]] |
| Enter | [[keys.playStopAll]] |
| R | [[keys.restart]] |
| C | [[keys.capture]] |
| Z, Y (Ctrl+Z, Ctrl+Y) | [[keys.undo]] / [[keys.redo]] |
| Delete / Shift+Delete | [[keys.clear]] / [[keys.clearAll]] |
| 1…8 / Shift+1…8 | [[keys.select]] / [[keys.recordOn]] |
| ← → Tab | [[keys.neighbour]] |
| PageUp / PageDown | [[keys.preset]] |
| M | [[keys.metronome]] |
| P | [[keys.performance]] |
| T | [[keys.tuner]] |
| E | [[keys.editor]] |
| Ctrl+S / Ctrl+O | [[main.save]] / [[main.open]] |

## Gdy coś nie działa

* **„[[code.notConnected]]”** — sprawdź kabel USB, zamknij Marshall Gateway i inne programy używające portu MIDI wzmacniacza, naciśnij **⟳** w panelu CODE.
* **Brak dźwięku lub błąd dźwięku** — w ustawieniach wybierz CODE jako wejście i wyjście; spróbuj trybu **[[settings.shared]]**; karta **[[tabs.audio]]** → **[[audio.restart]]**.
* **Pętle nie trzymają rytmu z twoją grą** — wykonaj kalibrację.
* **Przełącznik nożny nic nie robi** — przełącz go w tryb SWITCH; zajrzyj na kartę **[[tabs.midi]]**; naciśnij **[[foot.standard]]**.
* **Inteligentna pętla wycięła nie ten fragment** — od razu naciśnij **Z**; jeśli zdarza się to często, wybierz w „[[opt.accuracy]] …” poziom ściślejszy; jeśli prawdziwe powtórzenia nie są znajdowane — luźniejszy.
* **Dzienniki** do zgłoszenia błędu: `%APPDATA%\CodeLooper\looper.log` (polecenia i każda decyzja inteligentnej pętli), `midi-monitor.log`, `error.log`; ostatnie nagrania inteligentnej pętli są w `%APPDATA%\CodeLooper\smart-takes`.
