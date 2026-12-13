using System.Globalization;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Server.Errors;
using TinapayanMMS.UseCases.Accounts;
using TinapayanMMS.UseCases.Production;
using TinapayanMMS.UseCases.Wire;

namespace TinapayanMMS.Server.Sessions;

/// <summary>
/// A connected app's request (docs/adr/0038): the key in its X-Api-Key header, looked up by its hash, whose user then makes
/// the request. Only the endpoints under /api/v1/production ask for this scheme, and they ask for no other: a key opens
/// nothing else, and a person's session doesn't open them.
/// </summary>
internal sealed class AppKeyAuthentication(
    IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder, IAppKeyRepository keys, TimeProvider clock)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "AppKey";

    public const string HeaderName = "X-Api-Key";

    /// <summary>How long a key's last-used time may lag before a request moves it on.</summary>
    private static readonly TimeSpan TouchEvery = TimeSpan.FromMinutes(1);

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var given = Request.Headers[HeaderName].ToString();
        if (given.Length == 0)
        {
            return AuthenticateResult.NoResult();
        }

        if (await keys.FindAsync(SessionTokens.HashOf(given), Context.RequestAborted) is not { } key)
        {
            return AuthenticateResult.Fail("No such key.");
        }

        var now = clock.GetLocalNow().DateTime;
        if (key.LastUsedAt is not { } last || now - last > TouchEvery)
        {
            await keys.TouchAsync(key.Id, now, Context.RequestAborted);
        }

        Context.Items[HttpCurrentUser.ItemKey] = new HttpCurrentUser.Signed(key.User!, 0);
        Context.Items[HttpCurrentApp.ItemKey] = key;
        var identity = new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, key.UserId.ToString(CultureInfo.InvariantCulture))], SchemeName);
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName));
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties) =>
        ApiErrors.WriteAsync(Context, StatusCodes.Status401Unauthorized, new ApiError(
            "MMS Server doesn't know this key. Make one in TinapayanMMS's Settings → Server, under Connected Apps, and type it in again.", ApiErrorKind.NotSignedIn));
}

/// <summary>The request's key, as AppKeyAuthentication found it.</summary>
internal sealed class HttpCurrentApp(IHttpContextAccessor accessor) : ICurrentApp
{
    public const string ItemKey = "TinapayanMMS.AppKey";

    public AppKey Key => accessor.HttpContext?.Items[ItemKey] as AppKey ?? throw new NotSignedInException();
}
