using TinapayanSMS.Domain.Entities;
using TinapayanSMS.Domain.Enums;
using TinapayanSMS.Presentation.Trees;

namespace TinapayanSMS.Presentation.Customers;

/// <summary>
/// The Customers view's list: the customers by name in a folder for businesses and one for individuals, the active ones
/// unless Show All is picked, and a search over their names, codes, TINs, phones and contact persons.
/// </summary>
public sealed class CustomersList(IFolderedListHost<Customer> host)
    : FolderedRecordList<Customer>(host, c => c.Id, c => c.Name, NoteOf, "New Customer")
{
    public static IReadOnlyList<Choice<bool>> ShowChoices { get; } = [new(false, "Active"), new(true, "All")];

    private bool _showInactive;

    /// <summary>Inactive customers show too.</summary>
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

    /// <summary>"C-0001 · Inactive".</summary>
    public static string NoteOf(Customer customer) => customer.IsActive ? customer.Code : $"{customer.Code} · Inactive";

    protected override bool Shows(Customer record) => ShowInactive || record.IsActive;

    protected override bool Matches(Customer record, string search) =>
        Holds(record.Name, search) || Holds(record.Code, search) || Holds(record.Tin, search) || Holds(record.Phone, search) || Holds(record.ContactPerson, search);

    protected override string FolderOf(Customer record) => record.Kind.ToString();

    protected override string FolderTitle(string key) => key == nameof(CustomerKind.Business) ? "Businesses" : "Individuals";

    protected override IEnumerable<Customer> InOrder(IEnumerable<Customer> records) =>
        records.OrderBy(c => c.Kind != CustomerKind.Business).ThenBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase);

    protected override void ShowEverything() => ShowInactive = true;
}
