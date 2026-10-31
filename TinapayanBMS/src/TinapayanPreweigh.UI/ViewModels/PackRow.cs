using System.Globalization;
using TinapayanPreweigh.ApplicationCore.Rules;
using TinapayanPreweigh.Domain.Entities;
using TinapayanPreweigh.Domain.Enums;

namespace TinapayanPreweigh.UI.ViewModels;

/// <summary>A pack on the Packs screen, under its mix, as read at <see cref="Version"/>.</summary>
/// <param name="Mix">Its mix's heading: the mix's name, its complete batches and its packs shown.</param>
/// <param name="Batches">How many batches its session weighed of its mix, for "Batch 1 of 2".</param>
public sealed record PackRow(Pack Pack, ListSection Mix, int Batches, PackUrgency Urgency)
{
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

    /// <summary>The details' line: "Batch 1 of 2 · Wet · weighed Mon 2 Nov, 5:30 AM".</summary>
    public string DetailsText => $"Batch {BatchText} · {Group} · weighed {WeighedText}";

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
