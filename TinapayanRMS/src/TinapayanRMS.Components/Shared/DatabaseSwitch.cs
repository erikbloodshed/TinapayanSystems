using Tinapayan.Shared.Components.App;
using TinapayanRMS.UseCases.Database;

namespace TinapayanRMS.Components.Shared;

/// <summary>
/// Opens another database (Settings → Databases, Restore as New Database, the sign-in panel): what's unsaved or running is
/// dealt with first as closing the window deals with it (<see cref="UnsavedChangesGuard"/>), then the choice is kept and
/// the app starts again on it (<see cref="IAppWindow.Restart"/>), so every service is built afresh on that database. When
/// the user stays, or something is still running, nothing changes. One per page the window loads, as its guard is.
/// </summary>
public sealed class DatabaseSwitch(UnsavedChangesGuard guard, IDatabaseLibrary databases, IAppWindow window)
{
    public async Task OpenAsync(string name)
    {
        if (!await guard.ResolveBeforeClosingAsync())
        {
            return;
        }

        databases.Choose(name);
        window.Restart();
    }
}
