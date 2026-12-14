using CodeLooper.Looper;
using CodeLooper.Session;

namespace CodeLooper.Tests;

public class AutosaveTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "CodeLooperTests", Guid.NewGuid().ToString("N"));
    private static readonly IReadOnlyList<string?> Names = Enumerable.Range(0, 100).Select(i => (string?)$"P{i + 1}").ToList();

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private static Rig OneLoop(float pluck = 0.8f)
    {
        var rig = new Rig();
        rig.Engine.Flow = RecordFlow.RecordPlayDub;
        rig.At(0, CommandType.RecPlay);
        rig.Pluck(12_000, pluck);
        rig.At(48_000, CommandType.RecPlay);
        rig.RunUntil(100_000);
        return rig;
    }

    [Fact]
    public void Saved_loops_are_offered_and_restored_after_a_restart()
    {
        var auto = new Autosave(Path.Combine(_root, "Autosave"));
        Assert.Null(auto.Pending());
        using (var rig = OneLoop())
            Assert.Equal(1, auto.Save(rig.Engine, new int?[] { 4, null, null, null }, Names));

        // "Restart": a new looper finds the loops of last time.
        var info = auto.Pending();
        Assert.NotNull(info);
        Assert.Single(info!.Tracks);
        Assert.Equal(4, info.Tracks[0].CodePreset);

        using var rig2 = new Rig();
        SessionStore.Load(auto.LatestFolder!, rig2.Engine);
        rig2.RunUntil(10_000);
        Assert.Equal(48_000, rig2.Engine.Tracks[0].Length);
        Assert.Equal(0.8f, rig2.Engine.Tracks[0].CopySamples()[12_000], 3);
    }

    [Fact]
    public void An_empty_looper_does_not_overwrite_the_last_loops()
    {
        var auto = new Autosave(Path.Combine(_root, "Autosave"));
        using (var rig = OneLoop())
            auto.Save(rig.Engine, new int?[4], Names);
        using (var empty = new Rig())
            Assert.Equal(0, auto.Save(empty.Engine, new int?[4], Names));
        Assert.NotNull(auto.Pending());
        Assert.False(Directory.Exists(auto.Folder + ".new"));
    }

    [Fact]
    public void Hidden_loops_are_not_offered_again_until_new_ones_are_saved()
    {
        var auto = new Autosave(Path.Combine(_root, "Autosave"));
        using (var rig = OneLoop())
            auto.Save(rig.Engine, new int?[4], Names);
        auto.Dismiss();
        Assert.Null(auto.Pending());
        using (var rig = OneLoop(0.5f))
            auto.Save(rig.Engine, new int?[4], Names);
        Assert.NotNull(auto.Pending());
    }

    [Fact]
    public void A_save_cut_short_while_replacing_still_leaves_the_previous_loops()
    {
        var auto = new Autosave(Path.Combine(_root, "Autosave"));
        using (var rig = OneLoop())
            auto.Save(rig.Engine, new int?[4], Names);
        Directory.Move(auto.Folder, auto.Folder + ".old"); // as if the crash came between the two moves
        Assert.Equal(auto.Folder + ".old", auto.LatestFolder);
        Assert.NotNull(auto.Pending());
        using (var rig = OneLoop(0.6f))
            auto.Save(rig.Engine, new int?[4], Names);
        Assert.Equal(auto.Folder, auto.LatestFolder);
        Assert.False(Directory.Exists(auto.Folder + ".old"));
    }

    [Fact]
    public void Unanswered_loops_are_kept_as_a_session_before_new_ones_replace_them()
    {
        var auto = new Autosave(Path.Combine(_root, "Autosave"));
        using (var rig = OneLoop())
            auto.Save(rig.Engine, new int?[4], Names);
        string sessions = Path.Combine(_root, "Sessions");
        string? kept = auto.Archive(sessions);
        Assert.NotNull(kept);
        Assert.EndsWith("autosave", kept);
        Assert.True(File.Exists(Path.Combine(kept!, "session.json")));
        Assert.True(File.Exists(Path.Combine(kept!, "track1.wav")));
        Assert.Null(auto.Pending());
        Assert.Null(auto.LatestFolder);
    }
}
