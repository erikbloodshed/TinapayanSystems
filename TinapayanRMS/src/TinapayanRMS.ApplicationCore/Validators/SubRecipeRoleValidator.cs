using FluentValidation;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;

namespace TinapayanRMS.ApplicationCore.Validators;

public sealed class SubRecipeRoleValidator : AbstractValidator<SubRecipeRole>
{
    public SubRecipeRoleValidator()
    {
        RuleFor(r => r.Name).NotEmpty().WithMessage("Name is required.");
        RuleFor(r => r).Satisfies(SubRecipeRules.EnsureRoleTicksAllowed);
    }
}
