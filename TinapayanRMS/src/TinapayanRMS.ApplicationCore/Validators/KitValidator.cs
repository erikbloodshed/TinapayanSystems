using FluentValidation;
using TinapayanRMS.Domain.Entities;

namespace TinapayanRMS.ApplicationCore.Validators;

public sealed class KitValidator : AbstractValidator<Kit>
{
    /// <summary>The most characters a kit's name holds, as its column does.</summary>
    public const int MaxNameLength = 100;

    public KitValidator()
    {
        RuleFor(k => k.Name).NotEmpty().WithMessage("Name is required.");
        RuleFor(k => k.Name).MaximumLength(MaxNameLength).WithMessage($"A kit's name can be at most {MaxNameLength} characters.");
    }
}
