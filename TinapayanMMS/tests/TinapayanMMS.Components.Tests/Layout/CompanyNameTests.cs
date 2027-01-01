using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Tinapayan.Shared.Presentation.App;
using Tinapayan.Shared.Testing.Components;
using TinapayanMMS.Components.Layout;
using TinapayanMMS.Components.Tests.Fixtures;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.UseCases.Changes;
using TinapayanMMS.UseCases.Settings;

namespace TinapayanMMS.Components.Tests.Layout;

/// <summary>The window's title follows the company's name as MMS Server has it, whichever PC saved it (Settings → Company).</summary>
public class CompanyNameTests
{
    [Test]
    public async Task The_title_has_the_name_saved_and_follows_it_as_another_PC_changes_it()
    {
        await using var context = AppServices.NewContext();
        var server = new Server { Name = "Riverside Bakery" };
        context.Services.AddSingleton<IPrintSettingsEditor>(server);
        context.Services.AddSingleton<IChangeNotices>(server);
        context.RenderingAsTheWebView();
        var window = context.Services.GetRequiredService<FakeAppWindow>();

        // Locked until someone signs in: the server isn't asked before.
        var layout = context.Render<MainLayout>();
        window.Title.Should().StartWith("Tinapayan Festival Bakeshoppe — ");
        await layout.InvokeAsync(() => context.Services.GetRequiredService<AppLock>().Unlock());
        await layout.WaitForAssertionAsync(() => window.Title.Should().StartWith("Riverside Bakery — "));

        server.Name = "Hilltop Bakery";
        server.Tell(ChangeArea.Items);
        window.Title.Should().StartWith("Riverside Bakery — ", "another change is not the company's");
        server.Tell(ChangeArea.PrintSettings);
        await layout.WaitForAssertionAsync(() => window.Title.Should().StartWith("Hilltop Bakery — "));

        // Saved while the line was down, so nothing told of it.
        server.Name = "Lakeside Bakery";
        server.ComeBack();
        await layout.WaitForAssertionAsync(() => window.Title.Should().StartWith("Lakeside Bakery — "));
    }

    private sealed class Server : IPrintSettingsEditor, IChangeNotices
    {
        public string? Name { get; set; }

        public event Action<ChangeArea, long>? Changed;

        public event Action? Reconnected;

        public void Tell(ChangeArea area) => Changed?.Invoke(area, 0);

        public void ComeBack() => Reconnected?.Invoke();

        public Task<PrintSettingsDetail> GetAsync(CancellationToken cancellationToken) => Task.FromResult(new PrintSettingsDetail(
            PaperSize.A4, PaperOrientation.Portrait, PageMargins.Normal, Name, null, null, null, null, PrintTypeSize.Normal));

        public Task SaveAsync(PrintSettingsDetail settings, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
