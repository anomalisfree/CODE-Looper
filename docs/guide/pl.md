# CODE Looper — instrukcja

[English](en.md) · [Русский](ru.md) · [Українська](uk.md) · **Polski** · [Deutsch](de.md) · [Français](fr.md) · [Español](es.md) · [Português (Brasil)](pt.md) · [Italiano](it.md) · [日本語](ja.md) · [中文 (简体)](zh.md)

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
* W skrótach klawiszowych Cmd zastępuje Ctrl. **Otwórz**, **Zapisz** i **Eksport WAV** są też w menu **Plik** na pasku menu.
* Na Macu nie ma trybu wyłącznego; **Bufor** ustawia się w oknie **Ustawienia** (domyślnie 20 ms).
* Ustawienia, logi i kopie zapasowe presetów są w `~/Library/Application Support/CodeLooper` zamiast w `%APPDATA%\CodeLooper`.
* **Nie wygaszaj ekranu** i **Przywracaj dźwięk po uśpieniu** w oknie **Ustawienia** są włączone: póki looper jest otwarty, ekran nie gaśnie, a po uśpieniu Maca pętle są zatrzymane i dźwięk wraca sam.

## Okno główne

![Okno główne](../images/pl/main.png)

| Nr | Co to jest |
|---|---|
| 1 | **Otwórz**, **Zapisz** — sesje (każda ścieżka to plik WAV); **Eksport WAV** — wszystkie ścieżki zmiksowane do jednego pliku stereo. |
| 2 | **Kalibracja** — mierzy opóźnienie, którego program sam nie widzi (zob. „Ustawienia i kalibracja”). |
| 3 | **Ustawienia** i język interfejsu. |
| 4 | Wskaźniki wejścia i wyjścia; **WZMOC.** — wzmocnienie wejścia, **PĘTLE** — głośność wszystkich pętli. |
| 5 | Stan: dźwięk (częstotliwość, tryb, opóźnienia, obciążenie procesora) i wzmacniacz. |
| 6 | Ścieżki. |
| 7 | Panel CODE: bieżący preset wzmacniacza i efekty. |
| 8 | Transport i tryby nagrywania. |
| 9 | Karty: **Przełącznik nożny i MIDI**, **Równość gry**, **Monitor MIDI**, **Audio**, **Dziennik**, **Klawisze**. Na prawo od nazw kart pojawiają się komunikaty loopera. |

## Pierwsza pętla

1. Przełącz przełącznik nożny w **tryb SWITCH** (na wyświetlaczu wzmacniacza numer presetu). W trybie PRESET jego przyciski zmieniają presety i do loopera się nie nadają.
2. Naciśnij **przycisk 1** (albo **spację**): wybrana ścieżka nagrywa. Zagraj frazę.
3. Naciśnij **przycisk 1** jeszcze raz: pętla się zamyka i gra bez przerwy, a ty od razu nagrywasz na nią overdub. Kolejne naciśnięcie kończy overdub i pętla po prostu gra. (Przy drugiej kolejności przycisku, NAGR → GRA → OVERDUB, pętla najpierw gra, a następne naciśnięcie zaczyna overdub.)
4. **Przycisk 2** zatrzymuje ścieżkę; dwa szybkie naciśnięcia ją czyszczą (cofnięcie ją przywraca).
5. **Przycisk 3** przechodzi do następnej ścieżki: nagraj na niej kolejną partię.

Pierwsza pętla wyznacza **cykl** i tempo. Ścieżki z włączonym **SYNC** dostają długość w całych cyklach (×2, ×3 …) i grają z nim w rytmie.

Gdy włączona jest **Inteligentna pętla** (domyślnie jest włączona), nie trzeba naciskać dokładnie w rytm: zagraj frazę **dwa razy lub więcej** i zamknij nagranie — looper znajdzie, gdzie fraza się powtórzyła, i zostawi dokładnie jedno powtórzenie.

## Ścieżka

![Ścieżka](../images/pl/track.png)

| Nr | Co to jest |
|---|---|
| 1 | Numer ścieżki, stan (Pusta, Nagrywanie, Odtwarzanie, Overdub …) i długość pętli; „×2” — dwa cykle. |
| 2 | Pierścień pokazuje, gdzie jest pętla. Kliknięcie ścieżki ją wybiera. |
| 3 | Duży przycisk pokazuje, co zrobi następne naciśnięcie: **● NAGRYWAJ**, **● OVERDUB**, **▶ GRAJ**. |
| 4 | **DUB** — overdub wł./wył., **■** — stop (dwa razy: wyczyść), **↶** — cofnij ostatnią warstwę, **↷** — przywróć ją, **✕** — wyczyść ścieżkę. |
| 5 | **GŁOŚ** — głośność, **PAN** — panorama, **FB** — sprzężenie: ile starych warstw zostaje przy każdym overdubie (100% — nic nie wygasa). |
| 6 | **M** — wycisz, **S** — solo, **REV** — odwrotnie, **SYNC** — długość w całych cyklach pierwszej pętli. |
| 7 | Preset CODE ścieżki (**⤓** bierze bieżący preset wzmacniacza): wzmacniacz przełącza się na niego, gdy nagrywasz na ścieżce lub ją wybierasz. Rytm można nagrać na czystym brzmieniu, a solo na przesterze, nie dotykając wzmacniacza. |

## Transport i tryby nagrywania

![Transport](../images/pl/transport.png)

| Nr | Co to jest |
|---|---|
| 1 | **▶ WSZYSTKO**, **■ WSZYSTKO**, **⟲** — wszystkie pętle od początku, **✕ WSZYSTKO**. |
| 2 | **TEMPO, BPM** i **MIAR W CYKLU** (÷2, −, +, ×2); kropki pokazują miarę, niżej — długość cyklu. |
| 3 | **Długość nagrania**: „po naciśnięciu” albo 1, 2, 4, 8, 16 taktów — wtedy nagranie kończy się samo, dokładnie na czas. Pierwsza pętla wymaga do tego stałego tempa. |
| 4 | **Start od dźwięku**: po naciśnięciu ścieżka czeka na pierwszą nutę; nagranie zaczyna się 5 ms przed jej atakiem. |
| 5 | **METRONOM**, miar w takcie, dźwięk — Kliki, Rock, Pop, Shuffle, Ballada — i głośność. Perkusja nie trafia do pętli (wejście USB wzmacniacza przenosi tylko gitarę), ale trafia do nagrania występu. |
| 6 | **Stałe tempo**: pierwsza pętla staje się całą liczbą taktów ustawionego tempa. |
| 7 | **Takt odliczania**: takt kliknięć przed pierwszym nagraniem (tylko przy stałym tempie). |
| 8 | **Inteligentna pętla** i to, jak równo grasz („gra: …”) — zob. niżej. |
| 9 | **Kwantyzacja**: na ścieżkach od drugiej nagranie zaczyna się i kończy dokładnie na cyklu. |
| 10 | **KOLEJNOŚĆ PRZYCISKU**: NAGR → OVERDUB → GRA albo NAGR → GRA → OVERDUB. |
| 11 | **PĘTLA Z ZAGRANEGO** (klawisz **C**) — zob. niżej. |
| 12 | **WYSTĘP** (klawisz **P**): nagrywa wszystko, co słyszysz, do pliku WAV; **Folder** otwiera folder z nagraniami. |

Pod każdym przełącznikiem jest napisane, co robi; szczegóły — w podpowiedzi. Pomocniki nagrywania (3, 4) są domyślnie wyłączone: dopóki ich nie włączysz, nagrywanie działa jak dawniej.

## Inteligentna pętla

Naciśnij nagrywanie, zagraj frazę dwa razy lub więcej i zamknij nagranie (przycisk 1, Stop albo Overdub). Looper znajdzie, gdzie fraza się powtórzyła, i zostawi dokładnie jedno powtórzenie:

* cięcie wypada tuż przed atakiem nuty, od której zaczyna się fraza, a długość pętli to dokładna odległość między powtórzeniami, więc nie trzeba naciskać dokładnie na miarę;
* pętla gra dalej w rytm tego, co grałeś, nawet jeśli nacisnąłeś za wcześnie lub za późno;
* z frazy wynika liczba miar i tempo; według nich działają metronom i synchronizacja delaya.

Jeśli nic się nie powtórzyło, powstaje zwykła pętla według naciśnięć. Jeśli looper się pomylił, naciśnij **Z** od razu, przed pierwszym overdubem: wróci pętla według naciśnięć.

Przy **stałym tempie** pętla pozostaje całą liczbą taktów na siatce metronomu: zagraj jednotaktowy riff trzy razy, a zostanie jeden takt. Na ścieżkach SYNC tak samo, tylko zamiast taktów cykle.

**Jak równo grasz.** Lista „gra: …” pod przełącznikiem określa, jak ściśle porównywane są powtórzenia. Działa dla inteligentnej pętli i dla „Pętla z zagranego”:

| Poziom | Dla kogo |
|---|---|
| **równo** (domyślnie) | nuty w granicach około ±15 ms od miary; powtórzenie musi pasować na każdym 2-sekundowym odcinku, nie tylko średnio |
| **swobodnie** | bardzo nierówna gra (około ±18 ms); jak w poprzednich wersjach |
| **bardzo równo** | około ±8 ms; najbardziej ścisły, drugie przejście może odbiec od pierwszego najwyżej o 60 ms |

Fałszywa pętla jest gorsza od przeoczonej: trzeba ją zauważyć i cofnąć, a przeoczona po prostu zostawia nagranie tak, jak nacisnąłeś. Dlatego domyślnie ustawione jest „równo”. Karta **Równość gry** ocenia każde nagranie tymi samymi słowami: jeśli wychodzi gorzej niż „równo”, wybierz „swobodnie”.

### Pętla z zagranego

Nie trzeba wcześniej naciskać nagrywania: zagraj frazę kilka razy i naciśnij **C** (albo przycisk). Looper znajdzie frazę w ostatnich sekundach gry (do 12 s na frazę) i zrobi z niej pętlę na wybranej lub pierwszej wolnej ścieżce. Pętla od razu gra dalej w rytmie. Jeśli pętle już grają, brane są ostatnie całe cykle według ich siatki. Tę akcję można też przypisać do przycisku przełącznika nożnego lub kontrolera MIDI.

## Panel CODE

![Panel CODE](../images/pl/amp.png)

| Nr | Co to jest |
|---|---|
| 1 | Bieżący preset: numer, nazwa, model wzmacniacza, końcówka mocy i kolumna. |
| 2 | **◀ ▶** i lista przełączają presety (także **PageUp / PageDown**). |
| 3 | **✎ EDYTOR PRESETÓW** (klawisz **E**) — zob. niżej. |
| 4 | Pokrętła presetu. |
| 5 | Efekty: kliknięcie włącza lub wyłącza blok na wzmacniaczu. |
| 6 | **Dopasuj do tempa pętli**: czas delaya CODE podąża za tempem pętli; wybierz wartość nuty („Nuta”). |
| 7 | **Przełączaj wzmacniacz na preset ścieżki**: wzmacniacz przełącza się na preset ścieżki, gdy na niej nagrywasz lub ją wybierasz. |
| 8 | **⟳** — połącz ponownie ze wzmacniaczem i odczytaj jego presety od nowa. |

Looper zmienia brzmienie „na żywo”, jak pokrętła na panelu. Do pamięci wzmacniacza zapisuje **tylko** wtedy, gdy zapisujesz preset w edytorze.

## Edytor presetów

![Edytor presetów](../images/pl/editor.png)

| Nr | Co to jest |
|---|---|
| 1 | **WZMACNIACZ**: 100 slotów wzmacniacza (▶ — ten, który teraz brzmi); wybór slotu przełącza na niego wzmacniacz. **PLIK**: presety otwartego pliku. |
| 2 | Nazwa presetu i skąd pochodzi; „● zmieniony, niezapisany”, gdy są niezapisane zmiany. |
| 3 | **Od razu we wzmacniaczu**: każda zmiana od razu brzmi na wzmacniaczu; nic nie jest zapisywane w slocie. |
| 4 | **💾 Do pliku…** — zapisz preset jako `.codepreset` (czytelny JSON) lub `.syx`. |
| 5 | **⇧ DO WZMACNIACZA…** — zapisz preset w slocie wzmacniacza. Przed pierwszym zapisem wszystkie 100 presetów trafia do kopii w `%APPDATA%\CodeLooper\code-backups`; po zapisie slot jest odczytywany i porównywany bajt po bajcie. |
| 6 | Łańcuch sygnału: kliknięcie bloku pokazuje jego pokrętła, lampka go włącza i wyłącza. |
| 7 | Wzmacniacz: model, Gain, Bass, Middle, Treble, Volume, Gate, końcówka mocy (Presence, Resonance) i kolumna. |
| 8 | Efekty: typ i wszystkie parametry pod prawdziwymi nazwami; delay ma **TAP**. |
| 9 | **⟳ Odczytaj wszystko ze wzmacniacza**, **⇩ Zapisz wszystkie 100 do pliku…**, **📂 Otwórz plik presetów…** (`.codepreset`, `.codebank`, `.syx`). Cały plik można zapisać z powrotem do wzmacniacza — tak przywraca się kopię zapasową. |

Pokrętła: przeciągaj w górę i w dół (z **Shift** — dokładniej), kółko myszy, strzałki; dwuklik ustawia wartość środkową. Okno nie jest modalne: looper i przełącznik nożny działają, gdy jest otwarte.

## Tuner

![Tuner](../images/pl/tuner.png)

Naciśnij **Tuner** u góry, klawisz **T** albo przycisk footswitcha z przypisanym „Tuner (otwórz / zamknij)”. Tuner otwiera się nad ścieżkami; **T**, **Esc** lub **✕** go zamyka. Pętle grają dalej, a do wzmacniacza nic nie jest wysyłane.

| Nr | Co to jest |
|---|---|
| 1 | Dźwięk, do którego stroisz, z oktawą; pod nim struna, częstotliwość w hercach i odchyłka w centach (¢, setna część półtonu). |
| 2 | Wskazówka: na lewo od środka — za nisko, na prawo — za wysoko; zielona strefa to ±2 centy. Pod nią stroboskop: paski przesuwają się w stronę odchyłki, tym szybciej, im bardziej struna jest rozstrojona, i stoją w miejscu, gdy jest nastrojona. Widać więc nawet ułamek centa. |
| 3 | Struny stroju: strojona jest w ramce, a struna, która utrzymała strój przez pół sekundy, dostaje ✓. |
| 4 | Strój: Chromatyczny (dowolny dźwięk), Standardowy, Drop D, O pół tonu niżej, O cały ton niżej, Drop C, DADGAD, Otwarty G (Open G), Otwarty D (Open D), 7-strunowa. W stroju tuner podaje najbliższą strunę, nawet gdy brakuje do niej całego tonu; chromatyczny pokazuje każdy dźwięk. |
| 5 | Strój koncertowy **A4**: **−** / **+** od 410 do 470 Hz; dwuklik przywraca 440. |
| 6 | Nazwy dźwięków: C D E albo do-re-mi. |
| 7 | Zamyka tuner. |

Tuner słyszy dźwięk, który wzmacniacz wysyła przez USB — już po modelu wzmacniacza i efektach. Na czystych i przesterowanych presetach mierzy tak samo, z dokładnością do ułamka centa, ale chorus, flanger, vibrato i efekty zmieniające wysokość sprawiają, że wskazówka się waha: do strojenia wybierz czysty preset albo wyłącz te efekty. Graj po jednej strunie i pozwól jej wybrzmieć. Mocne uderzenie na sekundę lub dwie podwyższa strunę (niską E nawet o 30 centów): tuner uznaje ją za nastrojoną dopiero wtedy, gdy wysokość przestaje pływać, więc uderzaj delikatnie albo strój według wysokości, na której się ustali.

## Przełącznik nożny i MIDI

![Przełącznik nożny i MIDI](../images/pl/footswitch.png)

| Nr | Co to jest |
|---|---|
| 1 | Przypisania: który przycisk lub komunikat MIDI co robi. |
| 2 | **Domyślne: przełącznik nożny CODE (tryb SWITCH)** przywraca standardowy zestaw (poniżej). |
| 3 | Nowe przypisanie: wybierz akcję i ścieżkę, potem **Przypisz: naciśnij przycisk…** i naciśnij przycisk przełącznika lub kontrolera. |

Standardowy zestaw dla przełącznika nożnego w **trybie SWITCH**:

| Przycisk | Efekt na nim (domyślnie) | MIDI z CODE | Akcja loopera |
|---|---|---|---|
| 1 | Pedal | CC 75 | Nagrywanie / Overdub / Odtw. |
| 2 | Mod | CC 85 | Stop (dwa razy szybko — wyczyść ścieżkę) |
| 3 | Delay | CC 103 | Następna ścieżka (i jej preset CODE) |
| — | Reverb, jeśli jest na przycisku | CC 108 | Cofnij / przywróć |

Czwarty przycisk nic nie wysyła przez USB: zmienia bank i wychodzi z trybu SWITCH.

Looper rozpoznaje przycisk po efekcie, który przełącza. Naciśnięcie przełącza też ten efekt na wzmacniaczu, więc looper od razu przełącza go z powrotem („Przywracaj efekt CODE”, można wyłączyć dla każdego przypisania); efekt może mignąć na kilka milisekund. Jeśli w twoim presecie przyciski mają inne efekty, przypisz je przez **Przypisz: naciśnij przycisk…**. Karta **Monitor MIDI** pokazuje wszystko, co wysyła wzmacniacz.

## Równość gry

![Równość gry](../images/pl/timing.png)

Po każdym nagraniu (pierwszej pętli lub overdubie) looper sprawdza, jak równo zostało zagrane.

| Nr | Co to jest |
|---|---|
| 1 | Nagrania (ostatnie 30, do zamknięcia programu). |
| 2 | **±N ms** — jak daleko nuty zwykle odchodzą od miary: do 8 ms „bardzo równo”, do 15 „równo”, do 25 „trochę nierówno”, do 40 „nierówno”, dalej „bardzo nierówno”. Niżej: czy się spieszysz, czy spóźniasz, czy tempo ucieka, czy pierwsza miara taktu i nuty między miarami wypadają wcześniej czy później. |
| 3 | Każda kropka to nuta: wyżej — po mierze, niżej — przed nią; kolor pokazuje, jak daleko od miary. Niebieska linia to twoja własna miara; jeśli jest nachylona, tempo ucieka. |

Miara to metronom albo pętle, do których grałeś; bez nich nuty porównuje się z twoim własnym tempem. Nagrania krótsze niż 2,5 s lub z mniej niż 8 nutami nie są oceniane. Analiza działa w tle i niczego nie zmienia w pętlach; można ją wyłączyć w ustawieniach.

## Ustawienia i kalibracja

![Ustawienia](../images/pl/settings.png)

* **Wejście (nagrywanie gitary)** i **Wyjście (odtwarzanie pętli)** — dźwięk USB wzmacniacza (Windows nazywa go „Cyfrowy interfejs audio (CODE)” lub podobnie).
* **Tryb WASAPI**: **Współdzielony** albo **Wyłączny**. Najmniejsze opóźnienie daje tryb wyłączny z **buforem** 3–5 ms (na CODE 50: wejście ≈2 ms, wyjście ≈3 ms); inne programy nie mogą wtedy grać przez CODE.
* **Korekta opóźnienia, ms** ustawia kalibracja; **Programowy odsłuch wejścia** zwykle nie jest potrzebny — CODE gra sam.
* **Ścieżki** (do 8), **Maks. długość pętli** (do 8 min), **Poziomy cofania**.
* **Dwa razy „Stop” czyści ścieżkę**, **Autozapis pętli**, **Analizuj równość każdego nagrania** — domyślnie włączone.
* **Port MIDI CODE**, **Kanał MIDI CODE**, **Opóźnienie przełącznika, ms**, **Dodatkowy kontroler MIDI**.

![Kalibracja](../images/pl/calibration.png)

Opóźnienie USB program mierzy sam; Windows nie widzi tylko opóźnienia przetworników wewnątrz wzmacniacza. Naciśnij **Kalibracja**, wycisz struny dłonią ręki na gryfie, naciśnij **Start** i uderzaj w struny w rytm 14 głośnych kliknięć. Potem naciśnij **Zastosuj**. Poprawka jest zapamiętywana osobno dla każdego urządzenia i trybu.

## Sesje, nagrania, autozapis

* **Zapisz** zapisuje każdą ścieżkę jako WAV (32-bit float) oraz `session.json` (tempo, głośności, presety CODE) w `Dokumenty\CODE Looper\Sessions`. **Otwórz** wczytuje sesję.
* **Eksport WAV** miksuje wszystkie ścieżki do jednego pliku WAV stereo.
* **WYSTĘP** (**P**) nagrywa wszystko, co brzmi — gitarę razem z pętlami i perkusją — do pliku WAV 24 bit w `Dokumenty\CODE Looper\Recordings`. Kliknięcia metronomu nie są nagrywane.
* **Autozapis**: pętle zapisują się w tle. Po awarii lub przypadkowym zamknięciu nad kartami pojawia się wiersz, który proponuje je przywrócić: **Przywróć** albo **Ukryj**.
* **Czyszczenie można cofnąć**: **Z** przywraca wyczyszczoną ścieżkę z warstwami, dopóki nie nagrasz na niej czegoś nowego.

## Klawisze

| Klawisz | Akcja |
|---|---|
| Spacja | nagrywanie / odtwarzanie / overdub |
| O | overdub wł./wył. |
| S / Shift+S | zatrzymaj ścieżkę / zatrzymaj wszystko |
| Enter | odtwórz / zatrzymaj wszystko |
| R | wszystkie pętle od początku |
| C | pętla z zagranego |
| Z, Y (Ctrl+Z, Ctrl+Y) | cofnij warstwę / przywróć warstwę |
| Delete / Shift+Delete | wyczyść ścieżkę / wyczyść wszystko |
| 1…8 / Shift+1…8 | wybierz ścieżkę / nagrywanie na ścieżce N |
| ← → Tab | sąsiednia ścieżka |
| PageUp / PageDown | preset CODE |
| M | metronom |
| P | nagranie występu |
| T | tuner (Esc go zamyka) |
| E | edytor presetów CODE |
| Ctrl+S / Ctrl+O | Zapisz / Otwórz |

## Gdy coś nie działa

* **„CODE: niepołączony”** — sprawdź kabel USB, zamknij Marshall Gateway i inne programy używające portu MIDI wzmacniacza, naciśnij **⟳** w panelu CODE.
* **Brak dźwięku lub błąd dźwięku** — w ustawieniach wybierz CODE jako wejście i wyjście; spróbuj trybu **Współdzielony**; karta **Audio** → **Uruchom audio ponownie**.
* **Pętle nie trzymają rytmu z twoją grą** — wykonaj kalibrację.
* **Przełącznik nożny nic nie robi** — przełącz go w tryb SWITCH; zajrzyj na kartę **Monitor MIDI**; naciśnij **Domyślne: przełącznik nożny CODE (tryb SWITCH)**.
* **Inteligentna pętla wycięła nie ten fragment** — od razu naciśnij **Z**; jeśli zdarza się to często, wybierz w „gra: …” poziom ściślejszy; jeśli prawdziwe powtórzenia nie są znajdowane — luźniejszy.
* **Dzienniki** do zgłoszenia błędu: `%APPDATA%\CodeLooper\looper.log` (polecenia i każda decyzja inteligentnej pętli), `midi-monitor.log`, `error.log`; ostatnie nagrania inteligentnej pętli są w `%APPDATA%\CodeLooper\smart-takes`.
