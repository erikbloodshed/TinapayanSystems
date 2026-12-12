using System.Reflection;
using System.Runtime.CompilerServices;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Postgres;
using TinapayanMMS.Presentation.Shared;

namespace TinapayanMMS.Components.Tests.Architecture;

/// <summary>
/// What the architecture tests read: the repository's folder, the app's own assemblies by layer, and the types written by
/// hand in them (docs/adr/0010-layers-use-cases-and-drafts.md).
/// </summary>
internal static class Codebase
{
    public static readonly Assembly SharedCore = typeof(IUnitOfWork).Assembly;
    public static readonly Assembly SharedPostgres = typeof(PostgresTools).Assembly;
    public static readonly Assembly Domain = System.Reflection.Assembly.Load("TinapayanMMS.Domain");
    public static readonly Assembly ApplicationCore = System.Reflection.Assembly.Load("TinapayanMMS.ApplicationCore");
    public static readonly Assembly Infrastructure = System.Reflection.Assembly.Load("TinapayanMMS.Infrastructure");
    public static readonly Assembly UseCases = System.Reflection.Assembly.Load("TinapayanMMS.UseCases");
    public static readonly Assembly Client = System.Reflection.Assembly.Load("TinapayanMMS.Client");
    public static readonly Assembly Presentation = typeof(ScreenState).Assembly;
    public static readonly Assembly Components = typeof(ServiceRegistration).Assembly;
    public static readonly Assembly SetupCore = System.Reflection.Assembly.Load("TinapayanMMS.Setup.Core");

    /// <summary>The layers below the screens, which hold no double and round with a named mode (docs/adr/0013).</summary>
    public static readonly Assembly[] BelowTheScreens = [Domain, ApplicationCore, Infrastructure, UseCases, Client, Presentation];

    /// <summary>The folder holding TinapayanMMS.slnx.</summary>
    public static string RepositoryRoot()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "TinapayanMMS.slnx")))
        {
            folder = folder.Parent;
        }

        return folder?.FullName ?? throw new InvalidOperationException("The tests aren't running under the repository's folder.");
    }

    /// <summary>The types of <paramref name="assembly"/> someone wrote: not a closure, an iterator or a Razor builder's.</summary>
    public static IEnumerable<Type> WrittenTypes(Assembly assembly) =>
        assembly.GetTypes().Where(type => !IsGenerated(type));

    private static bool IsGenerated(Type type) =>
        type.IsDefined(typeof(CompilerGeneratedAttribute), inherit: false)
        || type.Name.Contains('<', StringComparison.Ordinal)
        || (type.DeclaringType is { } outer && IsGenerated(outer));

    /// <summary>A type and every type it's built from: <c>IDbContextFactory&lt;TinapayanMMSDbContext&gt;</c> is both.</summary>
    public static IEnumerable<Type> Unwrapped(Type type)
    {
        yield return type;
        if (type.HasElementType)
        {
            foreach (var inner in Unwrapped(type.GetElementType()!))
            {
                yield return inner;
            }
        }

        if (type.IsGenericType)
        {
            foreach (var inner in type.GetGenericArguments().SelectMany(Unwrapped))
            {
                yield return inner;
            }
        }
    }
}
