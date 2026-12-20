# CODE Looper — guía de uso

CODE Looper es un looper multipista para Windows y Mac (versión preliminar) que trabaja directamente con un amplificador **Marshall CODE** por un solo cable USB: graba la guitarra desde la entrada USB del amplificador, reproduce los bucles por su altavoz, recibe órdenes de la pedalera CODE y cambia los presets y efectos del amplificador.

## Qué necesitas

* Windows 10 u 11 y el [.NET 9 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/9.0).
* O, como versión preliminar, un Mac con macOS 15 o posterior: ver «En Mac (versión preliminar)» más abajo.
* Un amplificador Marshall CODE (probado con el CODE 50) y un cable USB. No hace falta driver.
* Opcional: la pedalera PEDL-91009 conectada al amplificador, o cualquier controlador MIDI.

## Primeros pasos

1. Descarga el programa de la página [Releases](https://github.com/anomalisfree/CODE-Looper/releases) (o compílalo desde el código, ver el [README](../../README.md)), descomprímelo donde quieras y ejecuta `CodeLooper.exe`.
2. Enciende el amplificador, conéctalo por USB e inicia el programa. Cierra Marshall Gateway y cualquier otro programa que use el puerto MIDI del amplificador.
3. Mira los dos indicadores de arriba (5 en la imagen de abajo): la línea de audio («48 kHz · compartido …») y «CODE: conectado» deben estar en verde.
4. El idioma de la interfaz se elige en la lista de arriba a la derecha (3). Cambia al momento y se recuerda.

## En Mac (versión preliminar)

Hay una versión preliminar para Mac en la página [Releases](https://github.com/anomalisfree/CODE-Looper/releases): el mismo looper en una ventana nueva, que Windows también recibirá con la versión 2.0. Las imágenes de esta guía son de Windows.

* Necesitas macOS 15 Sequoia o posterior. Descarga el archivo `mac-arm64` para un Mac con Apple silicon (M1 o posterior) o `mac-x64` para un Mac con Intel; ábrelo y mueve **CODE Looper** a Aplicaciones.
* La app no está notarizada por Apple, así que la primera vez macOS se niega a abrirla: cierra el aviso, abre **Ajustes del Sistema → Privacidad y seguridad** y haz clic en **Abrir igualmente**.
* Permite el micrófono cuando macOS lo pida: así ve macOS la entrada USB del CODE. Sin ese permiso el looper graba silencio.
* En los atajos, Cmd ocupa el lugar de Ctrl. **[[main.open]]**, **[[main.save]]** y **[[main.export]]** también están en el menú **[[menu.file]]** de la barra de menús.
* En Mac no hay modo exclusivo; el **[[settings.buffer]]** se ajusta en **[[main.settings]]** (20 ms por defecto).
* Los ajustes, los registros y las copias de seguridad de los presets están en `~/Library/Application Support/CodeLooper` en lugar de `%APPDATA%\CodeLooper`.
* **[[settings.screenOn]]** y **[[settings.afterSleep]]** en **[[main.settings]]** están activados: mientras el looper está abierto la pantalla no se apaga, y después del reposo del Mac los loops quedan parados y el audio vuelve solo.

## La ventana principal

![Ventana principal](../images/%LANG%/main.png)

| N.º | Qué es |
|---|---|
| 1 | **[[main.open]]**, **[[main.save]]** — sesiones (cada pista como archivo WAV); **[[main.export]]** — todas las pistas mezcladas en un archivo estéreo. |
| 2 | **[[main.calibrate]]** — mide la latencia que el programa no ve por sí mismo (ver «Ajustes y calibración»). |
| 3 | **[[main.settings]]** y el idioma de la interfaz. |
| 4 | Medidores de entrada y salida; **[[main.gain]]** — ganancia de entrada, **[[main.loops]]** — volumen de todos los bucles. |
| 5 | Estado: el audio (frecuencia, modo, latencias, carga de CPU) y el amplificador. |
| 6 | Las pistas. |
| 7 | El panel CODE: el preset actual del amplificador y sus efectos. |
| 8 | Transporte y modos de grabación. |
| 9 | Pestañas: **[[tabs.footswitch]]**, **[[tabs.timing]]**, **[[tabs.midi]]**, **[[tabs.audio]]**, **[[tabs.log]]**, **[[tabs.keys]]**. Los mensajes del looper aparecen a la derecha de las pestañas. |

## Tu primer bucle

1. Pon la pedalera en **modo SWITCH** (la pantalla del amplificador muestra el número de preset). En modo PRESET sus botones cambian de preset y no sirven para el looper.
2. Pulsa el **botón 1** (o la **barra espaciadora**): la pista seleccionada graba. Toca una frase.
3. Pulsa otra vez el **botón 1**: el bucle se cierra y sigue sin cortes, y enseguida grabas un overdub encima. Otra pulsación termina el overdub y el bucle simplemente suena. (Con el otro orden del botón, [[flow.playFirst]], el bucle suena primero y la siguiente pulsación empieza el overdub.)
4. El **botón 2** detiene la pista; dos pulsaciones rápidas la borran (deshacer la devuelve).
5. El **botón 3** pasa a la pista siguiente: graba ahí la siguiente parte.

El primer bucle fija el **ciclo** y el tempo. Las pistas con **SYNC** toman una duración de ciclos enteros (×2, ×3 …) y suenan a tiempo con él.

Con **[[opt.smartLoop]]** (activado por defecto) no hace falta pulsar justo a tiempo: toca la frase **dos veces o más** y cierra la toma — el looper encuentra dónde se repitió la frase y deja exactamente una repetición.

## Una pista

![Pista](../images/%LANG%/track.png)

| N.º | Qué es |
|---|---|
| 1 | Número de pista, estado ([[state.empty]], [[state.recording]], [[state.playing]], [[state.overdubbing]] …) y duración del bucle; «×2» — dos ciclos. |
| 2 | El anillo muestra por dónde va el bucle. Un clic en la pista la selecciona. |
| 3 | El botón grande muestra qué hará la próxima pulsación: **[[btn.record]]**, **[[btn.overdub]]**, **[[btn.play]]**. |
| 4 | **DUB** overdub sí/no, **■** parar (dos veces: borrar), **↶** deshacer la última capa, **↷** rehacerla, **✕** borrar la pista. |
| 5 | **[[track.vol]]** volumen, **[[track.pan]]** panorama, **FB** realimentación: cuánto de las capas antiguas queda en cada overdub (100 % — nada se desvanece). |
| 6 | **M** silencio, **S** solo, **REV** al revés, **SYNC** duración en ciclos enteros del primer bucle. |
| 7 | El preset CODE de la pista (**⤓** toma el actual del amplificador): el amplificador cambia a él cuando grabas en la pista o la seleccionas. El ritmo en limpio y el solo con distorsión, sin tocar el amplificador. |

## Transporte y modos de grabación

![Transporte](../images/%LANG%/transport.png)

| N.º | Qué es |
|---|---|
| 1 | **[[transport.playAll]]**, **[[transport.stopAll]]**, **⟲** todos los bucles desde el principio, **[[transport.clearAll]]**. |
| 2 | **[[transport.tempo]]** y **[[transport.beatsPerCycle]]** (÷2, −, +, ×2); los puntos muestran el pulso, debajo — la duración del ciclo. |
| 3 | **[[opt.recordLength]]**: «[[opt.byPress]]» o 1, 2, 4, 8, 16 compases — la toma termina sola, justo a tiempo. El primer bucle necesita para ello un tempo fijo. |
| 4 | **[[opt.startOnSound]]**: tras la pulsación la pista espera tu primera nota; la grabación empieza 5 ms antes de su ataque. |
| 5 | **[[transport.metronome]]**, pulsos por compás, el sonido — [[metro.click]], [[metro.rock]], [[metro.pop]], [[metro.shuffle]], [[metro.ballad]] — y el volumen. La batería no entra en los bucles (la entrada USB del amplificador solo lleva la guitarra), pero sí en la grabación de la actuación. |
| 6 | **[[opt.fixedTempo]]**: el primer bucle se convierte en un número entero de compases del tempo fijado. |
| 7 | **[[opt.countIn]]**: un compás de clics antes de la primera grabación (solo con tempo fijo). |
| 8 | **[[opt.smartLoop]]** y lo regular que tocas («[[opt.accuracy]] …») — ver abajo. |
| 9 | **[[opt.quantize]]**: desde la pista 2 la grabación empieza y termina exactamente en el ciclo. |
| 10 | **[[transport.flow]]**: [[flow.dubFirst]] o [[flow.playFirst]]. |
| 11 | **[[transport.capture]]** (tecla **C**) — ver abajo. |
| 12 | **[[perf.caption]]** (tecla **P**): graba todo lo que oyes en un archivo WAV; **[[perf.folder]]** abre la carpeta de las grabaciones. |

Debajo de cada interruptor dice qué hace; los detalles están en la ayuda emergente. Las ayudas de grabación (3, 4) están desactivadas por defecto: mientras no las actives, la grabación funciona como antes.

## Bucle inteligente

Pulsa grabar, toca una frase dos veces o más y cierra la toma (botón 1, Parar u Overdub). El looper encuentra dónde se repitió la frase y deja exactamente una repetición:

* el corte va justo antes del ataque de la nota con la que empieza la frase, y la duración del bucle es la distancia exacta entre repeticiones, así que no hace falta pulsar justo en el pulso;
* el bucle sigue a tiempo con lo que tocabas, aunque hayas pulsado antes o después;
* de la frase salen el número de pulsos y el tempo; el metrónomo y la sincronización del delay los siguen.

Si nada se repitió, obtienes un bucle normal según tus pulsaciones. Si el looper se equivocó, pulsa **Z** justo después, antes del primer overdub: vuelve el bucle según tus pulsaciones.

Con **tempo fijo** el bucle sigue siendo un número entero de compases sobre la rejilla del metrónomo: toca un riff de un compás tres veces y queda un compás. En las pistas SYNC funciona igual, con ciclos en lugar de compases.

**Lo regular que tocas.** La lista «[[opt.accuracy]] …» bajo el interruptor fija lo estricta que es la comparación de repeticiones. Sirve para el bucle inteligente y para «[[action.captureRecent]]»:

| Nivel | Para quién |
|---|---|
| **[[accuracy.steady]]** (por defecto) | notas a unos ±15 ms del pulso; una repetición debe coincidir en cada tramo de 2 segundos, no solo en promedio |
| **[[accuracy.loose]]** | toque muy irregular (unos ±18 ms); como en versiones anteriores |
| **[[accuracy.tight]]** | unos ±8 ms; el más estricto, la segunda pasada no puede apartarse de la primera más de 60 ms |

Un bucle falso es peor que uno perdido: hay que notarlo y deshacerlo, mientras que uno perdido simplemente deja la toma como la pulsaste. Por eso «[[accuracy.steady]]» es el valor por defecto. La pestaña **[[tabs.timing]]** califica cada toma con las mismas palabras: si dice algo peor que «[[accuracy.steady]]», elige «[[accuracy.loose]]».

### [[action.captureRecent]]

No hace falta pulsar grabar antes: toca una frase varias veces y pulsa **C** (o el botón). El looper encuentra la frase en los últimos segundos de tu toque (hasta 12 s por frase) y hace con ella un bucle en la pista seleccionada o en la primera libre. El bucle sigue sonando a tiempo enseguida. Si ya suenan bucles, se toman los últimos ciclos enteros sobre su rejilla. Esta acción también se puede asignar a un botón de la pedalera o de un controlador MIDI.

## El panel CODE

![Panel CODE](../images/%LANG%/amp.png)

| N.º | Qué es |
|---|---|
| 1 | El preset actual: número, nombre, modelo de amplificador, etapa de potencia y pantalla. |
| 2 | **◀ ▶** y la lista cambian de preset (también **RePág / AvPág**). |
| 3 | **[[code.editor]]** (tecla **E**) — ver abajo. |
| 4 | Los mandos del preset. |
| 5 | Efectos: un clic enciende o apaga el bloque en el amplificador. |
| 6 | **[[code.delaySync]]**: el tiempo del delay del CODE sigue el tempo del bucle; elige la figura («[[code.delayNote]]»). |
| 7 | **[[code.trackPresets]]**: el amplificador cambia al preset de la pista cuando grabas en ella o la seleccionas. |
| 8 | **⟳** reconecta con el amplificador y vuelve a leer sus presets. |

El looper cambia el sonido «en vivo», como los mandos del amplificador. Escribe en la memoria del amplificador **solo** cuando guardas un preset en el editor.

## Editor de presets

![Editor de presets](../images/%LANG%/editor.png)

| N.º | Qué es |
|---|---|
| 1 | **[[editor.tabAmp]]**: las 100 memorias del amplificador (▶ — la que suena); elegir una cambia el amplificador a ella. **[[editor.tabFile]]**: los presets de un archivo abierto. |
| 2 | Nombre del preset y su origen; «[[editor.dirty]]» si hay cambios sin guardar. |
| 3 | **[[editor.live]]**: cada cambio suena al momento en el amplificador; no se escribe nada en una memoria. |
| 4 | **[[editor.saveFile]]** — guardar el preset como `.codepreset` (JSON legible) o `.syx`. |
| 5 | **[[editor.store]]** — escribir el preset en una memoria del amplificador. Antes de la primera escritura se guarda copia de los 100 presets en `%APPDATA%\CodeLooper\code-backups`; después la memoria se relee y se compara byte a byte. |
| 6 | La cadena de señal: un clic en un bloque muestra sus mandos, su piloto lo enciende y apaga. |
| 7 | El amplificador: modelo, Gain, Bass, Middle, Treble, Volume, Gate, etapa de potencia (Presence, Resonance) y pantalla. |
| 8 | Los efectos: tipo y todos los parámetros con su nombre real; el delay tiene **TAP**. |
| 9 | **[[editor.readAll]]**, **[[editor.exportAll]]**, **[[editor.openFile]]** (`.codepreset`, `.codebank`, `.syx`). Un archivo entero se puede volver a escribir en el amplificador: así se restaura una copia. |

Mandos: arrastra arriba y abajo (con **Mayús** para pasos finos), rueda del ratón, flechas; un doble clic pone el valor medio. La ventana no es modal: el looper y la pedalera siguen funcionando mientras está abierta.

## [[main.tuner]]

![Afinador](../images/%LANG%/tuner.png)

Pulsa **[[main.tuner]]** arriba, la tecla **T** o un botón de la pedalera al que hayas asignado «[[action.tuner]]». El afinador se abre sobre las pistas; **T**, **Esc** o **✕** lo cierran. Los bucles siguen sonando y no se envía nada al amplificador.

| N.º | Qué es |
|---|---|
| 1 | La nota a la que afinar, con su octava; debajo, la cuerda, la frecuencia en Hz y la desviación en cents (¢, la centésima parte de un semitono). |
| 2 | La aguja: a la izquierda del centro, baja; a la derecha, alta; la zona verde es ±2 cents. Debajo, el estroboscopio: sus franjas se mueven hacia el lado de la desviación, más rápido cuanto más desafinada está la cuerda, y se quedan quietas cuando está afinada, así que muestra incluso una fracción de cent. |
| 3 | Las cuerdas de la afinación: la que estás afinando aparece enmarcada, y una cuerda que se mantiene afinada medio segundo recibe un ✓. |
| 4 | La afinación: [[tuner.t.chromatic]], [[tuner.t.standard]], [[tuner.t.dropD]], [[tuner.t.halfDown]], [[tuner.t.fullDown]], [[tuner.t.dropC]], DADGAD, [[tuner.t.openG]], [[tuner.t.openD]], [[tuner.t.sevenString]]. En una afinación, el afinador indica la cuerda más cercana aunque esté a un tono entero; cromático muestra cualquier nota. |
| 5 | Diapasón **A4**: **−** / **+** de 410 a 470 Hz; un doble clic vuelve a 440. |
| 6 | Nombres de las notas: C D E o Do Re Mi. |
| 7 | Cierra el afinador. |

El afinador oye el sonido que el amplificador envía por USB, ya con su modelo de amplificador y sus efectos. Mide con precisión de fracciones de cent tanto en presets limpios como distorsionados, pero el chorus, el flanger, el vibrato y los efectos de tono hacen que la aguja oscile: para afinar, elige un preset limpio o apaga esos efectos. Toca una cuerda cada vez y déjala sonar. Un ataque fuerte deja la cuerda alta durante uno o dos segundos (el Mi grave, hasta 30 cents): el afinador solo la da por afinada cuando la altura deja de moverse, así que toca con suavidad o afina según la altura en la que se asienta.

## [[tabs.footswitch]]

![Pedalera y MIDI](../images/%LANG%/footswitch.png)

| N.º | Qué es |
|---|---|
| 1 | Las asignaciones: qué botón o mensaje MIDI hace qué. |
| 2 | **[[foot.standard]]** devuelve el juego estándar de abajo. |
| 3 | Asignación nueva: elige la acción y la pista, luego **[[foot.learn]]** y pulsa el botón de la pedalera o del controlador. |

El juego estándar, para la pedalera en **modo SWITCH**:

| Botón | Efecto en él (por defecto) | MIDI del CODE | Acción del looper |
|---|---|---|---|
| 1 | Pedal | CC 75 | [[action.recPlay]] |
| 2 | Mod | CC 85 | [[action.stop]] (dos veces rápido — borrar la pista) |
| 3 | Delay | CC 103 | [[action.nextTrack]] (y su preset CODE) |
| — | Reverb, si está en un botón | CC 108 | [[action.undoRedo]] |

El cuarto botón no envía nada por USB: cambia de banco y sale del modo SWITCH.

El looper reconoce un botón por el efecto que conmuta. Como la pulsación también conmuta ese efecto en el amplificador, el looper lo devuelve enseguida («[[foot.revert]]», se puede quitar en cada asignación); el efecto puede parpadear unos milisegundos. Si tu preset tiene otros efectos en los botones, asígnalos con **[[foot.learn]]**. La pestaña **[[tabs.midi]]** muestra todo lo que envía el amplificador.

## [[tabs.timing]]

![Regularidad](../images/%LANG%/timing.png)

Tras cada toma (un primer bucle o un overdub) el looper analiza lo regular que fue.

| N.º | Qué es |
|---|---|
| 1 | Las tomas (las últimas 30, hasta cerrar el programa). |
| 2 | **±N ms** — cuánto se apartan las notas del pulso: hasta 8 ms «[[timing.v1]]», hasta 15 «[[timing.v2]]», hasta 25 «[[timing.v3]]», hasta 40 «[[timing.v4]]», más «[[timing.v5]]». Debajo: si corres o te atrasas, si el tempo se desplaza, si el primer pulso del compás y las notas entre pulsos llegan antes o después. |
| 3 | Cada punto es una nota: arriba — tarde, abajo — pronto; el color indica la distancia al pulso. La línea azul es tu propio pulso; si se inclina, el tempo se desplaza. |

El pulso es el metrónomo o los bucles sobre los que tocabas; sin ellos, las notas se comparan con tu propio tempo. Las tomas de menos de 2,5 s o con menos de 8 notas no se califican. El análisis corre en segundo plano y no cambia nada en los bucles; se puede desactivar en los ajustes.

## Ajustes y calibración

![Ajustes](../images/%LANG%/settings.png)

* **[[settings.input]]** y **[[settings.output]]** — el audio USB del amplificador (Windows lo llama «Interfaz de audio digital (CODE)» o algo parecido).
* **[[settings.wasapi]]**: **[[settings.shared]]** o **[[settings.exclusive]]**. La latencia más baja es el modo exclusivo con un **búfer** de 3–5 ms (en el CODE 50: entrada ≈2 ms, salida ≈3 ms); otros programas no podrán entonces sonar por el CODE.
* **[[settings.offset]]** la fija la calibración; **[[settings.monitor]]** casi nunca hace falta — el CODE suena por sí mismo.
* **[[settings.tracks]]** (hasta 8), **[[settings.maxLoop]]** (hasta 8 min), **[[settings.undo]]**.
* **[[settings.doubleStop]]**, **[[settings.autosave]]**, **[[settings.timing]]** — activados por defecto.
* **[[settings.midiPort]]**, **[[settings.midiChannel]]**, **[[settings.footLatency]]**, **[[settings.extraMidi]]**.

![Calibración](../images/%LANG%/calibration.png)

El programa mide por sí mismo la latencia USB; Windows solo no ve el retardo de los convertidores dentro del amplificador. Pulsa **[[main.calibrate]]**, apaga las cuerdas con la palma de la mano del mástil, pulsa **[[cal.start]]** y golpea las cuerdas a tiempo con los 14 clics fuertes. Luego **[[common.apply]]**. La corrección se guarda por separado para cada dispositivo y modo.

## Sesiones, grabaciones, guardado automático

* **[[main.save]]** escribe cada pista como WAV (32-bit float) más `session.json` (tempo, volúmenes, presets CODE) en `Documentos\CODE Looper\Sessions`. **[[main.open]]** carga una sesión.
* **[[main.export]]** mezcla todas las pistas en un archivo WAV estéreo.
* **[[perf.caption]]** (**P**) graba todo lo que suena — la guitarra con los bucles y la batería — en un WAV de 24 bits en `Documentos\CODE Looper\Recordings`. Los clics del metrónomo no se graban.
* **Guardado automático**: los bucles se guardan en segundo plano. Tras un fallo o un cierre accidental, una línea sobre las pestañas ofrece recuperarlos: **[[autosave.restore]]** u **[[autosave.hide]]**.
* **Borrar se puede deshacer**: **Z** devuelve una pista borrada con sus capas, mientras no se grabe nada nuevo en ella.

## Teclas

| Tecla | Acción |
|---|---|
| Espacio | [[keys.recPlay]] |
| O | [[keys.overdub]] |
| S / Mayús+S | [[keys.stopTrack]] / [[keys.stopAll]] |
| Intro | [[keys.playStopAll]] |
| R | [[keys.restart]] |
| C | [[keys.capture]] |
| Z, Y (Ctrl+Z, Ctrl+Y) | [[keys.undo]] / [[keys.redo]] |
| Supr / Mayús+Supr | [[keys.clear]] / [[keys.clearAll]] |
| 1…8 / Mayús+1…8 | [[keys.select]] / [[keys.recordOn]] |
| ← → Tab | [[keys.neighbour]] |
| RePág / AvPág | [[keys.preset]] |
| M | [[keys.metronome]] |
| P | [[keys.performance]] |
| T | [[keys.tuner]] |
| E | [[keys.editor]] |
| Ctrl+S / Ctrl+O | [[main.save]] / [[main.open]] |

## Si algo no funciona

* **«[[code.notConnected]]»** — revisa el cable USB, cierra Marshall Gateway y otros programas que usen el puerto MIDI del amplificador, pulsa **⟳** en el panel CODE.
* **No hay sonido o hay un error de audio** — en los ajustes elige el CODE como entrada y salida; prueba el modo **[[settings.shared]]**; pestaña **[[tabs.audio]]** → **[[audio.restart]]**.
* **Los bucles no van a tiempo con tu toque** — haz la calibración.
* **La pedalera no hace nada** — ponla en modo SWITCH; mira la pestaña **[[tabs.midi]]**; pulsa **[[foot.standard]]**.
* **El bucle inteligente cortó el trozo equivocado** — pulsa **Z** enseguida; si pasa a menudo, elige en «[[opt.accuracy]] …» un nivel más estricto; si se pierden repeticiones reales, uno más flexible.
* **Registros** para informar de un problema: `%APPDATA%\CodeLooper\looper.log` (órdenes y cada decisión del bucle inteligente), `midi-monitor.log`, `error.log`; las últimas tomas del bucle inteligente están en `%APPDATA%\CodeLooper\smart-takes`.
