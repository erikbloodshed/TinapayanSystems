using Tinapayan.Shared.Presentation.Screens;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.UseCases.Settings;
using TinapayanMMS.UseCases.StockReturns;

namespace TinapayanMMS.Presentation.StockReturns;

/// <summary>
/// A return's line (docs/adr/0050), typed straight into its table: what it takes back (a received line of the supplier's
/// orders, or a transferred line of the department's transfers), how much, in the item's standard unit, the place it goes
/// from or comes back to, the day and why. <see cref="Id"/> is the line as last saved, 0 for one typed since.
/// </summary>
public sealed class ReturnLineRow : ObservableRow
{
    public int Id { get; init; }

    private int? _sourceLineId;

    /// <summary>The received or transferred line it takes back.</summary>
    public int? SourceLineId { get => _sourceLineId; set => RaiseAndSetIfChanged(ref _sourceLineId, value); }

    private decimal? _quantity;

    public decimal? Quantity { get => _quantity; set => RaiseAndSetIfChanged(ref _quantity, value); }

    private LocationDetail? _location;

    public LocationDetail? Location { get => _location; set => RaiseAndSetIfChanged(ref _location, value); }

    private string _sublocation = string.Empty;

    public string Sublocation { get => _sublocation; set => RaiseAndSetIfChanged(ref _sublocation, value ?? string.Empty); }

    private DateOnly? _returnedOn;

    /// <summary>The day it goes back: the row above's, or the return's date, to start with.</summary>
    public DateOnly? ReturnedOn { get => _returnedOn; set => RaiseAndSetIfChanged(ref _returnedOn, value); }

    private string _reason = string.Empty;

    /// <summary>Why it goes back: the row above's to start with.</summary>
    public string Reason { get => _reason; set => RaiseAndSetIfChanged(ref _reason, value ?? string.Empty); }

    /// <summary>Nothing picked or typed: a row left so is no line. Its day and reason alone, which it starts with, aren't typing.</summary>
    public bool IsBlank => SourceLineId is null && Quantity is null;

    public ReturnLineSnapshot ToSnapshot() => new(Id, SourceLineId, Quantity, Location?.Id, Sublocation, ReturnedOn, Reason);
}

/// <summary>
/// What a row can take back, as its picker shows it ("PO-2026-0001 · Flour · Warehouse/A1 · 25 of 50 kg left"), and as its
/// slip names it (<see cref="Name"/>: "PO-2026-0001 · Flour").
/// </summary>
public sealed record ReturnSourceChoice(ReturnSourceLine Source, string Text, string Name);

/// <summary>A return's line as an undo step holds it.</summary>
public sealed record ReturnLineSnapshot(int Id, int? SourceLineId, decimal? Quantity, int? LocationId, string Sublocation, DateOnly? ReturnedOn, string Reason);

/// <summary>A return's form as one undo step holds it.</summary>
public sealed record StockReturnFormSnapshot(
    int EditingId, ReturnDirection Direction, int? SupplierId, int? DepartmentId, DateOnly ReturnedOn, string Reference, string Remarks,
    IReadOnlyList<ReturnLineSnapshot> Lines)
    : IFormSnapshot<StockReturnFormSnapshot>
{
    private static readonly ReturnLineSnapshot[] NoLines = [];

    public bool ShowsSameAs(StockReturnFormSnapshot other) =>
        this with { Lines = NoLines } == other with { Lines = NoLines } && Lines.SequenceEqual(other.Lines);
}
