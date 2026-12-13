using Tinapayan.Shared.Presentation.Screens;

// In a namespace of the Presentation project's, as a screen's parts are: ScreenBase takes a get-only property of a type
// from one for a part, and watches its properties, lists and commands too.
namespace TinapayanSMS.Presentation.Shared;

/// <summary>A part of a test screen's state, as the Products screen's Packaging tab is: a command of its own.</summary>
public sealed class TestScreenPart : ObservableState
{
    public TestScreenPart()
    {
        RemoveCommand = ScreenCommand.Of(() => { }, () => _canRemove);
    }

    private bool _canRemove;

    /// <summary>Lets Remove run, saying so through the command alone, as a command whose test changed does.</summary>
    public void AllowRemove()
    {
        _canRemove = true;
        RemoveCommand.Refresh();
    }

    public ScreenCommand RemoveCommand { get; }
}
