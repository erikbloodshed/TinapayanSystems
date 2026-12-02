using AwesomeAssertions;
using TinapayanRMS.ApplicationCore.Validators;
using TinapayanRMS.Domain.Entities;

namespace TinapayanRMS.ApplicationCore.Tests.Validators;

public class ProductTagValidatorTests
{
    private readonly ProductTagValidator _validator = new();

    [Test]
    public void Accepts_a_named_tag()
    {
        _validator.Validate(new ProductTag { Name = "Holiday" }).IsValid.Should().BeTrue();
    }

    [Test]
    public void Rejects_a_missing_name()
    {
        var result = _validator.Validate(new ProductTag { Name = " " });

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == nameof(ProductTag.Name));
    }

    [Test]
    public void Rejects_a_name_longer_than_its_column()
    {
        var result = _validator.Validate(new ProductTag { Name = new string('a', 101) });

        result.Errors.Should().ContainSingle().Which.ErrorMessage.Should().Be("A tag's name can be at most 100 characters.");
    }
}
