namespace Tinapayan.Shared.Components.Controls;

/// <summary>
/// A password changed in the Prompts dialog: its title, whether the current one is asked for (there can be none yet), the fewest
/// characters the new one takes, and what OK runs, which answers whether it was changed. The dialog stays open, its boxes emptied,
/// until it was.
/// </summary>
public sealed record PasswordPromptRequest(string Title, bool AsksCurrent, int MinLength, Func<PasswordsTyped, Task<bool>> Change);

/// <summary>What was typed to change a password: the current one (empty when it wasn't asked for), the new one, and the new one again.</summary>
public sealed record PasswordsTyped(string Current, string New, string Confirmation)
{
    /// <summary>Nothing of what was typed, as a record's own text would have all of it.</summary>
    public override string ToString() => nameof(PasswordsTyped);
}
