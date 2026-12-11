using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.UseCases.Accounts;
using TinapayanMMS.UseCases.Settings;

namespace TinapayanMMS.Presentation.App;

/// <summary>
/// Who is signed in on this PC, and what they may do (docs/adr/0004): one for the process, so the page loading again keeps
/// it. The screens grey out by it (CanView, CanEdit, CanApprove); the server checks again behind them.
/// </summary>
public sealed class CurrentUserState
{
    private readonly Lock _lock = new();
    private SignedInUser? _user;
    private User _asEntity = new();

    /// <summary>Raised, on whichever thread, when someone signs in or out.</summary>
    public event Action? Changed;

    public SignedInUser? User
    {
        get
        {
            lock (_lock)
            {
                return _user;
            }
        }
    }

    public void Set(SignedInUser? user)
    {
        lock (_lock)
        {
            _user = user;
            _asEntity = user is null
                ? new User()
                : new User
                {
                    Id = user.Id,
                    UserName = user.UserName,
                    FullName = user.FullName,
                    IsAdministrator = user.IsAdministrator,
                    Rights = [.. user.Rights.Select(r => new UserAccessRight { Area = r.Area, CanView = r.CanView, CanEdit = r.CanEdit, CanApprove = r.CanApprove })],
                };
        }

        Changed?.Invoke();
    }

    public bool IsAdministrator => User?.IsAdministrator ?? false;

    /// <summary>
    /// Where the user's new forms start, of <paramref name="locations"/>: their own default location while it's active,
    /// else the shop's default, else the first active location (inFlow's personal default ahead of the system's).
    /// </summary>
    public LocationDetail? StartingLocation(IEnumerable<LocationDetail> locations)
    {
        var active = locations.Where(l => l.IsActive).ToList();
        return active.FirstOrDefault(l => l.Id == User?.DefaultLocationId)
            ?? active.FirstOrDefault(l => l.IsDefault)
            ?? active.FirstOrDefault();
    }

    public bool CanView(AccessArea area) => User is not null && AccessRules.CanView(Entity, area);

    public bool CanEdit(AccessArea area) => User is not null && AccessRules.CanEdit(Entity, area);

    public bool CanApprove(AccessArea area) => User is not null && AccessRules.CanApprove(Entity, area);

    private User Entity
    {
        get
        {
            lock (_lock)
            {
                return _asEntity;
            }
        }
    }
}
