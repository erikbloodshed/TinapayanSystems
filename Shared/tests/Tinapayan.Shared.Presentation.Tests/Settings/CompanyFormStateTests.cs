using AwesomeAssertions;
using Serilog;
using Tinapayan.Shared.Core.Rules;
using Tinapayan.Shared.Presentation.Settings;

namespace Tinapayan.Shared.Presentation.Tests.Settings;

/// <summary>Settings' Company page (CompanyFormState): the name until one is saved, the name it needs, and the logo.</summary>
public class CompanyFormStateTests
{
    [Test]
    public async Task The_name_in_use_shows_until_one_is_saved_and_isnt_a_change()
    {
        var form = new Form();

        await form.LoadCommand.ExecuteAsync();

        (form.EditingName, form.EditingAddress, form.LogoSource).Should().Be(("The Cafe", null, null));
        form.HasUnsavedChanges.Should().BeFalse("nobody typed anything");
    }

    // A printout has the name only once it's saved, so one who wants the name there is can save it untouched.
    [Test]
    public async Task The_name_in_use_can_be_saved_as_it_is()
    {
        var form = new Form();
        form.SaveCommand.CanExecute().Should().BeFalse("it has not been read");
        await form.LoadCommand.ExecuteAsync();
        form.SaveCommand.CanExecute().Should().BeTrue();

        await form.SaveCommand.ExecuteAsync();

        (form.Saved.Name, form.SaveCommand.CanExecute()).Should().Be(("The Cafe", false));
    }

    [Test]
    public async Task Save_keeps_the_company_and_shows_it_as_its_kept()
    {
        var form = new Form();
        await form.LoadCommand.ExecuteAsync();
        (form.EditingName, form.EditingAddress) = (" Riverside Bakery ", "12 Mabini Street");

        await form.SaveCommand.ExecuteAsync();

        form.Saved.Should().Be(new CompanyDetails("Riverside Bakery", "12 Mabini Street", null, null));
        (form.EditingName, form.HasUnsavedChanges, form.SuccessMessage).Should().Be(("Riverside Bakery", false, "Company saved."));
    }

    [Test]
    public async Task A_company_with_no_name_is_refused()
    {
        var form = new Form();
        await form.LoadCommand.ExecuteAsync();
        form.EditingName = "  ";

        await form.SaveCommand.ExecuteAsync();

        (form.ErrorMessage, form.HasUnsavedChanges, form.Saved.Name).Should().Be(("Type the company name.", true, null));
    }

    [Test]
    public async Task Choose_reads_a_picture_into_the_logo_and_Save_keeps_it_until_Remove()
    {
        var form = new Form();
        await form.LoadCommand.ExecuteAsync();
        form.RemoveLogoCommand.CanExecute().Should().BeFalse("there is no logo to remove");

        await ChooseAsync(form, [1, 7, 7]);
        await form.SaveCommand.ExecuteAsync();

        form.LogoSource.Should().Be("data:image/png;base64," + Convert.ToBase64String([1, 7, 7]));
        form.Saved.Logo.Should().Equal(1, 7, 7);
        form.Saved.LogoContentType.Should().Be("image/png");
        form.RemoveLogoCommand.CanExecute().Should().BeTrue();

        await form.RemoveLogoCommand.ExecuteAsync();
        form.Saved.Logo.Should().NotBeNull("nothing is removed until it is saved");
        await form.SaveCommand.ExecuteAsync();
        form.Saved.Logo.Should().BeNull();
        form.Saved.LogoContentType.Should().BeNull();
        form.LogoSource.Should().BeNull();
    }

    [Test]
    public async Task A_picture_that_cant_be_a_logo_is_refused_and_the_logo_stays()
    {
        var form = new Form();
        await form.LoadCommand.ExecuteAsync();

        await ChooseAsync(form, [9, 9]);
        form.ErrorMessage.Should().Be("Not a picture.");

        await ChooseAsync(form, [1, 2, 3, 4, 5]);
        form.ErrorMessage.Should().Be("Too large.");
        (form.LogoSource, form.HasUnsavedChanges).Should().Be((null, false));
    }

    private static async Task ChooseAsync(Form form, byte[] picture)
    {
        var file = Path.Combine(Path.GetTempPath(), $"tinapayan-logo-{Guid.NewGuid():N}.png");
        await File.WriteAllBytesAsync(file, picture);
        try
        {
            using var _ = form.ChooseLogoFile.RegisterHandler(interaction => interaction.SetOutput(file));
            await form.ChooseLogoCommand.ExecuteAsync();
        }
        finally
        {
            File.Delete(file);
        }
    }

    private sealed class Form() : CompanyFormState(new LoggerConfiguration().CreateLogger())
    {
        public CompanyDetails Saved { get; private set; } = new(null, null, null, null);

        protected override string DefaultName => "The Cafe";

        protected override Task<CompanyDetails> GetAsync() => Task.FromResult(Saved);

        protected override Task<CompanyDetails> KeepAsync(CompanyDetails company) => Task.FromResult(Saved = company with { Name = company.Name?.Trim() });

        protected override void EnsureLogoSize(long bytes)
        {
            if (bytes > 4)
            {
                throw new BusinessRuleException("Too large.");
            }
        }

        protected override string LogoContentTypeOf(byte[] picture) =>
            picture[0] == 1 ? "image/png" : throw new BusinessRuleException("Not a picture.");
    }
}
