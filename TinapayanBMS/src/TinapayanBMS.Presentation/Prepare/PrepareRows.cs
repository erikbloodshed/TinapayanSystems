using System.Collections.ObjectModel;
using System.Globalization;
using TinapayanBMS.ApplicationCore.Rms;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Domain.Enums;

namespace TinapayanBMS.Presentation.Prepare;

/// <summary>One of the Prepare screen's three places a worksheet comes from.</summary>
public sealed record SourceOption(PrepSource Source, string Label);

/// <summary>A mix on the Prepare screen's picker: RMS's mix, as the copy has it.</summary>
public sealed record MixOption(RmsMix Mix)
{
    public int Id => Mix.Id;

    public string Name => Mix.Name;

    /// <summary>"Dough · 1,740 g", beside its name in the picker.</summary>
    public string Details => string.Create(CultureInfo.CurrentCulture, $"{Mix.Role} · {Mix.BatchWeight:#,0.#} g");
}

/// <summary>A saved plan, as the Prepare screen's and the Plan screen's plan pickers list it.</summary>
public sealed record PlanOption(SavedPlan Plan)
{
    /// <summary>"Saturday · Sat 7 Nov", or its name alone when it has no day.</summary>
    public string Label => Plan.MakeOn is { } day ? $"{Plan.Name} · {day.ToString("ddd d MMM", CultureInfo.CurrentCulture)}" : Plan.Name;

    /// <summary>What it holds: "12 products, half batches allowed, saved 30 Oct".</summary>
    public string Details => string.Create(
        CultureInfo.CurrentCulture,
        $"{Plan.Lines.Count} {(Plan.Lines.Count == 1 ? "product" : "products")}, {(Plan.HalfBatches ? "half batches allowed" : "whole batches")}, saved {Plan.SavedAt:d MMM}");
}

/// <summary>
/// One ingredient of one mix on the Prepare screen's worksheet, or its part in one group when it's split. A class, not a
/// record: a table keys its rows by them.
/// </summary>
/// <param name="mixIndex">Which of the worksheet's mixes it's in: what Remove Mix takes away.</param>
/// <param name="perBatch">Its grams in one batch: what a whole batch's pack takes.</param>
/// <param name="total">Its grams across all the batches.</param>
public sealed class WorksheetLineRow(int mixIndex, string mix, string group, string ingredient, decimal perBatch, decimal total)
{
    public int MixIndex { get; } = mixIndex;

    /// <summary>The mix's heading, "Pandesal Dough · 2½ batches".</summary>
    public string Mix { get; } = mix;

    /// <summary>The group's heading within the mix, "Main · 1,015 g a batch".</summary>
    public string Group { get; } = group;

    public string Ingredient { get; } = ingredient;

    public decimal PerBatch { get; } = perBatch;

    public decimal Total { get; } = total;
}

/// <summary>A group's part of a mix on the worksheet: its heading over its lines.</summary>
public sealed class WorksheetGroupSection(string title, IEnumerable<WorksheetLineRow> lines)
{
    public string Title { get; } = title;

    public ObservableCollection<WorksheetLineRow> Lines { get; } = [.. lines];
}

/// <summary>A mix on the worksheet: its heading, "Pandesal Dough · 2½ batches", over its groups, in the worksheet's order.</summary>
public sealed class WorksheetMixSection(int index, string title, IReadOnlyList<WorksheetGroupSection> groups)
{
    public int Index { get; } = index;

    public string Title { get; } = title;

    public IReadOnlyList<WorksheetGroupSection> Groups { get; } = groups;
}
