using CommunityToolkit.Mvvm.ComponentModel;

namespace CodeLooper.App.ViewModels;

/// <summary>
/// An item of a list whose text follows the language. On a language change the items stay the same and only their
/// text is re-read, so a combo box never loses its choice (a new list of new strings left it empty).
/// Show it with a template bound to <see cref="Text"/> (TextOptionTemplate): with DisplayMemberPath the closed combo
/// box keeps the old text.
/// </summary>
public class TextOption(Func<string> text) : ObservableObject
{
    public string Text => text();
    public void Refresh() => OnPropertyChanged(nameof(Text));
    public override string ToString() => Text;
}

/// <summary>A note value the CODE delay follows: <see cref="Beats"/> of the loop's beat.</summary>
public sealed class DelaySyncOption(double beats, Func<string> text) : TextOption(text)
{
    public double Beats { get; } = beats;
}
