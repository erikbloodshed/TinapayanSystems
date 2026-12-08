using System.Text.Json;
using System.Text.Json.Serialization;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.Receiving;
using TinapayanMMS.UseCases.Rms;
using TinapayanMMS.UseCases.Stock;

namespace TinapayanMMS.UseCases.Wire;

/// <summary>
/// The records of the stock's use cases (items, receiving, the forms after them) as they cross the wire, as WireJson has the
/// rest: kept apart from it, so neither context is coupled to every record of the app. MMS Server reads with both.
/// </summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, UseStringEnumConverter = true)]
[JsonSerializable(typeof(IReadOnlyList<ItemSummary>))]
[JsonSerializable(typeof(ItemDetail))]
[JsonSerializable(typeof(ItemSaveRequest))]
[JsonSerializable(typeof(ItemRename))]
[JsonSerializable(typeof(ItemMoves))]
[JsonSerializable(typeof(ItemChoices))]
[JsonSerializable(typeof(IReadOnlyList<SupplierCatalogLine>))]
[JsonSerializable(typeof(RmsSettingsDetail))]
[JsonSerializable(typeof(RmsSettingsSave))]
[JsonSerializable(typeof(IReadOnlyList<RmsMaterialChoice>))]
[JsonSerializable(typeof(RmsImportRequest))]
[JsonSerializable(typeof(RmsImportResult))]
[JsonSerializable(typeof(IReadOnlyList<ReceiptSummary>))]
[JsonSerializable(typeof(ReceiptDetail))]
[JsonSerializable(typeof(ReceiptSaveRequest))]
[JsonSerializable(typeof(ReceivingChoices))]
[JsonSerializable(typeof(ItemStock))]
[JsonSerializable(typeof(IReadOnlyList<StockCardLine>))]
[JsonSerializable(typeof(IdResult))]
[JsonSerializable(typeof(TextResult))]
public sealed partial class StockWireJson : JsonSerializerContext;
