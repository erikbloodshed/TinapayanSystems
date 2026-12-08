using TinapayanMMS.Domain.Entities;

namespace TinapayanMMS.Infrastructure.Queries;

/// <summary>
/// Each entity's columns, id first, for the Dapper reads' SELECT lists (<see cref="Of{T}"/>): ColumnsTests checks them
/// against EF Core's model, so a column added to the model and not here fails. TinapayanRMS's.
/// </summary>
internal static class Columns
{
    internal static readonly IReadOnlyDictionary<Type, string[]> ByEntity = new Dictionary<Type, string[]>
    {
        [typeof(User)] = ["id", "user_name", "full_name", "password_hash", "password_salt", "password_iterations", "password_changed_at", "is_administrator", "is_active", "updated_at"],
        [typeof(UserAccessRight)] = ["id", "user_id", "area", "can_view", "can_edit", "can_approve"],
        [typeof(UserSession)] = ["id", "token_hash", "user_id", "pc_name", "started_at", "last_seen_at", "ends_at", "ended_at"],
        [typeof(SecuritySettings)] = ["id", "session_hours", "auto_lock_minutes"],
        [typeof(UnitOfMeasure)] = ["id", "name", "abbreviation"],
        [typeof(ItemCategory)] = ["id", "name", "code_format"],
        [typeof(Location)] = ["id", "name", "is_active"],
        [typeof(Sublocation)] = ["id", "location_id", "name"],
        [typeof(StoresSettings)] = ["id", "near_expiry_days"],
        [typeof(Supplier)] = ["id", "name", "contact_person", "phone", "email", "address", "tin", "terms", "lead_time_days", "remarks", "is_active", "updated_at"],
    };

    public static string Of<T>(string alias) => string.Join(", ", ByEntity[typeof(T)].Select(c => $"{alias}.{c}"));
}
