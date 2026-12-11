using AwesomeAssertions;
using TinapayanRMS.ApplicationCore.Validators;
using TinapayanRMS.Domain.Entities;

namespace TinapayanRMS.ApplicationCore.Tests.Validators;

public class SupplierValidatorTests
{
    private readonly SupplierValidator _validator = new();

    [Test]
    public void Accepts_a_named_supplier()
    {
        _validator.Validate(new Supplier { Name = "Divisoria Trading" }).IsValid.Should().BeTrue();
    }

    [Test]
    public void Rejects_a_missing_name()
    {
        var result = _validator.Validate(new Supplier { Name = " " });

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == nameof(Supplier.Name));
    }

    [Test]
    public void Rejects_a_name_longer_than_its_column()
    {
        var result = _validator.Validate(new Supplier { Name = new string('a', 101) });

        result.Errors.Should().ContainSingle().Which.ErrorMessage.Should().Be("A supplier's name can be at most 100 characters.");
    }
}
