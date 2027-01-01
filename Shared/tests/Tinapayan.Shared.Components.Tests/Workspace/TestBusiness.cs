using Microsoft.Extensions.DependencyInjection;
using Tinapayan.Shared.Components.App;
using Tinapayan.Shared.Components.Tests.Fixtures;
using Tinapayan.Shared.Components.Tests.Settings;
using Tinapayan.Shared.Components.Workspace;
using Tinapayan.Shared.Presentation.App;
using Tinapayan.Shared.Presentation.Screens;
using ILogger = Serilog.ILogger;

namespace Tinapayan.Shared.Components.Tests.Workspace;

/// <summary>An app with a Menu: a few screens, of which Items has a record of its own in each tab (<see cref="Notes"/>), and <see cref="TestPages"/> in Settings.</summary>
internal static class TestBusiness
{
    /// <summary>The entries started, by what they start.</summary>
    internal sealed class Started
    {
        public List<string> Names { get; } = [];
    }

    private static Task Start(IServiceProvider services, string what)
    {
        services.GetRequiredService<Started>().Names.Add(what);
        return Task.CompletedTask;
    }

    public static IReadOnlyList<MenuModule> Modules { get; } =
    [
        new("General", AppIcon.Home, [[MenuEntry.Home]]),
        new("Purchasing", AppIcon.PurchaseOrders,
        [
            [
                MenuEntry.New("New Purchase Order", "purchase-orders", s => Start(s, "New")) with { OnHome = true },
                MenuEntry.Screen("Purchase Order List", AppIcon.PurchaseOrders, "purchase-orders") with { TabName = "Purchase Orders" },
                MenuEntry.Filter("Unreceived", AppIcon.Receiving, "purchase-orders", s => Start(s, "Unreceived")),
            ],
            [MenuEntry.Screen("Supplier List", AppIcon.Suppliers, "suppliers") with { TabName = "Suppliers" }],
            [MenuEntry.Screen("Reorder Stock", AppIcon.Calculate, "reorder-stock")],
        ]),
        new("Inventory", AppIcon.Items,
        [
            [
                MenuEntry.New("New Item", "items", s => s.GetRequiredService<Notes>().NewAsync()),
                MenuEntry.Screen("Item List", AppIcon.Items, "items") with { OnHome = true, TabName = "Items" },
            ],
            [MenuEntry.AlsoHere("Stock on Hand", AppIcon.Stock, "reports/stock-on-hand")],
        ]),
        new("Reports", AppIcon.Reports,
        [
            [
                MenuEntry.Screen("Stock on Hand", AppIcon.Reports, "reports/stock-on-hand"),
                MenuEntry.Screen("Low Stock", AppIcon.Reports, "reports/low-stock"),
            ],
        ]),
        new("Administration", AppIcon.Account, [[MenuEntry.Setting(TestPages.Users, AppIcon.Account)]]),
        new("Settings", AppIcon.Settings, [[MenuEntry.Setting(TestPages.Units, AppIcon.Edit)], [new MenuEntry("All Settings", AppIcon.Settings)]]),
    ];

    public static BunitContext NewContext(bool isAdministrator = false)
    {
        var context = AppServices.NewContext();
        context.Services.AddSettingsDialog(TestPages.All);
        context.Services.AddSingleton(new SignedIn { IsAdministrator = isAdministrator });
        context.Services.AddSingleton(new AppLock(TimeProvider.System));
        context.Services.AddScoped<Started>();
        context.Services.AddWorkspace(Modules);
        context.Services.AddScoped<Notes>();
        context.Services.AddRecordView<Notes, Note, object>("items");
        return context;
    }
}

/// <summary>A record's form: a name and a number, saved whenever it's asked to be.</summary>
internal sealed class Note(ILogger log) : ScreenState(log), ITabForm, IDisposable
{
    public int RecordId { get; set => RaiseAndSetIfChanged(ref field, value); }

    public string? Name { get; private set => RaiseAndSetIfChanged(ref field, value); }

    public string TabTitle => Name ?? (RecordId == 0 ? "New note" : $"Note {RecordId}");

    public bool HasUnsavedChanges { get; set => RaiseAndSetIfChanged(ref field, value); }

    public void Type(string name) => (Name, HasUnsavedChanges) = (name, true);

    /// <summary>Starts it blank.</summary>
    public void Clear() => (RecordId, Name) = (0, null);

    // Saved, a new one is note 50.
    public Task<bool> ResolveUnsavedChangesAsync(bool revert) => AskAboutUnsavedChangesAsync(
        HasUnsavedChanges,
        TabTitle,
        () =>
        {
            (RecordId, HasUnsavedChanges) = (RecordId == 0 ? 50 : RecordId, false);
            return Task.FromResult(true);
        },
        () =>
        {
            HasUnsavedChanges &= !revert;
            return Task.CompletedTask;
        });

    public void FollowOwnSaveOf(IEnumerable<int> ids)
    {
    }

    public void Dispose()
    {
    }
}

/// <summary>A record view over notes 1 to 90.</summary>
internal sealed class Notes : RecordViewState<Note, object>
{
    private readonly ILogger _log;
    private readonly HashSet<int> _deleted = [];

    public Notes(ILogger log)
        : base(log)
    {
        _log = log;
        LoadCommand = new ScreenCommand(async () =>
        {
            await Reading;
            OpenRecordWaiting();
        });
        OpenBlank();
    }

    protected override Action<Note> StartBlank => static note => note.Clear();

    public override ScreenCommand LoadCommand { get; }

    public override ScreenCommand NewCommand => NothingToDo;

    protected override Note NewForm() => new(_log);

    public override bool OpenByName(string text) => false;

    /// <summary>The list being read: until it's done, no record is found.</summary>
    public Task Reading { get; set; } = Task.CompletedTask;

    // There's none past 90.
    public override void OpenRecord(int id)
    {
        var isFound = id <= 90 && !_deleted.Contains(id) && Reading.IsCompleted;
        RecordToOpen = isFound ? null : id;
        if (isFound)
        {
            OpenInTab(id, keep: false, note => note.RecordId = id);
        }
    }

    public void Keep(int id) => OpenInTab(id, keep: true, note => note.RecordId = id);

    public Task NewAsync() => AfterUnsavedChangesAsync(() => OpenDraft(static note => note.Clear()));

    /// <summary>Deletes note <paramref name="id"/>, the question answered Yes.</summary>
    public async Task DeleteAsync(int id)
    {
        using var yes = ConfirmDelete.RegisterHandler(question => question.SetOutput(true));
        await DeleteRecordAsync(id, null, "Delete it?", () => Task.FromResult(_deleted.Add(id)));
    }
}
