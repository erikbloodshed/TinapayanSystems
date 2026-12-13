using System.Globalization;
using Tinapayan.Shared.Core.Rules;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanRMS.ApplicationCore.Mms;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Presentation.RawMaterials;
using TinapayanRMS.UseCases.Mms;
using ILogger = Serilog.ILogger;

namespace TinapayanRMS.Presentation.Mms;

/// <summary>An item of TinapayanMMS's from one of its suppliers, as the Match dialog lists it.</summary>
public sealed record MmsChoice(MmsItem Item, MmsSupplierPrice Supplier)
{
    /// <summary>"bag of 25 kg", or "kg" for a supplier who sells it by its standard unit.</summary>
    public string PackText => Supplier.PackFactor == 1m && Supplier.Pack.Equals(Item.Unit, StringComparison.OrdinalIgnoreCase)
        ? Item.Unit
        : $"{Supplier.Pack} of {Supplier.PackFactor.ToString("0.####", CultureInfo.CurrentCulture)} {Item.Unit}";

    /// <summary>What the pack costs with VAT; empty with no price yet.</summary>
    public string PriceText => Supplier.Price is { } price ? (price * (1m + Supplier.VatRate / 100m)).ToString("N2", CultureInfo.CurrentCulture) : string.Empty;

    public bool Is(MmsMatch match) => Item.Id == match.ItemId && Supplier.SupplierId == match.SupplierId;
}

/// <summary>
/// Raw Materials' Match with MMS (docs/adr/0029): the item of TinapayanMMS's, and the supplier, that a brand price of the form
/// showing is, picked from MMS's list as it's read each time the dialog opens; or a new brand price made from one. What it
/// changes is the form's, an undo step of it, and Save keeps it.
/// </summary>
public sealed class MmsMatchState : ScreenState
{
    private readonly IMmsPrices _mms;
    private IReadOnlyList<MmsChoice> _all = [];
    private RawMaterialPurchaseCost? _form;
    private BrandPriceRow? _row;

    /// <summary>Which opening it is: MMS's answer to an earlier one, closed before it came, is let go.</summary>
    private int _opening;

    public MmsMatchState(IMmsPrices mms, ILogger logger)
        : base(logger)
    {
        _mms = mms;
        MatchCommand = new ScreenCommand(() => RunSafelyAsync(MatchAsync), () => Picked is not null && UnitSize is > 0m);
        UnmatchCommand = new ScreenCommand(() => RunSafelyAsync(UnmatchAsync), () => _row?.Mms is not null);
    }

    /// <summary>Whether this PC is connected to MMS: with no address, its column and buttons don't show.</summary>
    public bool IsOn => _mms.IsOn;

    private bool _isOpen;

    public bool IsOpen { get => _isOpen; private set => RaiseAndSetIfChanged(ref _isOpen, value); }

    /// <summary>Whether it makes a new brand price, rather than matching one there is.</summary>
    public bool IsAdding => _row is null;

    /// <summary>Puts the match, or the new brand price, on the form, and closes.</summary>
    public ScreenCommand MatchCommand { get; }

    /// <summary>Takes the row's match off it, leaving its price as it is, and closes.</summary>
    public ScreenCommand UnmatchCommand { get; }

    private string _search = string.Empty;

    /// <summary>What's typed: every word of it is somewhere in an item's code or name, or its supplier's.</summary>
    public string Search
    {
        get => _search;
        set
        {
            if (RaiseAndSetIfChanged(ref _search, value ?? string.Empty))
            {
                RaisePropertyChanged(nameof(Choices));
            }
        }
    }

    public IReadOnlyList<MmsChoice> Choices
    {
        get
        {
            var words = Search.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return [.. _all.Where(c => words.All(w => $"{c.Item.Code} {c.Item.Name} {c.Supplier.Supplier}".Contains(w, StringComparison.CurrentCultureIgnoreCase)))];
        }
    }

    private MmsChoice? _picked;

    public MmsChoice? Picked
    {
        get => _picked;
        set
        {
            if (RaiseAndSetIfChanged(ref _picked, value))
            {
                UnitSize = value is null ? null : Known(value)?.Size ?? SizeAsBought(value) ?? SizeAsMatched(value);
                RaisePropertyChanged(nameof(IsUnitSizeKnown));
                RaisePropertyChanged(nameof(UnitSizeText));
                MatchCommand.Refresh();
            }
        }
    }

    /// <summary>Whether how much one of the item's units is isn't typed: it converts by itself, or TinapayanMMS has what one measures.</summary>
    public bool IsUnitSizeKnown => Picked is { } picked && Known(picked) is not null;

    /// <summary>Where the size comes from; for one that's typed, what would save typing it again.</summary>
    public string UnitSizeText => Picked is not { } picked ? string.Empty : SourceText(picked) + HeldOtherwise(picked);

    private string SourceText(MmsChoice picked) => Known(picked)?.From switch
    {
        MmsSizeSource.Unit => "The two units convert by themselves.",
        MmsSizeSource.NetWeight => "Its net weight in TinapayanMMS.",
        MmsSizeSource.Length => "Its length in TinapayanMMS.",
        _ => $"TinapayanMMS doesn't say how much one {picked.Item.Unit} is: type it.",
    };

    private decimal? _unitSize;

    /// <summary>How many of the material's base units one of the item's units is.</summary>
    public decimal? UnitSize
    {
        get => _unitSize;
        set
        {
            if (RaiseAndSetIfChanged(ref _unitSize, value))
            {
                RaisePropertyChanged(nameof(PriceText));
                RaisePropertyChanged(nameof(UnitSizeText));
                MatchCommand.Refresh();
            }
        }
    }

    private bool _takesPrice = true;

    /// <summary>Whether its price is taken now, and offered from MMS as it changes there.</summary>
    public bool TakesPrice { get => _takesPrice; set => RaiseAndSetIfChanged(ref _takesPrice, value); }

    public string BaseUnit => _form?.BaseUnitAbbreviation ?? string.Empty;

    /// <summary>What the price comes to per base unit, with VAT: "0.0529 a g". Nothing while how much one is is still to be typed.</summary>
    public string PriceText => Picked is not { Supplier: var supplier } ? string.Empty
        : supplier.Price is not > 0m ? "No price in TinapayanMMS yet"
        : UnitSize is { } size && MmsPriceRules.PriceFor(supplier, size, 1m) is { } price ? $"{price.ToString("N4", CultureInfo.CurrentCulture)} a {BaseUnit}, with VAT"
        : string.Empty;

    /// <summary>Opens for <paramref name="row"/> of the form's table, or for a new row with none, and reads MMS's items.</summary>
    public async Task OpenAsync(RawMaterialPurchaseCost form, BrandPriceRow? row)
    {
        (_form, _row, _all, Picked, Search, ErrorMessage) = (form, row, [], null, string.Empty, null);
        TakesPrice = row?.Mms?.TakesPrice ?? true;
        UnmatchCommand.Refresh();
        IsOpen = true;
        var opening = ++_opening;
        await LoadSafelyAsync(async () =>
        {
            IReadOnlyList<MmsItem> items;
            try
            {
                items = await _mms.GetItemsAsync(CancellationToken.None);
            }
            catch (UnavailableException) when (opening != _opening)
            {
                return;
            }

            if (opening != _opening)
            {
                return;
            }

            _all = [.. items.SelectMany(i => i.Suppliers.Select(s => new MmsChoice(i, s)))];
            RaisePropertyChanged(nameof(Choices));
            if (row?.Mms is { } match)
            {
                Picked = _all.FirstOrDefault(c => c.Is(match));
                // One TinapayanMMS says is taken from there, never from the match, which may be from before it changed.
                if (Picked is not null && !IsUnitSizeKnown)
                {
                    UnitSize = match.UnitSize;
                }
            }
        });
    }

    public void Close()
    {
        _opening++;
        IsOpen = false;
    }

    private async Task MatchAsync()
    {
        var (form, picked, size) = (_form!, Picked!, UnitSize!.Value);
        var match = new MmsMatch(picked.Item.Id, picked.Supplier.SupplierId, MmsMatch.NameOf(picked.Item, picked.Supplier), picked.Item.Unit, size, TakesPrice);
        MmsPriceRules.EnsureValid(match);

        // A row with nothing typed yet is filled in as a new one is.
        var row = _row is { IsBlank: false } typed ? typed : null;
        EnsureStillThere(form, row);
        var supplierId = row is null ? await SupplierAsync(form, picked.Supplier.Supplier) : null;
        form.AsUndoStep(() =>
        {
            var target = row ?? (_row is { } blank && form.BrandPriceRows.Contains(blank) ? blank : Added(form));
            if (row is null)
            {
                Fill(form, target, picked, size, supplierId);
            }

            target.Mms = match;
            if (TakesPrice && target.Quantity is { } quantity && MmsPriceRules.PriceFor(picked.Supplier, size, quantity) is { } price)
            {
                target.Price = price;
            }
        });
        Close();
    }

    private Task UnmatchAsync()
    {
        EnsureStillThere(_form!, _row);
        _form!.AsUndoStep(() => _row!.Mms = null);
        Close();
        return Task.CompletedTask;
    }

    /// <summary>Refuses a row the form no longer has: the material was saved elsewhere and read again while this was open.</summary>
    private static void EnsureStillThere(RawMaterialPurchaseCost form, BrandPriceRow? row)
    {
        if (row is not null && !form.BrandPriceRows.Contains(row))
        {
            throw new BusinessRuleException("These prices were read again while this was open, as the material was saved elsewhere. Close this, and match the price again.");
        }
    }

    private static BrandPriceRow Added(RawMaterialPurchaseCost form)
    {
        var row = new BrandPriceRow(form);
        form.BrandPriceRows.Add(row);
        return row;
    }

    /// <summary>The supplier here of that name, or one added once the form's own question is answered; none when it isn't.</summary>
    private static async Task<int?> SupplierAsync(RawMaterialPurchaseCost form, string name)
    {
        var suppliers = form.SupplierPicker.Suppliers;
        if (suppliers.Options.FirstOrDefault(s => s.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) is { } known)
        {
            return known.Id;
        }

        return await suppliers.PromptForNew.Handle(name) is { } typed && !string.IsNullOrWhiteSpace(typed) ? (await suppliers.AddAsync(typed.Trim()))?.Id : null;
    }

    /// <summary>
    /// The supplier, the item's name as the brand, and the supplier's own pack when it's one of the units of measure here; else
    /// the largest unit its contents come in, so a bag this app has no name for is priced by the kilogram.
    /// </summary>
    private static void Fill(RawMaterialPurchaseCost form, BrandPriceRow row, MmsChoice picked, decimal size, int? supplierId)
    {
        (row.SupplierId, row.Brand) = (supplierId, picked.Item.Name);
        var pack = form.PurchaseUnitOptions.FirstOrDefault(o => IsNamed(o, picked.Supplier.Pack));
        row.PackKey = pack?.Key ?? (form.ContentsUnitOptions.Count > 1 ? form.ContentsUnitOptions[1].Key : PurchaseUnitChoice.BaseUnitKey);
        if (!row.IsContentsFixed)
        {
            row.ContentsQuantity = 1m;
            row.ContentsQuantity = picked.Supplier.PackFactor * size / (row.Quantity ?? 1m);

            // Contents show to one decimal, so a tin of 825 g isn't put as 0.8 kg.
            if (row.ContentsQuantity is { } contents && decimal.Round(contents, 1, MidpointRounding.AwayFromZero) != contents)
            {
                (row.ContentsUnitKey, row.ContentsQuantity) = (PurchaseUnitChoice.BaseUnitKey, picked.Supplier.PackFactor * size);
            }
        }
    }

    private MmsUnitSize? Known(MmsChoice choice) => MmsPriceRules.UnitSizeOf(choice.Item, _form!.MaterialType, _form.BaseUnit);

    /// <summary>A tray that MMS counts in trays, and this row is bought in: it holds what the row says.</summary>
    private decimal? SizeAsBought(MmsChoice choice) =>
        _row?.PackKey is { } pack && _form!.PurchaseUnitOptions.FirstOrDefault(o => o.Key == pack) is { } option && IsNamed(option, choice.Item.Unit) ? _row.Quantity : null;

    /// <summary>
    /// That this row's tin holds another amount than one there, so its price is for a share of it: said here, as a match leaves the
    /// row's own contents alone.
    /// </summary>
    private string HeldOtherwise(MmsChoice choice) =>
        UnitSize is { } size && _row is { Quantity: { } held, PackKey: { } key } && _form!.PurchaseUnitOptions.FirstOrDefault(o => o.Key == key) is { } pack
        && MmsPriceRules.OwnPackSize(pack.Name, pack.Abbreviation, choice.Item.Unit, choice.Supplier, size) is { } own && own != held
            ? string.Create(CultureInfo.CurrentCulture, $" But this price's {pack.Name} holds {held:#,0.####} {BaseUnit} here, not {own:#,0.####}: if that's out of date, close this and change its Contents first.")
            : string.Empty;

    private decimal? SizeAsMatched(MmsChoice choice) => _row?.Mms is { } match && match.ItemId == choice.Item.Id ? match.UnitSize : null;

    private static bool IsNamed(PurchaseUnitChoice option, string unit) =>
        option.Name.Equals(unit, StringComparison.OrdinalIgnoreCase) || option.Abbreviation.Equals(unit, StringComparison.OrdinalIgnoreCase);
}
