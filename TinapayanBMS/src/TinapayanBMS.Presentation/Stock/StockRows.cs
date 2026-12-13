using System.Globalization;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Domain.Enums;

namespace TinapayanBMS.Presentation.Stock;

/// <summary>A material on the Stock screen's list: what pre-weigh's cards hold of it, and its earliest expiry.</summary>
public sealed class StockMaterialRow
{
    public StockMaterialRow(StockMaterial material, IReadOnlyList<StockLot> lots, DateOnly today)
    {
        Material = material;
        Lots = lots;
        Grams = lots.Sum(l => l.Grams);
        var earliest = lots.Where(l => l.Grams > 0m).Select(l => (DateOnly?)l.Expiry).Min();
        EarliestExpiry = earliest;
        Urgency = earliest is { } day ? StockRules.UrgencyOf(day, today) : LotUrgency.InDate;
    }

    public StockMaterial Material { get; }

    public int Id => Material.Id;

    public string Name => Material.Name;

    public string Category => Material.Category;

    /// <summary>Its lots with grams left, by earliest expiry.</summary>
    public IReadOnlyList<StockLot> Lots { get; }

    public decimal Grams { get; }

    public bool HasStock => Lots.Count > 0;

    public DateOnly? EarliestExpiry { get; }

    public LotUrgency Urgency { get; }

    public string GramsText => Grams == 0m ? string.Empty : Grams.ToString("#,0.#", CultureInfo.CurrentCulture);

    public string EarliestText => EarliestExpiry is { } day ? StockRules.ExpiryText(day) : string.Empty;
}

/// <summary>A lot of the picked material, with how it stands against its expiry today.</summary>
public sealed record StockLotRow(StockLot Lot, LotUrgency Urgency)
{
    public string Key => $"{Lot.Lot}|{Lot.Expiry.DayNumber}";

    public string ExpiryText => StockRules.ExpiryText(Lot.Expiry);

    public string GramsText => Lot.Grams.ToString("#,0.#", CultureInfo.CurrentCulture);

    /// <summary>"GM-1101 · 1 Mar 2027 · 25,000 g", for the loss's picker.</summary>
    public string PickText => $"{Lot.Lot} · {ExpiryText} · {GramsText} g";

    /// <summary>"Flour · GM-1101 · …", for a picker over every material's lots.</summary>
    public string MaterialPickText => $"{Lot.MaterialName} · {PickText}";
}

/// <summary>A line of the picked material's stock card, with the card's balance after it.</summary>
public sealed record StockCardLine(StockMovement Movement, decimal Balance)
{
    public long Id => Movement.Id;

    public string AtText => Movement.At.ToString("d MMM yyyy, h:mm tt", CultureInfo.CurrentCulture);

    public string KindText => Movement.Kind switch
    {
        StockMovementKind.TransferIn => "From the warehouse",
        _ => Movement.Kind.ToString(),
    };

    public string ExpiryText => StockRules.ExpiryText(Movement.Expiry);

    public string InText => Movement.Quantity > 0m ? Movement.Quantity.ToString("#,0.#", CultureInfo.CurrentCulture) : string.Empty;

    public string OutText => Movement.Quantity < 0m ? (-Movement.Quantity).ToString("#,0.#", CultureInfo.CurrentCulture) : string.Empty;

    public string BalanceText => Balance.ToString("#,0.#", CultureInfo.CurrentCulture);

    /// <summary>"Torn sack · QA Carla Diaz": why, and who confirmed it.</summary>
    public string NoteText => string.Join(" · ", new[] { Movement.Reason, Movement.ConfirmedBy is { } qa ? "QA " + qa : null }.Where(t => !string.IsNullOrEmpty(t)));

    /// <summary>The card's lines with the running balance of the whole card, every lot together.</summary>
    public static IReadOnlyList<StockCardLine> Of(IEnumerable<StockMovement> movements)
    {
        var balance = 0m;
        return [.. movements.Select(m => new StockCardLine(m, balance += m.Quantity))];
    }
}

/// <summary>Show on the Stock screen: the materials with stock, or every purchased ingredient.</summary>
public sealed record StockShowOption(string Label, bool All)
{
    public static IReadOnlyList<StockShowOption> Options { get; } = [new("In stock", false), new("All materials", true)];
}
