using System.Text.Json;
using System.Text.Json.Serialization;
using TinapayanMMS.UseCases.Data;

namespace TinapayanMMS.UseCases.Wire;

/// <summary>Settings → Import and Export's records as they cross the wire: the files' text, and what an import did.</summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, UseStringEnumConverter = true)]
[JsonSerializable(typeof(CsvText))]
[JsonSerializable(typeof(DataImportRequest))]
[JsonSerializable(typeof(ImportResult))]
public sealed partial class DataWireJson : JsonSerializerContext;
