using System.Text.Json;
using System.Text.Json.Serialization;
using TinapayanMMS.UseCases.Purchasing;
using TinapayanMMS.UseCases.Receiving;

namespace TinapayanMMS.UseCases.Wire;

/// <summary>
/// The records of purchasing's use cases (purchase orders, Reorder Stock, the approvals waiting, returns to the supplier)
/// as they cross the wire: a context of their own, as StockWireJson's, so none is coupled to every record. MMS Server
/// reads with all of them.
/// </summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, UseStringEnumConverter = true)]
[JsonSerializable(typeof(IReadOnlyList<PurchaseOrderSummary>))]
[JsonSerializable(typeof(PurchaseOrderDetail))]
[JsonSerializable(typeof(PurchaseOrderSaveRequest))]
[JsonSerializable(typeof(PurchaseOrderStep))]
[JsonSerializable(typeof(PurchaseOrderStock))]
[JsonSerializable(typeof(PurchaseOrderReceiveRequest))]
[JsonSerializable(typeof(PurchasingChoices))]
[JsonSerializable(typeof(IReadOnlyList<ReorderLine>))]
[JsonSerializable(typeof(MakeOrdersRequest))]
[JsonSerializable(typeof(IReadOnlyList<int>))]
[JsonSerializable(typeof(ApprovalsWaiting))]
[JsonSerializable(typeof(IReadOnlyList<SupplierReturnSummary>))]
[JsonSerializable(typeof(SupplierReturnDetail))]
[JsonSerializable(typeof(SupplierReturnSaveRequest))]
[JsonSerializable(typeof(SupplierReturnChoices))]
[JsonSerializable(typeof(IdResult))]
[JsonSerializable(typeof(TextResult))]
public sealed partial class PurchasingWireJson : JsonSerializerContext;
