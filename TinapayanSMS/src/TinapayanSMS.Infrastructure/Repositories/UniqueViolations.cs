using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace TinapayanSMS.Infrastructure.Repositories;

/// <summary>A save refused by a unique index, told by the index's name, so its refusal can say which value is taken.</summary>
internal static class UniqueViolations
{
    /// <summary>The unique index <paramref name="exception"/> broke; null when it isn't a unique index's refusal.</summary>
    public static string? IndexOf(DbUpdateException exception) =>
        exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } postgres ? postgres.ConstraintName ?? string.Empty : null;
}
