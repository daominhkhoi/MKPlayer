param([int]$ProcessId)
# QA helper: prints whether the main window really has WS_EX_TOPMOST (Always on Top).
Add-Type @"
using System; using System.Runtime.InteropServices;
public static class Ex { [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h, int i); }
"@
$h = (Get-Process -Id $ProcessId).MainWindowHandle
"WS_EX_TOPMOST=" + ((([Ex]::GetWindowLong($h, -20)) -band 0x8) -ne 0)
