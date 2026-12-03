using FluentValidation;
using TinapayanRMS.Domain.Entities;

namespace TinapayanRMS.ApplicationCore.Validators;

public sealed class SupplierValidator : AbstractValidator<Supplier>
{
    /// <summary>The most characters a supplier's name holds, as its column does.</summary>
    public const int MaxNameLength = 100;

    public SupplierValidator()
    {
        RuleFor(s => s.Name).NotEmpty().WithMessage("Name is required.");
        RuleFor(s => s.Name).MaximumLength(MaxNameLength).WithMessage($"A supplier's name can be at most {MaxNameLength} characters.");
    }
}
