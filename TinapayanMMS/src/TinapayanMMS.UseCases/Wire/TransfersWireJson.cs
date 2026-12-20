using System.Text.Json;
using System.Text.Json.Serialization;
using TinapayanMMS.UseCases.MaterialTransfers;
using TinapayanMMS.UseCases.StockReturns;

namespace TinapayanMMS.UseCases.Wire;

/// <summary>The records of the material transfers' and returns' use cases as they cross the wire (docs/adr/0050): a context of their own.</summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, UseStringEnumConverter = true)]
[JsonSerializable(typeof(IReadOnlyList<MaterialTransferSummary>))]
[JsonSerializable(typeof(MaterialTransferDetail))]
[JsonSerializable(typeof(MaterialTransferSaveRequest))]
[JsonSerializable(typeof(MaterialTransferStep))]
[JsonSerializable(typeof(MaterialTransferChoices))]
[JsonSerializable(typeof(IReadOnlyList<StockReturnSummary>))]
[JsonSerializable(typeof(StockReturnDetail))]
[JsonSerializable(typeof(StockReturnSaveRequest))]
[JsonSerializable(typeof(StockReturnStep))]
[JsonSerializable(typeof(StockReturnChoices))]
[JsonSerializable(typeof(IReadOnlyList<ReturnSourceLine>))]
[JsonSerializable(typeof(IdResult))]
public sealed partial class TransfersWireJson : JsonSerializerContext;
