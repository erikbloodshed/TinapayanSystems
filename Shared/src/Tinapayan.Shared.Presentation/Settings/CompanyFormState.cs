using System.Reactive;
using Tinapayan.Shared.Core.Rules;
using Tinapayan.Shared.Presentation.Screens;
using ILogger = Serilog.ILogger;

namespace Tinapayan.Shared.Presentation.Settings;

/// <summary>The company as its Settings page has it: what the window's title and each printout call it, and its logo.</summary>
public sealed record CompanyDetails(string? Name, string? Address, byte[]? Logo, string? LogoContentType);

/// <summary>
/// Settings' Company page (docs/adr/0022-the-company-has-a-page-of-its-own.md): the company's name, address and logo. The app
/// says where they're kept, what a logo may be, and the name there is until one is saved.
/// </summary>
public abstract class CompanyFormState : SettingsFormState
{
    /// <summary>What the last Save kept, tidied: what the fields show then.</summary>
    private CompanyDetails? _kept;

    /// <summary>Whether the name shown is the default one, none being saved: Save can keep it as it is.</summary>
    private bool _nameIsDefault;

    private string? _editingName;
    private string? _editingAddress;
    private (byte[] Picture, string ContentType)? _editingLogo;

    protected CompanyFormState(ILogger logger)
        : base(logger)
    {
        ChooseLogoCommand = new ScreenCommand(() => RunSafelyAsync(async () =>
        {
            if (await ChooseLogoFile.Handle(Unit.Default) is not { } path)
            {
                return;
            }

            EnsureLogoSize(new FileInfo(path).Length);
            var picture = await File.ReadAllBytesAsync(path);
            EditingLogo = (picture, LogoContentTypeOf(picture));
        }));
        RemoveLogoCommand = ScreenCommand.Of(() => EditingLogo = null, () => EditingLogo is not null);
    }

    public string? EditingName
    {
        get => _editingName;
        set => RaiseAndSetIfChanged(ref _editingName, value);
    }

    public string? EditingAddress
    {
        get => _editingAddress;
        set => RaiseAndSetIfChanged(ref _editingAddress, value);
    }

    /// <summary>The logo picked, with its media type; null for none.</summary>
    public (byte[] Picture, string ContentType)? EditingLogo
    {
        get => _editingLogo;
        private set
        {
            if (RaiseAndSetIfChanged(ref _editingLogo, value))
            {
                RaisePropertyChanged(nameof(LogoSource));
            }
        }
    }

    /// <summary>The logo picked as a picture's address the page can show; null for none.</summary>
    public string? LogoSource => EditingLogo is { } logo ? $"data:{logo.ContentType};base64,{Convert.ToBase64String(logo.Picture)}" : null;

    /// <summary>Choose…: a PNG or JPEG picture, through <see cref="ChooseLogoFile"/>, shown until Save keeps it.</summary>
    public ScreenCommand ChooseLogoCommand { get; }

    /// <summary>Remove: no logo, once saved.</summary>
    public ScreenCommand RemoveLogoCommand { get; }

    /// <summary>Answered with the picture file chosen, or null when cancelled.</summary>
    public Interaction<Unit, string?> ChooseLogoFile { get; } = new();

    /// <summary>The name the company has until one is saved.</summary>
    protected abstract string DefaultName { get; }

    protected override object Fields => (EditingName ?? string.Empty, EditingAddress ?? string.Empty, EditingLogo);

    protected override bool CanSave => _nameIsDefault || base.CanSave;

    /// <summary>The company as it's saved, its name null while none is.</summary>
    protected abstract Task<CompanyDetails> GetAsync();

    /// <summary>Saves the company, puts it in use in this window, and returns it as it's kept.</summary>
    protected abstract Task<CompanyDetails> KeepAsync(CompanyDetails company);

    /// <summary>Refuses a picture too large for a logo, before it's read.</summary>
    protected abstract void EnsureLogoSize(long bytes);

    /// <summary>A picture's media type, read from its bytes; refuses one that can't be a logo.</summary>
    protected abstract string LogoContentTypeOf(byte[] picture);

    protected override async Task ReadAsync()
    {
        // Not until it's read: nothing can be saved where the reading fails.
        _nameIsDefault = false;
        var company = await GetAsync();
        Show(company);
        _nameIsDefault = company.Name is null;
    }

    protected override async Task WriteAsync()
    {
        var company = new CompanyDetails(EditingName, EditingAddress, EditingLogo?.Picture, EditingLogo?.ContentType);
        if (string.IsNullOrWhiteSpace(company.Name))
        {
            throw new BusinessRuleException("Type the company name.");
        }

        _kept = await KeepAsync(company);
        _nameIsDefault = false;
        SuccessMessage = "Company saved.";
    }

    protected override void ShowAsKept() => Show(_kept!);

    private void Show(CompanyDetails company)
    {
        EditingName = company.Name ?? DefaultName;
        EditingAddress = company.Address;
        EditingLogo = company.Logo is { } logo ? (logo, company.LogoContentType!) : null;
    }
}
