param([string]$Media, [string]$DataDir)
# QA helper: launch the debug build on an isolated data folder with a media argument and accept the resume prompt.
$env:MK_DATA_DIR = $DataDir
Get-Process MKPlayer -ErrorAction SilentlyContinue | % { $_.CloseMainWindow() | Out-Null; $_.WaitForExit(8000) | Out-Null }
$p = Start-Process -PassThru (Join-Path $PSScriptRoot "..\src\MKPlayer\bin\Debug\net10.0-windows\MKPlayer.exe") -ArgumentList "`"$Media`""
Start-Sleep 5
Add-Type -AssemblyName UIAutomationClient
$root = [System.Windows.Automation.AutomationElement]::FromHandle($p.MainWindowHandle)
$w = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Window)
$dlg = $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $w)
if ($dlg) {
  $b = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, "Tiếp tục xem")
  $btn = $dlg.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $b)
  if ($btn) { $btn.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke(); "resume prompt accepted" }
}
Start-Sleep 3
$p.Id
