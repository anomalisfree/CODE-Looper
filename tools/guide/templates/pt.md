# CODE Looper — guia de uso

CODE Looper é um looper multipista para Windows e Mac (versão prévia) que trabalha diretamente com um amplificador **Marshall CODE** por um único cabo USB: grava a guitarra pela entrada USB do amplificador, toca os loops pelo alto-falante dele, recebe comandos da pedaleira CODE e troca os presets e efeitos do amplificador.

## O que você precisa

* Windows 10 ou 11 e o [.NET 9 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/9.0).
* Ou, como versão prévia, um Mac com macOS 15 ou mais recente: veja “No Mac (versão prévia)” mais abaixo.
* Um amplificador Marshall CODE (testado no CODE 50) e um cabo USB. Não é preciso driver.
* Opcional: a pedaleira PEDL-91009 ligada ao amplificador, ou qualquer controlador MIDI.

## Primeiros passos

1. Baixe o programa na página [Releases](https://github.com/anomalisfree/CODE-Looper/releases) (ou compile a partir do código, veja o [README](../../README.md)), descompacte em qualquer pasta e execute `CodeLooper.exe`.
2. Ligue o amplificador, conecte-o por USB e abra o programa. Feche o Marshall Gateway e qualquer outro programa que use a porta MIDI do amplificador.
3. Veja os dois indicadores no alto (5 na imagem abaixo): a linha de áudio (“48 kHz · compartilhado …”) e “CODE: conectado” devem estar verdes.
4. O idioma da interface é escolhido na lista no canto superior direito (3). Muda na hora e fica salvo.

## No Mac (versão prévia)

Uma versão prévia para Mac está na página [Releases](https://github.com/anomalisfree/CODE-Looper/releases): o mesmo looper numa janela nova, que o Windows também vai receber com a versão 2.0. As imagens deste guia são do Windows.

* É preciso o macOS 15 Sequoia ou mais recente. Baixe o arquivo `mac-arm64` para um Mac com Apple silicon (M1 ou mais recente) ou `mac-x64` para um Mac com Intel; abra-o e mova o **CODE Looper** para Aplicativos.
* O app não é notarizado pela Apple, por isso na primeira vez o macOS se recusa a abri-lo: feche o aviso, abra **Ajustes do Sistema → Privacidade e Segurança** e clique em **Abrir Mesmo Assim**.
* Permita o microfone quando o macOS pedir: é assim que o macOS vê a entrada USB do CODE. Sem essa permissão o looper grava silêncio.
* Nos atalhos, Cmd substitui Ctrl. **[[main.open]]**, **[[main.save]]** e **[[main.export]]** também estão no menu **[[menu.file]]** da barra de menus.
* No Mac não há modo exclusivo; o **[[settings.buffer]]** é ajustado em **[[main.settings]]** (20 ms por padrão).
* As configurações, os logs e os backups dos presets ficam em `~/Library/Application Support/CodeLooper` em vez de `%APPDATA%\CodeLooper`.
* **[[settings.screenOn]]** e **[[settings.afterSleep]]** em **[[main.settings]]** estão ligados: enquanto o looper está aberto, a tela não apaga, e depois do repouso do Mac os loops ficam parados e o áudio volta sozinho.

## A janela principal

![Janela principal](../images/%LANG%/main.png)

| N.º | O que é |
|---|---|
| 1 | **[[main.open]]**, **[[main.save]]** — sessões (cada pista como arquivo WAV); **[[main.export]]** — todas as pistas mixadas num arquivo estéreo. |
| 2 | **[[main.calibrate]]** — mede a latência que o programa não vê sozinho (veja “Configurações e calibração”). |
| 3 | **[[main.settings]]** e o idioma da interface. |
| 4 | Medidores de entrada e saída; **[[main.gain]]** — ganho de entrada, **[[main.loops]]** — volume de todos os loops. |
| 5 | Estado: o áudio (taxa, modo, latências, uso de CPU) e o amplificador. |
| 6 | As pistas. |
| 7 | O painel CODE: o preset atual do amplificador e seus efeitos. |
| 8 | Transporte e modos de gravação. |
| 9 | Abas: **[[tabs.footswitch]]**, **[[tabs.timing]]**, **[[tabs.midi]]**, **[[tabs.audio]]**, **[[tabs.log]]**, **[[tabs.keys]]**. As mensagens do looper aparecem à direita das abas. |

## Seu primeiro loop

1. Ponha a pedaleira em **modo SWITCH** (o visor do amplificador mostra o número do preset). No modo PRESET os botões dela trocam de preset e não servem para o looper.
2. Aperte o **botão 1** (ou a **barra de espaço**): a pista selecionada grava. Toque uma frase.
3. Aperte o **botão 1** de novo: o loop se fecha e continua sem pausa, e você já grava um overdub por cima. Mais um toque termina o overdub e o loop simplesmente toca. (Com a outra ordem do botão, [[flow.playFirst]], o loop toca primeiro e o toque seguinte começa o overdub.)
4. O **botão 2** para a pista; dois toques rápidos a apagam (desfazer a traz de volta).
5. O **botão 3** passa para a próxima pista: grave nela a próxima parte.

O primeiro loop define o **ciclo** e o andamento. Pistas com **SYNC** ganham uma duração de ciclos inteiros (×2, ×3 …) e tocam no tempo com ele.

Com **[[opt.smartLoop]]** (ligado por padrão), não é preciso apertar exatamente no tempo: toque a frase **duas vezes ou mais** e feche a gravação — o looper encontra onde a frase se repetiu e deixa exatamente uma repetição.

## Uma pista

![Pista](../images/%LANG%/track.png)

| N.º | O que é |
|---|---|
| 1 | Número da pista, estado ([[state.empty]], [[state.recording]], [[state.playing]], [[state.overdubbing]] …) e duração do loop; “×2” — dois ciclos. |
| 2 | O anel mostra onde o loop está. Um clique na pista a seleciona. |
| 3 | O botão grande mostra o que o próximo toque fará: **[[btn.record]]**, **[[btn.overdub]]**, **[[btn.play]]**. |
| 4 | **DUB** overdub liga/desliga, **■** parar (duas vezes: apagar), **↶** desfazer a última camada, **↷** refazê-la, **✕** apagar a pista. |
| 5 | **[[track.vol]]** volume, **[[track.pan]]** pan, **FB** realimentação: quanto das camadas antigas fica a cada overdub (100% — nada some). |
| 6 | **M** mudo, **S** solo, **REV** ao contrário, **SYNC** duração em ciclos inteiros do primeiro loop. |
| 7 | O preset CODE da pista (**⤓** pega o atual do amplificador): o amplificador muda para ele quando você grava na pista ou a seleciona. Base no limpo e solo com drive, sem mexer no amplificador. |

## Transporte e modos de gravação

![Transporte](../images/%LANG%/transport.png)

| N.º | O que é |
|---|---|
| 1 | **[[transport.playAll]]**, **[[transport.stopAll]]**, **⟲** todos os loops do início, **[[transport.clearAll]]**. |
| 2 | **[[transport.tempo]]** e **[[transport.beatsPerCycle]]** (÷2, −, +, ×2); os pontos mostram o tempo, embaixo — a duração do ciclo. |
| 3 | **[[opt.recordLength]]**: “[[opt.byPress]]” ou 1, 2, 4, 8, 16 compassos — a gravação termina sozinha, na hora certa. O primeiro loop precisa de andamento fixo para isso. |
| 4 | **[[opt.startOnSound]]**: depois do toque a pista espera sua primeira nota; a gravação começa 5 ms antes do ataque dela. |
| 5 | **[[transport.metronome]]**, tempos por compasso, o som — [[metro.click]], [[metro.rock]], [[metro.pop]], [[metro.shuffle]], [[metro.ballad]] — e o volume. A bateria não entra nos loops (a entrada USB do amplificador só leva a guitarra), mas entra na gravação da apresentação. |
| 6 | **[[opt.fixedTempo]]**: o primeiro loop vira um número inteiro de compassos do andamento definido. |
| 7 | **[[opt.countIn]]**: um compasso de cliques antes da primeira gravação (só com andamento fixo). |
| 8 | **[[opt.smartLoop]]** e o quão regular você toca (“[[opt.accuracy]] …”) — veja abaixo. |
| 9 | **[[opt.quantize]]**: a partir da pista 2 a gravação começa e termina exatamente no ciclo. |
| 10 | **[[transport.flow]]**: [[flow.dubFirst]] ou [[flow.playFirst]]. |
| 11 | **[[transport.capture]]** (tecla **C**) — veja abaixo. |
| 12 | **[[perf.caption]]** (tecla **P**): grava tudo o que você ouve num arquivo WAV; **[[perf.folder]]** abre a pasta das gravações. |

Embaixo de cada chave está escrito o que ela faz; os detalhes ficam na dica. As ajudas de gravação (3, 4) vêm desligadas: enquanto você não as ligar, a gravação funciona como antes.

## Loop inteligente

Aperte gravar, toque uma frase duas vezes ou mais e feche a gravação (botão 1, Parar ou Overdub). O looper encontra onde a frase se repetiu e deixa exatamente uma repetição:

* o corte fica logo antes do ataque da nota com que a frase começa, e a duração do loop é a distância exata entre as repetições, então não é preciso apertar exatamente no tempo;
* o loop continua no tempo do que você tocava, mesmo que tenha apertado antes ou depois;
* da frase saem o número de tempos e o andamento; o metrônomo e a sincronização do delay os seguem.

Se nada se repetiu, você tem um loop normal pelos seus toques. Se o looper errou, aperte **Z** logo em seguida, antes do primeiro overdub: o loop pelos seus toques volta.

Com **andamento fixo** o loop continua sendo um número inteiro de compassos na grade do metrônomo: toque um riff de um compasso três vezes e fica um compasso. Nas pistas SYNC é igual, com ciclos no lugar de compassos.

**O quão regular você toca.** A lista “[[opt.accuracy]] …” embaixo da chave define o rigor da comparação das repetições. Vale para o loop inteligente e para “[[action.captureRecent]]”:

| Nível | Para quem |
|---|---|
| **[[accuracy.steady]]** (padrão) | notas a cerca de ±15 ms do tempo; a repetição precisa bater em cada trecho de 2 segundos, não só na média |
| **[[accuracy.loose]]** | toque bem irregular (cerca de ±18 ms); como nas versões anteriores |
| **[[accuracy.tight]]** | cerca de ±8 ms; o mais rigoroso, a segunda passada pode se afastar da primeira no máximo 60 ms |

Um loop falso é pior que um perdido: é preciso notá-lo e desfazê-lo, enquanto um perdido só deixa a gravação como você apertou. Por isso “[[accuracy.steady]]” é o padrão. A aba **[[tabs.timing]]** avalia cada gravação com as mesmas palavras: se ela disser algo pior que “[[accuracy.steady]]”, escolha “[[accuracy.loose]]”.

### [[action.captureRecent]]

Não é preciso apertar gravar antes: toque uma frase algumas vezes e aperte **C** (ou o botão). O looper encontra a frase nos últimos segundos do seu toque (até 12 s por frase) e faz dela um loop na pista selecionada ou na primeira livre. O loop já continua tocando no tempo. Se já há loops tocando, são pegos os últimos ciclos inteiros na grade deles. Essa ação também pode ir num botão da pedaleira ou de um controlador MIDI.

## O painel CODE

![Painel CODE](../images/%LANG%/amp.png)

| N.º | O que é |
|---|---|
| 1 | O preset atual: número, nome, modelo de amplificador, estágio de potência e gabinete. |
| 2 | **◀ ▶** e a lista trocam de preset (também **PageUp / PageDown**). |
| 3 | **[[code.editor]]** (tecla **E**) — veja abaixo. |
| 4 | Os botões do preset. |
| 5 | Efeitos: um clique liga ou desliga o bloco no amplificador. |
| 6 | **[[code.delaySync]]**: o tempo do delay do CODE segue o andamento do loop; escolha a figura (“[[code.delayNote]]”). |
| 7 | **[[code.trackPresets]]**: o amplificador muda para o preset da pista quando você grava nela ou a seleciona. |
| 8 | **⟳** reconecta ao amplificador e lê de novo os presets dele. |

O looper muda o som “ao vivo”, como os botões do amplificador. Ele grava na memória do amplificador **só** quando você salva um preset no editor.

## Editor de presets

![Editor de presets](../images/%LANG%/editor.png)

| N.º | O que é |
|---|---|
| 1 | **[[editor.tabAmp]]**: as 100 posições do amplificador (▶ — a que está soando); escolher uma muda o amplificador para ela. **[[editor.tabFile]]**: os presets de um arquivo aberto. |
| 2 | Nome do preset e de onde ele veio; “[[editor.dirty]]” se há alterações não salvas. |
| 3 | **[[editor.live]]**: cada mudança soa na hora no amplificador; nada é gravado numa posição. |
| 4 | **[[editor.saveFile]]** — salvar o preset como `.codepreset` (JSON legível) ou `.syx`. |
| 5 | **[[editor.store]]** — gravar o preset numa posição do amplificador. Antes da primeira gravação os 100 presets são copiados para `%APPDATA%\CodeLooper\code-backups`; depois a posição é lida de volta e comparada byte a byte. |
| 6 | A cadeia de sinal: um clique num bloco mostra os ajustes dele, a luz o liga e desliga. |
| 7 | O amplificador: modelo, Gain, Bass, Middle, Treble, Volume, Gate, estágio de potência (Presence, Resonance) e gabinete. |
| 8 | Os efeitos: tipo e todos os parâmetros com os nomes reais; o delay tem **TAP**. |
| 9 | **[[editor.readAll]]**, **[[editor.exportAll]]**, **[[editor.openFile]]** (`.codepreset`, `.codebank`, `.syx`). Um arquivo inteiro pode ser gravado de volta no amplificador — é assim que se restaura um backup. |

Botões: arraste para cima e para baixo (com **Shift** para passos finos), roda do mouse, setas; um clique duplo põe o valor do meio. A janela não é modal: o looper e a pedaleira continuam funcionando enquanto ela está aberta.

## [[main.tuner]]

![Afinador](../images/%LANG%/tuner.png)

Aperte **[[main.tuner]]** no alto, a tecla **T** ou um botão da pedaleira ao qual você atribuiu “[[action.tuner]]”. O afinador abre por cima das faixas; **T**, **Esc** ou **✕** o fecham. Os loops continuam tocando e nada é enviado ao amplificador.

| N.º | O que é |
|---|---|
| 1 | A nota de destino, com a oitava; embaixo, a corda, a frequência em Hz e o desvio em cents (¢, um centésimo de semitom). |
| 2 | O ponteiro: à esquerda do meio, baixa; à direita, alta; a zona verde é ±2 cents. Embaixo, o estroboscópio: as faixas correm para o lado do desvio, mais rápido quanto mais desafinada estiver a corda, e param quando ela está afinada — assim aparece até uma fração de cent. |
| 3 | As cordas da afinação: a que você está afinando fica em destaque, e uma corda que se mantém afinada por meio segundo ganha um ✓. |
| 4 | A afinação: [[tuner.t.chromatic]], [[tuner.t.standard]], [[tuner.t.dropD]], [[tuner.t.halfDown]], [[tuner.t.fullDown]], [[tuner.t.dropC]], DADGAD, [[tuner.t.openG]], [[tuner.t.openD]], [[tuner.t.sevenString]]. Numa afinação, o afinador indica a corda mais próxima, mesmo a um tom inteiro; cromático mostra qualquer nota. |
| 5 | Diapasão **A4**: **−** / **+** de 410 a 470 Hz; um clique duplo volta a 440. |
| 6 | Nomes das notas: C D E ou Dó Ré Mi. |
| 7 | Fecha o afinador. |

O afinador ouve o som que o amplificador manda pelo USB, já depois do modelo de amplificador e dos efeitos. Ele mede com precisão de frações de cent em presets limpos e distorcidos, mas chorus, flanger, vibrato e efeitos de pitch fazem o ponteiro oscilar: para afinar, escolha um preset limpo ou desligue esses efeitos. Toque uma corda de cada vez e deixe soar. Um ataque forte deixa a corda alta por um ou dois segundos (o Mi grave, até 30 cents): o afinador só a considera afinada quando a altura para de se mover; então toque com suavidade ou afine pela altura em que ela se acomoda.

## [[tabs.footswitch]]

![Pedaleira e MIDI](../images/%LANG%/footswitch.png)

| N.º | O que é |
|---|---|
| 1 | As atribuições: que botão ou mensagem MIDI faz o quê. |
| 2 | **[[foot.standard]]** devolve o conjunto padrão abaixo. |
| 3 | Nova atribuição: escolha a ação e a pista, depois **[[foot.learn]]** e aperte o botão da pedaleira ou do controlador. |

O conjunto padrão, para a pedaleira em **modo SWITCH**:

| Botão | Efeito nele (padrão) | MIDI do CODE | Ação do looper |
|---|---|---|---|
| 1 | Pedal | CC 75 | [[action.recPlay]] |
| 2 | Mod | CC 85 | [[action.stop]] (duas vezes rápido — apagar a pista) |
| 3 | Delay | CC 103 | [[action.nextTrack]] (e o preset CODE dela) |
| — | Reverb, se estiver num botão | CC 108 | [[action.undoRedo]] |

O quarto botão não envia nada pelo USB: ele troca de banco e sai do modo SWITCH.

O looper reconhece um botão pelo efeito que ele liga. Como o toque também liga esse efeito no amplificador, o looper o volta na hora (“[[foot.revert]]”, dá para desligar em cada atribuição); o efeito pode piscar por alguns milissegundos. Se o seu preset tem outros efeitos nos botões, atribua-os com **[[foot.learn]]**. A aba **[[tabs.midi]]** mostra tudo o que o amplificador envia.

## [[tabs.timing]]

![Regularidade](../images/%LANG%/timing.png)

Depois de cada gravação (um primeiro loop ou um overdub) o looper analisa o quão regular ela foi.

| N.º | O que é |
|---|---|
| 1 | As gravações (as últimas 30, até fechar o programa). |
| 2 | **±N ms** — quanto as notas costumam se afastar do tempo: até 8 ms “[[timing.v1]]”, até 15 “[[timing.v2]]”, até 25 “[[timing.v3]]”, até 40 “[[timing.v4]]”, acima disso “[[timing.v5]]”. Embaixo: se você corre ou atrasa, se o andamento escorrega, se o primeiro tempo do compasso e as notas entre os tempos chegam antes ou depois. |
| 3 | Cada ponto é uma nota: em cima — atrasada, embaixo — adiantada; a cor mostra a distância do tempo. A linha azul é o seu próprio tempo; se ela inclina, o andamento escorrega. |

O tempo é o metrônomo ou os loops com que você tocava; sem eles, as notas são comparadas com o seu próprio andamento. Gravações com menos de 2,5 s ou menos de 8 notas não são avaliadas. A análise roda em segundo plano e não muda nada nos loops; dá para desligá-la nas configurações.

## Configurações e calibração

![Configurações](../images/%LANG%/settings.png)

* **[[settings.input]]** e **[[settings.output]]** — o áudio USB do amplificador (o Windows o chama de “Interface de áudio digital (CODE)” ou algo parecido).
* **[[settings.wasapi]]**: **[[settings.shared]]** ou **[[settings.exclusive]]**. A menor latência é o modo exclusivo com **[[settings.buffer]]** de 3–5 ms (no CODE 50: entrada ≈2 ms, saída ≈3 ms); outros programas então não conseguem tocar pelo CODE.
* **[[settings.offset]]** é definida pela calibração; **[[settings.monitor]]** quase nunca é preciso — o CODE soa sozinho.
* **[[settings.tracks]]** (até 8), **[[settings.maxLoop]]** (até 8 min), **[[settings.undo]]**.
* **[[settings.doubleStop]]**, **[[settings.autosave]]**, **[[settings.timing]]** — ligados por padrão.
* **[[settings.midiPort]]**, **[[settings.midiChannel]]**, **[[settings.footLatency]]**, **[[settings.extraMidi]]**.

![Calibração](../images/%LANG%/calibration.png)

O programa mede sozinho a latência USB; o Windows só não vê o atraso dos conversores dentro do amplificador. Aperte **[[main.calibrate]]**, abafe as cordas com a palma da mão do braço, aperte **[[cal.start]]** e bata nas cordas no tempo dos 14 cliques altos. Depois **[[common.apply]]**. A correção fica salva separadamente para cada dispositivo e modo.

## Sessões, gravações, salvamento automático

* **[[main.save]]** grava cada pista como WAV (32-bit float) mais `session.json` (andamento, volumes, presets CODE) em `Documentos\CODE Looper\Sessions`. **[[main.open]]** carrega uma sessão.
* **[[main.export]]** mixa todas as pistas num arquivo WAV estéreo.
* **[[perf.caption]]** (**P**) grava tudo o que soa — a guitarra com os loops e a bateria — num WAV de 24 bits em `Documentos\CODE Looper\Recordings`. Os cliques do metrônomo não são gravados.
* **Salvamento automático**: os loops são salvos em segundo plano. Depois de uma falha ou de um fechamento acidental, uma linha acima das abas oferece recuperá-los: **[[autosave.restore]]** ou **[[autosave.hide]]**.
* **Apagar pode ser desfeito**: **Z** traz de volta uma pista apagada com suas camadas, enquanto nada novo for gravado nela.

## Teclas

| Tecla | Ação |
|---|---|
| Espaço | [[keys.recPlay]] |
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

## Se algo não funcionar

* **“[[code.notConnected]]”** — confira o cabo USB, feche o Marshall Gateway e outros programas que usem a porta MIDI do amplificador, aperte **⟳** no painel CODE.
* **Sem som ou erro de áudio** — nas configurações escolha o CODE como entrada e saída; tente o modo **[[settings.shared]]**; aba **[[tabs.audio]]** → **[[audio.restart]]**.
* **Os loops não ficam no tempo com o seu toque** — faça a calibração.
* **A pedaleira não faz nada** — ponha-a no modo SWITCH; olhe a aba **[[tabs.midi]]**; aperte **[[foot.standard]]**.
* **O loop inteligente cortou o trecho errado** — aperte **Z** na hora; se acontece com frequência, escolha em “[[opt.accuracy]] …” um nível mais rigoroso; se repetições reais são perdidas, um mais flexível.
* **Registros** para relatar um problema: `%APPDATA%\CodeLooper\looper.log` (comandos e cada decisão do loop inteligente), `midi-monitor.log`, `error.log`; as últimas gravações do loop inteligente ficam em `%APPDATA%\CodeLooper\smart-takes`.
