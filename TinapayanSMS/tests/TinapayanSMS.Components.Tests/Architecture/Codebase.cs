using System.Reflection;
using System.Runtime.CompilerServices;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanSMS.Domain.Entities;
using TinapayanSMS.Infrastructure;

namespace TinapayanSMS.Components.Tests.Architecture;

/// <summary>
/// What the architecture tests read: the repository's folder, the app's own assemblies by layer, and the types written by
/// hand in them (PLAN.md, "Solution structure"). As TinapayanRMS's, without its UseCases and Pricing layers.
/// </summary>
internal static class Codebase
{
    public static readonly Assembly Domain = typeof(SalesOrder).Assembly;
    public static readonly Assembly ApplicationCore = typeof(ApplicationCore.Rules.SalesOrderRules).Assembly;
    public static readonly Assembly Infrastructure = typeof(TinapayanSMSDbContext).Assembly;
    public static readonly Assembly Presentation = typeof(Presentation.App.MainWindowState).Assembly;

    /// <summary>What the screens' states are built on, which the apps share: held to what the app's own are.</summary>
    public static readonly Assembly SharedPresentation = typeof(ScreenState).Assembly;

    public static readonly Assembly Components = typeof(ServiceRegistration).Assembly;

    /// <summary>The components the apps share: held to what the app's own are.</summary>
    public static readonly Assembly SharedComponents = typeof(Tinapayan.Shared.Components.App.SharedComponents).Assembly;

    /// <summary>The folder holding TinapayanSMS.slnx.</summary>
    public static string RepositoryRoot()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "TinapayanSMS.slnx")))
        {
            folder = folder.Parent;
        }

        return folder?.FullName ?? throw new InvalidOperationException("The tests are not running under the repository's folder.");
    }

    /// <summary>The types of <paramref name="assembly"/> someone wrote: not a closure, an iterator or a Razor builder's.</summary>
    public static IEnumerable<Type> WrittenTypes(Assembly assembly) =>
        assembly.GetTypes().Where(type => !IsGenerated(type));

    private static bool IsGenerated(Type type) =>
        type.IsDefined(typeof(CompilerGeneratedAttribute), inherit: false)
        || type.Name.Contains('<', StringComparison.Ordinal)
        || (type.DeclaringType is { } outer && IsGenerated(outer));

    /// <summary>A type and every type it's built from: <c>IDbContextFactory&lt;TinapayanSMSDbContext&gt;</c> is both.</summary>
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
