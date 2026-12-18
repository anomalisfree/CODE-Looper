using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CodeLooper.Desktop.Controls;
using CodeLooper.Desktop.Diagnostics;
using CodeLooper.Desktop.ViewModels;
using CodeLooper.Desktop.Views;
using CodeLooper.Localization;
using CodeLooper.Marshall;
using CodeLooper.Midi;
using static CodeLooper.Desktop.Tests.TestWindow;

namespace CodeLooper.Desktop.Tests;

/// <summary>
/// The CODE preset editor on a CODE in memory (<see cref="FakeCode"/>): it reads, plays edits live as Control
/// Changes, and writes into the amp's memory only on the store panel's Store button, after backing up all 100 slots
/// and the slot itself, then reads the slot back. Backups go to a folder of the test, never the app's own.
/// </summary>
public sealed class PresetEditorTests : IDisposable
{
    private readonly string _language = L.Language;
    private readonly string _backups = Path.Combine(Path.GetTempPath(), $"codelooper-backups-{Guid.NewGuid():N}");

    public void Dispose()
    {
        L.SetLanguage(_language);
        try { Directory.Delete(_backups, recursive: true); } catch { /* none made */ }
    }

    public static TheoryData<string> Languages => [.. L.Languages.Select(l => l.Code)];

    /// <summary>Runs the UI thread's work until <paramref name="done"/> (the amp's answers come from other threads).</summary>
    private static void Until(Func<bool> done, string what, double seconds = 15)
    {
        var clock = Stopwatch.StartNew();
        while (!done())
        {
            if (clock.Elapsed.TotalSeconds > seconds) Assert.Fail($"waited {seconds} s for {what}");
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(5);
        }
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Runs the UI thread's work for a while (for what must not happen).</summary>
    private static void Wait(double seconds)
    {
        var clock = Stopwatch.StartNew();
        while (clock.Elapsed.TotalSeconds < seconds)
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(5);
        }
    }

    /// <summary>The looper on the CODE in memory, connected, with all 100 names read (as after the app's start).</summary>
    private static Looper Connected(FakeCode code, string language = "en")
    {
        var looper = new Looper(language, code);
        Assert.True(looper.Vm.Host.ConnectAmp());
        Until(() => looper.Vm.Host.Amp.Presets.All(p => p is not null), "the names of all presets");
        return looper;
    }

    /// <summary>The editor over the looper, with its backups in the test's folder; open once it shows the amp's preset.</summary>
    private (PresetEditorWindow Window, PresetEditorViewModel Editor) OpenEditor(Looper looper)
    {
        var editor = new PresetEditorViewModel(looper.Vm.Host, new AvaloniaUi(), looper.Dialogs, _backups);
        var window = new PresetEditorWindow { DataContext = editor };
        window.Show(looper.Window);
        Until(() => editor.SourceText == L.F("ed.ampSlot", 1), "the editor to show the amp's preset");
        window.UpdateLayout();
        return (window, editor);
    }

    private static ParamViewModel Param(BlockViewModel block, string id) => block.Params.Single(p => p.Id == id);

    private static bool IsStore(byte[] m) => m[7] == CodeSysEx.LocationPreset && m[8] == CodeSysEx.CmdSet;

    // ------------------------------------------------------------------ opening and editing

    [AvaloniaFact]
    public void The_E_key_and_the_button_open_one_editor_that_reads_the_amp_and_sends_nothing()
    {
        var log = new FileInfo(MainViewModel.MidiLogPath);
        var logBefore = log.Exists ? (log.Length, log.LastWriteTimeUtc) : default;
        var code = new FakeCode();
        using var looper = Connected(code);
        int sent = code.SentCopy().Count;

        looper.Press(Key.E, PhysicalKey.E);
        var window = looper.Dialog<PresetEditorWindow>();
        var editor = (PresetEditorViewModel)window.DataContext!;
        Until(() => editor.SourceText == L.F("ed.ampSlot", 1), "the editor to show the amp's preset");
        Assert.Equal("Slot 01", editor.PresetName.Trim());
        Assert.False(editor.IsDirty);
        Assert.True(editor.AmpConnected);
        Assert.Equal(L.F("ed.attached", 1, code.Slots[0].Name), editor.StatusText);
        Assert.All(editor.Slots, s => Assert.StartsWith("Slot ", s.Name));

        looper.Press(Key.E, PhysicalKey.E);
        looper.Click(Find<Button>(looper.Window, "AmpEditor"));
        Assert.Same(window, looper.Dialog<PresetEditorWindow>());   // still the one window

        Wait(0.3);
        Assert.Equal(sent, code.SentCopy().Count);                  // no Program or Control Change
        Assert.Empty(code.Stores);
        Assert.All(code.SysExCopy(), m => Assert.Equal(CodeSysEx.CmdRecall, m[8]));
        window.Close();

        log.Refresh();                                              // the made-up amp stays out of the player's MIDI log
        Assert.Equal(logBefore, log.Exists ? (log.Length, log.LastWriteTimeUtc) : default);
    }

    [AvaloniaFact]
    public void Edits_play_on_the_amp_as_Control_Changes_and_store_nothing()
    {
        var code = new FakeCode();
        using var looper = Connected(code);
        var (window, editor) = OpenEditor(looper);

        // a knob dragged up: 220 pixels are its whole range
        var bass = window.GetVisualDescendants().OfType<Knob>().Single(k => k.Label == "Bass");
        int before = bass.Value;
        var from = bass.TranslatePoint(new Point(bass.Bounds.Width / 2, 20), window)!.Value;
        window.MouseDown(from, MouseButton.Left);
        window.MouseMove(new Point(from.X, from.Y - 22));
        window.MouseMove(new Point(from.X, from.Y - 44));
        window.MouseUp(new Point(from.X, from.Y - 44), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        int expected = Math.Min(100, before + 20);
        Assert.Equal(expected, Param(editor.Amp, "Bass").Value);
        Assert.Equal(MidiMessage.ControlChange(1, CodeCC.Bass, expected), code.SentCopy()[^1]);

        // an effect switched off on its card, then another type for the reverb
        bool delayOn = editor.Delay.IsOn;
        editor.Delay.ToggleCommand.Execute(null);
        Assert.Equal(MidiMessage.ControlChange(1, CodeCC.OnOffCc(FxBlock.Delay), delayOn ? 0 : 1), code.SentCopy()[^1]);
        int reverb = (editor.Reverb.TypeIndex + 1) % editor.Reverb.Types.Length;
        editor.Reverb.TypeIndex = reverb;
        Assert.Equal(MidiMessage.ControlChange(1, CodeCC.TypeCc(FxBlock.Reverb), reverb), code.SentCopy()[^1]);
        Assert.Equal(reverb, code.Current.TypeOf(FxBlock.Reverb));  // the amp sounds like the editor

        Wait(1.0); // the check of the four panel controls and the read after the type change
        Assert.True(editor.IsDirty);
        Assert.Empty(code.Stores);
        Assert.DoesNotContain(code.SysExCopy(), IsStore);
        window.Close();
    }

    [AvaloniaFact]
    public void Another_preset_from_the_list_switches_the_amp_and_changes_none_of_its_settings()
    {
        var code = new FakeCode();
        using var looper = Connected(code);
        var (window, editor) = OpenEditor(looper);
        int sent = code.SentCopy().Count;

        editor.SelectedSlot = editor.Slots[2];
        Until(() => editor.SourceText == L.F("ed.ampSlot", 3), "slot 3 to open");
        window.UpdateLayout();
        Wait(0.5);

        var after = code.SentCopy().Skip(sent).ToList();
        Assert.Equal([MidiMessage.ProgramChange(1, 2)], after);     // the switch only: no control was written back
        Assert.Equal("Slot 03", editor.PresetName.Trim());
        Assert.False(editor.IsDirty);
        Assert.Equal(2, code.Program);
        Assert.True(code.Current.SameSettings(code.Slots[2]));
        window.Close();
    }

    [AvaloniaFact]
    public void A_knob_turned_on_the_amp_shows_in_the_editor()
    {
        var code = new FakeCode();
        using var looper = Connected(code);
        var (window, editor) = OpenEditor(looper);

        code.TurnOnAmp(CodeCC.Middle, 9);
        Until(() => Param(editor.Amp, "Middle").Value == 9, "the editor to follow the amp");
        Assert.True(editor.IsDirty);
        window.Close();
    }

    // ------------------------------------------------------------------ storing

    [AvaloniaFact]
    public void Store_writes_only_on_the_panels_Store_button_after_backing_up_all_slots_and_reads_the_slot_back()
    {
        var code = new FakeCode();
        using var looper = Connected(code);
        var (window, editor) = OpenEditor(looper);
        var original = code.Slots[4].Clone();
        editor.PresetName = "My Lead";
        Param(editor.Amp, "Gain").Value = 77;

        looper.Click(Find<Button>(window, "EditorStore"));
        Assert.True(editor.StorePanelOpen);
        Assert.True(Find<Panel>(window, "EditorStorePanel").IsVisible);
        Assert.Equal(0, editor.StoreTarget?.Slot);                // the slot being edited is offered first
        editor.StoreTarget = editor.Slots[4];
        Assert.Contains("Slot 05", editor.StoreWarning);         // what the slot holds now, to be replaced
        Wait(0.3);
        Assert.Empty(code.Stores);                                // the panel itself writes nothing

        var sysexBefore = code.SysExCopy().Count;
        var sentBefore = code.SentCopy().Count;
        looper.Click(Find<Button>(window, "EditorStoreConfirm"));
        Until(() => !editor.Busy && editor.Status == EditorStatus.Ok, "the store", 30);

        var (slot, stored) = Assert.Single(code.Stores);
        Assert.Equal(4, slot);
        Assert.True(stored.SameSettings(editor.Working));
        Assert.Equal("My Lead", stored.Name.Trim());
        Assert.Equal(77, stored.Gain);
        Assert.StartsWith(L.F("ed.storedOne", editor.Working.Name, 5), editor.StatusText);
        Assert.False(editor.IsDirty);
        Assert.Equal("My Lead", editor.Slots[4].Name.Trim());

        // the order on the wire: all 100 slots read, the slot read again, the store, the switch to it, the read-back
        var sysex = code.SysExCopy().Skip(sysexBefore).ToList();
        int store = sysex.FindIndex(IsStore);
        var reads = sysex.Take(store).Where(m => m[7] == CodeSysEx.LocationPreset && m[8] == CodeSysEx.CmdRecall).Select(m => (int)m[9]).ToList();
        Assert.Equal(Enumerable.Range(0, 100), reads.Take(100));
        Assert.Equal(4, reads[^1]);
        Assert.Contains(sysex.Skip(store + 1), m => m[7] == CodeSysEx.LocationPreset && m[8] == CodeSysEx.CmdRecall && m[9] == 4);
        Assert.Contains(MidiMessage.ProgramChange(1, 4), code.SentCopy().Skip(sentBefore));

        // the backup of the whole amp, as it was before
        var backup = Assert.Single(Directory.GetFiles(_backups, "backup-*" + CodePresetFile.BankExtension));
        var saved = CodePresetFile.Load(backup);
        Assert.Equal(100, saved.Count);
        Assert.True(saved.Single(p => p.Slot == 4).Preset.SameSettings(original));
        window.Close();
    }

    [AvaloniaFact]
    public void Cancel_closes_the_store_panel_and_nothing_is_written()
    {
        var code = new FakeCode();
        using var looper = Connected(code);
        var (window, editor) = OpenEditor(looper);
        Param(editor.Amp, "Gain").Value = 12;

        looper.Click(Find<Button>(window, "EditorStore"));
        looper.Click(Find<Button>(window, "EditorStoreCancel"));
        Assert.False(editor.StorePanelOpen);
        editor.ConfirmStoreCommand.Execute(null);                 // Store with the panel closed does nothing
        Wait(1.0);
        Assert.Empty(code.Stores);
        Assert.DoesNotContain(code.SysExCopy(), IsStore);
        Assert.False(Directory.Exists(_backups));                 // no backup was even needed
        Assert.True(editor.IsDirty);
        window.Close();
    }

    [AvaloniaFact]
    public void Without_a_full_backup_nothing_is_written()
    {
        var code = new FakeCode();
        using var looper = Connected(code);
        var (window, editor) = OpenEditor(looper);
        code.Mute.Add(57);                                        // a reply that never comes
        Param(editor.Amp, "Gain").Value = 12;

        editor.OpenStoreCommand.Execute(null);
        editor.StoreTarget = editor.Slots[4];
        editor.ConfirmStoreCommand.Execute(null);
        Until(() => !editor.Busy && editor.Status == EditorStatus.Error, "the backup to fail", 30);

        Assert.Equal(L.T("ed.backupFailed"), editor.StatusText);
        Assert.Empty(code.Stores);
        Assert.DoesNotContain(code.SysExCopy(), IsStore);
        window.Close();
    }

    [AvaloniaFact]
    public void A_slot_that_reads_back_otherwise_is_reported()
    {
        var code = new FakeCode { SpoilStores = p => p.Gain = (p.Gain + 1) % 101 };
        using var looper = Connected(code);
        var (window, editor) = OpenEditor(looper);
        Param(editor.Amp, "Gain").Value = 40;

        editor.OpenStoreCommand.Execute(null);
        editor.StoreTarget = editor.Slots[6];
        editor.ConfirmStoreCommand.Execute(null);
        Until(() => !editor.Busy && editor.Status == EditorStatus.Error, "the read-back", 30);

        Assert.Single(code.Stores);
        Assert.Contains(L.F("ed.pDiffers", 7, "").TrimEnd('(', ')', ' '), editor.StatusText);
        Assert.Equal(41, editor.Slots[6].Preset!.Gain);           // the list shows what the amp kept
        window.Close();
    }

    // ------------------------------------------------------------------ the window

    [AvaloniaFact]
    public void Closing_with_changes_saved_nowhere_asks_first()
    {
        var code = new FakeCode();
        using var looper = Connected(code);
        var (window, editor) = OpenEditor(looper);
        Param(editor.Amp, "Gain").Value = 33;

        looper.Dialogs.Answer = false;
        window.Close();
        Dispatcher.UIThread.RunJobs();
        Assert.True(window.IsVisible);
        Assert.Equal(L.T("ed.closeAsk"), looper.Dialogs.Questions[^1]);

        looper.Dialogs.Answer = true;
        window.Close();
        Until(() => !window.IsVisible, "the window to close");
        Assert.Empty(code.Stores);
    }

    [AvaloniaFact]
    public void The_backups_link_opens_the_backup_folder()
    {
        var code = new FakeCode();
        using var looper = Connected(code);
        var (window, editor) = OpenEditor(looper);
        editor.OpenBackupsCommand.Execute(null);
        Assert.Equal(_backups, looper.Dialogs.Folders[^1]);
        window.Close();
    }

    /// <summary>The Mac's save panel added .codebank to "CODE-2026-12-18.codebank" (seen with the owner's amp).</summary>
    [Theory]
    [InlineData("CODE-2026-12-18.codebank", FileKind.Bank, true, "CODE-2026-12-18")]
    [InlineData("Lead 2.0.codepreset", FileKind.Preset, true, "Lead 2.0")]
    [InlineData("CODE-2026-12-18.codebank", FileKind.Bank, false, "CODE-2026-12-18.codebank")]
    [InlineData("loop 2026-12-18 14-30.wav", FileKind.Wav, true, "loop 2026-12-18 14-30.wav")]
    public void The_save_panel_is_offered_a_name_it_will_not_double(string name, FileKind kind, bool mac, string offered) =>
        Assert.Equal(offered, AvaloniaDialogs.SuggestedName(name, kind, mac));

    [Theory]
    [InlineData("/x/CODE.codebank.codebank", "codebank", "/x/CODE.codebank")]
    [InlineData("/x/CODE.codebank", "codebank", "/x/CODE.codebank")]
    [InlineData("/x/CODE", "codebank", "/x/CODE.codebank")]
    [InlineData("/x/Lead 2.0", "codepreset", "/x/Lead 2.0.codepreset")]
    [InlineData("/x/session", null, "/x/session")]
    public void A_saved_file_has_its_extension_once(string path, string? extension, string saved) =>
        Assert.Equal(saved, AvaloniaDialogs.WithExtension(path, extension));

    /// <summary>
    /// The editor with made-up presets, as in the guide's pictures, at its size and at its smallest, then with the
    /// store panel open: no text is cut and nothing sticks out of its card.
    /// </summary>
    [AvaloniaTheory]
    [MemberData(nameof(Languages))]
    public void The_editor_fits_in_every_language(string code)
    {
        using var looper = new Looper(code);
        var editor = new PresetEditorViewModel(null, new AvaloniaUi(), looper.Dialogs);
        var window = new PresetEditorWindow { DataContext = editor, Width = 1500, Height = 900, ConfirmOnClose = false };
        window.Show(looper.Window);
        editor.ShowDemo(DemoData.Presets(), 3, asIfConnected: true);
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();

        var problems = TextProblems(window, window);
        window.Width = 1150;
        window.Height = 680;
        window.UpdateLayout();
        problems.AddRange(TextProblems(window, window));
        editor.StoreTarget = editor.Slots[3];
        editor.StorePanelOpen = true;
        window.UpdateLayout();
        problems.AddRange(TextProblems(window, Find<Panel>(window, "EditorStorePanel")));
        foreach (var button in FindAll<Button>(window, "EditorStore").Concat(FindAll<Button>(window, "EditorSaveFile")))
            if (InWindow(window, button).Right > window.Bounds.Width - 12)
                problems.Add("the header's buttons run out of the window");
        Assert.True(problems.Count == 0, $"{code}:\n" + string.Join("\n", problems.Distinct()));
        window.Close();
    }
}
