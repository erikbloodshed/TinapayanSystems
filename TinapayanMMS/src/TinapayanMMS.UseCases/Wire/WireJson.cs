using System.Text.Json;
using System.Text.Json.Serialization;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.UseCases.Accounts;
using TinapayanMMS.UseCases.Settings;
using TinapayanMMS.UseCases.Suppliers;
using TinapayanMMS.UseCases.Status;

namespace TinapayanMMS.UseCases.Wire;

/// <summary>
/// How the use cases' records cross the wire between the app and MMS Server (docs/adr/0002): JSON, camelCase, enums by
/// name, serialised by source generation, so both sides read and write the same and nothing is found by reflection. A
/// record a use case takes or gives is listed here.
/// </summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, UseStringEnumConverter = true)]
[JsonSerializable(typeof(ServerStatus))]
[JsonSerializable(typeof(ServerAbout))]
[JsonSerializable(typeof(ApiError))]
[JsonSerializable(typeof(SignInStatus))]
[JsonSerializable(typeof(SignInRequest))]
[JsonSerializable(typeof(FirstAdministratorRequest))]
[JsonSerializable(typeof(SignedIn))]
[JsonSerializable(typeof(SignedInUser))]
[JsonSerializable(typeof(PasswordChange))]
[JsonSerializable(typeof(DefaultLocationChange))]
[JsonSerializable(typeof(IReadOnlyList<UserDetail>))]
[JsonSerializable(typeof(UserSaveRequest))]
[JsonSerializable(typeof(IReadOnlyList<SessionInfo>))]
[JsonSerializable(typeof(SecuritySettingsDetail))]
[JsonSerializable(typeof(IReadOnlyList<BackupFile>))]
[JsonSerializable(typeof(BackupStatus))]
[JsonSerializable(typeof(BackupCopyFolder))]
[JsonSerializable(typeof(MasterResetRequest))]
[JsonSerializable(typeof(IReadOnlyList<UnitOfMeasureDetail>))]
[JsonSerializable(typeof(LookupTableChanges<UnitOfMeasureDetail>))]
[JsonSerializable(typeof(IReadOnlyList<CategoryDetail>))]
[JsonSerializable(typeof(LookupTableChanges<CategoryDetail>))]
[JsonSerializable(typeof(IReadOnlyList<LocationDetail>))]
[JsonSerializable(typeof(LookupTableChanges<LocationDetail>))]
[JsonSerializable(typeof(IReadOnlyList<DepartmentDetail>))]
[JsonSerializable(typeof(LookupTableChanges<DepartmentDetail>))]
[JsonSerializable(typeof(IReadOnlyList<TaxingSchemeDetail>))]
[JsonSerializable(typeof(LookupTableChanges<TaxingSchemeDetail>))]
[JsonSerializable(typeof(StoresSettingsDetail))]
[JsonSerializable(typeof(PrintSettingsDetail))]
[JsonSerializable(typeof(IReadOnlyList<SupplierDetail>))]
[JsonSerializable(typeof(SupplierSaveRequest))]
[JsonSerializable(typeof(IReadOnlyList<SupplierOrder>))]
[JsonSerializable(typeof(IdResult))]
[JsonSerializable(typeof(TextResult))]
public sealed partial class WireJson : JsonSerializerContext;

/// <summary>
/// What MMS Server answers with a failure (docs/adr/0002): the words the screen shows, and which kind it is, so the app's
/// client throws the same exception again.
/// </summary>
public sealed record ApiError(string Error, ApiErrorKind Kind);

public enum ApiErrorKind
{
    /// <summary>A rule's refusal (422).</summary>
    Rule,

    /// <summary>A save over another PC's (409).</summary>
    SavedSince,

    /// <summary>No right for it (403).</summary>
    NoRight,

    /// <summary>No session, or one that has ended (401).</summary>
    NotSignedIn,

    /// <summary>Anything else: a bug, or the database (500).</summary>
    Failed,
}

/// <summary>A new record's id, as a save gives it.</summary>
public sealed record IdResult(long Id);

/// <summary>A piece of text a use case gives, such as a backup's file name.</summary>
public sealed record TextResult(string Text);
