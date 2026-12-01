using TinapayanRMS.Presentation.Shared;
using TinapayanRMS.UseCases.Settings;
using ILogger = Serilog.ILogger;

namespace TinapayanRMS.Presentation.Settings;

/// <summary>
/// Settings → Optional Fields: whether the Raw Materials form shows an ingredient's Allergens and its Tolerance %, each
/// off until it's ticked (CostingDefaults.ShowAllergens, ShowTolerance), for the whole shop. A tick is saved at once, and
/// the Raw Materials screen follows it at its next load (RawMaterialsState), which Settings closing over it starts. A field
/// turned off is only hidden: what's saved in it is kept, and TinapayanBMS still reads it.
/// </summary>
public sealed class OptionalFieldsState(ICostingDefaultsEditor editor, ILogger logger) : ScreenState(logger)
{
    private bool _showAllergens;
    /// <summary>Whether the Raw Materials form shows Allergens.</summary>
    public bool ShowAllergens
    {
        get => _showAllergens;
        private set => RaiseAndSetIfChanged(ref _showAllergens, value);
    }

    private bool _showTolerance;
    /// <summary>Whether the Raw Materials form shows Tolerance %.</summary>
    public bool ShowTolerance
    {
        get => _showTolerance;
        private set => RaiseAndSetIfChanged(ref _showTolerance, value);
    }

    private bool _isLoaded;
    /// <summary>
    /// Whether the boxes say what's saved: false until the first load is back. Ticked before then, a box would save over the
    /// other one's saved state with its unread one.
    /// </summary>
    public bool IsLoaded
    {
        get => _isLoaded;
        private set => RaiseAndSetIfChanged(ref _isLoaded, value);
    }

    public ScreenCommand LoadCommand => field ??= new ScreenCommand(() => LoadSafelyAsync(async () =>
    {
        var defaults = await Task.Run(() => editor.GetAsync(CancellationToken.None));
        ShowAllergens = defaults.ShowAllergens;
        ShowTolerance = defaults.ShowTolerance;
        IsLoaded = true;
    }));

    /// <summary>The Allergens box ticked or cleared: saved at once, or put back as it was when the save is refused.</summary>
    public Task SetShowAllergensAsync(bool show) => SaveAsync(show, ShowTolerance);

    /// <summary>The Tolerance % box ticked or cleared, as <see cref="SetShowAllergensAsync"/>.</summary>
    public Task SetShowToleranceAsync(bool show) => SaveAsync(ShowAllergens, show);

    private Task SaveAsync(bool showAllergens, bool showTolerance) => RunSafelyAsync(async () =>
    {
        var (allergensBefore, toleranceBefore) = (ShowAllergens, ShowTolerance);
        (ShowAllergens, ShowTolerance) = (showAllergens, showTolerance);
        try
        {
            await Task.Run(() => editor.SetOptionalFieldsAsync(showAllergens, showTolerance, CancellationToken.None));
        }
        catch
        {
            (ShowAllergens, ShowTolerance) = (allergensBefore, toleranceBefore);
            throw;
        }
    });
}
