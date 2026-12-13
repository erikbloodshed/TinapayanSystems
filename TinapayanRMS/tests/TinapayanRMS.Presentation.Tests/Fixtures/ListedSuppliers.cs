using Tinapayan.Shared.Presentation.Screens;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Presentation.RawMaterials;
using TinapayanRMS.UseCases.RawMaterials;
using TinapayanRMS.UseCases.Settings;

namespace TinapayanRMS.Presentation.Tests.Fixtures;

/// <summary>
/// The suppliers a Raw Materials draft's prices pick from (<see cref="RawMaterialSuppliers"/>), for a test with no database:
/// a fixed list, held in memory, which a name typed into a Supplier cell is added to, as the view's would be saved.
/// </summary>
internal static class ListedSuppliers
{
    public static RawMaterialSuppliers Of(params string[] names)
    {
        var editor = new InMemorySupplierEditor(names);
        var suppliers = new RawMaterialSuppliers(editor, new DirectScreen());
        suppliers.Show(editor.Suppliers);
        return suppliers;
    }

    private sealed class InMemorySupplierEditor(string[] names) : ISupplierEditor
    {
        public List<Supplier> Suppliers { get; } = [.. names.Select((name, i) => new Supplier { Id = i + 1, Name = name })];

        public Task<IReadOnlyList<Supplier>> GetAllAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<Supplier>>([.. Suppliers.Select(s => new Supplier { Id = s.Id, Name = s.Name })]);

        public Task<Supplier> AddAsync(string name, CancellationToken cancellationToken)
        {
            var added = new Supplier { Id = Suppliers.Count + 1, Name = name.Trim() };
            Suppliers.Add(added);
            return Task.FromResult(added);
        }

        public void EnsureValid(LookupTableChanges<Supplier> changes) => throw new NotSupportedException();

        public Task SaveAsync(LookupTableChanges<Supplier> changes, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    /// <summary>A screen that runs what it's given at once, and lets what goes wrong through to the test.</summary>
    private sealed class DirectScreen : IScreenPartHost
    {
        public BackgroundWork Work => throw new NotSupportedException();

        public Task RunSafelyAsync(Func<Task> action) => action();

        public void LoadLatest<T>(IObservable<T> values, Func<T, CancellationToken, Task> load) => throw new NotSupportedException();

        public void ShowError(string? message)
        {
        }

        public void ShowSuccess(string? message)
        {
        }

        public void ShowFailure(Exception exception, string? context = null) => throw exception;
    }
}
