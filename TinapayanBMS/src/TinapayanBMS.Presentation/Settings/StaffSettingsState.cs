using Tinapayan.Shared.Presentation.Screens;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Domain.Enums;
using ILogger = Serilog.ILogger;

namespace TinapayanBMS.Presentation.Settings;

/// <summary>A member of staff as Settings → Staff lists them: their name, roles and Active, as ticked, and as saved.</summary>
public sealed class StaffRow(StaffMember member) : ObservableState
{
    public StaffMember Saved { get; } = member;

    public int Id => Saved.Id;

    private string _name = member.Name;

    public string Name
    {
        get => _name;
        set
        {
            if (RaiseAndSetIfChanged(ref _name, value ?? string.Empty))
            {
                RaisePropertyChanged(nameof(IsChanged));
            }
        }
    }

    private StaffRoles _roles = member.Roles;

    public StaffRoles Roles
    {
        get => _roles;
        private set
        {
            if (RaiseAndSetIfChanged(ref _roles, value))
            {
                RaisePropertyChanged(nameof(IsChanged));
            }
        }
    }

    private bool _isActive = member.IsActive;

    public bool IsActive
    {
        get => _isActive;
        set
        {
            if (RaiseAndSetIfChanged(ref _isActive, value))
            {
                RaisePropertyChanged(nameof(IsChanged));
            }
        }
    }

    public bool Holds(StaffRoles role) => (Roles & role) != 0;

    /// <summary>A role's box ticked or cleared.</summary>
    public void SetRole(StaffRoles role, bool on) => Roles = on ? Roles | role : Roles & ~role;

    public bool IsChanged => !string.Equals(Name.Trim(), Saved.Name, StringComparison.Ordinal) || Roles != Saved.Roles || IsActive != Saved.IsActive;
}

/// <summary>
/// Settings' Staff tab: the people who sign for SOP-PRD-001's steps, each with their roles (section 2). An appointed
/// alternate is given the role they cover. Kept in the database, for every PC. A member of staff is saved on their own row;
/// what they signed keeps their name, so one who leaves is made inactive, or deleted.
/// </summary>
public sealed class StaffSettingsState : ScreenState
{
    private readonly IStaffRepository _staff;

    public StaffSettingsState(IStaffRepository staff, ILogger logger)
        : base(logger)
    {
        _staff = staff;
        LoadCommand = new ScreenCommand(() => LoadSafelyAsync(LoadAsync));
        AddCommand = new ScreenCommand(() => RunSafelyAsync(AddAsync), () => NewName.Trim().Length > 0);
        _newRole = StaffRules.RoleNames[0].Role;
    }

    /// <summary>The roles, as the table's columns head them.</summary>
    public static IReadOnlyList<(StaffRoles Role, string Name)> Roles => StaffRules.RoleNames;

    private IReadOnlyList<StaffRow> _rows = [];

    public IReadOnlyList<StaffRow> Staff
    {
        get => _rows;
        private set => RaiseAndSetIfChanged(ref _rows, value);
    }

    private string _newName = string.Empty;

    public string NewName
    {
        get => _newName;
        set
        {
            if (RaiseAndSetIfChanged(ref _newName, value ?? string.Empty))
            {
                AddCommand.Refresh();
            }
        }
    }

    private StaffRoles _newRole;

    /// <summary>The new member of staff's first role; more are ticked on their row.</summary>
    public StaffRoles NewRole
    {
        get => _newRole;
        set => RaiseAndSetIfChanged(ref _newRole, value);
    }

    public ScreenCommand LoadCommand { get; }

    public ScreenCommand AddCommand { get; }

    public Task SaveAsync(StaffRow row) => RunSafelyAsync(async () =>
    {
        await _staff.SaveAsync(new StaffMember { Id = row.Id, Name = row.Name, Roles = row.Roles, IsActive = row.IsActive, Version = row.Saved.Version }, CancellationToken.None);
        await LoadAsync();
        SuccessMessage = $"{row.Name.Trim()} was saved.";
    });

    public Task DeleteAsync(StaffRow row) => RunWithConfirmationAsync(
        $"Delete {row.Saved.Name}? What they signed keeps their name.",
        async () =>
        {
            await _staff.DeleteAsync(row.Id, CancellationToken.None);
            await LoadAsync();
        });

    private async Task LoadAsync() =>
        Staff = [.. (await _staff.GetAllAsync(CancellationToken.None)).Select(s => new StaffRow(s))];

    private async Task AddAsync()
    {
        var name = NewName.Trim();
        await _staff.SaveAsync(new StaffMember { Name = name, Roles = NewRole }, CancellationToken.None);
        NewName = string.Empty;
        await LoadAsync();
        SuccessMessage = $"{name} was added as {StaffRules.NameOf(NewRole)}. Tick their other roles on their row.";
    }
}
