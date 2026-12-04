<#
  One-time setup of the CopilotView agent on this Windows PC. Run it by double-clicking "Instalar CopilotView.cmd"
  (it asks Windows for administrator rights, which the firewall rule needs; you approve the prompt).

  It does exactly two things:
   1. a Windows Firewall rule "CopilotView agent": inbound TCP 8766 for PhoneBoxAgent.exe, only from the local
      subnet (your own Wi-Fi/LAN), on Private and Public networks (home Wi-Fi is often marked Public). Without it
      Windows silently blocks the phone and the panel stays offline.
   2. a "CopilotView" shortcut on the Desktop that runs start-copilotview.ps1.
  It starts nothing at Windows login; the agent's tray menu has "Start with Windows" if you want that.
  Remove everything with: .\install-copilotview.ps1 -Remove
#>
param(
  [string]$Dir = 'E:\ProjetosCode\CopilotView-dev',
  [switch]$Remove
)
$ErrorActionPreference = 'Stop'
$admin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $admin) {
  $argList = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$PSCommandPath`"", '-Dir', "`"$Dir`"") + $(if ($Remove) { '-Remove' })
  Start-Process powershell -Verb RunAs -ArgumentList $argList
  exit
}
$exe = Join-Path $Dir 'app\PhoneBoxAgent.exe'
$rule = 'CopilotView agent'
$lnk = Join-Path ([Environment]::GetFolderPath('Desktop')) 'CopilotView.lnk'
try {
  if ($Remove) {
    Get-NetFirewallRule -DisplayName $rule -ErrorAction SilentlyContinue | Remove-NetFirewallRule
    Remove-Item -LiteralPath $lnk -ErrorAction SilentlyContinue
    Write-Host 'Removed the firewall rule and the Desktop shortcut.'
  } else {
    if (-not (Test-Path -LiteralPath $exe)) { throw "Agent not found: $exe" }
    Get-NetFirewallRule -DisplayName $rule -ErrorAction SilentlyContinue | Remove-NetFirewallRule
    New-NetFirewallRule -DisplayName $rule -Direction Inbound -Action Allow -Protocol TCP -LocalPort 8766 `
      -Program $exe -Profile Private, Public -RemoteAddress LocalSubnet | Out-Null
    $start = Join-Path $PSScriptRoot 'start-copilotview.ps1'
    $sh = (New-Object -ComObject WScript.Shell).CreateShortcut($lnk)
    $sh.TargetPath = (Get-Command powershell.exe).Source
    $sh.Arguments = "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File `"$start`" -Dir `"$Dir`""
    $sh.WorkingDirectory = $Dir
    $sh.IconLocation = "$exe,0"
    $sh.Description = 'Start the CopilotView agent'
    $sh.Save()
    Write-Host 'Done: firewall rule added and "CopilotView" shortcut created on the Desktop.'
  }
} catch { Write-Host "Failed: $($_.Exception.Message)" -ForegroundColor Red }
Read-Host 'Enter to close'
