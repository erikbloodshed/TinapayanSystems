using System.Reflection;

namespace TinapayanMMS.Components.Tests.Fixtures;

/// <summary>A use case of a server with nothing in it: every list it's asked for is empty, and it does nothing else.</summary>
public class EmptyServer : DispatchProxy
{
    public static T Of<T>()
        where T : class => Create<T, EmptyServer>();

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
        targetMethod?.ReturnType is { IsGenericType: true } task && task.GenericTypeArguments[0] is { IsGenericType: true } list
        && list.GetGenericTypeDefinition() == typeof(IReadOnlyList<>)
            ? typeof(Task).GetMethod(nameof(Task.FromResult))!.MakeGenericMethod(list).Invoke(null, [Array.CreateInstance(list.GenericTypeArguments[0], 0)])
            : throw new NotSupportedException($"{targetMethod?.Name} isn't a list.");
}
