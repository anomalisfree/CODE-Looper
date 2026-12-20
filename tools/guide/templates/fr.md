# CODE Looper — guide d'utilisation

CODE Looper est un looper multipiste pour Windows et Mac (préversion) qui travaille directement avec un ampli **Marshall CODE** par un seul câble USB : il enregistre la guitare depuis l'entrée USB de l'ampli, joue les boucles par son haut-parleur, reçoit les commandes du pédalier CODE et change les presets et les effets de l'ampli.

## Ce qu'il vous faut

* Windows 10 ou 11 et le [.NET 9 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/9.0).
* Ou, en préversion, un Mac sous macOS 15 ou plus récent : voir « Sur Mac (préversion) » plus bas.
* Un ampli Marshall CODE (testé sur le CODE 50) et un câble USB. Aucun pilote n'est nécessaire.
* En option : le pédalier PEDL-91009 branché sur l'ampli, ou n'importe quel contrôleur MIDI.

## Premiers pas

1. Téléchargez le programme sur la page [Releases](https://github.com/anomalisfree/CODE-Looper/releases) (ou compilez-le depuis les sources, voir le [README](../../README.md)), décompressez-le où vous voulez et lancez `CodeLooper.exe`.
2. Allumez l'ampli, branchez-le en USB et lancez le programme. Fermez Marshall Gateway et tout autre programme qui utilise le port MIDI de l'ampli.
3. Regardez les deux voyants en haut (5 sur l'image ci-dessous) : la ligne audio (« 48 kHz · partagé … ») et « CODE : connecté » doivent être verts.
4. La langue de l'interface se choisit dans la liste en haut à droite (3). Elle change aussitôt et est mémorisée.

## Sur Mac (préversion)

Une préversion pour Mac est disponible sur la page [Releases](https://github.com/anomalisfree/CODE-Looper/releases) : le même looper dans une nouvelle fenêtre, que Windows recevra aussi avec la version 2.0. Les images de ce guide viennent de Windows.

* Il faut macOS 15 Sequoia ou plus récent. Prenez l'archive `mac-arm64` pour un Mac avec puce Apple (M1 ou plus récent), `mac-x64` pour un Mac Intel ; ouvrez-la et déplacez **CODE Looper** dans le dossier Applications.
* L'application n'est pas notarisée par Apple : la première fois, macOS refuse de l'ouvrir. Fermez le message, ouvrez **Réglages Système → Confidentialité et sécurité** et cliquez sur **Ouvrir quand même**.
* Autorisez le micro quand macOS le demande : c'est ainsi que macOS voit l'entrée USB du CODE. Sans cela, le looper enregistre du silence.
* Dans les raccourcis, Cmd remplace Ctrl. **[[main.open]]**, **[[main.save]]** et **[[main.export]]** se trouvent aussi dans le menu **[[menu.file]]** de la barre des menus.
* Le mode exclusif n'existe pas sur Mac ; le **[[settings.buffer]]** se règle dans la fenêtre **[[main.settings]]** (20 ms par défaut).
* Les réglages, les journaux et les sauvegardes des presets sont dans `~/Library/Application Support/CodeLooper` au lieu de `%APPDATA%\CodeLooper`.
* **[[settings.screenOn]]** et **[[settings.afterSleep]]** dans la fenêtre **[[main.settings]]** sont activés : tant que le looper est ouvert, l'écran reste allumé, et après la veille du Mac les boucles sont arrêtées et l'audio revient tout seul.

## La fenêtre principale

![Fenêtre principale](../images/%LANG%/main.png)

| N° | Ce que c'est |
|---|---|
| 1 | **[[main.open]]**, **[[main.save]]** — les sessions (chaque piste en fichier WAV) ; **[[main.export]]** — toutes les pistes mixées dans un seul fichier stéréo. |
| 2 | **[[main.calibrate]]** — mesure la latence que le programme ne voit pas lui-même (voir « Réglages et calibrage »). |
| 3 | **[[main.settings]]** et la langue de l'interface. |
| 4 | Vumètres d'entrée et de sortie ; **[[main.gain]]** — gain d'entrée, **[[main.loops]]** — volume de toutes les boucles. |
| 5 | État : l'audio (fréquence, mode, latences, charge du processeur) et l'ampli. |
| 6 | Les pistes. |
| 7 | Le panneau CODE : le preset courant de l'ampli et ses effets. |
| 8 | Transport et modes d'enregistrement. |
| 9 | Onglets : **[[tabs.footswitch]]**, **[[tabs.timing]]**, **[[tabs.midi]]**, **[[tabs.audio]]**, **[[tabs.log]]**, **[[tabs.keys]]**. Les messages du looper s'affichent à droite des onglets. |

## Votre première boucle

1. Mettez le pédalier en **mode SWITCH** (l'écran de l'ampli affiche le numéro du preset). En mode PRESET ses boutons changent de preset et ne servent à rien au looper.
2. Appuyez sur le **bouton 1** (ou la **barre d'espace**) : la piste sélectionnée enregistre. Jouez une phrase.
3. Appuyez à nouveau sur le **bouton 1** : la boucle se ferme et continue sans trou, et vous enregistrez aussitôt un overdub par-dessus. Un nouvel appui termine l'overdub et la boucle joue simplement. (Avec l'autre ordre du bouton, [[flow.playFirst]], la boucle joue d'abord et l'appui suivant lance l'overdub.)
4. Le **bouton 2** arrête la piste ; deux appuis rapides l'effacent (l'annulation la ramène).
5. Le **bouton 3** passe à la piste suivante : enregistrez-y la partie suivante.

La première boucle fixe le **cycle** et le tempo. Les pistes avec **SYNC** prennent une longueur en cycles entiers (×2, ×3 …) et jouent en mesure avec lui.

Avec **[[opt.smartLoop]]** (activée par défaut), inutile d'appuyer pile en rythme : jouez la phrase **deux fois ou plus**, puis fermez la prise — le looper trouve où la phrase s'est répétée et garde exactement une répétition.

## Une piste

![Piste](../images/%LANG%/track.png)

| N° | Ce que c'est |
|---|---|
| 1 | Numéro de la piste, état ([[state.empty]], [[state.recording]], [[state.playing]], [[state.overdubbing]] …) et longueur de la boucle ; « ×2 » — deux cycles. |
| 2 | L'anneau montre où en est la boucle. Un clic sur la piste la sélectionne. |
| 3 | Le grand bouton indique ce que fera le prochain appui : **[[btn.record]]**, **[[btn.overdub]]**, **[[btn.play]]**. |
| 4 | **DUB** overdub oui/non, **■** stop (deux fois : effacer), **↶** annuler la dernière couche, **↷** la rétablir, **✕** effacer la piste. |
| 5 | **[[track.vol]]** volume, **[[track.pan]]** panoramique, **FB** réinjection : ce qui reste des anciennes couches à chaque overdub (100 % — rien ne s'estompe). |
| 6 | **M** muet, **S** solo, **REV** à l'envers, **SYNC** longueur en cycles entiers de la première boucle. |
| 7 | Le preset CODE de la piste (**⤓** prend celui de l'ampli) : l'ampli y passe quand vous enregistrez sur la piste ou la sélectionnez. La rythmique en son clair et le solo en saturé, sans toucher l'ampli. |

## Transport et modes d'enregistrement

![Transport](../images/%LANG%/transport.png)

| N° | Ce que c'est |
|---|---|
| 1 | **[[transport.playAll]]**, **[[transport.stopAll]]**, **⟲** toutes les boucles depuis le début, **[[transport.clearAll]]**. |
| 2 | **[[transport.tempo]]** et **[[transport.beatsPerCycle]]** (÷2, −, +, ×2) ; les points montrent le temps, dessous — la longueur du cycle. |
| 3 | **[[opt.recordLength]]** : « [[opt.byPress]] » ou 1, 2, 4, 8, 16 mesures — la prise se termine alors toute seule, pile à l'heure. La première boucle a besoin d'un tempo fixe pour cela. |
| 4 | **[[opt.startOnSound]]** : après l'appui la piste attend votre première note ; l'enregistrement commence 5 ms avant son attaque. |
| 5 | **[[transport.metronome]]**, temps par mesure, le son — [[metro.click]], [[metro.rock]], [[metro.pop]], [[metro.shuffle]], [[metro.ballad]] — et le volume. La batterie n'entre pas dans les boucles (l'entrée USB de l'ampli ne transmet que la guitare), mais elle est dans l'enregistrement de la prestation. |
| 6 | **[[opt.fixedTempo]]** : la première boucle devient un nombre entier de mesures au tempo choisi. |
| 7 | **[[opt.countIn]]** : une mesure de clics avant le premier enregistrement (seulement avec un tempo fixe). |
| 8 | **[[opt.smartLoop]]** et la régularité de votre jeu (« [[opt.accuracy]] … ») — voir plus bas. |
| 9 | **[[opt.quantize]]** : à partir de la piste 2, l'enregistrement commence et finit exactement sur le cycle. |
| 10 | **[[transport.flow]]** : [[flow.dubFirst]] ou [[flow.playFirst]]. |
| 11 | **[[transport.capture]]** (touche **C**) — voir plus bas. |
| 12 | **[[perf.caption]]** (touche **P**) : enregistre tout ce que vous entendez dans un fichier WAV ; **[[perf.folder]]** ouvre le dossier des enregistrements. |

Sous chaque interrupteur, une ligne dit ce qu'il fait ; les détails sont dans l'info-bulle. Les aides à l'enregistrement (3, 4) sont désactivées par défaut : tant que vous ne les activez pas, l'enregistrement fonctionne comme avant.

## Boucle intelligente

Lancez l'enregistrement, jouez une phrase deux fois ou plus et fermez la prise (bouton 1, Stop ou Overdub). Le looper trouve où la phrase s'est répétée et garde exactement une répétition :

* la coupe tombe juste avant l'attaque de la note par laquelle commence la phrase, et la longueur de la boucle est l'écart exact entre les répétitions : pas besoin d'appuyer pile sur le temps ;
* la boucle continue en mesure avec ce que vous jouiez, même si vous avez appuyé trop tôt ou trop tard ;
* le nombre de temps et le tempo sont tirés de la phrase ; le métronome et la synchro du délai les suivent.

Si rien ne s'est répété, vous obtenez une boucle ordinaire selon vos appuis. Si le looper s'est trompé, appuyez sur **Z** juste après, avant le premier overdub : la boucle selon vos appuis revient.

Avec un **tempo fixe**, la boucle reste un nombre entier de mesures sur la grille du métronome : jouez un riff d'une mesure trois fois et une mesure est gardée. Sur les pistes SYNC c'est pareil, avec des cycles au lieu de mesures.

**La régularité de votre jeu.** La liste « [[opt.accuracy]] … » sous l'interrupteur règle la sévérité de la comparaison des répétitions. Elle vaut pour la boucle intelligente et pour « [[action.captureRecent]] » :

| Niveau | Pour qui |
|---|---|
| **[[accuracy.steady]]** (par défaut) | notes à environ ±15 ms du temps ; une répétition doit correspondre sur chaque tranche de 2 secondes, pas seulement en moyenne |
| **[[accuracy.loose]]** | jeu très irrégulier (environ ±18 ms) ; comme dans les versions précédentes |
| **[[accuracy.tight]]** | environ ±8 ms ; le plus strict, le second passage ne peut s'écarter du premier de plus de 60 ms |

Une fausse boucle est pire qu'une boucle manquée : il faut la remarquer et l'annuler, alors qu'une boucle manquée laisse simplement la prise telle que vous l'avez faite. C'est pourquoi « [[accuracy.steady]] » est le réglage par défaut. L'onglet **[[tabs.timing]]** note chaque prise avec les mêmes mots : s'il indique moins bien que « [[accuracy.steady]] », choisissez « [[accuracy.loose]] ».

### [[action.captureRecent]]

Inutile d'appuyer sur enregistrer avant : jouez une phrase plusieurs fois et appuyez sur **C** (ou le bouton). Le looper retrouve la phrase dans les dernières secondes de jeu (jusqu'à 12 s par phrase) et en fait une boucle sur la piste sélectionnée ou la première libre. La boucle continue aussitôt en mesure. Si des boucles jouent déjà, les derniers cycles entiers sur leur grille sont pris. Cette action peut aussi être placée sur un bouton du pédalier ou d'un contrôleur MIDI.

## Le panneau CODE

![Panneau CODE](../images/%LANG%/amp.png)

| N° | Ce que c'est |
|---|---|
| 1 | Le preset courant : numéro, nom, modèle d'ampli, étage de puissance et baffle. |
| 2 | **◀ ▶** et la liste changent de preset (aussi **Page↑ / Page↓**). |
| 3 | **[[code.editor]]** (touche **E**) — voir plus bas. |
| 4 | Les potentiomètres du preset. |
| 5 | Les effets : un clic allume ou éteint le bloc sur l'ampli. |
| 6 | **[[code.delaySync]]** : le temps du délai du CODE suit le tempo de la boucle ; choisissez la valeur de note (« [[code.delayNote]] »). |
| 7 | **[[code.trackPresets]]** : l'ampli passe au preset de la piste quand vous enregistrez dessus ou la sélectionnez. |
| 8 | **⟳** reconnecte l'ampli et relit ses presets. |

Le looper change le son « en direct », comme les potentiomètres de l'ampli. Il n'écrit dans la mémoire de l'ampli **que** lorsque vous enregistrez un preset dans l'éditeur.

## Éditeur de presets

![Éditeur de presets](../images/%LANG%/editor.png)

| N° | Ce que c'est |
|---|---|
| 1 | **[[editor.tabAmp]]** : les 100 emplacements de l'ampli (▶ — celui qui sonne) ; en choisir un y fait passer l'ampli. **[[editor.tabFile]]** : les presets d'un fichier ouvert. |
| 2 | Nom du preset et sa provenance ; « [[editor.dirty]] » s'il y a des changements non enregistrés. |
| 3 | **[[editor.live]]** : chaque changement s'entend aussitôt sur l'ampli ; rien n'est écrit dans un emplacement. |
| 4 | **[[editor.saveFile]]** — enregistrer le preset en `.codepreset` (JSON lisible) ou `.syx`. |
| 5 | **[[editor.store]]** — écrire le preset dans un emplacement de l'ampli. Avant la première écriture, les 100 presets sont sauvegardés dans `%APPDATA%\CodeLooper\code-backups` ; ensuite l'emplacement est relu et comparé octet par octet. |
| 6 | La chaîne du signal : un clic sur un bloc montre ses réglages, son voyant l'allume et l'éteint. |
| 7 | L'ampli : modèle, Gain, Bass, Middle, Treble, Volume, Gate, étage de puissance (Presence, Resonance) et baffle. |
| 8 | Les effets : type et tous les réglages sous leur vrai nom ; le délai a **TAP**. |
| 9 | **[[editor.readAll]]**, **[[editor.exportAll]]**, **[[editor.openFile]]** (`.codepreset`, `.codebank`, `.syx`). Un fichier entier peut être réécrit dans l'ampli — c'est ainsi qu'on restaure une sauvegarde. |

Potentiomètres : glissez vers le haut ou le bas (avec **Maj** pour plus de finesse), molette, flèches ; un double-clic donne la valeur médiane. La fenêtre n'est pas modale : le looper et le pédalier continuent de fonctionner pendant qu'elle est ouverte.

## [[main.tuner]]

![Accordeur](../images/%LANG%/tuner.png)

Appuyez sur **[[main.tuner]]** en haut, sur la touche **T** ou sur un bouton du pédalier auquel vous avez attribué « [[action.tuner]] ». L'accordeur s'ouvre par-dessus les pistes ; **T**, **Échap** ou **✕** le ferment. Les boucles continuent de jouer et rien n'est envoyé à l'ampli.

| N° | Ce que c'est |
|---|---|
| 1 | La note visée, avec son octave ; dessous, la corde, la fréquence en Hz et l'écart en cents (¢, un centième de demi-ton). |
| 2 | L'aiguille : à gauche du milieu, trop bas ; à droite, trop haut ; la zone verte fait ±2 cents. Dessous, le stroboscope : ses bandes défilent dans le sens de l'écart, d'autant plus vite que la corde est fausse, et s'arrêtent quand elle est juste – on voit ainsi même une fraction de cent. |
| 3 | Les cordes de l'accordage : celle que vous accordez est encadrée, et une corde restée juste pendant une demi-seconde reçoit un ✓. |
| 4 | L'accordage : [[tuner.t.chromatic]], [[tuner.t.standard]], [[tuner.t.dropD]], [[tuner.t.halfDown]], [[tuner.t.fullDown]], [[tuner.t.dropC]], DADGAD, [[tuner.t.openG]], [[tuner.t.openD]], [[tuner.t.sevenString]]. Dans un accordage, l'accordeur indique la corde la plus proche, même à un ton entier ; chromatique affiche n'importe quelle note. |
| 5 | Diapason **A4** : **−** / **+** de 410 à 470 Hz ; un double-clic revient à 440. |
| 6 | Noms des notes : C D E ou Do Ré Mi. |
| 7 | Ferme l'accordeur. |

L'accordeur entend le son que l'ampli envoie par USB, après son modèle d'ampli et ses effets. Il mesure au centième près sur les presets clairs comme saturés, mais chorus, flanger, vibrato et effets de hauteur font osciller l'aiguille : pour accorder, choisissez un preset clair ou coupez ces effets. Jouez une corde à la fois et laissez-la sonner. Une attaque forte laisse la corde trop haute pendant une ou deux secondes (le mi grave, jusqu'à 30 cents) : l'accordeur ne la déclare juste qu'une fois sa hauteur stabilisée ; attaquez donc en douceur, ou accordez sur la hauteur où elle se pose.

## [[tabs.footswitch]]

![Pédalier et MIDI](../images/%LANG%/footswitch.png)

| N° | Ce que c'est |
|---|---|
| 1 | Les affectations : quel bouton ou message MIDI fait quoi. |
| 2 | **[[foot.standard]]** rétablit le jeu standard ci-dessous. |
| 3 | Nouvelle affectation : choisissez l'action et la piste, puis **[[foot.learn]]** et appuyez sur le bouton du pédalier ou du contrôleur. |

Le jeu standard, pour le pédalier en **mode SWITCH** :

| Bouton | Effet dessus (par défaut) | MIDI du CODE | Action du looper |
|---|---|---|---|
| 1 | Pedal | CC 75 | [[action.recPlay]] |
| 2 | Mod | CC 85 | [[action.stop]] (deux fois vite — effacer la piste) |
| 3 | Delay | CC 103 | [[action.nextTrack]] (et son preset CODE) |
| — | Reverb, s'il est sur un bouton | CC 108 | [[action.undoRedo]] |

Le quatrième bouton n'envoie rien par USB : il change de banque et quitte le mode SWITCH.

Le looper reconnaît un bouton à l'effet qu'il commute. Comme l'appui commute aussi cet effet sur l'ampli, le looper le remet aussitôt (« [[foot.revert]] », désactivable pour chaque affectation) ; l'effet peut clignoter quelques millisecondes. Si votre preset a d'autres effets sur les boutons, affectez-les avec **[[foot.learn]]**. L'onglet **[[tabs.midi]]** montre tout ce que l'ampli envoie.

## [[tabs.timing]]

![Régularité](../images/%LANG%/timing.png)

Après chaque prise (une première boucle ou un overdub), le looper évalue la régularité du jeu.

| N° | Ce que c'est |
|---|---|
| 1 | Les prises (les 30 dernières, jusqu'à la fermeture du programme). |
| 2 | **±N ms** — l'écart habituel des notes par rapport au temps : jusqu'à 8 ms « [[timing.v1]] », 15 « [[timing.v2]] », 25 « [[timing.v3]] », 40 « [[timing.v4]] », au-delà « [[timing.v5]] ». Dessous : si vous pressez ou traînez, si le tempo dérive, si le premier temps de la mesure et les notes entre les temps arrivent tôt ou tard. |
| 3 | Chaque point est une note : en haut — en retard, en bas — en avance ; la couleur montre l'écart au temps. La ligne bleue est votre propre temps ; si elle penche, le tempo dérive. |

Le temps, c'est le métronome ou les boucles sur lesquels vous jouiez ; sans eux, les notes sont comparées à votre propre tempo. Les prises de moins de 2,5 s ou de moins de 8 notes ne sont pas évaluées. L'analyse tourne en arrière-plan et ne change rien aux boucles ; on peut la désactiver dans les réglages.

## Réglages et calibrage

![Réglages](../images/%LANG%/settings.png)

* **[[settings.input]]** et **[[settings.output]]** — l'audio USB de l'ampli (Windows l'appelle « Interface audio numérique (CODE) » ou de façon proche).
* **[[settings.wasapi]]** : **[[settings.shared]]** ou **[[settings.exclusive]]**. La latence la plus basse est en mode exclusif avec une **[[settings.buffer]]** de 3–5 ms (sur le CODE 50 : entrée ≈2 ms, sortie ≈3 ms) ; les autres programmes ne peuvent alors plus jouer par le CODE.
* **[[settings.offset]]** est réglée par le calibrage ; **[[settings.monitor]]** est rarement utile — le CODE sonne tout seul.
* **[[settings.tracks]]** (jusqu'à 8), **[[settings.maxLoop]]** (jusqu'à 8 min), **[[settings.undo]]**.
* **[[settings.doubleStop]]**, **[[settings.autosave]]**, **[[settings.timing]]** — activés par défaut.
* **[[settings.midiPort]]**, **[[settings.midiChannel]]**, **[[settings.footLatency]]**, **[[settings.extraMidi]]**.

![Calibrage](../images/%LANG%/calibration.png)

Le programme mesure lui-même la latence USB ; seul le délai des convertisseurs de l'ampli est invisible pour Windows. Appuyez sur **[[main.calibrate]]**, étouffez les cordes avec la paume de la main qui tient le manche, appuyez sur **[[cal.start]]** et frappez les cordes en mesure avec les 14 clics forts. Puis **[[common.apply]]**. La correction est mémorisée séparément pour chaque appareil et chaque mode.

## Sessions, enregistrements, sauvegarde automatique

* **[[main.save]]** écrit chaque piste en WAV (32-bit float) plus `session.json` (tempo, volumes, presets CODE) dans `Documents\CODE Looper\Sessions`. **[[main.open]]** charge une session.
* **[[main.export]]** mixe toutes les pistes dans un seul fichier WAV stéréo.
* **[[perf.caption]]** (**P**) enregistre tout ce qui sonne — la guitare avec les boucles et la batterie — dans un WAV 24 bits dans `Documents\CODE Looper\Recordings`. Les clics du métronome ne sont pas enregistrés.
* **Sauvegarde automatique** : les boucles sont sauvegardées en arrière-plan. Après un plantage ou une fermeture accidentelle, une ligne au-dessus des onglets propose de les reprendre : **[[autosave.restore]]** ou **[[autosave.hide]]**.
* **L'effacement s'annule** : **Z** ramène une piste effacée avec ses couches, tant que rien de nouveau n'y a été enregistré.

## Touches

| Touche | Action |
|---|---|
| Espace | [[keys.recPlay]] |
| O | [[keys.overdub]] |
| S / Maj+S | [[keys.stopTrack]] / [[keys.stopAll]] |
| Entrée | [[keys.playStopAll]] |
| R | [[keys.restart]] |
| C | [[keys.capture]] |
| Z, Y (Ctrl+Z, Ctrl+Y) | [[keys.undo]] / [[keys.redo]] |
| Suppr / Maj+Suppr | [[keys.clear]] / [[keys.clearAll]] |
| 1…8 / Maj+1…8 | [[keys.select]] / [[keys.recordOn]] |
| ← → Tab | [[keys.neighbour]] |
| Page↑ / Page↓ | [[keys.preset]] |
| M | [[keys.metronome]] |
| P | [[keys.performance]] |
| T | [[keys.tuner]] |
| E | [[keys.editor]] |
| Ctrl+S / Ctrl+O | [[main.save]] / [[main.open]] |

## Si quelque chose ne marche pas

* **« [[code.notConnected]] »** — vérifiez le câble USB, fermez Marshall Gateway et les autres programmes qui utilisent le port MIDI de l'ampli, appuyez sur **⟳** dans le panneau CODE.
* **Pas de son ou erreur audio** — dans les réglages, choisissez le CODE en entrée et en sortie ; essayez le mode **[[settings.shared]]** ; onglet **[[tabs.audio]]** → **[[audio.restart]]**.
* **Les boucles ne sont pas en mesure avec votre jeu** — faites le calibrage.
* **Le pédalier ne fait rien** — mettez-le en mode SWITCH ; regardez l'onglet **[[tabs.midi]]** ; appuyez sur **[[foot.standard]]**.
* **La boucle intelligente a coupé le mauvais passage** — appuyez tout de suite sur **Z** ; si cela arrive souvent, choisissez un niveau plus strict dans « [[opt.accuracy]] … » ; si de vraies répétitions sont manquées, un niveau plus souple.
* **Journaux** pour signaler un problème : `%APPDATA%\CodeLooper\looper.log` (commandes et chaque décision de la boucle intelligente), `midi-monitor.log`, `error.log` ; les dernières prises de la boucle intelligente sont dans `%APPDATA%\CodeLooper\smart-takes`.
