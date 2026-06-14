$ErrorActionPreference = 'Stop'

$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
$principal = New-Object Security.Principal.WindowsPrincipal($identity)
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw "Please run PowerShell as Administrator, then execute this script again."
}

$ourGuid = '{0EBD97B2-9120-4665-A447-6A3B64510E21}'
$composerGuid = '{1A49690A-CC1F-4C81-9B96-303C52F14AC3}'
$inspectionGuid = '{4ce26566-12af-4c5a-a1ac-e5ed72a3e0c8}'

Write-Host "Disabling all per-user SolidWorks startup add-ins..."
Get-ChildItem 'HKCU:\Software\SolidWorks\AddInsStartup' -ErrorAction SilentlyContinue | ForEach-Object {
    Set-ItemProperty -Path $_.PSPath -Name '(default)' -Value 0 -Type DWord -ErrorAction SilentlyContinue
}

Write-Host "Removing Drawing Check Assistant machine registration..."
Remove-Item -Path "HKLM:\SOFTWARE\SolidWorks\AddIns\$ourGuid" -Recurse -Force -ErrorAction SilentlyContinue
Remove-Item -Path "HKLM:\SOFTWARE\Classes\CLSID\$ourGuid" -Recurse -Force -ErrorAction SilentlyContinue
Remove-Item -Path 'HKLM:\SOFTWARE\Classes\DrawingCheckAssistant.AddIn' -Recurse -Force -ErrorAction SilentlyContinue
Remove-Item -Path "HKCU:\Software\SolidWorks\AddInsStartup\$ourGuid" -Recurse -Force -ErrorAction SilentlyContinue
Remove-Item -Path "HKCU:\Software\SolidWorks\AddIns\$ourGuid" -Recurse -Force -ErrorAction SilentlyContinue
Remove-Item -Path "HKCU:\Software\Classes\CLSID\$ourGuid" -Recurse -Force -ErrorAction SilentlyContinue
Remove-Item -Path 'HKCU:\Software\Classes\DrawingCheckAssistant.AddIn' -Recurse -Force -ErrorAction SilentlyContinue

Write-Host "Disabling Composer add-in load flag..."
Set-ItemProperty -Path "HKLM:\SOFTWARE\SolidWorks\AddIns\$composerGuid" -Name '(default)' -Value 0 -Type DWord -ErrorAction SilentlyContinue
Remove-Item -Path "HKCU:\Software\SolidWorks\AddInsStartup\$composerGuid" -Recurse -Force -ErrorAction SilentlyContinue

Write-Host "Disabling Inspection add-in load flag..."
Set-ItemProperty -Path "HKLM:\SOFTWARE\SolidWorks\SolidWorks 2022\Addins\$inspectionGuid" -Name '(default)' -Value 0 -Type DWord -ErrorAction SilentlyContinue
Remove-Item -Path "HKCU:\Software\SolidWorks\AddInsStartup\$inspectionGuid" -Recurse -Force -ErrorAction SilentlyContinue

Write-Host "Repair complete."
Write-Host "Restart SolidWorks. If prompted about Inspection, choose No / Disable."
