using System.Reflection;
using TinapayanMMS.ApplicationCore.Rules;

namespace TinapayanMMS.Presentation.Tests.Fixtures;

/// <summary>
/// A use case behind a network that can fail once MMS Server has done what was asked (docs/adr/0054): while
/// <see cref="Loses"/>, it's done and the screen hears the server can't be reached. <see cref="Sent"/> is every request.
/// With no server given, nothing is done either.
/// </summary>
public class LosesAnswers<T> : DispatchProxy
    where T : class
{
    internal T? Server { get; set; }

    public bool Loses { get; set; }

    public List<object?> Sent { get; } = [];

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        Sent.Add(args![0]);
        var answer = Server is null ? null : targetMethod!.Invoke(Server, args);
        return Loses
            ? typeof(LosesAnswers<T>).GetMethod(nameof(LoseAsync), BindingFlags.NonPublic | BindingFlags.Static)!
                .MakeGenericMethod(targetMethod!.ReturnType.GetGenericArguments()).Invoke(null, [answer])
            : answer;
    }

    private static async Task<TAnswer> LoseAsync<TAnswer>(Task<TAnswer>? answer)
    {
        if (answer is not null)
        {
            await answer;
        }

        throw new ServerUnreachableException(ServerUnreachableException.TextFor("OFFICE"));
    }
}

public static class LosesAnswers
{
    /// <summary>Puts such a network before <paramref name="server"/>: the use case a screen is given, and the network to fail.</summary>
    public static (T UseCase, LosesAnswers<T> Network) Before<T>(T? server)
        where T : class
    {
        var useCase = DispatchProxy.Create<T, LosesAnswers<T>>();
        var network = (LosesAnswers<T>)(object)useCase;
        network.Server = server;
        return (useCase, network);
    }
}
