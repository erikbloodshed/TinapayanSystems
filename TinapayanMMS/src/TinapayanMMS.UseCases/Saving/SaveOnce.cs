using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.Domain.Entities;

namespace TinapayanMMS.UseCases.Saving;

/// <summary>What became of what a save made, asked when it's sent again: gone, still as the save left it, or moved on since.</summary>
internal enum Standing
{
    Gone,
    AsLeft,
    MovedOn,
}

/// <summary>What a save sent again is refused with: when what's sent isn't what was saved, and when what was saved has moved on.</summary>
internal sealed record SentAgainTexts(string ChangedSince, string MovedOn);

/// <summary>
/// A new record's save, made once however often it's sent (docs/adr/0054). The network can fail after MMS Server has saved and
/// before the app hears of it: the user saves again, and a second record would take the stock out twice. The form gives a
/// new record a key and sends it with each try; the key is kept in the save's own transaction, so one stands exactly when
/// the other does. The writes take turns (IUnitOfWork), so a try sent while the first is still running waits for it.
/// </summary>
internal sealed class SaveOnce(IUnitOfWork unitOfWork, ISaveKeyRepository keys)
{
    public const string ChangedSinceText = "Already saved, without your last changes. Open it from the list.";
    public const string MovedOnText = "Already saved, and changed since. Open it from the list.";

    /// <summary>Runs <paramref name="save"/> in one transaction, or tells the id it made when it was sent before.</summary>
    /// <param name="key">The new record's; null for a saved one, which its saved version guards (SavedVersionRules).</param>
    /// <param name="left">
    /// The status the step leaves the record at, which says the step too: a Save, and then a Transfer of the same, aren't one save
    /// sent twice. A record at another status now (posted, reopened) has moved on, so it isn't told as the step's.
    /// </param>
    /// <param name="statusOf">The status of the record of that id now; null for one deleted since, which is saved anew.</param>
    public async Task<int> RunAsync<TRequest, TStatus>(
        Guid? key, TStatus left, TRequest request, JsonTypeInfo<TRequest> type, Func<int, Task<TStatus?>> statusOf, Func<Task<int>> save,
        CancellationToken cancellationToken)
        where TStatus : struct, Enum =>
        IdOf(await RunAsync(
            key, left.ToString(), request, type,
            async made => await statusOf(IdOf(made)) is not { } now ? Standing.Gone
                : EqualityComparer<TStatus>.Default.Equals(now, left) ? Standing.AsLeft : Standing.MovedOn,
            async () => (await save()).ToString(CultureInfo.InvariantCulture), new(ChangedSinceText, MovedOnText), cancellationToken));

    /// <summary>For a save that answers something else than one id, as text, and is refused in words of its own.</summary>
    /// <param name="standingOf">What became of what it made, by its answer: gone, it's saved anew.</param>
    /// <inheritdoc cref="RunAsync{TRequest, TStatus}(Guid?, TStatus, TRequest, JsonTypeInfo{TRequest}, Func{int, Task{TStatus?}}, Func{Task{int}}, CancellationToken)"/>
    public Task<string> RunAsync<TRequest>(
        Guid? key, string step, TRequest request, JsonTypeInfo<TRequest> type, Func<string, Task<Standing>> standingOf, Func<Task<string>> save, SentAgainTexts texts,
        CancellationToken cancellationToken) =>
        unitOfWork.RunAsync(
            async () =>
            {
                if (await FirstAnswerAsync(key, step, request, type, standingOf, texts, cancellationToken) is { } first)
                {
                    return first;
                }

                var result = await save();
                if (key is { } sent)
                {
                    await keys.KeepAsync(new SaveKey { Key = sent, Contents = ContentsOf(step, request, type), Result = result }, cancellationToken);
                }

                return result;
            },
            cancellationToken);

    /// <summary>
    /// What it was told when it was sent before; null when it wasn't. For a save that checks what it's given against the
    /// records before it runs: a repeat is told first, as the records may have changed since it was done.
    /// </summary>
    public async Task<string?> FirstAnswerAsync<TRequest>(
        Guid? key, string step, TRequest request, JsonTypeInfo<TRequest> type, Func<string, Task<Standing>> standingOf, SentAgainTexts texts,
        CancellationToken cancellationToken)
    {
        if (key is not { } sent || await keys.FindAsync(sent, cancellationToken) is not { } first)
        {
            return null;
        }

        var standing = await standingOf(first.Result);
        if (standing == Standing.Gone)
        {
            return null;
        }

        return !first.Contents.AsSpan().SequenceEqual(ContentsOf(step, request, type)) ? throw new SavedSinceException(texts.ChangedSince)
            : standing == Standing.MovedOn ? throw new SavedSinceException(texts.MovedOn)
            : first.Result;
    }

    private static byte[] ContentsOf<TRequest>(string step, TRequest request, JsonTypeInfo<TRequest> type) =>
        SHA256.HashData([.. Encoding.UTF8.GetBytes(step), 0, .. JsonSerializer.SerializeToUtf8Bytes(request, type)]);

    private static int IdOf(string result) => int.Parse(result, CultureInfo.InvariantCulture);
}
