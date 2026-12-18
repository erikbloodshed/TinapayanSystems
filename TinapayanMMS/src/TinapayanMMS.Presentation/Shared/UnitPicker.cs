using TinapayanMMS.UseCases.Settings;

namespace TinapayanMMS.Presentation.Shared;

/// <summary>
/// The picker of an item's unit: its Standard, Purchasing or Issuing Unit, each of which takes a unit typed into it, as
/// the Category picker takes a category (<see cref="CategoryPicker{TCategory}"/>). Once the picker is left, the unit of
/// the name or the abbreviation typed, whatever its case, is picked, and one the shop doesn't keep yet brings up a prompt
/// to add it, name and abbreviation, so counting an item in a unit nobody has typed in doesn't mean a trip to Settings. A
/// cancelled prompt, or a unit refused, puts back the unit the picker had; a name that turns out to be listed is picked
/// instead; a picker emptied has no unit, where it may (a Purchasing or Issuing Unit), and keeps its unit where it may not
/// (the Standard Unit). Only a pick from the list takes effect at once (<see cref="PickAsync"/>): the picker's "no pick"
/// comes as much from a name it doesn't list, Escape and a box rubbed out, so it's settled as the picker is left, from
/// what PickField says it holds then. Picking is awaited: the Standard Unit of a saved item asks what one of the old unit
/// is in the new (docs/adr/0044) before it's picked.
/// </summary>
public sealed class UnitPicker
{
    private readonly Func<UnitOfMeasureDetail?> _current;
    private readonly Func<UnitOfMeasureDetail?, Task> _pickAsync;
    private readonly Func<IEnumerable<UnitOfMeasureDetail>> _options;
    private readonly Func<string> _typed;
    private readonly Action<string> _showText;
    private readonly Func<string, Task<UnitOfMeasureDetail?>> _promptAsync;
    private readonly Func<UnitOfMeasureDetail, Task<UnitOfMeasureDetail?>> _addAsync;
    private readonly Func<Func<Task>, Task> _runSafely;
    private readonly Action<string> _added;
    private readonly Action<Exception> _showFailure;
    private readonly bool _allowEmpty;

    // The unit the picker held when it took the cursor, for a cancelled prompt to put back (Begin).
    private UnitOfMeasureDetail? _before;

    // Set while CommitAsync runs: its prompt takes the cursor from the picker, which would settle it again.
    private bool _isCommitting;

    /// <param name="current">The form's unit now.</param>
    /// <param name="pickAsync">Sets the form's unit, as an undo step (AsUndoStep), and waits for whatever it asks.</param>
    /// <param name="options">The units the item can be counted in, which a name typed is looked for among.</param>
    /// <param name="typed">What's typed into the picker (its search text).</param>
    /// <param name="showText">Puts the unit held back into the picker's text, in place of what was typed.</param>
    /// <param name="promptAsync">Asks whether to add a unit of the name typed: the unit to add (its Id 0), or null if cancelled.</param>
    /// <param name="addAsync">Saves that unit and reads it back; null, with the reason showing, if refused.</param>
    /// <param name="runSafely">The screen's RunSafelyAsync, which the save runs in.</param>
    /// <param name="added">Tells the user a unit was added ("pail (pl) was added.").</param>
    /// <param name="showFailure">Shows what went wrong, from the picker, which nothing awaits.</param>
    /// <param name="allowEmpty">Whether the picker may be left with no unit; where it may not, rubbing it out keeps it.</param>
    public UnitPicker(
        Func<UnitOfMeasureDetail?> current,
        Func<UnitOfMeasureDetail?, Task> pickAsync,
        Func<IEnumerable<UnitOfMeasureDetail>> options,
        Func<string> typed,
        Action<string> showText,
        Func<string, Task<UnitOfMeasureDetail?>> promptAsync,
        Func<UnitOfMeasureDetail, Task<UnitOfMeasureDetail?>> addAsync,
        Func<Func<Task>, Task> runSafely,
        Action<string> added,
        Action<Exception> showFailure,
        bool allowEmpty = false)
    {
        _current = current;
        _pickAsync = pickAsync;
        _options = options;
        _typed = typed;
        _showText = showText;
        _promptAsync = promptAsync;
        _addAsync = addAsync;
        _runSafely = runSafely;
        _added = added;
        _showFailure = showFailure;
        _allowEmpty = allowEmpty;
    }

    /// <summary>A unit as its picker and the item's forms show it: "kilogram (kg)".</summary>
    public static string TextOf(UnitOfMeasureDetail unit)
    {
        ArgumentNullException.ThrowIfNull(unit);
        return $"{unit.Name} ({unit.Abbreviation})";
    }

    /// <summary>
    /// The picker took the cursor: its text starts as the unit's, and the unit is remembered, for a cancelled prompt to
    /// put back.
    /// </summary>
    public void Begin()
    {
        if (!_isCommitting)
        {
            _before = _current();
            _showText(_before is { } unit ? TextOf(unit) : string.Empty);
        }
    }

    /// <summary>
    /// A unit picked from the picker's list: the form's now, and the picker's text its. No pick (null) changes nothing:
    /// the combo box answers it to a name it doesn't list (Tab), after Escape, and to a box rubbed out before its empty
    /// text arrives, which only the picker's leaving tells apart (<see cref="CommitAsync"/>).
    /// </summary>
    public async Task PickAsync(UnitOfMeasureDetail? unit)
    {
        if (unit is not null)
        {
            await _pickAsync(unit);
            _showText(TextOf(unit));
        }
    }

    /// <summary>
    /// Settles what the picker was left holding (PickField says, as it's left): the unit of the name or the abbreviation
    /// typed, whatever its case, is picked; one that isn't a unit yet asks whether to add it; nothing, the picker rubbed
    /// out, is no unit where the picker may be empty. The unit held leaves it as it is.
    /// </summary>
    public async Task CommitAsync()
    {
        var typed = _typed().Trim();
        if (_isCommitting || Is(_current(), typed))
        {
            return;
        }

        if (typed.Length == 0)
        {
            if (_allowEmpty)
            {
                await _pickAsync(null);
            }
            else
            {
                _showText(_current() is { } held ? TextOf(held) : string.Empty);
            }

            return;
        }

        _isCommitting = true;
        try
        {
            if (Listed(typed) is { } listed)
            {
                await _pickAsync(listed);
                return;
            }

            var asked = await _promptAsync(typed);
            if (asked is null)
            {
                await PutBackAsync();
            }
            else if (Named(asked.Name) is { } named)
            {
                await _pickAsync(named);
            }
            else
            {
                await AddAsync(asked);
            }

            // The picker shows the unit it now holds rather than what was typed: the new one, or the one put back.
            _showText(_current() is { } unit ? TextOf(unit) : string.Empty);
        }
        catch (Exception ex)
        {
            // Nothing awaits this: it's the picker's, from the keyboard or the focus leaving.
            _showFailure(ex);
        }
        finally
        {
            _isCommitting = false;
        }
    }

    // Saves the unit and picks it. A refused one, or one saved but not read back, puts back the unit the picker had.
    private async Task AddAsync(UnitOfMeasureDetail asked)
    {
        UnitOfMeasureDetail? unit = null;
        await _runSafely(async () => unit = await _addAsync(asked));
        if (unit is null)
        {
            await PutBackAsync();
            return;
        }

        // Added, but picked only if the pick took: the Standard Unit of a saved item asks its conversion first, and a
        // question cancelled, or figures that wouldn't convert exactly, leave the unit as it was, with its own word on it.
        await _pickAsync(unit);
        if (_current()?.Id == unit.Id)
        {
            _added($"{TextOf(unit)} was added.");
        }
    }

    // Puts back the unit the picker had, where it isn't holding it anyway: the Standard Unit is picked through the
    // screen's RunSafelyAsync, which would take away the very failure a refused unit has just shown.
    private async Task PutBackAsync()
    {
        if (_current()?.Id != _before?.Id)
        {
            await _pickAsync(_before);
        }
    }

    // The unit of that name, its abbreviation, or its whole text ("kilogram (kg)"), which is what a picker left by Tab
    // holds.
    private UnitOfMeasureDetail? Listed(string name) => _options().FirstOrDefault(u => Is(u, name));

    // The unit of that name, for a name the prompt came back with: a unit named it already is picked rather than added
    // twice, while one abbreviated like another is left to Settings to refuse, which says which it clashes with.
    private UnitOfMeasureDetail? Named(string name) =>
        _options().FirstOrDefault(u => string.Equals(u.Name, name.Trim(), StringComparison.OrdinalIgnoreCase));

    private static bool Is(UnitOfMeasureDetail? unit, string name) =>
        unit is not null
        && (string.Equals(unit.Name, name, StringComparison.OrdinalIgnoreCase)
            || string.Equals(unit.Abbreviation, name, StringComparison.OrdinalIgnoreCase)
            || string.Equals(TextOf(unit), name, StringComparison.OrdinalIgnoreCase));
}
