using TinapayanBMS.ApplicationCore.Interfaces;

namespace TinapayanBMS.ApplicationCore.Rms;

/// <summary>
/// Where TinapayanRMS's Recipe API is, and its key when it has one: kept in each Windows user's view state on each PC
/// (<see cref="IViewStateStore"/>), since each PC may reach the RMS PC by a different address.
/// </summary>
/// <param name="Address">Its base address: http://localhost:5290 on the RMS PC itself, otherwise that PC's name or address.</param>
public sealed record RmsSettings(string Address, string? Key)
{
    public const string DefaultAddress = "http://localhost:5290";

    /// <summary>Its key in the view state: a list of the address, then the key when there is one.</summary>
    public const string ViewStateKey = "recipe-api";

    public static RmsSettings Default { get; } = new(DefaultAddress, null);

    /// <summary>What <paramref name="viewState"/> holds, or <see cref="Default"/> when it holds none.</summary>
    public static RmsSettings ReadFrom(IViewStateStore viewState) => viewState.ReadList(ViewStateKey) switch
    {
        [var address] => new(address, null),
        [var address, var key, ..] => new(address, key),
        _ => Default,
    };

    /// <summary>Keeps these in <paramref name="viewState"/>, in place of what it held.</summary>
    public void WriteTo(IViewStateStore viewState) => viewState.WriteList(ViewStateKey, Key is null ? [Address] : [Address, Key]);
}
