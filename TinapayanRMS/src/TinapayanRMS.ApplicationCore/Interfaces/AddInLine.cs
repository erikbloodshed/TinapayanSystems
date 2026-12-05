namespace TinapayanRMS.ApplicationCore.Interfaces;

/// <summary>
/// One of a linked section's add-ins as a caller hands it over (<see cref="LinkedUsageDraft.AddIns"/>): the ingredient and
/// its grams per batch, and the kit it's weighed out into (UsageAddInLine.KitId), null for the batch's own.
/// <para>
/// The implicit conversion from a plain <c>(IngredientId, Grams)</c> tuple lets callers keep writing
/// <c>[(ubeId, 20m)]</c>. As with <see cref="RecipeLine"/>, it cuts both ways: a projection that rebuilds add-ins as tuples
/// compiles and drops whatever else a line carries, so anything carrying add-ins from one place to another builds
/// <see cref="AddInLine"/>s itself.
/// </para>
/// </summary>
public readonly record struct AddInLine(int IngredientId, decimal Grams, int? KitId = null)
{
    public static implicit operator AddInLine((int IngredientId, decimal Grams) line) =>
        new(line.IngredientId, line.Grams);
}
