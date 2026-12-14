param([int]$ProcessId, [string]$Out, [int]$Width = 0, [int]$Height = 0)
# QA helper: resize (optional) and capture a top-level window with PrintWindow, independent of z-order.
# Dialogs and popups (menus, tooltips) of the same process are drawn on top, so modal prompts show up.
Add-Type -AssemblyName System.Drawing
Add-Type @"
using System; using System.Collections.Generic; using System.Runtime.InteropServices;
public static class Win {
  delegate bool EnumProc(IntPtr h, IntPtr l);
  [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc p, IntPtr l);
  [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
  [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
  // Visible top-level windows of a process, topmost last so later ones paint over earlier ones.
  public static List<IntPtr> Others(uint pid, IntPtr main) {
    var o = new List<IntPtr>();
    EnumWindows((h, l) => { uint p; GetWindowThreadProcessId(h, out p); if (p == pid && h != main && IsWindowVisible(h)) o.Insert(0, h); return true; }, IntPtr.Zero);
    return o;
  }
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
# Main window first, then its dialogs/popups; the canvas grows to fit popups that overflow the window.
$parts = @($h) + @([Win]::Others($p.Id, $h)) | ForEach-Object {
  $or = New-Object Win+RECT
  [Win]::GetWindowRect($_, [ref]$or) | Out-Null
  if ($or.R -gt $or.L -and $or.B -gt $or.T) { [pscustomobject]@{ H = $_; R = $or } }
}
$L = [int]($parts.R.L | Measure-Object -Minimum).Minimum; $T = [int]($parts.R.T | Measure-Object -Minimum).Minimum
$cw = [int]($parts.R.R | Measure-Object -Maximum).Maximum - $L; $ch = [int]($parts.R.B | Measure-Object -Maximum).Maximum - $T
$bmp = New-Object System.Drawing.Bitmap $cw, $ch
$g = [System.Drawing.Graphics]::FromImage($bmp)
foreach ($part in $parts) {
  $w = $part.R.R - $part.R.L; $hh = $part.R.B - $part.R.T
  $img = New-Object System.Drawing.Bitmap $w, $hh
  $pg = [System.Drawing.Graphics]::FromImage($img); $pdc = $pg.GetHdc()
  [Win]::PrintWindow($part.H, $pdc, 2) | Out-Null
  $pg.ReleaseHdc($pdc); $pg.Dispose()
  $g.DrawImage($img, $part.R.L - $L, $part.R.T - $T, $w, $hh); $img.Dispose()
}
$g.Dispose()
$bmp.Save($Out, [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
"$($cw)x$($ch) -> $Out"
