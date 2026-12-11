using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.UseCases.Accounts;

namespace TinapayanMMS.Server.Sessions;

/// <summary>The request's user, as SessionAuthentication found them (docs/adr/0004).</summary>
internal sealed class HttpCurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    public const string ItemKey = "TinapayanMMS.SignedIn";

    public User User => Current?.User ?? throw new NotSignedInException();

    public long SessionId => Current?.SessionId ?? 0;

    private Signed? Current => accessor.HttpContext?.Items[ItemKey] as Signed;

    internal sealed record Signed(User User, long SessionId);
}
