using System.Text.Json;
using System.Text.Json.Serialization;
using TinapayanMMS.UseCases.Accounts;
using TinapayanMMS.UseCases.Production;

namespace TinapayanMMS.UseCases.Wire;

/// <summary>The connected apps' records as they cross the wire (docs/adr/0038): TinapayanBMS's, and the keys' own.</summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, UseStringEnumConverter = true)]
[JsonSerializable(typeof(ProductionStatus))]
[JsonSerializable(typeof(IReadOnlyList<ProductionStock>))]
[JsonSerializable(typeof(ProductionRequest))]
[JsonSerializable(typeof(ProductionRequisition))]
[JsonSerializable(typeof(ProductionCancel))]
[JsonSerializable(typeof(ProductionReturn))]
[JsonSerializable(typeof(IReadOnlyList<AppKeyDetail>))]
[JsonSerializable(typeof(AppKeyRequest))]
public sealed partial class ProductionWireJson : JsonSerializerContext;
