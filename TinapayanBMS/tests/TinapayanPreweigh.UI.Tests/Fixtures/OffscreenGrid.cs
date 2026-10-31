using System.Diagnostics.CodeAnalysis;
using System.Windows;
using System.Windows.Threading;
using Syncfusion.UI.Xaml.Grid;

namespace TinapayanPreweigh.UI.Tests.Fixtures;

/// <summary>
/// A real SfDataGrid in a window placed off-screen, on an STA thread of its own, for tests of what the keys do in a live
/// grid's layout and selection. From TinapayanRMS.
/// </summary>
public static class OffscreenGrid
{
    /// <summary>
    /// Makes the grid with <paramref name="create"/>, shows it and lets it settle, then hands it to <paramref name="test"/>,
    /// all on one STA thread. Skipped without SYNCFUSION_LICENSE_KEY: an unlicensed Syncfusion control shows a dialog.
    /// </summary>
    public static void Run(Func<SfDataGrid> create, Action<SfDataGrid> test) =>
        StaThread.RunLicensed(() =>
        {
            Window? window = null;
            try
            {
                var grid = create();
                grid.VerticalAlignment = VerticalAlignment.Top;
                window = new Window
                {
                    Content = grid,
                    Width = 900,
                    Height = 900,
                    Left = -20000,
                    Top = -20000,
                    WindowStartupLocation = WindowStartupLocation.Manual,
                    ShowActivated = false,
                    ShowInTaskbar = false,
                };
                window.Show();
                Pump();

                test(grid);
            }
            finally
            {
                window?.Close();
            }
        });

    /// <summary>Runs the dispatcher long enough for layout and the grid's own deferred work to finish.</summary>
    public static void Pump()
    {
        var until = DateTime.UtcNow.AddMilliseconds(500);
        while (DateTime.UtcNow < until)
        {
            var frame = new DispatcherFrame();
            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ContextIdle, () => frame.Continue = false);
            Dispatcher.PushFrame(frame);
            Thread.Sleep(15);
        }
    }
}

/// <summary>
/// Every test that builds a real grid or picker in a window: they run one at a time, as the app has one UI thread and one
/// edit at a time. Syncfusion keeps some of a grid's edit state in statics for the whole process, and windows up at once
/// on separate STA threads fought over the keyboard's focus in TinapayanRMS's runs.
/// </summary>
[CollectionDefinition(Name)]
[SuppressMessage("Naming", "CA1711", Justification = "xUnit names a collection definition class after the collection it defines.")]
public class OffscreenGridCollection
{
    public const string Name = "Offscreen grid";
}
