using Tinapayan.Shared.Presentation.Screens;
using TinapayanSMS.Domain.Entities;
using TinapayanSMS.Presentation.Customers;
using TinapayanSMS.Presentation.Shared;

namespace TinapayanSMS.Presentation.SalesOrders;

/// <summary>
/// The order's Customer picker, which takes a name typed into it (<see cref="CustomerPicker"/>): a customer's name picks
/// them, and one who isn't a customer yet is offered to be added, asked whether they're a business or a person, so an
/// order from someone new is taken without a trip to Customers. They're added with the next code and a new customer's
/// start (regular VAT, no withholding, cash), which Customers fills in later.
/// </summary>
public sealed partial class SalesOrderForm
{
    /// <summary>The customer picked, as the picker shows them; none for none yet.</summary>
    public Customer? EditingCustomer => CustomerId is { } id ? _view.CustomerOf(id) : null;

    private string _customerSearchText = string.Empty;

    /// <summary>
    /// What's typed into the Customer picker, as it's typed (PickField's OnTyped), which the picker settles as it's left
    /// (CustomerPicker.CommitAsync).
    /// </summary>
    public string CustomerSearchText
    {
        get => _customerSearchText;
        set => RaiseAndSetIfChanged(ref _customerSearchText, value ?? string.Empty);
    }

    /// <summary>Picks the customer typed or listed, and offers to add one who isn't a customer yet.</summary>
    public AddingPicker<Customer, ChoicePromptResult> CustomerPicker { get; private set; } = null!;

    /// <summary>Asked for a new customer's name and kind; null when cancelled.</summary>
    public Interaction<ChoicePromptRequest, ChoicePromptResult?> AskChoice { get; } = new();

    /// <summary>The view's customers were read again: the picker lists them, and shows the order's among them.</summary>
    internal void CustomersChanged()
    {
        RaisePropertyChanged(nameof(CustomerChoices));
        RaisePropertyChanged(nameof(EditingCustomer));
    }

    private AddingPicker<Customer, ChoicePromptResult> NewCustomerPicker() => new(
        () => EditingCustomer, customer => AsUndoStep(() => PickCustomer(customer)), () => CustomerChoices, c => c.Name,
        () => CustomerSearchText, text => CustomerSearchText = text, AskNewCustomerAsync, AddCustomerAsync, RunSafelyAsync,
        message => SuccessMessage = message, ex => ShowFailure(ex));

    /// <summary>Asks whether to add <paramref name="name"/> as a customer, with their name as it's to be kept and their kind.</summary>
    private Task<ChoicePromptResult?> AskNewCustomerAsync(string name) =>
        AskChoice.Handle(new ChoicePromptRequest(
            "New Customer",
            "Name",
            name,
            "Kind",
            [.. CustomerText.Kinds.Select(k => k.Text)],
            0,
            $"“{name}” is not a customer yet. Add them? They get the next customer code, regular VAT, no withholding and cash "
                + "terms: fill in their TIN, address and the rest under Customers."));

    private Task<Customer?> AddCustomerAsync(string name, ChoicePromptResult answer) =>
        _view.AddCustomerAsync(answer.Text.Trim(), CustomerText.Kinds[answer.Choice].Value);
}
