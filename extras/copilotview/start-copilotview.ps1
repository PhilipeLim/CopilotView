<#
  Starts the CopilotView agent (the PC side of the panel) in one click. Does nothing when it is already running.
  The phone finds the PC by itself on the same Wi-Fi once the agent runs (and the firewall rule from
  install-copilotview.ps1 is in place); no adb, no cable.

  .\start-copilotview.ps1
#>
param(
  [string]$Dir = 'E:\ProjetosCode\CopilotView-dev',   # holds app\PhoneBoxAgent.exe and config.json (outside git)
  [int]$Port = 18765
)
$exe = Join-Path $Dir 'app\PhoneBoxAgent.exe'
$cfg = Join-Path $Dir 'config.json'
if (-not (Test-Path -LiteralPath $exe)) { Write-Host "Agent not found: $exe (see extras\copilotview\README.md, 'Install on Windows')"; Read-Host 'Enter to close'; exit 1 }
if (Get-Process -Name 'PhoneBoxAgent' -ErrorAction SilentlyContinue) { Write-Host 'CopilotView agent is already running.'; Start-Sleep 2; exit 0 }
Start-Process -FilePath $exe -ArgumentList @('--config', "`"$cfg`"", '--port', $Port) -WorkingDirectory (Split-Path $exe) -WindowStyle Hidden
Write-Host 'CopilotView agent started (tray icon near the clock).'
Start-Sleep 2
