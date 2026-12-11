using FluentValidation;
using TinapayanRMS.Domain.Entities;

namespace TinapayanRMS.ApplicationCore.Validators;

public sealed class ProductTagValidator : AbstractValidator<ProductTag>
{
    public ProductTagValidator()
    {
        RuleFor(t => t.Name).NotEmpty().WithMessage("Name is required.");
        RuleFor(t => t.Name).MaximumLength(100).WithMessage("A tag's name can be at most 100 characters.");
    }
}
