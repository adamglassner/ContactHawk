# Removes the ContactHawk Server Windows service set up by Install-Service.ps1.
# Your data in C:\ProgramData\ContactHawk Server is kept unless you add -DeleteData.
# (If you used the Setup installer, uninstall from Settings > Apps or the Start Menu instead.)
param([switch]$DeleteData)
$ErrorActionPreference = 'SilentlyContinue'
if (-not ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    $extra = if ($DeleteData) { ' -DeleteData' } else { '' }
    Start-Process powershell -Verb RunAs -ArgumentList "-ExecutionPolicy Bypass -File `"$PSCommandPath`"$extra"
    exit
}
Stop-Service ContactHawkServer -Force
Start-Sleep -Seconds 2
sc.exe delete ContactHawkServer | Out-Null
Remove-NetFirewallRule -DisplayName 'ContactHawk Server'
Remove-Item (Join-Path $env:ProgramFiles 'ContactHawk Server') -Recurse -Force
$data = Join-Path $env:ProgramData 'ContactHawk Server'
if ($DeleteData) {
    Remove-Item $data -Recurse -Force
    Write-Host "ContactHawk Server and its data were removed."
} else {
    Write-Host "ContactHawk Server removed. Your data is still in $data (run with -DeleteData to remove it too)."
}
