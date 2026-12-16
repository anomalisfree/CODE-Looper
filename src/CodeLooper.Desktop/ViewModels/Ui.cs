namespace CodeLooper.Desktop.ViewModels;

/// <summary>
/// The UI thread, for view models that know no UI framework: the host raises its events on any thread, the view
/// models change their properties on this one.
/// </summary>
public interface IUiThread
{
    bool CheckAccess();

    /// <summary>Runs <paramref name="action"/> on the UI thread after the work waiting there.</summary>
    void Post(Action action);
}

/// <summary>A status light; the theme picks its colour (see <c>Themes/StateBrushes.cs</c>).</summary>
public enum StatusLevel
{
    /// <summary>Not known yet (grey).</summary>
    Unknown,
    /// <summary>Working (green).</summary>
    Ok,
    /// <summary>Working, with a recent problem (amber).</summary>
    Warning,
    /// <summary>Not working (red).</summary>
    Error,
}
