using Tinapayan.Shared.Presentation.Screens;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Presentation.Trees;
using ILogger = Serilog.ILogger;

namespace TinapayanMMS.Presentation.Shared;

/// <summary>A record view, whose list's renames and moves are checked by <see cref="SavedVersionCheck"/>.</summary>
public abstract class RecordViewState<TForm>(ILogger logger) : RecordViewState<TForm, SavedVersionCheck>(logger), IRecordListHost, IRevertScreen, IShownForm
    where TForm : ScreenState, ITabForm, IDisposable
{
    // :revert and :print, for the form showing.
    ScreenCommand IRevertScreen.RevertCommand => (Form as IRevertScreen)?.RevertCommand ?? NothingToDo;

    object? IShownForm.ShownForm => Form;

    /// <summary>What a view's load asks MMS Server for, at once rather than one after the other: its form's choices and its list.</summary>
    protected static async Task<(TChoices Choices, TList List)> BothAsync<TChoices, TList>(Task<TChoices> choices, Task<TList> list)
    {
        await Task.WhenAll(choices, list);
        return (await choices, await list);
    }
}
