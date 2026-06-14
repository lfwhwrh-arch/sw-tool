$ErrorActionPreference = 'Stop'

$dll = Join-Path $PSScriptRoot 'bin\Release\DrawingCheckAssistant.dll'
if (-not (Test-Path $dll)) {
    throw "Add-in DLL not found: $dll. Build Release first."
}

$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
$principal = New-Object Security.Principal.WindowsPrincipal($identity)
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw "Please run PowerShell as Administrator, then execute this script again."
}

$guid = '{0EBD97B2-9120-4665-A447-6A3B64510E21}'
$assembly = [Reflection.Assembly]::LoadFile($dll)
$assemblyName = $assembly.FullName
$runtimeVersion = $assembly.ImageRuntimeVersion
$codeBase = (New-Object System.Uri($dll)).AbsoluteUri

$clsidRoot = "HKLM:\SOFTWARE\Classes\CLSID\$guid"
New-Item -Path $clsidRoot -Force | Out-Null
Set-ItemProperty -Path $clsidRoot -Name '(default)' -Value 'DrawingCheckAssistant.AddIn.DrawingCheckAddIn'

New-Item -Path "$clsidRoot\InprocServer32" -Force | Out-Null
Set-ItemProperty -Path "$clsidRoot\InprocServer32" -Name '(default)' -Value 'mscoree.dll'
Set-ItemProperty -Path "$clsidRoot\InprocServer32" -Name 'ThreadingModel' -Value 'Both'
Set-ItemProperty -Path "$clsidRoot\InprocServer32" -Name 'Class' -Value 'DrawingCheckAssistant.AddIn.DrawingCheckAddIn'
Set-ItemProperty -Path "$clsidRoot\InprocServer32" -Name 'Assembly' -Value $assemblyName
Set-ItemProperty -Path "$clsidRoot\InprocServer32" -Name 'RuntimeVersion' -Value $runtimeVersion
Set-ItemProperty -Path "$clsidRoot\InprocServer32" -Name 'CodeBase' -Value $codeBase

New-Item -Path "$clsidRoot\ProgId" -Force | Out-Null
Set-ItemProperty -Path "$clsidRoot\ProgId" -Name '(default)' -Value 'DrawingCheckAssistant.AddIn'

New-Item -Path 'HKLM:\SOFTWARE\Classes\DrawingCheckAssistant.AddIn\CLSID' -Force | Out-Null
Set-ItemProperty -Path 'HKLM:\SOFTWARE\Classes\DrawingCheckAssistant.AddIn\CLSID' -Name '(default)' -Value $guid

New-Item -Path "HKLM:\SOFTWARE\SolidWorks\AddIns\$guid" -Force | Out-Null
Set-ItemProperty -Path "HKLM:\SOFTWARE\SolidWorks\AddIns\$guid" -Name '(default)' -Value 1 -Type DWord
Set-ItemProperty -Path "HKLM:\SOFTWARE\SolidWorks\AddIns\$guid" -Name 'Title' -Value 'Drawing Check Assistant'
Set-ItemProperty -Path "HKLM:\SOFTWARE\SolidWorks\AddIns\$guid" -Name 'Description' -Value 'SolidWorks drawing release checker.'

New-Item -Path "HKCU:\Software\SolidWorks\AddInsStartup\$guid" -Force | Out-Null
Set-ItemProperty -Path "HKCU:\Software\SolidWorks\AddInsStartup\$guid" -Name '(default)' -Value 1 -Type DWord

Write-Host "Registered machine-wide SolidWorks add-in: Drawing Check Assistant"
Write-Host "Restart SolidWorks, then open Tools -> Add-Ins."
