using System.Text.Json;
using System.Text.Json.Serialization;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.Stock;

namespace TinapayanMMS.UseCases.Wire;

/// <summary>
/// The records of the stock's use cases (items, the stock itself, the forms after them) as they cross the wire, as WireJson
/// has the rest: kept apart from it, so neither context is coupled to every record of the app. MMS Server reads with both.
/// </summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, UseStringEnumConverter = true)]
[JsonSerializable(typeof(IReadOnlyList<ItemSummary>))]
[JsonSerializable(typeof(ItemDetail))]
[JsonSerializable(typeof(ItemSaveRequest))]
[JsonSerializable(typeof(ItemRename))]
[JsonSerializable(typeof(ItemMoves))]
[JsonSerializable(typeof(ItemChoices))]
[JsonSerializable(typeof(IReadOnlyList<SupplierCatalogLine>))]
[JsonSerializable(typeof(ItemStock))]
[JsonSerializable(typeof(IReadOnlyList<StockCardLine>))]
[JsonSerializable(typeof(IReadOnlyList<ItemOrderLine>))]
[JsonSerializable(typeof(IdResult))]
public sealed partial class StockWireJson : JsonSerializerContext;
