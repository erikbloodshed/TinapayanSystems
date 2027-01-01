using AwesomeAssertions;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Server.Tests.Fixtures;
using TinapayanMMS.UseCases.Accounts;
using TinapayanMMS.UseCases.Settings;

namespace TinapayanMMS.Server.Tests.Settings;

/// <summary>Settings → Printing over the wire: saved on one PC, its logo's bytes and all, and read on another.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class PrintSettingsWireTests(DatabaseFixture fixture) : WireTestBase(fixture)
{
    [Test]
    public async Task Printing_saved_on_one_PC_is_read_on_another()
    {
        await SeedUserAsync("admin", isAdministrator: true);
        await SeedUserAsync("clerk", rights: [Right(AccessArea.Items)]);
        using var office = NewPc();
        await On<ISignIn>(office).SignInAsync(new SignInRequest("admin", TestPassword, "OFFICE"), Cancellation);
        using var store = NewPc();
        await On<ISignIn>(store).SignInAsync(new SignInRequest("clerk", TestPassword, "STORE"), Cancellation);
        byte[] jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 9, 8, 7];

        await On<IPrintSettingsEditor>(office).SaveAsync(
            new(PaperSize.Letter, PaperOrientation.Portrait, PageMargins.Wide, "Tinapayan Stores", "Pasig City", jpeg, "image/jpeg", null, PrintTypeSize.Compact),
            Cancellation);
        var read = await On<IPrintSettingsEditor>(store).GetAsync(Cancellation);

        (read.PaperSize, read.Margins, read.BusinessName, read.BusinessAddress, read.LogoContentType, read.TypeSize)
            .Should().Be((PaperSize.Letter, PageMargins.Wide, "Tinapayan Stores", "Pasig City", "image/jpeg", PrintTypeSize.Compact));
        read.Logo.Should().Equal(jpeg);
    }
}
