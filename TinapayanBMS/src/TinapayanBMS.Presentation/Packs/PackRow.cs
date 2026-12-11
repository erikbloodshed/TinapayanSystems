using System.Collections.ObjectModel;
using System.Globalization;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Domain.Enums;

namespace TinapayanBMS.Presentation.Packs;

/// <summary>A choice of which packs the Packs screen shows: those on hand, used, thrown away, or all.</summary>
public sealed record StatusOption(PackStatus? Status, string Label);

/// <summary>
/// A pack on the Packs screen, under its mix, as read at <see cref="Version"/>. A class, not a record: a table keys its
/// rows by them.
/// </summary>
/// <param name="batches">How many batches its session weighed of its mix, for "Batch 1 of 2".</param>
public sealed class PackRow(Pack pack, int batches, PackUrgency urgency)
{
    public Pack Pack { get; } = pack;

    /// <summary>How many batches its session weighed of its mix.</summary>
    public int Batches { get; } = batches;

    /// <summary>Expired or due soon, for a pack on hand that is.</summary>
    public PackUrgency Urgency { get; } = urgency;

    public int Id => Pack.Id;

    public uint Version => Pack.Version;

    public PackStatus Status => Pack.Status;

    public bool IsOnHand => Pack.Status == PackStatus.OnHand;

    /// <summary>The number on its label: "#41".</summary>
    public string Number => $"#{Pack.Id}";

    public string MixName => Pack.MixName;

    /// <summary>"1 of 2", or "3 of 3 (½)" for a half batch.</summary>
    public string BatchText => Pack.BatchFraction == 1m ? $"{Pack.BatchNumber} of {Batches}" : $"{Pack.BatchNumber} of {Batches} (½)";

    public string Group => Pack.GroupName;

    public decimal Grams => Pack.TotalGrams;

    public string WeighedText => Pack.PreparedAt.ToString("ddd d MMM, h:mm tt", CultureInfo.CurrentCulture);

    /// <summary>When it should be used by, or "Keeps".</summary>
    public string UseByText => Pack.UseBy is { } at ? at.ToString("ddd d MMM, h:mm tt", CultureInfo.CurrentCulture) : "Keeps";

    /// <summary>The details' line: "Batch 1 of 2 · Wet · weighed Mon 2 Nov, 5:30 AM", and its Batch Sheet's number.</summary>
    public string DetailsText => $"Batch {BatchText} · {Group} · weighed {WeighedText}" + (Pack.BatchSheet is { } sheet ? $" · {sheet.Number}" : string.Empty);

    /// <summary>The details' second line: "Use by Mon 2 Nov, 5:30 PM · On hand", or "Keeps · Used …".</summary>
    public string StateText => $"{(Pack.UseBy is null ? "Keeps" : $"Use by {UseByText}")} · {StatusText}";

    /// <summary>"Expired" or "Due soon" for a pack on hand that is; empty otherwise.</summary>
    public string UrgencyText => Urgency switch
    {
        PackUrgency.Expired => "Expired",
        PackUrgency.DueSoon => "Due soon",
        _ => string.Empty,
    };

    /// <summary>"On hand", "Used Mon 2 Nov, 7:00 AM", "Thrown away Mon 2 Nov, 7:00 AM: dropped".</summary>
    public string StatusText => Pack.Status switch
    {
        PackStatus.Used => $"Used {Closed}",
        PackStatus.Discarded => $"Thrown away {Closed}: {Pack.DiscardReason}",
        _ => "On hand",
    };

    private string Closed => Pack.ClosedAt?.ToString("ddd d MMM, h:mm tt", CultureInfo.CurrentCulture) ?? string.Empty;
}

/// <summary>A mix's heading on the Packs screen, "Pandesal Dough · 2½ batches complete · 7 packs", over its packs shown.</summary>
public sealed class PackSection(string mixName, string title, IEnumerable<PackRow> rows)
{
    public string MixName { get; } = mixName;

    public string Title { get; } = title;

    public ObservableCollection<PackRow> Rows { get; } = [.. rows];
}
