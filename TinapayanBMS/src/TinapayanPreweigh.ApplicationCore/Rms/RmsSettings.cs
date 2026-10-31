namespace TinapayanPreweigh.ApplicationCore.Rms;

/// <summary>
/// Where TinapayanRMS's Recipe API is, and its key when it has one: kept on each PC (ISettingsStore), since each may reach
/// the RMS PC by a different address.
/// </summary>
/// <param name="Address">Its base address: http://localhost:5290 on the RMS PC itself, otherwise that PC's name or address.</param>
public sealed record RmsSettings(string Address, string? Key)
{
    public const string DefaultAddress = "http://localhost:5290";

    public static RmsSettings Default { get; } = new(DefaultAddress, null);
}
