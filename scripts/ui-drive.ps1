param([int]$ProcessId, [string[]]$Steps)
# QA helper: drives MK Player through UI Automation. Step forms:
#   click:<Name>   invoke/toggle/select element by automation name
#   key:<keys>     SendKeys to the window (e.g. ^t, {F11}, {ESC})
#   wait:<ms>
#   read:<AutomationId|Name>  prints element name/value
#   state:<Name>   prints toggle state
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Windows.Forms
Add-Type @"
using System; using System.Runtime.InteropServices;
public static class Fg { [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h); [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int c); }
"@
$p = Get-Process -Id $ProcessId
[Fg]::ShowWindow($p.MainWindowHandle, 9) | Out-Null
$root = [System.Windows.Automation.AutomationElement]::FromHandle($p.MainWindowHandle)
function Find($name) {
  $c1 = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $name)
  $c2 = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::AutomationIdProperty, $name)
  $or = New-Object System.Windows.Automation.OrCondition($c1, $c2)
  $all = $root.FindAll([System.Windows.Automation.TreeScope]::Descendants, $or)
  $o = $null
  foreach ($e in $all) { if (-not $e.Current.IsOffscreen) { if ($e.Current.IsControlElement -and ($e.GetSupportedPatterns().Count -gt 0)) { return $e }; if ($null -eq $o) { $o = $e } } }
  if ($null -ne $o) { return $o }
  if ($all.Count -gt 0) { return $all[0] }
  return $null
}
foreach ($step in $Steps) {
  $kind, $arg = $step.Split(':', 2)
  switch ($kind) {
    'wait' { Start-Sleep -Milliseconds ([int]$arg) }
    'key' { [Fg]::SetForegroundWindow($p.MainWindowHandle) | Out-Null; Start-Sleep -Milliseconds 150; [System.Windows.Forms.SendKeys]::SendWait($arg); "key $arg" }
    default {
      $e = Find $arg
      if ($null -eq $e) { "MISSING $arg"; continue }
      if ($kind -eq 'read') { $v = $null; if ($e.TryGetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern, [ref]$v)) { "$arg = $($v.Current.Value)" } else { "$arg = $($e.Current.Name)" }; continue }
      if ($kind -eq 'state') { $t = $null; if ($e.TryGetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern, [ref]$t)) { "$arg toggle=$($t.Current.ToggleState)" } else { $s=$null; if ($e.TryGetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern, [ref]$s)) { "$arg selected=$($s.Current.IsSelected)" } else { "$arg enabled=$($e.Current.IsEnabled)" } }; continue }
      $pat = $null
      if ($e.TryGetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern, [ref]$pat)) { $pat.Invoke(); "invoked $arg" }
      elseif ($e.TryGetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern, [ref]$pat)) { $pat.Toggle(); "toggled $arg" }
      elseif ($e.TryGetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern, [ref]$pat)) { $pat.Select(); "selected $arg" }
      else { "no pattern $arg" }
    }
  }
}
