using System.Text.Json;
using System.Text.Json.Serialization;
using TinapayanMMS.UseCases.QuickFind;

namespace TinapayanMMS.UseCases.Wire;

/// <summary>Find's records as they cross the wire.</summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(IReadOnlyList<FoundRecord>))]
public sealed partial class FindWireJson : JsonSerializerContext;
