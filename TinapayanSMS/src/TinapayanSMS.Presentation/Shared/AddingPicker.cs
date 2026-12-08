namespace TinapayanSMS.Presentation.Shared;

/// <summary>
/// A picker that takes a name typed into it, and offers to add one it doesn't list: a product's Category (its prompt asks
/// the new category's code format) and a sales order's Customer (its prompt asks whether they're a person or a business).
/// Once the picker is left, the item of the name typed, whatever its case, is picked, and a name that isn't one yet brings
/// up the prompt to add it, so filing a product under a new category, or taking an order from a new customer, doesn't
/// mean a trip to another screen. A cancelled prompt, or an item refused, puts back the one the picker had; a picker
/// emptied has none. Only a pick from the list, or an item's whole name typed (<see cref="Type"/>), takes effect at once
/// (<see cref="Pick"/>): the picker's "no pick" comes as much from a name it doesn't list, Escape and a box rubbed out, so
/// it's settled as the picker is left, from what PickField says it holds then. The screen keeps what the page binds (the
/// item, the text typed and the prompt) and says how an item is added; every change of the pick is one undo step.
/// TinapayanRMS's CategoryPicker, whose prompt asks the new category's name instead.
/// </summary>
/// <typeparam name="TItem">What's picked: a category, a customer.</typeparam>
/// <typeparam name="TAnswer">What the prompt answers, for the item to be added with: a code format, a name and a kind.</typeparam>
public sealed class AddingPicker<TItem, TAnswer>
    where TItem : class
    where TAnswer : class
{
    private readonly Func<TItem?> _current;
    private readonly Action<TItem?> _pick;
    private readonly Func<IEnumerable<TItem>> _options;
    private readonly Func<TItem, string> _nameOf;
    private readonly Func<string> _typed;
    private readonly Action<string> _showText;
    private readonly Func<string, Task<TAnswer?>> _promptAsync;
    private readonly Func<string, TAnswer, Task<TItem?>> _addAsync;
    private readonly Func<Func<Task>, Task> _runSafely;
    private readonly Action<string> _added;
    private readonly Action<Exception> _showFailure;

    // The item the picker held when it took the cursor, for a cancelled prompt to put back (Begin).
    private TItem? _before;

    // Set while CommitAsync runs: its prompt takes the cursor from the picker, which would settle it again.
    private bool _isCommitting;

    /// <param name="current">The form's item now.</param>
    /// <param name="pick">Sets the form's item, as an undo step (AsUndoStep).</param>
    /// <param name="options">The items a name typed is looked for among.</param>
    /// <param name="nameOf">An item's name.</param>
    /// <param name="typed">What's typed into the picker (its search text).</param>
    /// <param name="showText">Puts the item held back into the picker's text, in place of what was typed.</param>
    /// <param name="promptAsync">Asks whether to add an item of the name typed, and what it's added with; null if cancelled.</param>
    /// <param name="addAsync">Saves an item of that name with the prompt's answer and reads it back; null, with the reason showing, if refused.</param>
    /// <param name="runSafely">The screen's RunSafelyAsync, which the save runs in.</param>
    /// <param name="added">Tells the user an item was added ("Cookies was added.").</param>
    /// <param name="showFailure">Shows what went wrong, from the picker, which nothing awaits.</param>
    public AddingPicker(
        Func<TItem?> current,
        Action<TItem?> pick,
        Func<IEnumerable<TItem>> options,
        Func<TItem, string> nameOf,
        Func<string> typed,
        Action<string> showText,
        Func<string, Task<TAnswer?>> promptAsync,
        Func<string, TAnswer, Task<TItem?>> addAsync,
        Func<Func<Task>, Task> runSafely,
        Action<string> added,
        Action<Exception> showFailure)
    {
        _current = current;
        _pick = pick;
        _options = options;
        _nameOf = nameOf;
        _typed = typed;
        _showText = showText;
        _promptAsync = promptAsync;
        _addAsync = addAsync;
        _runSafely = runSafely;
        _added = added;
        _showFailure = showFailure;
    }

    /// <summary>
    /// The picker took the cursor: its text starts as the item's name, and the item is remembered, for a cancelled prompt
    /// to put back.
    /// </summary>
    public void Begin()
    {
        if (!_isCommitting)
        {
            _before = _current();
            _showText(_before is { } item ? _nameOf(item) : string.Empty);
        }
    }

    /// <summary>
    /// What's typed into the picker, as it's typed (PickField's OnTyped): the picker's text; and an item's whole name, in
    /// any case, picks it at once, as a pick from the list does, so what follows the pick (a new product's code) follows as
    /// the name is finished, with no Enter. Part of a name picks nothing until the picker is left: a new item's name could
    /// start as another's does.
    /// </summary>
    public void Type(string text)
    {
        _showText(text ?? string.Empty);
        var typed = (text ?? string.Empty).Trim();
        if (!_isCommitting && !IsNamed(_current(), typed) && Listed(typed) is { } listed)
        {
            _pick(listed);
        }
    }

    /// <summary>
    /// An item picked from the picker's list: the form's now, and the picker's text its name. No pick (null) changes
    /// nothing: the combo box answers it to a name it doesn't list (Tab), after Escape, and to a box rubbed out before its
    /// empty text arrives, which only the picker's leaving tells apart (<see cref="CommitAsync"/>).
    /// </summary>
    public void Pick(TItem? item)
    {
        if (item is not null)
        {
            _pick(item);
            _showText(_nameOf(item));
        }
    }

    /// <summary>
    /// Settles what the picker was left holding (PickField says, as it's left): the item of the name typed, whatever its
    /// case, is picked; a name that isn't one yet asks whether to add it; nothing, the picker rubbed out, is no item. The
    /// name of the item held leaves it as it is.
    /// </summary>
    public async Task CommitAsync()
    {
        var typed = _typed().Trim();
        if (_isCommitting || IsNamed(_current(), typed))
        {
            return;
        }

        if (typed.Length == 0)
        {
            _pick(default);
            return;
        }

        _isCommitting = true;
        try
        {
            if (Listed(typed) is { } listed)
            {
                _pick(listed);
                return;
            }

            if (await _promptAsync(typed) is { } answer)
            {
                await AddAsync(typed, answer);
            }
            else
            {
                _pick(_before);
            }

            // The picker shows the item it now holds rather than what was typed: the new one, or the one put back.
            _showText(_current() is { } item ? _nameOf(item) : string.Empty);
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

    // Saves the item and picks it. A refused one, or one saved but not read back, puts back the item the picker had.
    private async Task AddAsync(string name, TAnswer answer)
    {
        TItem? item = null;
        await _runSafely(async () => item = await _addAsync(name, answer));
        if (item is null)
        {
            _pick(_before);
            return;
        }

        _pick(item);
        _added($"{_nameOf(item)} was added.");
    }

    private TItem? Listed(string name) => _options().FirstOrDefault(c => IsNamed(c, name));

    private bool IsNamed(TItem? item, string name) =>
        item is not null && string.Equals(_nameOf(item), name, StringComparison.OrdinalIgnoreCase);
}
