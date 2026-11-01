namespace TinapayanPreweigh.UI.ViewModels;

/// <summary>
/// One ingredient of one mix on the Prepare screen's worksheet, or its part in one group when it's split, under its mix and then that group.
/// </summary>
/// <param name="MixIndex">Which of the worksheet's mixes it's in: what Remove Mix takes away.</param>
/// <param name="Mix">The mix's heading, "Pandesal Dough · 2½ batches", in the worksheet's order.</param>
/// <param name="Group">The group's heading within the mix, "Main · 1,015 g a batch", in the groups' order.</param>
/// <param name="PerBatch">Its grams in one batch: what a whole batch's pack takes.</param>
/// <param name="Total">Its grams across all the batches.</param>
public sealed record WorksheetLineRow(int MixIndex, ListSection Mix, ListSection Group, string Ingredient, decimal PerBatch, decimal Total);
