namespace TinapayanMMS.Setup.Core;

/// <summary>
/// The packages the setup's chain holds, by their ids in installer/Bundle (Bundle.wxs, Prerequisites.wxs), in the order
/// they're installed, with the names setup shows.
/// </summary>
public static class SetupPackages
{
    public const string WebView2 = "WebView2";
    public const string DotNetRuntime = "DotNetRuntime";
    public const string AspNetCoreRuntime = "AspNetCoreRuntime";
    public const string PostgreSql = "PostgreSql";
    public const string TinapayanMMS = "TinapayanMMS";

    /// <summary>The MSI's feature that holds MMS Server (installer/Package.wxs).</summary>
    public const string ServerFeature = "Server";

    /// <summary>The MSI's action that sets MMS Server up (Setup-Server.ps1).</summary>
    public const string SetupServerAction = "SetupServer";

    public static string NameOf(string packageId) => packageId switch
    {
        WebView2 => "Microsoft Edge WebView2 Runtime",
        DotNetRuntime => ".NET Runtime 11",
        AspNetCoreRuntime => "ASP.NET Core Runtime 11",
        PostgreSql => "PostgreSQL 19 and pgAdmin",
        TinapayanMMS => "TinapayanMMS",
        _ => packageId,
    };
}
