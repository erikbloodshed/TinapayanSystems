using Tinapayan.Shared.Presentation.Screens;
using TinapayanMMS.UseCases.Receiving;
using TinapayanMMS.UseCases.Settings;

namespace TinapayanMMS.Presentation.MaterialTransfers;

/// <summary>
/// A material transfer's line (docs/adr/0050), typed straight into its table as the department's slip has it: the item, how
/// much, in one of its units (its issuing unit to start with), the place it's taken from and the day it goes. <see cref="LineId"/>
/// is the line as last saved, 0 for one typed since.
/// </summary>
public sealed class TransferLineRow : ObservableRow
{
    public int LineId { get; init; }

    private ReceivingItemChoice? _item;

    public ReceivingItemChoice? Item { get => _item; set => RaiseAndSetIfChanged(ref _item, value); }

    private UnitOfMeasureDetail? _unit;

    public UnitOfMeasureDetail? Unit { get => _unit; set => RaiseAndSetIfChanged(ref _unit, value); }

    private decimal? _quantity;

    public decimal? Quantity { get => _quantity; set => RaiseAndSetIfChanged(ref _quantity, value); }

    private TransferPlace? _place;

    /// <summary>Where it's taken from: a location and its sublocation.</summary>
    public TransferPlace? Place { get => _place; set => RaiseAndSetIfChanged(ref _place, value); }

    private DateOnly? _issuedOn;

    /// <summary>The day it goes: the row above's, or the transfer's date, to start with.</summary>
    public DateOnly? IssuedOn { get => _issuedOn; set => RaiseAndSetIfChanged(ref _issuedOn, value); }

    /// <summary>Nothing picked or typed: a row left so is no line. Its day alone, which it starts with, isn't typing.</summary>
    public bool IsBlank => Item is null && Quantity is null;

    public TransferLineSnapshot ToSnapshot() => new(LineId, Item?.Id, Unit?.Id, Quantity, Place?.LocationId, Place?.Sublocation ?? string.Empty, IssuedOn);
}

/// <summary>
/// A place a line is taken from, as its picker shows it ("Warehouse/A1 · 30 kg", what's there now), and as its slip names
/// it (<see cref="Name"/>: "Warehouse/A1").
/// </summary>
public sealed record TransferPlace(int LocationId, string Sublocation, string Text, string Name);

/// <summary>A transfer's line as an undo step holds it.</summary>
public sealed record TransferLineSnapshot(int LineId, int? ItemId, int? UnitId, decimal? Quantity, int? LocationId, string Sublocation, DateOnly? IssuedOn);

/// <summary>A material transfer's form as one undo step holds it.</summary>
public sealed record MaterialTransferFormSnapshot(
    int EditingId, DateOnly TransferredOn, int? DepartmentId, int? LocationId, string SlipNumber, string ReceivedBy, string Remarks,
    IReadOnlyList<TransferLineSnapshot> Lines)
    : IFormSnapshot<MaterialTransferFormSnapshot>
{
    private static readonly TransferLineSnapshot[] NoLines = [];

    public bool ShowsSameAs(MaterialTransferFormSnapshot other) =>
        this with { Lines = NoLines } == other with { Lines = NoLines } && Lines.SequenceEqual(other.Lines);
}
