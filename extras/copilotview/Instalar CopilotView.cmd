@echo off
rem One-time setup: firewall rule for the phone + Desktop shortcut. Asks for administrator rights.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0install-copilotview.ps1"
