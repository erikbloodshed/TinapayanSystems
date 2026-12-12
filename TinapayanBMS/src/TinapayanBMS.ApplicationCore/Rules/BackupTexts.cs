using Tinapayan.Shared.Core.Rules;

namespace TinapayanBMS.ApplicationCore.Rules;

/// <summary>What TinapayanBMS says of a backup or a database it refuses (the shared BackupRules).</summary>
public static class BackupTexts
{
    public static BackupWords Words { get; } = new("TinapayanBMS");
}
