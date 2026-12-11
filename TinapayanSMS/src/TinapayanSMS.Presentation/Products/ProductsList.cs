using System.Globalization;
using TinapayanSMS.ApplicationCore.Rules;
using TinapayanSMS.Domain.Entities;
using TinapayanSMS.Presentation.Trees;

namespace TinapayanSMS.Presentation.Products;

/// <summary>
/// The Products view's list: the products by name in a folder for each category (Uncategorized last), the active ones
/// unless Show All is picked, and a search over their names, codes and categories.
/// </summary>
public sealed class ProductsList(IFolderedListHost<Product> host)
    : FolderedRecordList<Product>(host, p => p.Id, p => p.Name, NoteOf, "New Product")
{
    public static IReadOnlyList<Choice<bool>> ShowChoices { get; } = [new(false, "Active"), new(true, "All")];

    private bool _showInactive;

    public bool ShowInactive
    {
        get => _showInactive;
        set
        {
            if (RaiseAndSetIfChanged(ref _showInactive, value))
            {
                RefreshTree();
            }
        }
    }

    /// <summary>"PAN-001 · ₱5.00 / pc", with "Inactive" after an inactive one.</summary>
    public static string NoteOf(Product product) =>
        $"{product.Code} · {product.Price.ToString("N2", CultureInfo.CurrentCulture)} / {product.Unit}" + (product.IsActive ? string.Empty : " · Inactive");

    protected override bool Shows(Product record) => ShowInactive || record.IsActive;

    protected override bool Matches(Product record, string search) =>
        Holds(record.Name, search) || Holds(record.Code, search) || Holds(record.Category, search);

    protected override string FolderOf(Product record) => ProductRules.FolderOf(record.Category);

    protected override IEnumerable<Product> InOrder(IEnumerable<Product> records) =>
        records
            .OrderBy(p => string.IsNullOrWhiteSpace(p.Category))
            .ThenBy(p => ProductRules.FolderOf(p.Category), StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase);

    protected override void ShowEverything() => ShowInactive = true;
}
