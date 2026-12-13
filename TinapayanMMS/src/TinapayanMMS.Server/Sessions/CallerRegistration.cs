using Microsoft.AspNetCore.Authentication;
using TinapayanMMS.UseCases.Accounts;
using TinapayanMMS.UseCases.Production;

namespace TinapayanMMS.Server.Sessions;

/// <summary>Registers who a request can come from: a person signed in (docs/adr/0004), or another app with its key (docs/adr/0038).</summary>
internal static class CallerRegistration
{
    public static IServiceCollection AddCallers(this IServiceCollection services)
    {
        services.AddScoped<ICurrentUser, HttpCurrentUser>();
        services.AddScoped<ICurrentApp, HttpCurrentApp>();

        // A session unless an endpoint says otherwise, as production's do.
        services.AddAuthentication(SessionAuthentication.SchemeName)
            .AddScheme<AuthenticationSchemeOptions, SessionAuthentication>(SessionAuthentication.SchemeName, null)
            .AddScheme<AuthenticationSchemeOptions, AppKeyAuthentication>(AppKeyAuthentication.SchemeName, null);
        services.AddAuthorization();
        return services;
    }
}
