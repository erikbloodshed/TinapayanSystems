using System.Globalization;
using TinapayanPreweigh.ApplicationCore.Rms;
using TinapayanPreweigh.Domain.Enums;

namespace TinapayanPreweigh.UI.ViewModels;

/// <summary>One of the Prepare screen's three places a worksheet comes from.</summary>
public sealed record SourceOption(PrepSource Source, string Label);

/// <summary>A Production Plan saved in RMS, as the Prepare screen's plan picker lists it.</summary>
public sealed record PlanOption(RmsSavedPlan Plan)
{
    /// <summary>"Saturday · Sat 7 Nov", or its name alone when it has no day.</summary>
    public string Label => Plan.MakeOn is { } day ? $"{Plan.Name} · {day.ToString("ddd d MMM", CultureInfo.CurrentCulture)}" : Plan.Name;

    /// <summary>What it holds: "12 products, half batches allowed, saved 30 Oct".</summary>
    public string Details => string.Create(
        CultureInfo.CurrentCulture,
        $"{Plan.Lines.Count} {(Plan.Lines.Count == 1 ? "product" : "products")}, {(Plan.HalfBatches ? "half batches allowed" : "whole batches")}, saved {Plan.SavedAt:d MMM}");
}
