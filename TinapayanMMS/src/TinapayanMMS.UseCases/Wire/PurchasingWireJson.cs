using System.Text.Json;
using System.Text.Json.Serialization;
using TinapayanMMS.UseCases.Purchasing;

namespace TinapayanMMS.UseCases.Wire;

/// <summary>
/// The records of purchasing's use cases (purchase orders, what came in on them and what went back, Reorder Stock) as they
/// cross the wire: a context of their own, as StockWireJson's, so none is coupled to every record. MMS Server reads with
/// all of them.
/// </summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, UseStringEnumConverter = true)]
[JsonSerializable(typeof(IReadOnlyList<PurchaseOrderSummary>))]
[JsonSerializable(typeof(PurchaseOrderDetail))]
[JsonSerializable(typeof(PurchaseOrderSaveRequest))]
[JsonSerializable(typeof(PurchaseOrderStep))]
[JsonSerializable(typeof(PurchaseOrderStock))]
[JsonSerializable(typeof(PurchaseOrderStockRequest))]
[JsonSerializable(typeof(PurchasingChoices))]
[JsonSerializable(typeof(IReadOnlyList<ReorderLine>))]
[JsonSerializable(typeof(MakeOrdersRequest))]
[JsonSerializable(typeof(IReadOnlyList<int>))]
[JsonSerializable(typeof(IdResult))]
[JsonSerializable(typeof(TextResult))]
public sealed partial class PurchasingWireJson : JsonSerializerContext;
