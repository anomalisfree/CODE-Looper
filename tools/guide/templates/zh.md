# CODE Looper 使用说明

CODE Looper 是一款适用于 Windows 和 Mac（预览版）的多轨循环录音软件（Looper），只需一根 USB 线就能直接配合 **Marshall CODE** 音箱使用：从音箱的 USB 输入录下吉他，通过音箱的扬声器播放循环，接收 CODE 脚踏开关的指令，并切换音箱的预设和效果。

## 需要准备

* Windows 10 或 11，以及 [.NET 9 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/9.0)。
* 或者，预览版：macOS 15 或更新版本的 Mac，见下文“Mac 版（预览版）”。
* 一台 Marshall CODE 音箱（已在 CODE 50 上测试）和一根 USB 线。不需要驱动。
* 可选：接在音箱上的 PEDL-91009 脚踏开关，或任意 MIDI 控制器。

## 开始使用

1. 在 [Releases](https://github.com/anomalisfree/CODE-Looper/releases) 页面下载程序（或从源码编译，见 [README](../../README.md)），解压到任意文件夹，运行 `CodeLooper.exe`。
2. 打开音箱，用 USB 连接电脑，然后启动程序。请关闭 Marshall Gateway 以及其他占用音箱 MIDI 端口的程序。
3. 看顶部的两个指示灯（下图中的 5）：音频一行（“48 kHz · 共享 …”）和“CODE: 已连接”都应为绿色。
4. 界面语言在右上角的列表（3）中选择，立即生效并会被记住。

## Mac 版（预览版）

Mac 版的预览版在 [Releases](https://github.com/anomalisfree/CODE-Looper/releases) 页面：同样的功能，换成了新窗口；Windows 也会在 2.0 版用上这个窗口。本指南中的图片来自 Windows。

* 需要 macOS 15 Sequoia 或更新版本。Apple 芯片（M1 或更新）的 Mac 请下载 `mac-arm64` 压缩包，Intel 芯片的 Mac 请下载 `mac-x64`；打开后把 **CODE Looper** 移到“应用程序”文件夹。
* 此应用未经 Apple 公证，所以第一次打开时 macOS 会拒绝：关闭提示，打开 **系统设置 → 隐私与安全性**，点击 **仍要打开**。
* macOS 询问麦克风权限时请允许：macOS 把 CODE 的 USB 输入当作麦克风。不允许的话，录到的只有静音。
* 快捷键中用 Cmd 代替 Ctrl。**[[main.open]]**、**[[main.save]]** 和 **[[main.export]]** 也在菜单栏的 **[[menu.file]]** 菜单里。
* Mac 上没有独占模式；**[[settings.buffer]]** 在 **[[main.settings]]** 中设置（默认 20 ms）。
* 设置、日志和预设备份位于 `~/Library/Application Support/CodeLooper`，而不是 `%APPDATA%\CodeLooper`。
* **[[main.settings]]** 中的 **[[settings.screenOn]]** 和 **[[settings.afterSleep]]** 默认开启：程序打开期间屏幕不会熄灭；Mac 睡眠后，循环会停止，音频会自动恢复。

## 主窗口

![主窗口](../images/%LANG%/main.png)

| 编号 | 说明 |
|---|---|
| 1 | **[[main.open]]**、**[[main.save]]** — 工程（每条音轨保存为一个 WAV 文件）；**[[main.export]]** — 把所有音轨混成一个立体声文件。 |
| 2 | **[[main.calibrate]]** — 测量程序自己看不到的延迟（见“设置与校准”）。 |
| 3 | **[[main.settings]]** 和界面语言。 |
| 4 | 输入和输出电平表；**[[main.gain]]** 是输入增益，**[[main.loops]]** 是所有循环的音量。 |
| 5 | 状态：音频（采样率、模式、延迟、CPU 占用）和音箱。 |
| 6 | 音轨。 |
| 7 | CODE 面板：音箱当前的预设和效果。 |
| 8 | 走带控制和录音模式。 |
| 9 | 选项卡：**[[tabs.footswitch]]**、**[[tabs.timing]]**、**[[tabs.midi]]**、**[[tabs.audio]]**、**[[tabs.log]]**、**[[tabs.keys]]**。Looper 的提示信息显示在选项卡右侧。 |

## 第一个循环

1. 把脚踏开关切到 **SWITCH 模式**（音箱屏幕显示预设编号）。在 PRESET 模式下，它的按钮会切换预设，不能用来控制 Looper。
2. 按 **按钮 1**（或 **空格键**）：选中的音轨开始录音。弹一段乐句。
3. 再按一次 **按钮 1**：循环闭合并无缝继续播放，同时你立刻在上面叠录（overdub）。再按一次结束叠录，循环继续播放。（如果按钮顺序选的是另一种 [[flow.playFirst]]，循环先播放，下一次按下才开始叠录。）
4. **按钮 2** 停止音轨；快速按两次则清除音轨（撤销可以恢复）。
5. **按钮 3** 切换到下一条音轨：在那里录下一个声部。

第一个循环决定 **周期** 和速度。开启 **SYNC** 的音轨长度为整数个周期（×2、×3 …），并与之合拍。

开启 **[[opt.smartLoop]]**（默认开启）时，不需要精确地踩在拍子上：把乐句弹 **两遍或更多**，然后结束录音——Looper 会找到乐句重复的位置，只保留恰好一遍。

## 音轨

![音轨](../images/%LANG%/track.png)

| 编号 | 说明 |
|---|---|
| 1 | 音轨编号、状态（[[state.empty]]、[[state.recording]]、[[state.playing]]、[[state.overdubbing]] …）和循环长度；“×2”表示两个周期。 |
| 2 | 圆环显示循环当前的位置。点击音轨即可选中它。 |
| 3 | 大按钮显示下一次按下会做什么：**[[btn.record]]**、**[[btn.overdub]]**、**[[btn.play]]**。 |
| 4 | **DUB** 叠录开/关，**■** 停止（按两次：清除），**↶** 撤销最后一层，**↷** 重做，**✕** 清除音轨。 |
| 5 | **[[track.vol]]** 音量，**[[track.pan]]** 声像，**FB** 反馈：每次叠录时旧的层保留多少（100% 表示完全不衰减）。 |
| 6 | **M** 静音，**S** 独奏，**REV** 反向，**SYNC** 长度为第一个循环周期的整数倍。 |
| 7 | 音轨的 CODE 预设（**⤓** 读取音箱当前预设）：在这条音轨上录音或选中它时，音箱会切换到这个预设。不用动音箱，就能用干净音色录节奏、用失真音色录独奏。 |

## 走带控制和录音模式

![走带控制](../images/%LANG%/transport.png)

| 编号 | 说明 |
|---|---|
| 1 | **[[transport.playAll]]**、**[[transport.stopAll]]**、**⟲** 所有循环从头开始、**[[transport.clearAll]]**。 |
| 2 | **[[transport.tempo]]** 和 **[[transport.beatsPerCycle]]**（÷2、−、+、×2）；圆点显示节拍，下方是周期长度。 |
| 3 | **[[opt.recordLength]]**：“[[opt.byPress]]”或 1、2、4、8、16 小节——选择小节数时录音会准时自动结束。第一个循环需要固定速度才能这样用。 |
| 4 | **[[opt.startOnSound]]**：按下后音轨等待你的第一个音；录音从它起音前 5 ms 开始。 |
| 5 | **[[transport.metronome]]**、每小节拍数、音色（[[metro.click]]、[[metro.rock]]、[[metro.pop]]、[[metro.shuffle]]、[[metro.ballad]]）和音量。鼓声不会进入循环（音箱的 USB 输入只传吉他），但会进入演奏录音。 |
| 6 | **[[opt.fixedTempo]]**：第一个循环成为设定速度下的整数个小节。 |
| 7 | **[[opt.countIn]]**：第一次录音前先响一小节的点击声（仅在固定速度时）。 |
| 8 | **[[opt.smartLoop]]** 以及你演奏的稳定程度（“[[opt.accuracy]] …”）——见下文。 |
| 9 | **[[opt.quantize]]**：从第 2 条音轨起，录音恰好在周期上开始和结束。 |
| 10 | **[[transport.flow]]**：[[flow.dubFirst]] 或 [[flow.playFirst]]。 |
| 11 | **[[transport.capture]]**（**C** 键）——见下文。 |
| 12 | **[[perf.caption]]**（**P** 键）：把你听到的一切录成 WAV 文件；**[[perf.folder]]** 打开录音文件夹。 |

每个开关下方都写着它的作用，详情见提示框。录音辅助功能（3、4）默认关闭：不打开它们，录音方式就和以前一样。

## 智能循环

开始录音，把乐句弹两遍或更多，然后结束录音（按钮 1、停止或叠录）。Looper 会找到乐句重复的位置，只保留恰好一遍：

* 切点就在乐句第一个音的起音之前，循环长度就是两次重复之间的准确间隔，所以不必正好踩在拍子上；
* 即使你按早了或按晚了，循环也会按你弹的节奏继续；
* 拍数和速度由乐句得出，节拍器和延迟同步都跟随它们。

如果没有重复，就得到一个按你按键时间录下的普通循环。如果 Looper 判断错了，请在第一次叠录之前马上按 **Z**：会恢复按按键时间录下的循环。

在 **固定速度** 下，循环仍是节拍器网格上的整数个小节：把一小节的 riff 弹三遍，就留下一小节。SYNC 音轨也一样，只是单位从小节换成周期。

**你演奏的稳定程度。** 开关下方的“[[opt.accuracy]] …”列表决定比较重复时有多严格。它同时作用于智能循环和“[[action.captureRecent]]”：

| 级别 | 适合谁 |
|---|---|
| **[[accuracy.steady]]**（默认） | 音符偏离节拍约 ±15 ms；重复必须在每个 2 秒片段上都吻合，而不只是平均吻合 |
| **[[accuracy.loose]]** | 很不稳定的演奏（约 ±18 ms）；与以前的版本相同 |
| **[[accuracy.tight]]** | 约 ±8 ms；最严格，第二遍与第一遍最多相差 60 ms |

错误的循环比漏掉的循环更麻烦：你得发现它并撤销，而漏掉的循环只是保留你按键时的录音。所以默认是“[[accuracy.steady]]”。**[[tabs.timing]]** 选项卡用同样的词语评价每一次录音：如果评价比“[[accuracy.steady]]”差，请选择“[[accuracy.loose]]”。

### [[action.captureRecent]]

不需要事先按录音：把乐句弹几遍，然后按 **C**（或按钮）。Looper 会在你最近几秒的演奏中（每句最长 12 秒）找到乐句，并把它做成循环放到选中的或第一条空音轨上。循环立刻按节奏继续播放。如果已有循环在播放，就按它们的网格取最后几个完整周期。这个操作也可以分配给脚踏开关或 MIDI 控制器的按钮。

## CODE 面板

![CODE 面板](../images/%LANG%/amp.png)

| 编号 | 说明 |
|---|---|
| 1 | 当前预设：编号、名称、音箱模型、功放和箱体。 |
| 2 | **◀ ▶** 和列表用于切换预设（也可以用 **PageUp / PageDown**）。 |
| 3 | **[[code.editor]]**（**E** 键）——见下文。 |
| 4 | 预设的旋钮。 |
| 5 | 效果：点击即可在音箱上打开或关闭该模块。 |
| 6 | **[[code.delaySync]]**：CODE 的延迟时间跟随循环速度；选择音符时值（“[[code.delayNote]]”）。 |
| 7 | **[[code.trackPresets]]**：在音轨上录音或选中它时，音箱切换到这条音轨的预设。 |
| 8 | **⟳** 重新连接音箱并重新读取它的预设。 |

Looper 像转动音箱上的旋钮一样“实时”改变音色。**只有**在编辑器里保存预设时，它才会写入音箱的存储。

## 预设编辑器

![预设编辑器](../images/%LANG%/editor.png)

| 编号 | 说明 |
|---|---|
| 1 | **[[editor.tabAmp]]**：音箱的 100 个存储位（▶ 表示正在发声的那个）；选中一个，音箱就切换过去。**[[editor.tabFile]]**：已打开文件中的预设。 |
| 2 | 预设名称及其来源；有未保存的修改时显示“[[editor.dirty]]”。 |
| 3 | **[[editor.live]]**：每次修改立即在音箱上发声；不会写入任何存储位。 |
| 4 | **[[editor.saveFile]]** — 把预设保存为 `.codepreset`（可读的 JSON）或 `.syx`。 |
| 5 | **[[editor.store]]** — 把预设写入音箱的存储位。第一次写入前，全部 100 个预设会备份到 `%APPDATA%\CodeLooper\code-backups`；写入后会读回该存储位并逐字节比较。 |
| 6 | 信号链：点击模块显示它的旋钮，指示灯用于打开或关闭它。 |
| 7 | 音箱：模型、Gain、Bass、Middle、Treble、Volume、Gate、功放（Presence、Resonance）和箱体。 |
| 8 | 效果：类型以及所有参数的真实名称；延迟有 **TAP**。 |
| 9 | **[[editor.readAll]]**、**[[editor.exportAll]]**、**[[editor.openFile]]**（`.codepreset`、`.codebank`、`.syx`）。整个文件可以写回音箱——备份就是这样恢复的。 |

旋钮：上下拖动（按住 **Shift** 更精细）、鼠标滚轮、方向键；双击设为中间值。窗口不是模态的：打开时 Looper 和脚踏开关照常工作。

## [[main.tuner]]

![调音器](../images/%LANG%/tuner.png)

按顶部的 **[[main.tuner]]**、**T** 键, 或分配了“[[action.tuner]]”的踏板按钮。调音器显示在音轨上方; **T**、**Esc** 或 **✕** 关闭它。循环继续播放, 不会向音箱发送任何内容。

| 编号 | 说明 |
|---|---|
| 1 | 要调到的音及其八度; 下面是弦、频率 (Hz) 和偏差 (音分 ¢, 半音的百分之一)。 |
| 2 | 指针: 中线左边偏低, 右边偏高; 绿色区域为 ±2 音分。下面是频闪条: 条纹朝偏差方向移动, 偏得越多移得越快, 调准时静止不动, 因此连不到一个音分的偏差也能看出。 |
| 3 | 定弦的各根弦: 正在调的弦带边框, 保持调准半秒的弦会打上 ✓。 |
| 4 | 定弦: [[tuner.t.chromatic]], [[tuner.t.standard]], [[tuner.t.dropD]], [[tuner.t.halfDown]], [[tuner.t.fullDown]], [[tuner.t.dropC]], DADGAD, [[tuner.t.openG]], [[tuner.t.openD]], [[tuner.t.sevenString]]。选择定弦后, 调音器会显示最近的那根弦, 即使相差一个全音; 半音阶模式显示任意音。 |
| 5 | 标准音高 **A4**: **−** / **+** 在 410 到 470 Hz 之间调整; 双击恢复 440。 |
| 6 | 音名: C D E 或 Do Re Mi。 |
| 7 | 关闭调音器。 |

调音器听到的是音箱通过 USB 送出的声音, 也就是经过音箱模型和效果之后的声音。无论干净还是失真的预设, 它都能精确到零点几个音分, 但合唱、镶边、颤音和变调效果会让指针摆动: 调音时请选择干净的预设, 或关闭这些效果。每次弹一根弦, 让它持续发声。用力拨弦会让弦在一两秒内偏高 (低音 E 弦最多高 30 音分): 调音器要等音高稳定后才判定为准, 所以请轻轻拨弦, 或按音高稳定下来的位置来调。

## [[tabs.footswitch]]

![脚踏开关与 MIDI](../images/%LANG%/footswitch.png)

| 编号 | 说明 |
|---|---|
| 1 | 分配：哪个按钮或 MIDI 消息执行什么操作。 |
| 2 | **[[foot.standard]]** 恢复下面的标准设置。 |
| 3 | 新分配：选择操作和音轨，然后点 **[[foot.learn]]**，再按脚踏开关或控制器上的按钮。 |

**SWITCH 模式**下脚踏开关的标准设置：

| 按钮 | 按钮上的效果（默认） | CODE 发出的 MIDI | Looper 操作 |
|---|---|---|---|
| 1 | Pedal | CC 75 | [[action.recPlay]] |
| 2 | Mod | CC 85 | [[action.stop]]（快速按两次清除音轨） |
| 3 | Delay | CC 103 | [[action.nextTrack]]（及其 CODE 预设） |
| — | Reverb（如果它被分配到按钮上） | CC 108 | [[action.undoRedo]] |

第四个按钮不通过 USB 发送任何内容：它切换音色库并退出 SWITCH 模式。

Looper 根据按钮切换的效果来识别它。按下按钮时音箱上的这个效果也会被切换，所以 Looper 会立即把它切回去（“[[foot.revert]]”，每个分配都可以关闭）；效果可能会闪烁几毫秒。如果你的预设在按钮上放的是别的效果，请用 **[[foot.learn]]** 分配。**[[tabs.midi]]** 选项卡显示音箱发出的所有内容。

## [[tabs.timing]]

![节奏稳定度](../images/%LANG%/timing.png)

每次录音（第一个循环或叠录）之后，Looper 都会分析你弹得有多稳。

| 编号 | 说明 |
|---|---|
| 1 | 录音记录（最近 30 次，直到关闭程序）。 |
| 2 | **±N ms** — 音符通常偏离节拍多少：8 ms 以内“[[timing.v1]]”，15 以内“[[timing.v2]]”，25 以内“[[timing.v3]]”，40 以内“[[timing.v4]]”，更大则“[[timing.v5]]”。下方显示：你是抢拍还是拖拍，速度是否漂移，小节第一拍和拍子之间的音是偏早还是偏晚。 |
| 3 | 每个点是一个音：上方为偏晚，下方为偏早；颜色表示离节拍的距离。蓝线是你自己的节拍；如果它倾斜，说明速度在漂移。 |

节拍指你跟着弹的节拍器或循环；没有它们时，就和你自己的速度比较。短于 2.5 秒或少于 8 个音的录音不做分析。分析在后台进行，不会改动循环；可以在设置中关闭。

## 设置与校准

![设置](../images/%LANG%/settings.png)

* **[[settings.input]]** 和 **[[settings.output]]** — 音箱的 USB 音频（Windows 中名为“数字音频接口 (CODE)”或类似名称）。
* **[[settings.wasapi]]**：**[[settings.shared]]** 或 **[[settings.exclusive]]**。延迟最低的是独占模式加 3–5 ms 的 **[[settings.buffer]]**（CODE 50 上输入 ≈2 ms，输出 ≈3 ms）；此时其他程序无法通过 CODE 发声。
* **[[settings.offset]]** 由校准设定；**[[settings.monitor]]** 通常不需要——CODE 本身就会发声。
* **[[settings.tracks]]**（最多 8）、**[[settings.maxLoop]]**（最长 8 分钟）、**[[settings.undo]]**。
* **[[settings.doubleStop]]**、**[[settings.autosave]]**、**[[settings.timing]]** — 默认开启。
* **[[settings.midiPort]]**、**[[settings.midiChannel]]**、**[[settings.footLatency]]**、**[[settings.extraMidi]]**。

![校准](../images/%LANG%/calibration.png)

USB 延迟由程序自己测量；Windows 唯一看不到的是音箱内部转换器的延迟。按 **[[main.calibrate]]**，用按弦手的手掌捂住琴弦，按 **[[cal.start]]**，然后跟着 14 下响亮的点击声扫弦。最后按 **[[common.apply]]**。修正值会针对每个设备和模式分别保存。

## 工程、录音、自动保存

* **[[main.save]]** 把每条音轨保存为 WAV（32-bit float），并把 `session.json`（速度、音量、CODE 预设）保存到 `文档\CODE Looper\Sessions`。**[[main.open]]** 载入工程。
* **[[main.export]]** 把所有音轨混成一个立体声 WAV 文件。
* **[[perf.caption]]**（**P**）把所有声音——吉他、循环和鼓——录成 24 位 WAV，保存到 `文档\CODE Looper\Recordings`。节拍器的点击声不会被录进去。
* **自动保存**：循环在后台保存。程序崩溃或误关闭后，选项卡上方会出现一行提示，可以恢复它们：**[[autosave.restore]]** 或 **[[autosave.hide]]**。
* **清除可以撤销**：只要还没在这条音轨上录新内容，按 **Z** 就能连同各层一起恢复被清除的音轨。

## 按键

| 按键 | 操作 |
|---|---|
| 空格 | [[keys.recPlay]] |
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

## 遇到问题时

* **“[[code.notConnected]]”** — 检查 USB 线，关闭 Marshall Gateway 和其他占用音箱 MIDI 端口的程序，然后点 CODE 面板上的 **⟳**。
* **没有声音或出现音频错误** — 在设置中把输入和输出都选为 CODE；试试 **[[settings.shared]]** 模式；**[[tabs.audio]]** 选项卡 → **[[audio.restart]]**。
* **循环和你的演奏对不上拍** — 做一次校准。
* **脚踏开关没有反应** — 把它切到 SWITCH 模式；查看 **[[tabs.midi]]** 选项卡；点 **[[foot.standard]]**。
* **智能循环切错了片段** — 立即按 **Z**；如果经常发生，在“[[opt.accuracy]] …”中选更严格的级别；如果真正的重复没被找到，选更宽松的级别。
* **日志**（报告问题时使用）：`%APPDATA%\CodeLooper\looper.log`（指令和智能循环的每次判断）、`midi-monitor.log`、`error.log`；智能循环最近的录音保存在 `%APPDATA%\CodeLooper\smart-takes`。
