using System.Text.Json;
using System.Text.Json.Serialization;
using TinapayanMMS.UseCases.StockControl;

namespace TinapayanMMS.UseCases.Wire;

/// <summary>The records of Stock Control's use cases as they cross the wire: a context of their own.</summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, UseStringEnumConverter = true)]
[JsonSerializable(typeof(StockControlChoices))]
[JsonSerializable(typeof(IReadOnlyList<StockAdjustmentSummary>))]
[JsonSerializable(typeof(StockAdjustmentDetail))]
[JsonSerializable(typeof(StockAdjustmentSaveRequest))]
[JsonSerializable(typeof(StockAdjustmentStep))]
[JsonSerializable(typeof(IReadOnlyList<CountSheetSummary>))]
[JsonSerializable(typeof(CountSheetDetail))]
[JsonSerializable(typeof(CountSheetSaveRequest))]
[JsonSerializable(typeof(CountSheetStep))]
[JsonSerializable(typeof(IReadOnlyList<StockTransferSummary>))]
[JsonSerializable(typeof(StockTransferDetail))]
[JsonSerializable(typeof(StockTransferSaveRequest))]
[JsonSerializable(typeof(IdResult))]
public sealed partial class StockControlWireJson : JsonSerializerContext;
