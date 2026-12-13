using System.Globalization;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Domain.Enums;
using TinapayanRMS.Pricing.Versions;
using TinapayanRMS.Pricing;

namespace TinapayanRMS.Presentation.Products;

/// <summary>
/// One version on the Products screen's History tab: when it was saved, its note, and its figures as they were then and
/// at today's prices, at the screen's cost basis.
/// </summary>
public sealed class ProductVersionRow : ObservableRow
{
    private readonly Action<ProductVersionRow, string?> _noteTyped;

    public ProductVersionRow(ProductVersion version, ProductVersionContent content, Action<ProductVersionRow, string?> noteTyped)
    {
        Id = version.Id;
        Number = version.Number;
        SavedAt = version.SavedAt;
        _note = version.Note;
        Content = content;
        _noteTyped = noteTyped;
    }

    public int Id { get; }

    public int Number { get; }

    public DateTime SavedAt { get; }

    /// <summary>"Version 3", what the screen calls it.</summary>
    public string Title => $"Version {Number}";

    public string SavedText => SavedAt.ToString("MMM d, yyyy, h:mm tt", CultureInfo.CurrentCulture);

    public ProductVersionContent Content { get; }

    public decimal? CurrentPrice => Content.CurrentPrice;

    private string? _note;
    /// <summary>What the user wrote about it. Typed into the table, it's saved as the cell is left.</summary>
    public string? Note
    {
        get => _note;
        set
        {
            var previous = _note;
            RaiseAndSetIfChanged(ref _note, value);
            if (!string.Equals(previous ?? string.Empty, value ?? string.Empty, StringComparison.Ordinal))
            {
                _noteTyped(this, previous);
            }
        }
    }

    /// <summary>Puts the note back as it was, without saving it: a note the save refused.</summary>
    public void RevertNote(string? note)
    {
        _note = note;
        RaisePropertyChanged(nameof(Note));
    }

    private ProductCostSummary _then = ProductCostSummary.Empty;
    /// <summary>Its costing with its materials at their costs then.</summary>
    public ProductCostSummary Then
    {
        get => _then;
        private set
        {
            RaiseAndSetIfChanged(ref _then, value);
            RaisePropertyChanged(nameof(BaseCostThen));
            RaisePropertyChanged(nameof(SuggestedPriceThen));
        }
    }

    private ProductCostSummary _today = ProductCostSummary.Empty;
    /// <summary>Its costing with its materials at their costs today.</summary>
    public ProductCostSummary Today
    {
        get => _today;
        private set
        {
            RaiseAndSetIfChanged(ref _today, value);
            RaisePropertyChanged(nameof(BaseCostToday));
            RaisePropertyChanged(nameof(SuggestedPriceToday));
        }
    }

    public decimal BaseCostThen => Then.BaseCost;

    public decimal SuggestedPriceThen => Then.SellingPrice;

    public decimal BaseCostToday => Today.BaseCost;

    public decimal SuggestedPriceToday => Today.SellingPrice;

    /// <summary>Works its figures out again, then and today, at <paramref name="basis"/>.</summary>
    internal void Price(
        int productId,
        CostBasis basis,
        IReadOnlyDictionary<int, RawMaterial> materialsNow,
        IReadOnlyDictionary<int, ComponentCosts> componentCostsNow,
        decimal wastagePercentNow,
        decimal vatPercentNow)
    {
        var (product, detail) = ProductVersionSnapshot.ToDetail(productId, Content);
        Then = SavedProductReader.Build(product, detail, basis).Costs;
        var (_, detailNow) = ProductVersionSnapshot.ToDetail(productId, Content, componentCostsNow, wastagePercentNow, vatPercentNow);
        Today = SavedProductReader.Build(product, detailNow, basis, materialsNow).Costs;
    }
}
