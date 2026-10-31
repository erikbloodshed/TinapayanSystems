using System.Runtime.ExceptionServices;
using System.Windows.Threading;

namespace TinapayanPreweigh.UI.Tests.Fixtures;

/// <summary>
/// Runs a test's WPF work on an STA thread of its own, as the app's UI thread is, since WPF elements can only be made on
/// one. An exception the work throws surfaces in the test. From TinapayanRMS.
/// </summary>
public static class StaThread
{
    public static void Run(Action test)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                test();
            }
            catch (Exception ex)
            {
                failure = ex;
            }
            finally
            {
                Dispatcher.CurrentDispatcher.InvokeShutdown();
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        if (failure is not null)
        {
            ExceptionDispatchInfo.Capture(failure).Throw();
        }
    }
}
