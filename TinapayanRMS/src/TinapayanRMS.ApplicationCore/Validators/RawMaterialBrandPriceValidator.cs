using FluentValidation;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;

namespace TinapayanRMS.ApplicationCore.Validators;

/// <summary>
/// The Purchase Cost Setup grid's pre-check, run when the Raw Materials screen saves: the price rule
/// RawMaterialBrandPriceRepository runs (RuleValidation), contents above 0, and the supplier's and brand's lengths, which
/// their columns hold.
/// </summary>
public sealed class RawMaterialBrandPriceValidator : AbstractValidator<RawMaterialBrandPrice>
{
    /// <summary>The most characters a supplier or a brand holds, as its columns do.</summary>
    public const int MaxBrandLength = 100;

    public RawMaterialBrandPriceValidator()
    {
        RuleFor(p => p.Supplier).MaximumLength(MaxBrandLength).WithMessage($"A supplier is at most {MaxBrandLength} characters.");
        RuleFor(p => p.Brand).MaximumLength(MaxBrandLength).WithMessage($"A brand is at most {MaxBrandLength} characters.");
        RuleFor(p => p.ContentsQuantity).GreaterThan(0m).WithMessage("A pack's contents must be more than 0.");
        RuleFor(p => p.Price).Satisfies(RawMaterialRules.EnsureValidBrandPrice);
    }
}
