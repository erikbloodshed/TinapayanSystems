namespace Tinapayan.Shared.Setup;

/// <summary>
/// The prerequisites setup installs where a PC lacks them, by their ids in Shared/installer/prerequisites.json, in the order
/// they're installed, with the names setup shows (the repository's docs/adr/0003).
/// </summary>
public static class SetupPackages
{
    public const string WebView2 = "WebView2";
    public const string DotNetRuntime = "DotNetRuntime";
    public const string AspNetCoreRuntime = "AspNetCoreRuntime";
    public const string PostgreSql = "PostgreSql";

    public static string NameOf(string packageId) => packageId switch
    {
        WebView2 => "Microsoft Edge WebView2 Runtime",
        DotNetRuntime => ".NET Runtime 11",
        AspNetCoreRuntime => "ASP.NET Core Runtime 11",
        PostgreSql => "PostgreSQL 19 and pgAdmin",
        _ => packageId,
    };
}
