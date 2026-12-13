using Tinapayan.Shared.Presentation.Screens;
using TinapayanSMS.ApplicationCore.Interfaces;
using TinapayanSMS.ApplicationCore.Rules;
using TinapayanSMS.Domain.Entities;
using TinapayanSMS.Domain.Enums;
using TinapayanSMS.Presentation.Shared;
using ILogger = Serilog.ILogger;

namespace TinapayanSMS.Presentation.Settings;

/// <summary>
/// Settings' Sales tab: the VAT rate and the Senior Citizen and PWD discount a new sales order starts with, which Save
/// saves (an order keeps the rates it was made with, so a change reaches only orders started after it); and how the
/// shop's dates are shown, saved and put in use as it's picked (DateText), for every screen, printout and export.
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
            _dateStyle = saved.DateStyle;
            DateText.Style = saved.DateStyle;
            RaisePropertyChanged(nameof(DateStyle));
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

    /// <summary>What the Date Format picker offers, each shown with December 8, 2026 in it.</summary>
    public IReadOnlyList<KeyValuePair<DateStyle, string>> DateStyleChoices { get; } =
        [.. DateStyles.All.Select(style => KeyValuePair.Create(style, DateStyles.LabelOf(style)))];

    private DateStyle _dateStyle = DateStyle.MonthDayYear;

    /// <summary>How the shop's dates are shown.</summary>
    public DateStyle DateStyle => _dateStyle;

    /// <summary>
    /// A style picked: saved for the whole shop and put in use here at once. Another PC takes it the next time it starts,
    /// or opens Sales Orders. One that couldn't be saved leaves the style as it was.
    /// </summary>
    public Task PickDateStyleAsync(DateStyle style) => style == _dateStyle
        ? Task.CompletedTask
        : RunSafelyAsync(async () =>
        {
            await _settings.SetDateStyleAsync(style, CancellationToken.None);
            _dateStyle = style;
            DateText.Style = style;
            RaisePropertyChanged(nameof(DateStyle));
            SuccessMessage = $"Dates now show as {DateText.Of(new DateOnly(2026, 12, 8))}. The other PCs follow the next time they open Sales Orders or start TinapayanSMS.";
        });

    public ScreenCommand LoadCommand { get; }

    public ScreenCommand SaveCommand { get; }
}
