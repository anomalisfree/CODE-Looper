using Avalonia.Controls.Templates;
using CodeLooper.Desktop.ViewModels;

// Avalonia.Controls.Control is spelled out: CodeLooper.Control (Core's footswitch and MIDI actions) hides it here.
namespace CodeLooper.Desktop.Views;

/// <summary>
/// A control of the preset editor: a knob, or a column of modes when the parameter is a choice (WPF's DataTrigger on
/// IsChoice). Only the one shown is made, so a hidden list never writes a selection back into a knob's value.
/// </summary>
public sealed class ParamTemplate : IDataTemplate
{
    public IDataTemplate? Knob { get; set; }
    public IDataTemplate? Choice { get; set; }

    public bool Match(object? data) => data is ParamViewModel;

    public Avalonia.Controls.Control? Build(object? param) =>
        (param is ParamViewModel { IsChoice: true } ? Choice : Knob)?.Build(param);
}
