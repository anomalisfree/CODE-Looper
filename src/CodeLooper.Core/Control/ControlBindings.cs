using System.Text.Json.Serialization;
using CodeLooper.Localization;
using CodeLooper.Marshall;
using CodeLooper.Midi;

namespace CodeLooper.Control;

/// <summary>Things a footswitch, MIDI controller or key can trigger.</summary>
public enum LooperAction
{
    RecPlay,
    Overdub,
    Stop,
    Undo,
    Redo,
    /// <summary>Undo if possible, otherwise redo (one-button undo/redo like a pedal looper).</summary>
    UndoRedo,
    Clear,
    SelectTrack,
    NextTrack,
    PreviousTrack,
    PlayAll,
    StopAll,
    PlayStopAll,
    Restart,
    ClearAll,
    ToggleMetronome,
    NextPreset,
    PreviousPreset,
    /// <summary>Make a loop out of the phrase just played, without a record press.</summary>
    CaptureRecent,
    /// <summary>Start / stop recording the whole performance to a WAV file.</summary>
    RecordPerformance,
    /// <summary>Open / close the guitar tuner.</summary>
    ToggleTuner,
}

public static class LooperActionNames
{
    public static string Describe(LooperAction action) => action switch
    {
        LooperAction.RecPlay => L.T("action.recPlay"),
        LooperAction.Overdub => L.T("action.overdub"),
        LooperAction.Stop => L.T("action.stop"),
        LooperAction.Undo => L.T("action.undo"),
        LooperAction.Redo => L.T("action.redo"),
        LooperAction.UndoRedo => L.T("action.undoRedo"),
        LooperAction.Clear => L.T("action.clear"),
        LooperAction.SelectTrack => L.T("action.selectTrack"),
        LooperAction.NextTrack => L.T("action.nextTrack"),
        LooperAction.PreviousTrack => L.T("action.prevTrack"),
        LooperAction.PlayAll => L.T("action.playAll"),
        LooperAction.StopAll => L.T("action.stopAll"),
        LooperAction.PlayStopAll => L.T("action.playStopAll"),
        LooperAction.Restart => L.T("action.restart"),
        LooperAction.ClearAll => L.T("action.clearAll"),
        LooperAction.ToggleMetronome => L.T("action.metronome"),
        LooperAction.NextPreset => L.T("action.nextPreset"),
        LooperAction.PreviousPreset => L.T("action.prevPreset"),
        LooperAction.CaptureRecent => L.T("action.captureRecent"),
        LooperAction.RecordPerformance => L.T("action.recordPerformance"),
        LooperAction.ToggleTuner => L.T("action.tuner"),
        _ => action.ToString(),
    };

    /// <summary>Whether the action is aimed at one track (selected or fixed).</summary>
    public static bool IsTrackAction(LooperAction action) => action is LooperAction.RecPlay or LooperAction.Overdub
        or LooperAction.Stop or LooperAction.Undo or LooperAction.Redo or LooperAction.UndoRedo or LooperAction.Clear
        or LooperAction.SelectTrack;
}

/// <summary>Which MIDI message fires a binding.</summary>
public sealed record MidiTrigger
{
    public MidiKind Kind { get; init; }

    /// <summary>1..16, or 0 for any channel.</summary>
    public int Channel { get; init; }

    /// <summary>CC number, program number or note number.</summary>
    public int Number { get; init; }

    /// <summary>Exact value, or -1 for any value (on/off toggles of CODE alternate 0/1).</summary>
    public int Value { get; init; } = -1;

    /// <summary>True when the message must come from the CODE amp itself (its footswitch / knobs).</summary>
    public bool FromAmp { get; init; } = true;

    public bool Matches(MidiMessage msg, bool fromAmp)
    {
        if (fromAmp != FromAmp) return false;
        if (msg.Kind != Kind) return false;
        if (Channel != 0 && msg.Channel != Channel) return false;
        if (msg.Data1 != Number) return false;
        if (Value >= 0 && Kind == MidiKind.ControlChange && msg.Data2 != Value) return false;
        return true;
    }

    public static MidiTrigger FromMessage(MidiMessage msg, bool fromAmp) => new()
    {
        Kind = msg.Kind == MidiKind.NoteOff ? MidiKind.NoteOn : msg.Kind,
        Channel = 0,
        Number = msg.Data1,
        // CODE on/off switches toggle between 0 and 1: accept any value. Other controllers: exact value
        // only for momentary switches that send 127/0 (we trigger on the press).
        Value = msg.Kind == MidiKind.ControlChange && !(fromAmp && CodeCC.BlockForOnOffCc(msg.Data1) is not null) && msg.Data2 > 0 ? msg.Data2 : -1,
        FromAmp = fromAmp,
    };

    public override string ToString()
    {
        string src = FromAmp ? "CODE" : "MIDI";
        return Kind switch
        {
            MidiKind.ControlChange when FromAmp => $"{src}: {CodeCC.Describe(Number)} (CC {Number})",
            MidiKind.ControlChange => $"{src}: CC {Number}{(Value >= 0 ? $" = {Value}" : "")}",
            MidiKind.ProgramChange => $"{src}: Program {Number + 1}",
            MidiKind.NoteOn => $"{src}: Note {Number}",
            _ => $"{src}: {Kind} {Number}",
        };
    }
}

public sealed record MidiBinding
{
    public required MidiTrigger Trigger { get; init; }
    public LooperAction Action { get; init; }

    /// <summary>Track 0..N-1, or -1 for the selected track.</summary>
    public int Track { get; init; } = -1;

    /// <summary>
    /// For footswitch presses read from CODE: put the amp back the way it was (re-toggle the effect
    /// or re-select the previous preset), so the button works purely as a looper switch.
    /// </summary>
    public bool RevertAmp { get; init; } = true;

    [JsonIgnore]
    public string ActionText => LooperActionNames.Describe(Action) + (LooperActionNames.IsTrackAction(Action) ? (Track < 0 ? L.T("action.onSelected") : L.F("action.onTrack", Track + 1)) : "");

    [JsonIgnore]
    public string TriggerText => Trigger.ToString();

    /// <summary>
    /// Suggested setup for the CODE footswitch (PEDL-91009) in SWITCH mode. There buttons 1–3 toggle the
    /// effects assigned to them in the preset (Pedal / Mod / Delay by default) and CODE reports the toggle
    /// as that effect's on/off CC (75 / 85 / 103; Reverb is 108). Verified on a CODE 50: button 1 → CC 75,
    /// button 2 → CC 85, button 3 → CC 103. In PRESET mode the buttons send Program Change; button 4 sends nothing.
    /// </summary>
    public static List<MidiBinding> CodeFxModePreset() =>
    [
        new() { Trigger = new MidiTrigger { Kind = MidiKind.ControlChange, Number = CodeCC.PedalOn }, Action = LooperAction.RecPlay },
        new() { Trigger = new MidiTrigger { Kind = MidiKind.ControlChange, Number = CodeCC.ModOn }, Action = LooperAction.Stop },
        new() { Trigger = new MidiTrigger { Kind = MidiKind.ControlChange, Number = CodeCC.DelayOn }, Action = LooperAction.NextTrack },
        new() { Trigger = new MidiTrigger { Kind = MidiKind.ControlChange, Number = CodeCC.ReverbOn }, Action = LooperAction.UndoRedo },
    ];
}
