using System.Text.Json;
using System.Text.Json.Serialization;
using TinapayanMMS.UseCases.Reports;

namespace TinapayanMMS.UseCases.Wire;

/// <summary>The records of the reports as they cross the wire: a context of their own.</summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, UseStringEnumConverter = true)]
[JsonSerializable(typeof(IReadOnlyList<ReportItemChoice>))]
[JsonSerializable(typeof(IReadOnlyList<StockOnHandRow>))]
[JsonSerializable(typeof(StockCardReport))]
[JsonSerializable(typeof(IReadOnlyList<ConsumptionRow>))]
[JsonSerializable(typeof(IReadOnlyList<LowStockRow>))]
[JsonSerializable(typeof(IReadOnlyList<ExpiringRow>))]
[JsonSerializable(typeof(IReadOnlyList<OrderStatusRow>))]
public sealed partial class ReportsWireJson : JsonSerializerContext;
