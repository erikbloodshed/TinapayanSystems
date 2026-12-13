using Tinapayan.Shared.Presentation.Screens;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.UseCases.Accounts;
using TinapayanMMS.UseCases.Settings;
using ILogger = Serilog.ILogger;

namespace TinapayanMMS.Presentation.Settings;

/// <summary>What a key can open, as the tab offers it: the app it's for, what it opens, and where in that app it goes.</summary>
public sealed record AppKeyUseChoice(AppKeyUse Use, string Label, string App, string Where)
{
    public static IReadOnlyList<AppKeyUseChoice> All { get; } =
    [
        new(AppKeyUse.Prices, "The price list, to read", "TinapayanRMS", "TinapayanRMS's Settings → MMS Server"),
        new(AppKeyUse.Production, "Production's requisitions", "TinapayanBMS", "TinapayanBMS's Settings → MMS Server"),
    ];

    public static AppKeyUseChoice Of(AppKeyUse use) => All.First(c => c.Use == use);
}

/// <summary>
/// Settings → Server's Connected Apps (docs/adr/0038): the keys the shop's other apps ask MMS for things with, making one,
/// which shows once, and removing one.
/// </summary>
public sealed class ConnectedAppsState : ScreenState
{
    private readonly IAppKeys _keys;
    private readonly IUserEditor _users;
    private readonly IDepartmentEditor _departments;

    public ConnectedAppsState(IAppKeys keys, IUserEditor users, IDepartmentEditor departments, ILogger logger)
        : base(logger)
    {
        _keys = keys;
        _users = users;
        _departments = departments;
        LoadCommand = new ScreenCommand(() => LoadSafelyAsync(LoadAsync));
        CreateCommand = new ScreenCommand(() => RunSafelyAsync(CreateAsync), () => (!AsksForProduction || (User is not null && Department is not null)) && !string.IsNullOrWhiteSpace(Name));
    }

    public ScreenCommand LoadCommand { get; }

    /// <summary>Makes a key for the app named, and shows it.</summary>
    public ScreenCommand CreateCommand { get; }

    private IReadOnlyList<AppKeyDetail> _list = [];

    public IReadOnlyList<AppKeyDetail> Keys { get => _list; private set => RaiseAndSetIfChanged(ref _list, value); }

    private IReadOnlyList<UserDetail> _userChoices = [];

    /// <summary>Who its requisitions can be raised by: the active users but the administrators.</summary>
    public IReadOnlyList<UserDetail> Users { get => _userChoices; private set => RaiseAndSetIfChanged(ref _userChoices, value); }

    private IReadOnlyList<DepartmentDetail> _departmentChoices = [];

    public IReadOnlyList<DepartmentDetail> Departments { get => _departmentChoices; private set => RaiseAndSetIfChanged(ref _departmentChoices, value); }

    private AppKeyUseChoice _opens = AppKeyUseChoice.All[0];

    /// <summary>What the key to make opens; another's picked names its app too, while the name is still the last one's.</summary>
    public AppKeyUseChoice Opens
    {
        get => _opens;
        set
        {
            var named = Name == _opens.App;
            if (value is not null && RaiseAndSetIfChanged(ref _opens, value))
            {
                RaisePropertyChanged(nameof(AsksForProduction));
                if (named)
                {
                    Name = value.App;
                }

                CreateCommand.Refresh();
            }
        }
    }

    /// <summary>Whether it files things, which a user raises for a department.</summary>
    public bool AsksForProduction => Opens.Use == AppKeyUse.Production;

    private string _name = AppKeyUseChoice.All[0].App;

    public string Name
    {
        get => _name;
        set
        {
            RaiseAndSetIfChanged(ref _name, value ?? string.Empty);
            CreateCommand.Refresh();
        }
    }

    private UserDetail? _user;

    public UserDetail? User
    {
        get => _user;
        set
        {
            RaiseAndSetIfChanged(ref _user, value);
            CreateCommand.Refresh();
        }
    }

    private DepartmentDetail? _department;

    public DepartmentDetail? Department
    {
        get => _department;
        set
        {
            RaiseAndSetIfChanged(ref _department, value);
            CreateCommand.Refresh();
        }
    }

    private string? _made;

    /// <summary>The key just made, until the tab closes or another is made: the server can't tell it again.</summary>
    public string? Made { get => _made; private set => RaiseAndSetIfChanged(ref _made, value); }

    /// <summary>Where the key just made is to be pasted.</summary>
    public string MadeFor { get; private set; } = string.Empty;

    /// <summary>Forgets the key just made, as the tab closes.</summary>
    public void ForgetMade() => Made = null;

    public Task RemoveAsync(AppKeyDetail key) => RunSafelyAsync(async () =>
    {
        await _keys.RemoveAsync(key.Id, CancellationToken.None);
        Keys = await _keys.ListAsync(CancellationToken.None);
        SuccessMessage = $"{key.Name}'s key is removed. It can't ask MMS for anything until it has another.";
    });

    private async Task LoadAsync()
    {
        Keys = await _keys.ListAsync(CancellationToken.None);
        Users = [.. (await _users.ListAsync(CancellationToken.None)).Where(u => u is { IsActive: true, IsAdministrator: false })];
        Departments = [.. (await _departments.GetAllAsync(CancellationToken.None)).Where(d => d.IsActive)];
        User = Users.FirstOrDefault(u => u.Id == User?.Id);
        Department = Departments.FirstOrDefault(d => d.Id == Department?.Id) ?? (Departments.Count == 1 ? Departments[0] : null);
    }

    private async Task CreateAsync()
    {
        Made = null;
        var key = await _keys.CreateAsync(new AppKeyRequest(Name, AsksForProduction ? User!.Id : null, AsksForProduction ? Department!.Id : null, Opens.Use), CancellationToken.None);
        Keys = await _keys.ListAsync(CancellationToken.None);
        MadeFor = Opens.Where;
        Made = key;
    }
}
