using TinapayanMMS.UseCases.Requisitions;
using TinapayanMMS.UseCases.Settings;

namespace TinapayanMMS.Presentation.Requisitions;

/// <summary>
/// The requisitions' use cases, and the departments a form's Department picker adds to (RequisitionsState), as Releasing
/// holds the releases'.
/// </summary>
public sealed class Requisitioning(IRequisitionQueries queries, IRequisitionEditor editor, IDepartmentEditor departments)
{
    public IRequisitionQueries Queries => queries;

    public IRequisitionEditor Editor => editor;

    /// <summary>Adds a department of that name, in use (Settings' Edit right).</summary>
    internal Task AddDepartmentAsync(string name) => departments.SaveAsync(new([new DepartmentDetail(0, name, true)], [], []), CancellationToken.None);
}
