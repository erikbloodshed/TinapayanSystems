namespace TinapayanMMS.Domain.Entities;

/// <summary>
/// Someone the warehouse purchases from (the Suppliers screen). TinapayanRMS keeps its own suppliers for costing and doesn't
/// serve them, so MMS keeps these. A supplier who isn't used any more is made inactive, never deleted, so a receipt keeps
/// who it came from. Its catalog (what it sells and in what pack) comes with the items it names.
/// </summary>
public sealed class Supplier
{
    public const int NameMaxLength = 100;
    public const int ContactMaxLength = 100;
    public const int PhoneMaxLength = 50;
    public const int EmailMaxLength = 100;
    public const int AddressMaxLength = 300;
    public const int TinMaxLength = 30;
    public const int TermsMaxLength = 100;
    public const int RemarksMaxLength = 500;

    public int Id { get; set; }

    /// <summary>Unique ignoring case.</summary>
    public string Name { get; set; } = string.Empty;

    public string? ContactPerson { get; set; }

    public string? Phone { get; set; }

    public string? Email { get; set; }

    public string? Address { get; set; }

    /// <summary>The supplier's tax identification number, for the purchase orders.</summary>
    public string? Tin { get; set; }

    /// <summary>The supplier's terms, as they say them: "30 days", "COD".</summary>
    public string? Terms { get; set; }

    /// <summary>Days from a purchase order to its delivery, as a rule: Reorder Stock counts with it.</summary>
    public int? LeadTimeDays { get; set; }

    public string? Remarks { get; set; }

    /// <summary>The taxing scheme its purchase orders start with (docs/adr/0042); none leaves it to be picked on each.</summary>
    public int? TaxingSchemeId { get; set; }

    public bool IsActive { get; set; } = true;

    /// <summary>When it was last saved, local time (SavedVersionRules).</summary>
    public DateTime? UpdatedAt { get; set; }
}
