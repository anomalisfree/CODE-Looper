namespace CodeLooper.Looper;

/// <summary>
/// One looper track. Fields marked internal are owned by the audio thread; the public members are
/// safe to read from the UI (values may be one audio block old) and the mix parameters are safe to set.
/// </summary>
public sealed class LoopTrack
{
    internal const int MaxSegments = 8;

    internal float[] Buffer;
    /// <summary>The full-size recording buffer while <see cref="Buffer"/> holds a loaded loop.</summary>
    internal float[]? Spare;
    /// <summary>The loop being crossfaded out after its buffer was swapped while playing.</summary>
    internal float[]? OldBuffer;
    internal int OldLength;
    internal long OldAnchor;
    internal bool OldReverse;
    internal int FadeLeft;
    internal int LengthFrames;
    internal long Anchor;
    internal TrackState StateValue;
    internal long PlayFrom = long.MaxValue;
    internal long ArmedStart;
    internal bool Recorded;
    internal readonly RecordSegment[] Segments = new RecordSegment[MaxSegments];
    internal int SegmentCount;
    internal int SegmentCursor;
    internal float PlayGain;
    internal bool ClearPending;
    internal int PendingUndo;
    internal int PendingRedo;
    internal UndoLayer? ActiveLayer;
    internal UndoLayer? Standby;
    internal readonly List<UndoLayer> UndoStack;
    internal readonly List<UndoLayer> RedoStack;
    internal readonly float[] Preroll;
    internal float PeakValue;
    internal int VersionValue;
    internal int UndoUnavailable;

    /// <summary>Length the first take closes at by itself (set recording length), frames; 0 = at the press.</summary>
    internal int Planned;
    /// <summary>Armed and waiting for the first note (start on sound).</summary>
    internal bool WaitSound;
    /// <summary>With <see cref="WaitSound"/>: a note counts from this musical time on (after the press).</summary>
    internal long SoundFrom;
    /// <summary>The press that armed the track (start on sound).</summary>
    internal long PressedAt;
    /// <summary>A note that began during the pause after the press; it starts the take if it still sounds after the pause.</summary>
    internal long PendingOnset = long.MinValue;
    /// <summary>Musical time the take closed by itself (presses just around it are late presses for that end).</summary>
    internal long AutoClosedAt = long.MinValue;

    // The loop removed by the last Clear, kept until this track records or loads again (undo brings it back).
    // Its samples stay in Buffer: clearing only forgets the length.
    internal bool ClearedValid;
    internal int ClearedGen;
    internal int ClearedLength;
    internal long ClearedPhase;
    internal bool ClearedPlaying;
    internal long ClearedCycle;
    internal double ClearedBeats;
    internal readonly List<UndoLayer> ClearedUndo;
    internal readonly List<UndoLayer> ClearedRedo;

    internal LoopTrack(int index, int capacityFrames, int prerollFrames, int undoDepth)
    {
        Index = index;
        Buffer = new float[capacityFrames];
        Preroll = new float[prerollFrames];
        UndoStack = new List<UndoLayer>(undoDepth + 2);
        RedoStack = new List<UndoLayer>(undoDepth + 2);
        ClearedUndo = new List<UndoLayer>(undoDepth + 3);
        ClearedRedo = new List<UndoLayer>(undoDepth + 2);
    }

    public int Index { get; }

    // ------------------------------------------------------------------ mix parameters (UI writable)

    private volatile float _volume = 1f;
    private volatile float _pan;
    private volatile float _feedback = 1f;
    private volatile bool _mute;
    private volatile bool _solo;
    private volatile bool _reverse;
    private volatile bool _sync = true;

    /// <summary>Linear gain 0..2.</summary>
    public float Volume { get => _volume; set => _volume = Math.Clamp(value, 0f, 2f); }

    /// <summary>-1 (left) .. +1 (right).</summary>
    public float Pan { get => _pan; set => _pan = Math.Clamp(value, -1f, 1f); }

    /// <summary>How much of the existing loop survives an overdub pass: 1 = keep all, 0 = replace.</summary>
    public float Feedback { get => _feedback; set => _feedback = Math.Clamp(value, 0f, 1f); }

    public bool Mute { get => _mute; set => _mute = value; }
    public bool Solo { get => _solo; set => _solo = value; }
    public bool Reverse { get => _reverse; set => _reverse = value; }

    /// <summary>When true the loop length snaps to a multiple of the master cycle.</summary>
    public bool Sync { get => _sync; set => _sync = value; }

    // ------------------------------------------------------------------ read-only state for the UI

    public TrackState State => StateValue;
    public int Length => LengthFrames;
    public long LoopAnchor => Anchor;
    public bool IsEmpty => StateValue == TrackState.Empty;

    /// <summary>True while the first recording is running past the button press to complete the cycle.</summary>
    public bool IsFinishing => LengthFrames > 0 && !Recorded && StateValue != TrackState.Empty;

    public long ArmedStartTime => ArmedStart;

    /// <summary>Frames the take being recorded will close at by itself (set recording length); 0 = at the press.</summary>
    public int PlannedLength => Volatile.Read(ref Planned);

    /// <summary>Armed and waiting for the player's first note (start on sound).</summary>
    public bool IsWaitingForSound => StateValue == TrackState.Armed && WaitSound;

    /// <summary>The track was cleared and undo can still bring its loop back.</summary>
    public bool HasClearedLoop => StateValue == TrackState.Empty && Volatile.Read(ref ClearedValid);

    /// <summary>Changes whenever the loop content changes in bulk (finished pass, undo, clear, load).</summary>
    public int Version => Volatile.Read(ref VersionValue);

    public int UndoCount => UndoStack.Count;
    /// <summary>An undo layer for the next overdub is allocated.</summary>
    public bool UndoReady => Volatile.Read(ref Standby)?.Length == LengthFrames && LengthFrames > 0;
    public int RedoCount => RedoStack.Count;

    /// <summary>The loop samples. Read-only for the UI; values may change while overdubbing.</summary>
    public ReadOnlySpan<float> Samples => Buffer.AsSpan(0, Math.Min(LengthFrames, Buffer.Length));

    /// <summary>Peak level since the previous call.</summary>
    public float TakePeak()
    {
        float p = PeakValue;
        PeakValue = 0;
        return p;
    }

    /// <summary>Playback position (0..Length-1) heard at musical time <paramref name="musicalTime"/>.</summary>
    public int PositionAt(long musicalTime)
    {
        int len = LengthFrames;
        if (len <= 0) return 0;
        return (int)LooperMath.Mod(musicalTime - Anchor, len);
    }

    /// <summary>Copies the loop into a new array (for saving / export).</summary>
    public float[] CopySamples() => Samples.ToArray();

    internal void BumpVersion() => Interlocked.Increment(ref VersionValue);
}

internal static class LooperMath
{
    public static long Mod(long a, long m)
    {
        long r = a % m;
        return r < 0 ? r + m : r;
    }
}
