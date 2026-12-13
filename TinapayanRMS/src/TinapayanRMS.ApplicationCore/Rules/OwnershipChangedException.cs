using Tinapayan.Shared.Core.Rules;

namespace TinapayanRMS.ApplicationCore.Rules;

/// <summary>
/// A product's Save refused because a sub-recipe changed owner since (SavedVersionRules.OwnershipChanged): which one, so the
/// form can say what to do once it's read the product again.
/// </summary>
public sealed class OwnershipChangedException : SavedSinceException
{
    public OwnershipChangedException()
    {
    }

    public OwnershipChangedException(string message)
        : base(message)
    {
    }

    public OwnershipChangedException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public OwnershipChangedException(string message, OwnershipChange change)
        : base(message)
    {
        Change = change;
    }

    public OwnershipChange? Change { get; }
}
