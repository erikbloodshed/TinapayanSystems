using TinapayanMMS.Server.Endpoints;

namespace TinapayanMMS.Server;

/// <summary>
/// MMS Server's host (docs/adr/0002): the services and endpoints, built the same way by Program and by the tests'
/// in-memory server (Server.Tests). Run as a Windows service once installed, as a console app in development.
/// </summary>
public static class ServerHost
{
    public static WebApplication Build(string[] args, Action<WebApplicationBuilder>? configure = null)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            Args = args,
            ContentRootPath = AppContext.BaseDirectory,
        });
        builder.Configuration.AddJsonFile("server.json", optional: true);
        builder.Host.UseWindowsService(options => options.ServiceName = "TinapayanMMSServer");
        configure?.Invoke(builder);

        var app = builder.Build();
        app.MapStatus();
        return app;
    }
}
