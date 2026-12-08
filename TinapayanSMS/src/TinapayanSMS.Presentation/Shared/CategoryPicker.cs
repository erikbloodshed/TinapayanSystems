namespace TinapayanSMS.Presentation.Shared;

/// <summary>
/// The Category picker of a product's form, which takes a name typed into it: once the picker is left, the category of
/// that name, whatever its case, is picked, and a name that isn't one yet brings up a prompt to add it, with the code
/// format its new products' codes follow, so filing a product under a new category doesn't mean a trip to Settings. A
/// cancelled prompt, or a category refused, puts back the category the picker had; a picker emptied has none. Only a
/// pick from the list, or a category's whole name typed (<see cref="Type"/>), takes effect at once (<see cref="Pick"/>):
/// the picker's "no pick" comes as much from a name it doesn't list, Escape and a box rubbed out, so it's settled as the
/// picker is left, from what PickField says it holds then. The screen keeps what the page binds (the category, the text typed and the prompt) and says how a category is
/// added; every change of the pick is one undo step. TinapayanRMS's, whose prompt asks the new category's name instead.
/// </summary>
public sealed class CategoryPicker<TCategory>
    where TCategory : class
{
    private readonly Func<TCategory?> _current;
    private readonly Action<TCategory?> _pick;
    private readonly Func<IEnumerable<TCategory>> _options;
    private readonly Func<TCategory, string> _nameOf;
    private readonly Func<string> _typed;
    private readonly Action<string> _showText;
    private readonly Func<string, Task<string?>> _promptAsync;
    private readonly Func<string, string, Task<TCategory?>> _addAsync;
    private readonly Func<Func<Task>, Task> _runSafely;
    private readonly Action<string> _added;
    private readonly Action<Exception> _showFailure;

    // The category the picker held when it took the cursor, for a cancelled prompt to put back (Begin).
    private TCategory? _before;

    // Set while CommitAsync runs: its prompt takes the cursor from the picker, which would settle it again.
    private bool _isCommitting;

    /// <param name="current">The form's category now.</param>
    /// <param name="pick">Sets the form's category, as an undo step (AsUndoStep).</param>
    /// <param name="options">The categories a product can go in, which a name typed is looked for among.</param>
    /// <param name="nameOf">A category's name.</param>
    /// <param name="typed">What's typed into the picker (its CategorySearchText).</param>
    /// <param name="showText">Puts the category held back into the picker's text, in place of what was typed.</param>
    /// <param name="promptAsync">
    /// Asks whether to add a category of the name typed, and its code format: the format (empty for none), or null if
    /// cancelled.
    /// </param>
    /// <param name="addAsync">Saves a category of that name and code format and reads it back; null, with the reason showing, if refused.</param>
    /// <param name="runSafely">The screen's RunSafelyAsync, which the save runs in.</param>
    /// <param name="added">Tells the user a category was added ("Cookies was added.").</param>
    /// <param name="showFailure">Shows what went wrong, from the picker, which nothing awaits.</param>
    public CategoryPicker(
        Func<TCategory?> current,
        Action<TCategory?> pick,
        Func<IEnumerable<TCategory>> options,
        Func<TCategory, string> nameOf,
        Func<string> typed,
        Action<string> showText,
        Func<string, Task<string?>> promptAsync,
        Func<string, string, Task<TCategory?>> addAsync,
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
    /// The picker took the cursor: its text starts as the category's name, and the category is remembered, for a cancelled
    /// prompt to put back.
    /// </summary>
    public void Begin()
    {
        if (!_isCommitting)
        {
            _before = _current();
            _showText(_before is { } category ? _nameOf(category) : string.Empty);
        }
    }

    /// <summary>
    /// What's typed into the picker, as it's typed (PickField's OnTyped): the picker's text; and a category's whole name,
    /// in any case, picks it at once, as a pick from the list does, so a new product's code follows as the name is
    /// finished, with no Enter. Part of a name picks nothing until the picker is left: a new category's name could start
    /// as another's does.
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
    /// A category picked from the picker's list: the form's now, and the picker's text its name. No pick (null) changes
    /// nothing: the combo box answers it to a name it doesn't list (Tab), after Escape, and to a box rubbed out before its
    /// empty text arrives, which only the picker's leaving tells apart (<see cref="CommitAsync"/>).
    /// </summary>
    public void Pick(TCategory? category)
    {
        if (category is not null)
        {
            _pick(category);
            _showText(_nameOf(category));
        }
    }

    /// <summary>
    /// Settles what the picker was left holding (PickField says, as it's left): the category of the name typed, whatever
    /// its case, is picked; a name that isn't one yet asks whether to add it, and its code format; nothing, the picker
    /// rubbed out, is no category. The name of the category held leaves it as it is.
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

            if (await _promptAsync(typed) is { } format)
            {
                await AddAsync(typed, format.Trim());
            }
            else
            {
                _pick(_before);
            }

            // The picker shows the category it now holds rather than what was typed: the new one, or the one put back.
            _showText(_current() is { } category ? _nameOf(category) : string.Empty);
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

    // Saves the category and picks it. A refused one, or one saved but not read back, puts back the category the picker had.
    private async Task AddAsync(string name, string format)
    {
        TCategory? category = null;
        await _runSafely(async () => category = await _addAsync(name, format));
        if (category is null)
        {
            _pick(_before);
            return;
        }

        _pick(category);
        _added($"{_nameOf(category)} was added.");
    }

    private TCategory? Listed(string name) => _options().FirstOrDefault(c => IsNamed(c, name));

    private bool IsNamed(TCategory? category, string name) =>
        category is not null && string.Equals(_nameOf(category), name, StringComparison.OrdinalIgnoreCase);
}
