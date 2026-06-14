$ErrorActionPreference = 'Stop'

$guid = '{0EBD97B2-9120-4665-A447-6A3B64510E21}'

Remove-Item -Path "HKCU:\Software\SolidWorks\AddIns\$guid" -Recurse -Force -ErrorAction SilentlyContinue
Remove-Item -Path "HKCU:\Software\SolidWorks\AddInsStartup\$guid" -Recurse -Force -ErrorAction SilentlyContinue
Remove-Item -Path "HKCU:\Software\Classes\CLSID\$guid" -Recurse -Force -ErrorAction SilentlyContinue
Remove-Item -Path 'HKCU:\Software\Classes\DrawingCheckAssistant.AddIn' -Recurse -Force -ErrorAction SilentlyContinue

Write-Host "Unregistered per-user SolidWorks add-in: Drawing Check Assistant"
