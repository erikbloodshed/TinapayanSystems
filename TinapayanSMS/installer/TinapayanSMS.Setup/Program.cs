using System.Runtime.InteropServices;
using Tinapayan.Shared.Setup.Terminal;
using TinapayanSMS.Setup;

// The DLLs setup calls into come from System32 alone, never one planted beside a setup run from Downloads.
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

return await SetupProgram.RunAsync(TinapayanSMSApp.Description, args);
