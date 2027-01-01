using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Tests.Common.Fixtures;
using TinapayanMMS.UseCases.Changes;
using TinapayanMMS.UseCases.Settings;
using TinapayanMMS.UseCases.Tests.Fixtures;

namespace TinapayanMMS.UseCases.Tests.Settings;

/// <summary>Settings → Printing: read by anyone signed in, saved with Settings' Edit, tidied and checked as it's kept.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class PrintSettingsEditorTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3];

    [Test]
    public async Task Printing_is_A4_until_saved_then_kept_tidied_for_everyone()
    {
        using var keeper = UseCasesAs(await SeedUserAsync("keeper", rights: [Right(AccessArea.Settings, edit: true)]));
        using var clerk = UseCasesAs(await SeedUserAsync("clerk", rights: [Right(AccessArea.Items)]));
        var editor = UseCase<IPrintSettingsEditor>(keeper);

        var before = await UseCase<IPrintSettingsEditor>(clerk).GetAsync(Cancellation);
        await editor.SaveAsync(
            new(PaperSize.LongBond, PaperOrientation.Landscape, PageMargins.Narrow, "  Tinapayan Stores ", " ", Png, "image/png", " Internal ", PrintTypeSize.Large),
            Cancellation);
        var after = await UseCase<IPrintSettingsEditor>(clerk).GetAsync(Cancellation);
        var clerkSaving = () => UseCase<IPrintSettingsEditor>(clerk).SaveAsync(after, Cancellation);
        var notAPicture = () => editor.SaveAsync(after with { Logo = [1, 2, 3], LogoContentType = "image/png" }, Cancellation);
        var tooLong = () => editor.SaveAsync(after with { BusinessName = new string('x', PrintRules.MaxBusinessNameLength + 1) }, Cancellation);

        (before.PaperSize, before.Orientation, before.Margins, before.BusinessName, before.Logo).Should().Be((PaperSize.A4, PaperOrientation.Portrait, PageMargins.Normal, (string?)null, (byte[]?)null));
        (after.PaperSize, after.Orientation, after.Margins, after.BusinessName, after.BusinessAddress, after.FooterNote, after.TypeSize)
            .Should().Be((PaperSize.LongBond, PaperOrientation.Landscape, PageMargins.Narrow, "Tinapayan Stores", (string?)null, "Internal", PrintTypeSize.Large));
        after.Logo.Should().Equal(Png);
        await clerkSaving.Should().ThrowAsync<NoRightException>();
        await notAPicture.Should().ThrowAsync<BusinessRuleException>().WithMessage("A logo must be a PNG or JPEG picture.");
        await tooLong.Should().ThrowAsync<BusinessRuleException>().WithMessage($"The business's name can be at most {PrintRules.MaxBusinessNameLength} characters.");
        keeper.GetRequiredService<RecordedChanges>().Published.Should().Equal((ChangeArea.PrintSettings, 1L));
    }
}
