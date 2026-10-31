using System.Runtime.ExceptionServices;
using System.Windows.Threading;
using Syncfusion.Licensing;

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

    /// <summary>
    /// Runs <paramref name="test"/> on an STA thread with the Syncfusion license registered, as the app has it. Skipped
    /// without SYNCFUSION_LICENSE_KEY: an unlicensed Syncfusion control shows a dialog.
    /// </summary>
    public static void RunLicensed(Action test)
    {
        var licenseKey = Environment.GetEnvironmentVariable("SYNCFUSION_LICENSE_KEY", EnvironmentVariableTarget.Process)
            ?? Environment.GetEnvironmentVariable("SYNCFUSION_LICENSE_KEY", EnvironmentVariableTarget.User);
        Assert.SkipWhen(licenseKey is null, "SYNCFUSION_LICENSE_KEY isn't set, and an unlicensed Syncfusion control shows a dialog.");
        Run(() =>
        {
            SyncfusionLicenseProvider.RegisterLicense(licenseKey);
            test();
        });
    }
}
