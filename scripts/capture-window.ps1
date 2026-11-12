param([int]$ProcessId, [string]$Out, [int]$Width = 0, [int]$Height = 0)
# QA helper: resize (optional) and capture a top-level window with PrintWindow, independent of z-order.
Add-Type -AssemblyName System.Drawing
Add-Type @"
using System; using System.Runtime.InteropServices;
public static class Win {
  [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr dc, uint flags);
  [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr a, int x, int y, int w, int hh, uint f);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int c);
}
"@
$p = Get-Process -Id $ProcessId
$h = $p.MainWindowHandle
[Win]::ShowWindow($h, 9) | Out-Null; Start-Sleep -Milliseconds 300
if ($Width -gt 0) { [Win]::SetWindowPos($h, [IntPtr]::Zero, 40, 40, $Width, $Height, 0x0044) | Out-Null; Start-Sleep -Milliseconds 700 }
$r = New-Object Win+RECT
[Win]::GetWindowRect($h, [ref]$r) | Out-Null
$bmp = New-Object System.Drawing.Bitmap ($r.R - $r.L), ($r.B - $r.T)
$g = [System.Drawing.Graphics]::FromImage($bmp)
$dc = $g.GetHdc()
[Win]::PrintWindow($h, $dc, 2) | Out-Null
$g.ReleaseHdc($dc); $g.Dispose()
$bmp.Save($Out, [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
"$($r.R - $r.L)x$($r.B - $r.T) -> $Out"
