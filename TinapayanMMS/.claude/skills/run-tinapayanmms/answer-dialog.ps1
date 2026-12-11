# Answers the app's next Save or Open dialog for driver.ps1's file command, without the mouse or the keyboard: Windows'
# picker, hosted by PickerHost.exe for an unpackaged app (or by the app itself), found by its window handle (UI
# Automation's list of top-level windows leaves it out, and doesn't reach its File name box across the broker's process);
# the path set into its File name box (Edit 1001, or 1148's) by WM_SETTEXT, then its Save/Open button (IDOK) pressed.
param([Parameter(Mandatory)][string]$Path, [int]$TimeoutSeconds = 30)
$ErrorActionPreference = 'Stop'
Add-Type @"
using System; using System.Text; using System.Runtime.InteropServices;
public static class Picker {
  public delegate bool P(IntPtr h, IntPtr l);
  [DllImport("user32.dll")] public static extern bool EnumWindows(P p, IntPtr l);
  [DllImport("user32.dll")] public static extern bool EnumChildWindows(IntPtr parent, P p, IntPtr l);
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern int GetClassName(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll")] public static extern int GetDlgCtrlID(IntPtr h);
  [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, string l);
  [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, int m, IntPtr w, IntPtr l);
  public static IntPtr Dialog(uint[] pids) { IntPtr f = IntPtr.Zero; EnumWindows((h,l) => { uint pid; GetWindowThreadProcessId(h, out pid); var c = new StringBuilder(64); GetClassName(h,c,64); if (f == IntPtr.Zero && c.ToString()=="#32770" && IsWindowVisible(h) && Array.IndexOf(pids,pid)>=0) f = h; return true; }, IntPtr.Zero); return f; }
  public static IntPtr Child(IntPtr d, string cls, int id) { IntPtr f = IntPtr.Zero; EnumChildWindows(d, (h,l) => { var c = new StringBuilder(64); GetClassName(h,c,64); if (f == IntPtr.Zero && c.ToString()==cls && GetDlgCtrlID(h)==id) f = h; return true; }, IntPtr.Zero); return f; }
  public static string Title(IntPtr h) { var t = new StringBuilder(256); GetWindowText(h,t,256); return t.ToString(); }
}
"@
$deadline = (Get-Date).AddSeconds($TimeoutSeconds)
$dialog = [IntPtr]::Zero
while ($dialog -eq [IntPtr]::Zero -and (Get-Date) -lt $deadline) {
    $pids = [uint32[]]@(Get-Process -Name 'TinapayanMMS.Maui', 'PickerHost' -ErrorAction SilentlyContinue | ForEach-Object { $_.Id })
    $dialog = [Picker]::Dialog($pids)
    if ($dialog -eq [IntPtr]::Zero) { Start-Sleep -Milliseconds 300 }
}
if ($dialog -eq [IntPtr]::Zero) { throw "No Save or Open dialog came up within $TimeoutSeconds s." }
$title = [Picker]::Title($dialog)
Start-Sleep -Milliseconds 800
$edit = [Picker]::Child($dialog, 'Edit', 1001)
if ($edit -eq [IntPtr]::Zero) { $edit = [Picker]::Child($dialog, 'Edit', 1148) }
if ($edit -eq [IntPtr]::Zero) { throw "The dialog '$title' has no File name box." }
[void][Picker]::SendMessage($edit, 0x000C, [IntPtr]::Zero, $Path)   # WM_SETTEXT
Start-Sleep -Milliseconds 300
[void][Picker]::PostMessage($dialog, 0x0111, [IntPtr]1, [Picker]::Child($dialog, 'Button', 1))   # WM_COMMAND, IDOK
"Answered '$title' with $Path"
