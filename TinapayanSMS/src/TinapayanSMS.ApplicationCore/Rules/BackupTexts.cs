using Tinapayan.Shared.Core.Rules;

namespace TinapayanSMS.ApplicationCore.Rules;

/// <summary>What TinapayanSMS says of a backup or a database it refuses (the shared BackupRules).</summary>
public static class BackupTexts
{
    public static BackupWords Words { get; } = new("TinapayanSMS");
}
