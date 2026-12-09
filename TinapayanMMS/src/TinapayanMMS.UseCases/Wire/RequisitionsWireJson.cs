using System.Text.Json;
using System.Text.Json.Serialization;
using TinapayanMMS.UseCases.Requisitions;

namespace TinapayanMMS.UseCases.Wire;

/// <summary>The records of the requisitions' use cases as they cross the wire: a context of their own, as purchasing's.</summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, UseStringEnumConverter = true)]
[JsonSerializable(typeof(IReadOnlyList<RequisitionSummary>))]
[JsonSerializable(typeof(RequisitionDetail))]
[JsonSerializable(typeof(RequisitionSaveRequest))]
[JsonSerializable(typeof(RequisitionStep))]
[JsonSerializable(typeof(RequisitionApproval))]
[JsonSerializable(typeof(RequisitionChoices))]
[JsonSerializable(typeof(IdResult))]
public sealed partial class RequisitionsWireJson : JsonSerializerContext;
