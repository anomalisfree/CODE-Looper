namespace CodeLooper.Looper;

public enum TrackState
{
    Empty,
    /// <summary>Waiting for a quantized start (next cycle / count-in).</summary>
    Armed,
    Recording,
    Playing,
    Overdubbing,
    Stopped,
}

/// <summary>What the REC/PLAY button does after the first recording.</summary>
public enum RecordFlow
{
    /// <summary>REC → DUB → PLAY (Boss RC style).</summary>
    RecordDubPlay,
    /// <summary>REC → PLAY → DUB.</summary>
    RecordPlayDub,
}

public enum CommandType : byte
{
    /// <summary>Main button: record / overdub / play depending on state and <see cref="RecordFlow"/>.</summary>
    RecPlay,
    /// <summary>Toggle overdub.</summary>
    Overdub,
    Play,
    Stop,
    Undo,
    Redo,
    Clear,
    PlayAll,
    StopAll,
    ClearAll,
    /// <summary>Restart all playing loops from their beginning.</summary>
    Restart,
    /// <summary>Payload: <see cref="TrackLoad"/>.</summary>
    LoadTrack,
    /// <summary>Payload: <see cref="CycleSetup"/>.</summary>
    SetCycle,
    /// <summary>Re-anchor the free-running metronome grid at "now".</summary>
    ResetMetronome,
    /// <summary>Payload: <see cref="CalibrationSetup"/>.</summary>
    StartCalibration,
    CancelCalibration,
}

public readonly record struct LoopCommand(CommandType Type, int Track, long Timestamp, long MusicalTime, object? Payload);

/// <summary>Loop audio supplied by a session loader.</summary>
/// <param name="Anchor">Musical time of loop position 0 (keeps the phase of captured audio); null = now / cycle start.</param>
/// <param name="Play">Start playing at once instead of waiting stopped.</param>
/// <param name="Beats">Beats in the loop when it defines the cycle (0 = guess).</param>
/// <param name="Overdub">With <paramref name="Play"/>: go straight on into an overdub (record → dub flow).</param>
/// <param name="ReplacesRecordingFrom">
/// Replace the first take being recorded on the track (the one that started at this musical time) instead of
/// refusing a track that is recording. Used by the smart loop; ignored if that take has ended meanwhile.
/// </param>
/// <param name="ReplacesLoopFrom">
/// Swap the loop that was just closed (anchored at this musical time, <paramref name="ReplacesLoopLength"/> long,
/// no overdub layers yet) for this one while it keeps playing: a short crossfade, the track keeps its state
/// (an overdub in progress restarts on the new loop). <paramref name="Play"/> and <paramref name="Overdub"/> are
/// ignored. Used by the smart loop on a grid; ignored if the track has changed meanwhile.
/// </param>
/// <param name="ResetsCycle">With a swap: the loop defines the cycle, which takes its length, anchor and beats.</param>
public sealed record TrackLoad(float[] Buffer, int Length, bool Sync, float Volume, float Pan, bool Reverse,
                               long? Anchor = null, bool Play = false, double Beats = 0, bool Overdub = false,
                               long? ReplacesRecordingFrom = null, long? ReplacesLoopFrom = null,
                               int ReplacesLoopLength = 0, bool ResetsCycle = false);

public sealed record CycleSetup(long Length, double BeatsPerCycle, long? Anchor = null);

public sealed record CalibrationSetup(int Clicks, double IntervalSeconds, int CountInClicks);

internal struct RecordSegment
{
    public long Start;
    public long End;     // long.MaxValue while open
    public bool Initial; // first recording of the track (defines content) vs overdub
    public bool Begun;
    /// <summary>The player had something to keep time by when it began (a loop, the metronome, a count-in).</summary>
    public bool Referenced;
    /// <summary>The beat grid heard then (a beat starts at <see cref="GridAnchor"/>); 0 when nothing kept time.</summary>
    public double GridAnchor, GridBeat;
    /// <summary>Started by the first note (start on sound), the button having been pressed at <see cref="Pressed"/>.</summary>
    public bool OnSound;
    public long Pressed;
}

/// <summary>
/// A recording that has ended: what was played on <paramref name="Track"/> from <paramref name="Start"/> to
/// <paramref name="End"/> (musical time, input history). <paramref name="Referenced"/>: the player heard a loop,
/// the metronome or a count-in while playing it, so the beat grid was audible: <paramref name="GridAnchor"/> (where a
/// bar starts) and <paramref name="BeatLength"/> (frames). Without it they are 0: the grid is then the loop's own,
/// known once it is cut. <paramref name="OnSound"/>: it began with the first note, the button having been pressed at
/// <paramref name="Pressed"/>; <paramref name="SetLength"/>: it closed by itself at the set recording length.
/// </summary>
public readonly record struct FinishedTake(int Track, long Start, long End, bool Initial, bool Referenced,
                                           double GridAnchor = 0, double BeatLength = 0,
                                           bool OnSound = false, long Pressed = 0, bool SetLength = false);
