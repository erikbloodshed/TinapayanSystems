using System.Globalization;
using Tinapayan.Shared.Core.Rules;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanRMS.Presentation.RawMaterials;
using TinapayanRMS.UseCases.Mms;
using ILogger = Serilog.ILogger;

namespace TinapayanRMS.Presentation.Mms;

/// <summary>A changed price, ticked to take it. One whose material is open with unsaved changes can't be, and says so.</summary>
public sealed class MmsPriceRow(MmsPriceChange change, bool isBeingEdited, Action ticked) : ObservableRow
{
    public MmsPriceChange Change { get; } = change;

    public bool IsBeingEdited { get; } = isBeingEdited;

    private bool _isTicked = !isBeingEdited;

    public bool IsTicked
    {
        get => _isTicked;
        set
        {
            if (!IsBeingEdited && RaiseAndSetIfChanged(ref _isTicked, value))
            {
                ticked();
            }
        }
    }

    /// <summary>"+5.0%", or "−2.5%".</summary>
    public string ChangeText => (Change.ChangePercent < 0m ? "−" : "+") + Math.Abs(Change.ChangePercent).ToString("0.0", CultureInfo.CurrentCulture) + "%";

    public string SinceText => Change.Since?.ToString("d MMM yyyy", CultureInfo.CurrentCulture) ?? string.Empty;

    /// <summary>"Swan, Mill": the brand and the supplier here, as many as it has.</summary>
    public string SourceText => string.Join(", ", new[] { Change.Brand, Change.Supplier }.Where(t => !string.IsNullOrWhiteSpace(t)));
}

/// <summary>
/// Raw Materials' Prices from MMS (docs/adr/0029): the prices that differ in TinapayanMMS from what they are here, old beside
/// new, and taking the ones ticked. How many there are shows on its button, counted as Raw Materials opens.
/// </summary>
public sealed class MmsPricesState : ScreenState
{
    private readonly IMmsPrices _mms;
    private readonly RawMaterialsState _rawMaterials;

    public MmsPricesState(IMmsPrices mms, RawMaterialsState rawMaterials, ILogger logger)
        : base(logger)
    {
        _mms = mms;
        _rawMaterials = rawMaterials;
        OpenCommand = new ScreenCommand(OpenAsync);
        AcceptCommand = new ScreenCommand(() => RunSafelyAsync(AcceptAsync), () => Rows.Any(r => r.IsTicked));
    }

    public bool IsOn => _mms.IsOn;

    private bool _isOpen;

    public bool IsOpen { get => _isOpen; private set => RaiseAndSetIfChanged(ref _isOpen, value); }

    public ScreenCommand OpenCommand { get; }

    /// <summary>Takes the prices ticked, all or none, and shows the costs they give.</summary>
    public ScreenCommand AcceptCommand { get; }

    private IReadOnlyList<MmsPriceRow> _rows = [];

    public IReadOnlyList<MmsPriceRow> Rows
    {
        get => _rows;
        private set
        {
            RaiseAndSetIfChanged(ref _rows, value);
            AcceptCommand.Refresh();
        }
    }

    private IReadOnlyList<string> _unpriced = [];

    /// <summary>The matched prices MMS has none for any more, in words.</summary>
    public IReadOnlyList<string> Unpriced { get => _unpriced; private set => RaiseAndSetIfChanged(ref _unpriced, value); }

    private bool _isRead;

    /// <summary>Whether MMS has answered since the dialog opened, so an empty list means nothing has changed.</summary>
    public bool IsRead { get => _isRead; private set => RaiseAndSetIfChanged(ref _isRead, value); }

    /// <summary>
    /// Counts what has changed, for the button. MMS being off, or not accepted yet, says nothing: Raw Materials was opened for
    /// something else, and the dialog says it when it's asked.
    /// </summary>
    public async Task CountAsync()
    {
        if (!IsOn)
        {
            Show(MmsPriceReview.None);
            return;
        }

        try
        {
            Show(await _mms.ReviewAsync(CancellationToken.None));
        }
        catch (UnavailableException)
        {
        }
    }

    public void Close() => IsOpen = false;

    private async Task OpenAsync()
    {
        (IsRead, ErrorMessage, IsOpen) = (false, null, true);
        await LoadSafelyAsync(ReadAsync);
    }

    private async Task ReadAsync()
    {
        Show(await _mms.ReviewAsync(CancellationToken.None));
        IsRead = true;
    }

    private void Show(MmsPriceReview review)
    {
        var unticked = Rows.Where(r => !r.IsTicked && !r.IsBeingEdited).Select(r => r.Change.BrandPriceId).ToHashSet();
        var rows = review.Changes
            .Select(c => new MmsPriceRow(c, _rawMaterials.Tabs.Holding(c.RawMaterialId)?.Form.HasUnsavedChanges == true, AcceptCommand.Refresh))
            .ToList();
        foreach (var row in rows.Where(r => unticked.Contains(r.Change.BrandPriceId)))
        {
            row.IsTicked = false;
        }

        (Rows, Unpriced) = (rows, review.Unpriced);
    }

    private async Task AcceptAsync()
    {
        // Asked again as it's pressed: a form behind the dialog may have been typed into since.
        var picked = Rows.Where(r => r.IsTicked && _rawMaterials.Tabs.Holding(r.Change.RawMaterialId)?.Form.HasUnsavedChanges != true).Select(r => r.Change).ToList();
        try
        {
            await _mms.AcceptAsync(picked, CancellationToken.None);
        }
        catch (BusinessRuleException)
        {
            await ReadAsync();
            throw;
        }

        await _rawMaterials.LoadCommand.ExecuteAsync();
        await ReadAsync();
        SuccessMessage = picked.Count == 1 ? $"{picked[0].Material}'s new price was taken from TinapayanMMS." : $"{picked.Count} new prices were taken from TinapayanMMS.";
        if (Rows.Count == 0)
        {
            Close();
        }
    }
}
