using System.Text.Json.Serialization;
using Microsoft.Win32;
using TinapayanMMS.Setup.Core.Transactions;

namespace TinapayanMMS.Setup.Core.Windows;

/// <summary>A registry value as the journal keeps it: its name, its kind, and what it holds.</summary>
public sealed record RegistryValueData(string Name, RegistryValueKind Kind, string? Text = null, long? Number = null, string[]? Lines = null, byte[]? Bytes = null)
{
    public static RegistryValueData Of(string name, string text) => new(name, RegistryValueKind.String, Text: text);

    public static RegistryValueData Of(string name, int number) => new(name, RegistryValueKind.DWord, Number: number);

    [JsonIgnore]
    public object Value => Kind switch
    {
        RegistryValueKind.DWord => (int)(Number ?? 0),
        RegistryValueKind.QWord => Number ?? 0,
        RegistryValueKind.MultiString => Lines ?? [],
        RegistryValueKind.Binary => Bytes ?? [],
        _ => Text ?? "",
    };

    public static RegistryValueData Read(RegistryKey key, string name)
    {
        var kind = key.GetValueKind(name);
        var value = key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        return kind switch
        {
            RegistryValueKind.DWord => new RegistryValueData(name, kind, Number: Convert.ToInt32(value, System.Globalization.CultureInfo.InvariantCulture)),
            RegistryValueKind.QWord => new RegistryValueData(name, kind, Number: Convert.ToInt64(value, System.Globalization.CultureInfo.InvariantCulture)),
            RegistryValueKind.MultiString => new RegistryValueData(name, kind, Lines: (string[]?)value),
            RegistryValueKind.Binary => new RegistryValueData(name, kind, Bytes: (byte[]?)value),
            _ => new RegistryValueData(name, kind, Text: value?.ToString()),
        };
    }
}

/// <summary>Where a key is: HKEY_LOCAL_MACHINE's (64-bit view) for setup, HKEY_CURRENT_USER's in tests.</summary>
public enum RegistryRoot
{
    LocalMachine,
    CurrentUser,
}

/// <summary>Opening a key where setup keeps it: the 64-bit view, whatever setup's own bitness.</summary>
public static class RegistryPlaces
{
    public static RegistryKey Base(RegistryRoot root) =>
        RegistryKey.OpenBaseKey(root == RegistryRoot.LocalMachine ? RegistryHive.LocalMachine : RegistryHive.CurrentUser, RegistryView.Registry64);

    /// <summary>The key's values, or null when there's no key.</summary>
    public static IReadOnlyList<RegistryValueData>? Values(RegistryRoot root, string path)
    {
        using var baseKey = Base(root);
        using var key = baseKey.OpenSubKey(path);
        return key?.GetValueNames().Select(name => RegistryValueData.Read(key, name)).ToList();
    }
}

/// <summary>
/// A key put back as it was: the values it had, each with its kind, and no others; a key that wasn't there taken away.
/// </summary>
public sealed record RestoreRegistryKeyUndo(RegistryRoot Root, string Path, IReadOnlyList<RegistryValueData>? Values) : UndoAction
{
    public override string Describe() => Values is null ? $"Took away the registry key {Path}" : $"Put the registry key {Path} back as it was";

    public override Task UndoAsync(TransactionContext context, CancellationToken ct)
    {
        using var baseKey = RegistryPlaces.Base(Root);
        if (Values is null)
        {
            baseKey.DeleteSubKeyTree(Path, throwOnMissingSubKey: false);
            return Task.CompletedTask;
        }

        using var key = baseKey.CreateSubKey(Path, writable: true);
        foreach (var name in key.GetValueNames().Where(name => !Values.Any(value => string.Equals(value.Name, name, StringComparison.OrdinalIgnoreCase))))
        {
            key.DeleteValue(name, throwOnMissingValue: false);
        }

        foreach (var value in Values)
        {
            key.SetValue(value.Name, value.Value, value.Kind);
        }

        return Task.CompletedTask;
    }
}

/// <summary>
/// Values set in a key (a null value taken away), or the whole key taken away (<paramref name="removeKey"/>): the
/// install's settings, its Apps &amp; features entry. Undone by putting the key back exactly as it was.
/// </summary>
public sealed class RegistryKeyStep(RegistryRoot root, string path, IReadOnlyDictionary<string, RegistryValueData?> values, bool removeKey, string title)
    : ITransactionStep
{
    public string Title => title;

    public Task<StepChanges> CaptureAsync(TransactionContext context, CancellationToken ct) =>
        Task.FromResult(StepChanges.UndoneBy(new RestoreRegistryKeyUndo(root, path, RegistryPlaces.Values(root, path))));

    public Task RunAsync(TransactionContext context, IProgress<string>? detail, CancellationToken ct)
    {
        using var baseKey = RegistryPlaces.Base(root);
        if (removeKey)
        {
            baseKey.DeleteSubKeyTree(path, throwOnMissingSubKey: false);
            return Task.CompletedTask;
        }

        using var key = baseKey.CreateSubKey(path, writable: true);
        foreach (var (name, value) in values)
        {
            if (value is null)
            {
                key.DeleteValue(name, throwOnMissingValue: false);
            }
            else
            {
                key.SetValue(name, value.Value, value.Kind);
            }

            context.Faults.At($"registry {name}");
        }

        return Task.CompletedTask;
    }
}
