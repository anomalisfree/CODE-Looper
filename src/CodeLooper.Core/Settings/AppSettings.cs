using System.Text.Json;
using System.Text.Json.Serialization;
using CodeLooper.Control;
using CodeLooper.Looper;
using CodeLooper.Marshall;
using CodeLooper.Midi;

namespace CodeLooper.Settings;

public sealed class AppSettings
{
    /// <summary>Interface language (see <c>CodeLooper.Localization.L.Languages</c>); English unless chosen.</summary>
    public string Language { get; set; } = "en";

    // audio
    public string? CaptureDeviceId { get; set; }
    public string? RenderDeviceId { get; set; }
    public bool Exclusive { get; set; }
    public int BufferMs { get; set; } = 20;
    public int InputChannel { get; set; } = -1;
    public double InputGainDb { get; set; }
    public double MasterGainDb { get; set; }
    public bool SoftwareMonitoring { get; set; }

    /// <summary>Converter / USB delay added to the measured input latency (from calibration), per buffer setup.</summary>
    public Dictionary<string, double> LatencyOffsetMs { get; set; } = new();

    // looper
    public int TrackCount { get; set; } = 4;
    public double MaxLoopSeconds { get; set; } = 120;
    public int UndoDepth { get; set; } = 8;
    public RecordFlow Flow { get; set; } = RecordFlow.RecordDubPlay;
    public bool QuantizeToCycle { get; set; }
    /// <summary>Cut the first loop at the phrase that was played over and over in the take.</summary>
    public bool SmartLoop { get; set; } = true;
    public bool FixedTempo { get; set; }
    public double Bpm { get; set; } = 120;
    public int BeatsPerBar { get; set; } = 4;
    public bool CountIn { get; set; } = true;
    /// <summary>Set recording length in bars; 0 = a take ends at the press.</summary>
    public int RecordBars { get; set; }
    /// <summary>A take starts with the first note instead of the press.</summary>
    public bool StartOnSound { get; set; }
    /// <summary>Stop pressed twice quickly on the same track clears it (undo brings it back).</summary>
    public bool DoubleStopClears { get; set; } = true;
    /// <summary>Loops are saved in the background and offered back after the next start.</summary>
    public bool Autosave { get; set; } = true;
    public bool Metronome { get; set; }
    public double MetronomeVolume { get; set; } = 0.5;
    /// <summary>What the metronome plays: Click (the default), or a drum groove (Rock, Pop, Shuffle, Ballad).</summary>
    public string MetronomeSound { get; set; } = nameof(Looper.MetronomeSound.Click);
    /// <summary>Each take is checked for how evenly it was played (the "Timing" tab).</summary>
    public bool TimingAnalysis { get; set; } = true;
    /// <summary>The screen stays on, and the computer awake, while the looper is open (the Avalonia app).</summary>
    public bool KeepScreenOn { get; set; } = true;
    /// <summary>
    /// After the computer slept, the audio is opened again by itself on the same devices, the loops kept but stopped
    /// (the Avalonia app). Off: the audio waits for Restart audio, as after a lost device.
    /// </summary>
    public bool RecoverAfterSleep { get; set; } = true;
    /// <summary>
    /// How evenly the player repeats a phrase (Loose, the original tuning; Steady, the default; Tight): how strictly
    /// the smart loop and "loop what I played" compare the passes.
    /// </summary>
    public string PlayerAccuracy { get; set; } = nameof(Analysis.PlayerAccuracy.Steady);

    [JsonIgnore]
    public Analysis.LoopTolerance LoopTolerance =>
        Analysis.LoopTolerance.For(Enum.TryParse<Analysis.PlayerAccuracy>(PlayerAccuracy, out var a) ? a : Analysis.PlayerAccuracy.Steady);

    // tuner
    /// <summary>The tuner's tuning (an id of <c>CodeLooper.Analysis.GuitarTuning</c>): standard unless chosen.</summary>
    public string TunerTuning { get; set; } = "standard";
    /// <summary>Concert pitch for the tuner: A4 in Hz.</summary>
    public double TunerReferenceHz { get; set; } = 440;
    /// <summary>The tuner names notes Do Re Mi instead of C D E.</summary>
    public bool TunerSolfege { get; set; }

    // CODE
    public string CodeMidiDevice { get; set; } = "CODE";
    public int CodeMidiChannel { get; set; } = 1;
    public double ControllerLatencyMs { get; set; }
    public bool DelaySync { get; set; }
    public double DelaySyncBeats { get; set; } = 0.75; // dotted eighth
    public int?[] TrackPresets { get; set; } = new int?[4];
    public bool RecallPresetOnRecord { get; set; } = true;

    // control
    public List<MidiBinding> MidiBindings { get; set; } = new();

    /// <summary>Layout version of <see cref="MidiBindings"/> (0 in files written before it existed).</summary>
    public int BindingsVersion { get; set; }
    public const int CurrentBindingsVersion = 2;
    public string? ExtraMidiInput { get; set; }

    public string? LastSessionFolder { get; set; }

    [JsonIgnore]
    public string LatencyKey => $"{(Exclusive ? "exc" : "sh")}:{BufferMs}:{CaptureDeviceId}:{RenderDeviceId}";

    public double CurrentLatencyOffsetMs
    {
        get => LatencyOffsetMs.TryGetValue(LatencyKey, out var v) ? v : 0;
        set => LatencyOffsetMs[LatencyKey] = value;
    }

    // ------------------------------------------------------------------ persistence

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static string Folder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CodeLooper");

    public static string FilePath => Path.Combine(Folder, "settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var s = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), Json);
                if (s is not null)
                {
                    if (s.TrackPresets.Length < s.TrackCount) s.TrackPresets = [.. s.TrackPresets, .. new int?[s.TrackCount - s.TrackPresets.Length]];
                    s.MigrateBindings();
                    return s;
                }
            }
        }
        catch
        {
            // corrupted settings: start fresh
        }
        return Fresh();
    }

    /// <summary>The settings of a first start: defaults with the standard CODE footswitch bindings.</summary>
    public static AppSettings Fresh() =>
        new() { MidiBindings = MidiBinding.CodeFxModePreset(), BindingsVersion = CurrentBindingsVersion };

    /// <summary>
    /// Version 2 put "next track" on footswitch button 3 (Delay, CC 103) and undo on Reverb (CC 108). Bindings
    /// still exactly as the old standard set are moved over; anything the player changed is left alone.
    /// </summary>
    internal void MigrateBindings()
    {
        if (BindingsVersion >= CurrentBindingsVersion) return;
        BindingsVersion = CurrentBindingsVersion;
        static bool Standard(MidiBinding b, int cc, LooperAction a) =>
            b.Trigger.Kind == MidiKind.ControlChange && b.Trigger.Number == cc && b.Trigger.FromAmp && b.Trigger.Value < 0
            && b.Action == a && b.Track < 0 && b.RevertAmp;
        if (MidiBindings.Count != 4) return;
        var delay = MidiBindings.FirstOrDefault(b => Standard(b, CodeCC.DelayOn, LooperAction.UndoRedo));
        var reverb = MidiBindings.FirstOrDefault(b => Standard(b, CodeCC.ReverbOn, LooperAction.NextTrack));
        bool rest = MidiBindings.Any(b => Standard(b, CodeCC.PedalOn, LooperAction.RecPlay))
                    && MidiBindings.Any(b => Standard(b, CodeCC.ModOn, LooperAction.Stop));
        if (delay is null || reverb is null || !rest) return;
        MidiBindings[MidiBindings.IndexOf(delay)] = delay with { Action = LooperAction.NextTrack };
        MidiBindings[MidiBindings.IndexOf(reverb)] = reverb with { Action = LooperAction.UndoRedo };
    }

    public void Save()
    {
        Directory.CreateDirectory(Folder);
        var tmp = FilePath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(this, Json));
        File.Move(tmp, FilePath, overwrite: true);
    }

    public static string Serialize<T>(T value) => JsonSerializer.Serialize(value, Json);
    public static T? Deserialize<T>(string json) => JsonSerializer.Deserialize<T>(json, Json);
}
