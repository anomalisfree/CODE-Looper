# CODE Looper — guida all'uso

CODE Looper è un looper multitraccia per Windows e Mac (anteprima) che lavora direttamente con un amplificatore **Marshall CODE** tramite un solo cavo USB: registra la chitarra dall'ingresso USB dell'amplificatore, suona i loop dal suo altoparlante, riceve i comandi della pedaliera CODE e cambia i preset e gli effetti dell'amplificatore.

## Cosa serve

* Windows 10 o 11 e il [.NET 9 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/9.0).
* Oppure, in anteprima, un Mac con macOS 15 o successivo: vedi «Su Mac (anteprima)» più sotto.
* Un amplificatore Marshall CODE (provato sul CODE 50) e un cavo USB. Non serve nessun driver.
* Facoltativo: la pedaliera PEDL-91009 collegata all'amplificatore, o un qualsiasi controller MIDI.

## Per iniziare

1. Scarica il programma dalla pagina [Releases](https://github.com/anomalisfree/CODE-Looper/releases) (oppure compilalo dai sorgenti, vedi il [README](../../README.md)), estrailo in una cartella qualsiasi e avvia `CodeLooper.exe`.
2. Accendi l'amplificatore, collegalo via USB e avvia il programma. Chiudi Marshall Gateway e gli altri programmi che usano la porta MIDI dell'amplificatore.
3. Guarda i due indicatori in alto (5 nell'immagine qui sotto): la riga dell'audio («48 kHz · condivisa …») e «CODE: connesso» devono essere verdi.
4. La lingua dell'interfaccia si sceglie nell'elenco in alto a destra (3). Cambia subito e viene ricordata.

## Su Mac (anteprima)

Un'anteprima per Mac è sulla pagina [Releases](https://github.com/anomalisfree/CODE-Looper/releases): lo stesso looper in una finestra nuova, che anche Windows riceverà con la versione 2.0. Le immagini di questa guida vengono da Windows.

* Serve macOS 15 Sequoia o successivo. Scarica l'archivio `mac-arm64` per un Mac con Apple silicon (M1 o successivo) o `mac-x64` per un Mac Intel; aprilo e sposta **CODE Looper** in Applicazioni.
* L'app non è notarizzata da Apple, quindi la prima volta macOS si rifiuta di aprirla: chiudi il messaggio, apri **Impostazioni di Sistema → Privacy e sicurezza** e fai clic su **Apri comunque**.
* Consenti il microfono quando macOS lo chiede: è così che macOS vede l'ingresso USB del CODE. Senza questo permesso il looper registra silenzio.
* Nelle scorciatoie Cmd prende il posto di Ctrl. **[[main.open]]**, **[[main.save]]** e **[[main.export]]** sono anche nel menu **[[menu.file]]** della barra dei menu.
* Su Mac non c'è la modalità esclusiva; il **[[settings.buffer]]** si imposta in **[[main.settings]]** (20 ms di default).
* Impostazioni, log e backup dei preset sono in `~/Library/Application Support/CodeLooper` invece che in `%APPDATA%\CodeLooper`.
* **[[settings.screenOn]]** e **[[settings.afterSleep]]** in **[[main.settings]]** sono attivi: finché il looper è aperto lo schermo resta acceso, e dopo lo stop del Mac i loop sono fermi e l'audio torna da solo.

## La finestra principale

![Finestra principale](../images/%LANG%/main.png)

| N. | Cos'è |
|---|---|
| 1 | **[[main.open]]**, **[[main.save]]** — sessioni (ogni traccia come file WAV); **[[main.export]]** — tutte le tracce mixate in un file stereo. |
| 2 | **[[main.calibrate]]** — misura la latenza che il programma non vede da solo (vedi «Impostazioni e calibrazione»). |
| 3 | **[[main.settings]]** e la lingua dell'interfaccia. |
| 4 | Indicatori di ingresso e uscita; **[[main.gain]]** — guadagno d'ingresso, **[[main.loops]]** — volume di tutti i loop. |
| 5 | Stato: l'audio (frequenza, modalità, latenze, carico della CPU) e l'amplificatore. |
| 6 | Le tracce. |
| 7 | Il pannello CODE: il preset attuale dell'amplificatore e i suoi effetti. |
| 8 | Trasporto e modalità di registrazione. |
| 9 | Schede: **[[tabs.footswitch]]**, **[[tabs.timing]]**, **[[tabs.midi]]**, **[[tabs.audio]]**, **[[tabs.log]]**, **[[tabs.keys]]**. I messaggi del looper compaiono a destra delle schede. |

## Il tuo primo loop

1. Metti la pedaliera in **modalità SWITCH** (il display dell'amplificatore mostra il numero del preset). In modalità PRESET i suoi pulsanti cambiano preset e non servono al looper.
2. Premi il **pulsante 1** (o la **barra spaziatrice**): la traccia selezionata registra. Suona una frase.
3. Premi di nuovo il **pulsante 1**: il loop si chiude e continua senza pause, e registri subito un overdub sopra. Un'altra pressione chiude l'overdub e il loop suona e basta. (Con l'altro ordine del pulsante, [[flow.playFirst]], il loop prima suona e la pressione successiva avvia l'overdub.)
4. Il **pulsante 2** ferma la traccia; due pressioni rapide la cancellano (annulla la riporta).
5. Il **pulsante 3** passa alla traccia successiva: registraci la parte seguente.

Il primo loop fissa il **ciclo** e il tempo. Le tracce con **SYNC** prendono una durata di cicli interi (×2, ×3 …) e suonano a tempo con esso.

Con **[[opt.smartLoop]]** (attivo di default) non serve premere esattamente a tempo: suona la frase **due volte o più** e chiudi la ripresa — il looper trova dove la frase si è ripetuta e ne tiene esattamente una ripetizione.

## Una traccia

![Traccia](../images/%LANG%/track.png)

| N. | Cos'è |
|---|---|
| 1 | Numero della traccia, stato ([[state.empty]], [[state.recording]], [[state.playing]], [[state.overdubbing]] …) e durata del loop; «×2» — due cicli. |
| 2 | L'anello mostra dove si trova il loop. Un clic sulla traccia la seleziona. |
| 3 | Il pulsante grande mostra cosa farà la prossima pressione: **[[btn.record]]**, **[[btn.overdub]]**, **[[btn.play]]**. |
| 4 | **DUB** overdub sì/no, **■** stop (due volte: cancella), **↶** annulla l'ultimo strato, **↷** ripristinalo, **✕** cancella la traccia. |
| 5 | **[[track.vol]]** volume, **[[track.pan]]** panorama, **FB** feedback: quanto degli strati vecchi resta a ogni overdub (100% — nulla sfuma). |
| 6 | **M** muto, **S** solo, **REV** al contrario, **SYNC** durata in cicli interi del primo loop. |
| 7 | Il preset CODE della traccia (**⤓** prende quello attuale dell'amplificatore): l'amplificatore passa a esso quando registri sulla traccia o la selezioni. La ritmica pulita e l'assolo distorto, senza toccare l'amplificatore. |

## Trasporto e modalità di registrazione

![Trasporto](../images/%LANG%/transport.png)

| N. | Cos'è |
|---|---|
| 1 | **[[transport.playAll]]**, **[[transport.stopAll]]**, **⟲** tutti i loop dall'inizio, **[[transport.clearAll]]**. |
| 2 | **[[transport.tempo]]** e **[[transport.beatsPerCycle]]** (÷2, −, +, ×2); i punti mostrano il battito, sotto — la durata del ciclo. |
| 3 | **[[opt.recordLength]]**: «[[opt.byPress]]» oppure 1, 2, 4, 8, 16 battute — la ripresa finisce da sola, esattamente a tempo. Il primo loop ha bisogno per questo di un tempo fisso. |
| 4 | **[[opt.startOnSound]]**: dopo la pressione la traccia aspetta la tua prima nota; la registrazione inizia 5 ms prima del suo attacco. |
| 5 | **[[transport.metronome]]**, battiti per battuta, il suono — [[metro.click]], [[metro.rock]], [[metro.pop]], [[metro.shuffle]], [[metro.ballad]] — e il volume. La batteria non entra nei loop (l'ingresso USB dell'amplificatore porta solo la chitarra), ma entra nella registrazione dell'esibizione. |
| 6 | **[[opt.fixedTempo]]**: il primo loop diventa un numero intero di battute del tempo impostato. |
| 7 | **[[opt.countIn]]**: una battuta di clic prima della prima registrazione (solo con tempo fisso). |
| 8 | **[[opt.smartLoop]]** e quanto regolarmente suoni («[[opt.accuracy]] …») — vedi sotto. |
| 9 | **[[opt.quantize]]**: dalla traccia 2 la registrazione inizia e finisce esattamente sul ciclo. |
| 10 | **[[transport.flow]]**: [[flow.dubFirst]] oppure [[flow.playFirst]]. |
| 11 | **[[transport.capture]]** (tasto **C**) — vedi sotto. |
| 12 | **[[perf.caption]]** (tasto **P**): registra tutto ciò che senti in un file WAV; **[[perf.folder]]** apre la cartella delle registrazioni. |

Sotto ogni interruttore c'è scritto cosa fa; i dettagli sono nel suggerimento. Gli aiuti alla registrazione (3, 4) sono spenti di default: finché non li accendi, la registrazione funziona come prima.

## Loop intelligente

Premi registra, suona una frase due volte o più e chiudi la ripresa (pulsante 1, Stop od Overdub). Il looper trova dove la frase si è ripetuta e ne tiene esattamente una ripetizione:

* il taglio cade appena prima dell'attacco della nota con cui comincia la frase, e la durata del loop è la distanza esatta tra le ripetizioni, quindi non serve premere esattamente sul battito;
* il loop continua a tempo con ciò che suonavi, anche se hai premuto prima o dopo;
* dalla frase si ricavano il numero di battiti e il tempo; il metronomo e la sincronizzazione del delay li seguono.

Se niente si è ripetuto, ottieni un loop normale secondo le tue pressioni. Se il looper ha sbagliato, premi **Z** subito dopo, prima del primo overdub: torna il loop secondo le tue pressioni.

Con **tempo fisso** il loop resta un numero intero di battute sulla griglia del metronomo: suona un riff di una battuta tre volte e resta una battuta. Sulle tracce SYNC è lo stesso, con cicli al posto delle battute.

**Quanto regolarmente suoni.** L'elenco «[[opt.accuracy]] …» sotto l'interruttore stabilisce quanto è severo il confronto delle ripetizioni. Vale per il loop intelligente e per «[[action.captureRecent]]»:

| Livello | Per chi |
|---|---|
| **[[accuracy.steady]]** (default) | note a circa ±15 ms dal battito; una ripetizione deve combaciare su ogni tratto di 2 secondi, non solo in media |
| **[[accuracy.loose]]** | esecuzione molto irregolare (circa ±18 ms); come nelle versioni precedenti |
| **[[accuracy.tight]]** | circa ±8 ms; il più severo, il secondo passaggio può discostarsi dal primo al massimo di 60 ms |

Un loop sbagliato è peggio di uno mancato: bisogna accorgersene e annullarlo, mentre uno mancato lascia semplicemente la ripresa come l'hai premuta. Per questo «[[accuracy.steady]]» è il default. La scheda **[[tabs.timing]]** giudica ogni ripresa con le stesse parole: se dice qualcosa di peggio di «[[accuracy.steady]]», scegli «[[accuracy.loose]]».

### [[action.captureRecent]]

Non serve premere registra prima: suona una frase qualche volta e premi **C** (o il pulsante). Il looper trova la frase negli ultimi secondi di esecuzione (fino a 12 s per frase) e ne fa un loop sulla traccia selezionata o sulla prima libera. Il loop continua subito a tempo. Se dei loop stanno già suonando, si prendono gli ultimi cicli interi sulla loro griglia. Questa azione si può assegnare anche a un pulsante della pedaliera o di un controller MIDI.

## Il pannello CODE

![Pannello CODE](../images/%LANG%/amp.png)

| N. | Cos'è |
|---|---|
| 1 | Il preset attuale: numero, nome, modello di amplificatore, finale di potenza e cassa. |
| 2 | **◀ ▶** e l'elenco cambiano preset (anche **PagSu / PagGiù**). |
| 3 | **[[code.editor]]** (tasto **E**) — vedi sotto. |
| 4 | Le manopole del preset. |
| 5 | Effetti: un clic accende o spegne il blocco sull'amplificatore. |
| 6 | **[[code.delaySync]]**: il tempo del delay del CODE segue il tempo del loop; scegli la figura («[[code.delayNote]]»). |
| 7 | **[[code.trackPresets]]**: l'amplificatore passa al preset della traccia quando registri su di essa o la selezioni. |
| 8 | **⟳** riconnette l'amplificatore e rilegge i suoi preset. |

Il looper cambia il suono «dal vivo», come le manopole dell'amplificatore. Scrive nella memoria dell'amplificatore **solo** quando salvi un preset nell'editor.

## Editor dei preset

![Editor dei preset](../images/%LANG%/editor.png)

| N. | Cos'è |
|---|---|
| 1 | **[[editor.tabAmp]]**: le 100 memorie dell'amplificatore (▶ — quella che suona); sceglierne una ci porta l'amplificatore. **[[editor.tabFile]]**: i preset di un file aperto. |
| 2 | Nome del preset e da dove viene; «[[editor.dirty]]» se ci sono modifiche non salvate. |
| 3 | **[[editor.live]]**: ogni modifica suona subito sull'amplificatore; nulla viene scritto in una memoria. |
| 4 | **[[editor.saveFile]]** — salva il preset come `.codepreset` (JSON leggibile) o `.syx`. |
| 5 | **[[editor.store]]** — scrive il preset in una memoria dell'amplificatore. Prima della prima scrittura tutti i 100 preset vengono copiati in `%APPDATA%\CodeLooper\code-backups`; dopo la memoria viene riletta e confrontata byte per byte. |
| 6 | La catena del segnale: un clic su un blocco mostra le sue manopole, la sua spia lo accende e spegne. |
| 7 | L'amplificatore: modello, Gain, Bass, Middle, Treble, Volume, Gate, finale (Presence, Resonance) e cassa. |
| 8 | Gli effetti: tipo e tutti i parametri con i nomi veri; il delay ha **TAP**. |
| 9 | **[[editor.readAll]]**, **[[editor.exportAll]]**, **[[editor.openFile]]** (`.codepreset`, `.codebank`, `.syx`). Un file intero si può riscrivere nell'amplificatore: è così che si ripristina un backup. |

Manopole: trascina su e giù (con **Maiusc** per passi fini), rotella del mouse, frecce; un doppio clic imposta il valore centrale. La finestra non è modale: il looper e la pedaliera continuano a funzionare mentre è aperta.

## [[main.tuner]]

![Accordatore](../images/%LANG%/tuner.png)

Premi **[[main.tuner]]** in alto, il tasto **T** o un pulsante della pedaliera a cui hai assegnato «[[action.tuner]]». L'accordatore si apre sopra le tracce; **T**, **Esc** o **✕** lo chiudono. I loop continuano a suonare e all'amplificatore non viene inviato nulla.

| N. | Cos'è |
|---|---|
| 1 | La nota da raggiungere, con l'ottava; sotto, la corda, la frequenza in Hz e lo scostamento in cent (¢, un centesimo di semitono). |
| 2 | L'ago: a sinistra del centro è calante, a destra crescente; la zona verde è ±2 cent. Sotto, lo stroboscopio: le sue strisce scorrono verso lo scostamento, tanto più veloci quanto più la corda è stonata, e si fermano quando è intonata, così si vede anche una frazione di cent. |
| 3 | Le corde dell'accordatura: quella che stai accordando è incorniciata, e una corda rimasta intonata per mezzo secondo riceve un ✓. |
| 4 | L'accordatura: [[tuner.t.chromatic]], [[tuner.t.standard]], [[tuner.t.dropD]], [[tuner.t.halfDown]], [[tuner.t.fullDown]], [[tuner.t.dropC]], DADGAD, [[tuner.t.openG]], [[tuner.t.openD]], [[tuner.t.sevenString]]. In un'accordatura l'accordatore indica la corda più vicina, anche se manca un tono intero; cromatico mostra qualsiasi nota. |
| 5 | Diapason **A4**: **−** / **+** da 410 a 470 Hz; un doppio clic riporta a 440. |
| 6 | Nomi delle note: C D E o Do Re Mi. |
| 7 | Chiude l'accordatore. |

L'accordatore sente il suono che l'amplificatore manda via USB, già dopo il modello di amplificatore e gli effetti. Misura con precisione di frazioni di cent sia sui preset puliti sia su quelli distorti, ma chorus, flanger, vibrato ed effetti di pitch fanno oscillare l'ago: per accordare scegli un preset pulito o spegni questi effetti. Suona una corda alla volta e lasciala risuonare. Un attacco forte lascia la corda crescente per un secondo o due (il Mi basso fino a 30 cent): l'accordatore la dà per intonata solo quando l'altezza smette di muoversi, quindi suona con delicatezza o accorda sull'altezza in cui si assesta.

## [[tabs.footswitch]]

![Pedaliera e MIDI](../images/%LANG%/footswitch.png)

| N. | Cos'è |
|---|---|
| 1 | Le assegnazioni: quale pulsante o messaggio MIDI fa cosa. |
| 2 | **[[foot.standard]]** ripristina il set standard qui sotto. |
| 3 | Nuova assegnazione: scegli l'azione e la traccia, poi **[[foot.learn]]** e premi il pulsante della pedaliera o del controller. |

Il set standard, per la pedaliera in **modalità SWITCH**:

| Pulsante | Effetto su di esso (default) | MIDI dal CODE | Azione del looper |
|---|---|---|---|
| 1 | Pedal | CC 75 | [[action.recPlay]] |
| 2 | Mod | CC 85 | [[action.stop]] (due volte veloce — cancella la traccia) |
| 3 | Delay | CC 103 | [[action.nextTrack]] (e il suo preset CODE) |
| — | Reverb, se è su un pulsante | CC 108 | [[action.undoRedo]] |

Il quarto pulsante non invia niente via USB: cambia banco ed esce dalla modalità SWITCH.

Il looper riconosce un pulsante dall'effetto che commuta. Siccome la pressione commuta quell'effetto anche sull'amplificatore, il looper lo rimette subito («[[foot.revert]]», disattivabile per ogni assegnazione); l'effetto può lampeggiare per qualche millisecondo. Se il tuo preset ha altri effetti sui pulsanti, assegnali con **[[foot.learn]]**. La scheda **[[tabs.midi]]** mostra tutto ciò che l'amplificatore invia.

## [[tabs.timing]]

![Regolarità](../images/%LANG%/timing.png)

Dopo ogni ripresa (un primo loop o un overdub) il looper valuta quanto è stata regolare.

| N. | Cos'è |
|---|---|
| 1 | Le riprese (le ultime 30, finché il programma resta aperto). |
| 2 | **±N ms** — quanto le note si scostano di solito dal battito: fino a 8 ms «[[timing.v1]]», fino a 15 «[[timing.v2]]», fino a 25 «[[timing.v3]]», fino a 40 «[[timing.v4]]», oltre «[[timing.v5]]». Sotto: se corri o rallenti, se il tempo scivola, se il primo battito della battuta e le note tra i battiti arrivano prima o dopo. |
| 3 | Ogni punto è una nota: in alto — in ritardo, in basso — in anticipo; il colore mostra la distanza dal battito. La linea blu è il tuo battito; se è inclinata, il tempo scivola. |

Il battito è il metronomo o i loop su cui suonavi; senza di essi le note vengono confrontate con il tuo tempo. Le riprese sotto i 2,5 s o con meno di 8 note non vengono valutate. L'analisi gira in background e non cambia nulla nei loop; si può spegnere nelle impostazioni.

## Impostazioni e calibrazione

![Impostazioni](../images/%LANG%/settings.png)

* **[[settings.input]]** e **[[settings.output]]** — l'audio USB dell'amplificatore (Windows lo chiama «Interfaccia audio digitale (CODE)» o simile).
* **[[settings.wasapi]]**: **[[settings.shared]]** oppure **[[settings.exclusive]]**. La latenza più bassa è in modalità esclusiva con un **[[settings.buffer]]** di 3–5 ms (sul CODE 50: ingresso ≈2 ms, uscita ≈3 ms); gli altri programmi allora non possono suonare attraverso il CODE.
* **[[settings.offset]]** la imposta la calibrazione; **[[settings.monitor]]** non serve quasi mai — il CODE suona da solo.
* **[[settings.tracks]]** (fino a 8), **[[settings.maxLoop]]** (fino a 8 min), **[[settings.undo]]**.
* **[[settings.doubleStop]]**, **[[settings.autosave]]**, **[[settings.timing]]** — attivi di default.
* **[[settings.midiPort]]**, **[[settings.midiChannel]]**, **[[settings.footLatency]]**, **[[settings.extraMidi]]**.

![Calibrazione](../images/%LANG%/calibration.png)

Il programma misura da solo la latenza USB; Windows non vede solo il ritardo dei convertitori dentro l'amplificatore. Premi **[[main.calibrate]]**, smorza le corde col palmo della mano sul manico, premi **[[cal.start]]** e colpisci le corde a tempo con i 14 clic forti. Poi **[[common.apply]]**. La correzione viene ricordata separatamente per ogni dispositivo e modalità.

## Sessioni, registrazioni, salvataggio automatico

* **[[main.save]]** scrive ogni traccia come WAV (32-bit float) più `session.json` (tempo, volumi, preset CODE) in `Documenti\CODE Looper\Sessions`. **[[main.open]]** carica una sessione.
* **[[main.export]]** mixa tutte le tracce in un file WAV stereo.
* **[[perf.caption]]** (**P**) registra tutto ciò che suona — la chitarra con i loop e la batteria — in un WAV a 24 bit in `Documenti\CODE Looper\Recordings`. I clic del metronomo non vengono registrati.
* **Salvataggio automatico**: i loop vengono salvati in background. Dopo un crash o una chiusura accidentale, una riga sopra le schede propone di recuperarli: **[[autosave.restore]]** o **[[autosave.hide]]**.
* **La cancellazione si può annullare**: **Z** riporta una traccia cancellata con i suoi strati, finché non ci registri sopra qualcosa di nuovo.

## Tasti

| Tasto | Azione |
|---|---|
| Spazio | [[keys.recPlay]] |
| O | [[keys.overdub]] |
| S / Maiusc+S | [[keys.stopTrack]] / [[keys.stopAll]] |
| Invio | [[keys.playStopAll]] |
| R | [[keys.restart]] |
| C | [[keys.capture]] |
| Z, Y (Ctrl+Z, Ctrl+Y) | [[keys.undo]] / [[keys.redo]] |
| Canc / Maiusc+Canc | [[keys.clear]] / [[keys.clearAll]] |
| 1…8 / Maiusc+1…8 | [[keys.select]] / [[keys.recordOn]] |
| ← → Tab | [[keys.neighbour]] |
| PagSu / PagGiù | [[keys.preset]] |
| M | [[keys.metronome]] |
| P | [[keys.performance]] |
| T | [[keys.tuner]] |
| E | [[keys.editor]] |
| Ctrl+S / Ctrl+O | [[main.save]] / [[main.open]] |

## Se qualcosa non funziona

* **«[[code.notConnected]]»** — controlla il cavo USB, chiudi Marshall Gateway e gli altri programmi che usano la porta MIDI dell'amplificatore, premi **⟳** nel pannello CODE.
* **Niente suono o errore audio** — nelle impostazioni scegli il CODE come ingresso e uscita; prova la modalità **[[settings.shared]]**; scheda **[[tabs.audio]]** → **[[audio.restart]]**.
* **I loop non vanno a tempo con quello che suoni** — esegui la calibrazione.
* **La pedaliera non fa nulla** — mettila in modalità SWITCH; guarda la scheda **[[tabs.midi]]**; premi **[[foot.standard]]**.
* **Il loop intelligente ha tagliato il pezzo sbagliato** — premi subito **Z**; se succede spesso, scegli in «[[opt.accuracy]] …» un livello più severo; se le ripetizioni vere vengono perse, uno più tollerante.
* **Log** per segnalare un problema: `%APPDATA%\CodeLooper\looper.log` (comandi e ogni decisione del loop intelligente), `midi-monitor.log`, `error.log`; le ultime riprese del loop intelligente sono in `%APPDATA%\CodeLooper\smart-takes`.
