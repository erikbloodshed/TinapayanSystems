using FluentValidation;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;

namespace TinapayanRMS.ApplicationCore.Validators;

/// <summary>
/// The Purchase Cost Setup grid's pre-check, run when the Raw Materials screen saves: the price rule
/// RawMaterialBrandPriceRepository runs (RuleValidation), contents above 0, and the brand's length, which its column holds
/// (a supplier is picked from the list, SupplierValidator's).
/// </summary>
public sealed class RawMaterialBrandPriceValidator : AbstractValidator<RawMaterialBrandPrice>
{
    /// <summary>The most characters a brand holds, as its column does (and the legacy supplier columns).</summary>
    public const int MaxBrandLength = 100;

    public RawMaterialBrandPriceValidator()
    {
        RuleFor(p => p.Brand).MaximumLength(MaxBrandLength).WithMessage($"A brand is at most {MaxBrandLength} characters.");
        RuleFor(p => p.ContentsQuantity).GreaterThan(0m).WithMessage("A pack's contents must be more than 0.");
        RuleFor(p => p.Price).Satisfies(RawMaterialRules.EnsureValidBrandPrice);
    }
}
