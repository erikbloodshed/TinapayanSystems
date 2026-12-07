namespace TinapayanSMS.Infrastructure.Repositories;

/// <summary>What a typed box is kept as.</summary>
internal static class Text
{
    /// <summary><paramref name="text"/> without spaces at its ends; null for a box left blank.</summary>
    public static string? Tidy(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
