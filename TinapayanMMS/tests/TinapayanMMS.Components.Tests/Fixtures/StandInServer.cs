using System.Reflection;

namespace TinapayanMMS.Components.Tests.Fixtures;

/// <summary>A use case answered without a server: each list it's asked for is the one of its kind it was given, or empty.</summary>
public class StandInServer : DispatchProxy
{
    private object[] _lists = [];

    /// <param name="lists">What it has, an array a kind.</param>
    public static T Of<T>(params object[] lists)
        where T : class
    {
        var server = Create<T, StandInServer>();
        ((StandInServer)(object)server)._lists = lists;
        return server;
    }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
        targetMethod?.ReturnType is { IsGenericType: true } task && task.GenericTypeArguments[0] is { IsGenericType: true } list
        && list.GetGenericTypeDefinition() == typeof(IReadOnlyList<>)
            ? typeof(Task).GetMethod(nameof(Task.FromResult))!.MakeGenericMethod(list)
                .Invoke(null, [_lists.FirstOrDefault(list.IsInstanceOfType) ?? Array.CreateInstance(list.GenericTypeArguments[0], 0)])
            : throw new NotSupportedException($"{targetMethod?.Name} isn't a list.");
}
