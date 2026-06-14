$ErrorActionPreference = 'Stop'

$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
$principal = New-Object Security.Principal.WindowsPrincipal($identity)
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw "Please run PowerShell as Administrator, then execute this script again."
}

$guid = '{0EBD97B2-9120-4665-A447-6A3B64510E21}'

Remove-Item -Path "HKLM:\SOFTWARE\SolidWorks\AddIns\$guid" -Recurse -Force -ErrorAction SilentlyContinue
Remove-Item -Path "HKCU:\Software\SolidWorks\AddInsStartup\$guid" -Recurse -Force -ErrorAction SilentlyContinue
Remove-Item -Path "HKLM:\SOFTWARE\Classes\CLSID\$guid" -Recurse -Force -ErrorAction SilentlyContinue
Remove-Item -Path 'HKLM:\SOFTWARE\Classes\DrawingCheckAssistant.AddIn' -Recurse -Force -ErrorAction SilentlyContinue

Write-Host "Unregistered machine-wide SolidWorks add-in: Drawing Check Assistant"
