using TinapayanSMS.ApplicationCore.Interfaces;
using TinapayanSMS.Domain.Entities;
using TinapayanSMS.Presentation.Shared;
using ILogger = Serilog.ILogger;

namespace TinapayanSMS.Presentation.Settings;

/// <summary>
/// Settings' Sales tab: the VAT rate and the Senior Citizen and PWD discount a new sales order starts with. An order keeps
/// the rates it was made with, so a change reaches only orders started after it.
/// </summary>
public sealed class SalesSettingsState : ScreenState
{
    private readonly ISalesSettingsRepository _settings;

    public SalesSettingsState(ISalesSettingsRepository settings, ILogger logger)
        : base(logger)
    {
        _settings = settings;
        LoadCommand = new ScreenCommand(() => LoadSafelyAsync(async () =>
        {
            var saved = await _settings.GetAsync(CancellationToken.None);
            VatPercent = saved.VatPercent;
            ScPwdDiscountPercent = saved.ScPwdDiscountPercent;
        }));
        SaveCommand = new ScreenCommand(() => RunSafelyAsync(async () =>
        {
            await _settings.SetAsync(new SalesSettings { VatPercent = VatPercent, ScPwdDiscountPercent = ScPwdDiscountPercent }, CancellationToken.None);
            SuccessMessage = "Saved. New sales orders start with these rates; orders already made keep theirs.";
        }));
    }

    private decimal _vatPercent = SalesSettings.DefaultVatPercent;

    public decimal VatPercent
    {
        get => _vatPercent;
        set => RaiseAndSetIfChanged(ref _vatPercent, value);
    }

    private decimal _scPwdDiscountPercent = SalesSettings.DefaultScPwdDiscountPercent;

    public decimal ScPwdDiscountPercent
    {
        get => _scPwdDiscountPercent;
        set => RaiseAndSetIfChanged(ref _scPwdDiscountPercent, value);
    }

    public ScreenCommand LoadCommand { get; }

    public ScreenCommand SaveCommand { get; }
}
