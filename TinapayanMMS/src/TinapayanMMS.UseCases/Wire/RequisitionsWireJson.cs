using System.Text.Json;
using System.Text.Json.Serialization;
using TinapayanMMS.UseCases.Requisitions;
using TinapayanMMS.UseCases.Returns;

namespace TinapayanMMS.UseCases.Wire;

/// <summary>The records of the requisitions', releases' and returns to stores' use cases as they cross the wire: a context of their own.</summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, UseStringEnumConverter = true)]
[JsonSerializable(typeof(IReadOnlyList<RequisitionSummary>))]
[JsonSerializable(typeof(RequisitionDetail))]
[JsonSerializable(typeof(RequisitionSaveRequest))]
[JsonSerializable(typeof(RequisitionStep))]
[JsonSerializable(typeof(RequisitionApproval))]
[JsonSerializable(typeof(RequisitionChoices))]
[JsonSerializable(typeof(ReleasePlan))]
[JsonSerializable(typeof(ReleaseRequest))]
[JsonSerializable(typeof(IReadOnlyList<StoresReturnSummary>))]
[JsonSerializable(typeof(StoresReturnDetail))]
[JsonSerializable(typeof(StoresReturnSaveRequest))]
[JsonSerializable(typeof(StoresReturnChoices))]
[JsonSerializable(typeof(IdResult))]
public sealed partial class RequisitionsWireJson : JsonSerializerContext;
