using Microsoft.Extensions.DependencyInjection;
using TinapayanMMS.UseCases.Accounts;

namespace TinapayanMMS.UseCases;

/// <summary>
/// The use cases' implementations, which run on MMS Server alone (docs/adr/0010): registered by the server and by the
/// tests that run them in process, over the repositories Infrastructure registers. The app registers TinapayanMMS.Client's
/// classes behind the same interfaces instead.
/// </summary>
public static class UseCaseRegistration
{
    public static IServiceCollection AddTinapayanMMSUseCases(this IServiceCollection services)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<ISignIn, SignIn>();
        services.AddScoped<IMyAccount, MyAccount>();
        services.AddScoped<IUserEditor, UserEditor>();
        services.AddScoped<IServerSettings, ServerSettings>();
        return services;
    }
}
