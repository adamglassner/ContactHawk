# Installs ContactHawk Server as a Windows service that starts with Windows.
# Right-click → Run with PowerShell (it asks for administrator rights). Data: C:\ProgramData\ContactHawk Server
$ErrorActionPreference = 'Stop'
if (-not ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    Start-Process powershell -Verb RunAs -ArgumentList "-ExecutionPolicy Bypass -File `"$PSCommandPath`""
    exit
}
$dest = Join-Path $env:ProgramFiles 'ContactHawk Server'
$data = Join-Path $env:ProgramData 'ContactHawk Server'
New-Item -ItemType Directory -Force $dest, $data | Out-Null
if (Get-Service ContactHawkServer -ErrorAction SilentlyContinue) { Stop-Service ContactHawkServer -Force; Start-Sleep 2 }
Copy-Item (Join-Path $PSScriptRoot 'ContactHawkServer.exe') $dest -Force
Copy-Item (Join-Path $PSScriptRoot 'wwwroot') $dest -Recurse -Force
$settings = Join-Path $dest 'appsettings.json'
if (-not (Test-Path $settings)) {
    @{ ContactHawk = @{ Port = 8592; DataFolder = $data } } | ConvertTo-Json | Set-Content $settings -Encoding UTF8
}
if (-not (Get-Service ContactHawkServer -ErrorAction SilentlyContinue)) {
    sc.exe create ContactHawkServer binPath= "`"$dest\ContactHawkServer.exe`"" start= delayed-auto DisplayName= "ContactHawk Server" | Out-Null
    sc.exe description ContactHawkServer "Contacts sync, shared address books and CardDAV for ContactHawk (web panel on port 8592)." | Out-Null
}
# Restart it if it stops unexpectedly (and when restarted from the web panel)
sc.exe failure ContactHawkServer reset= 86400 actions= restart/3000/restart/3000/restart/10000 | Out-Null
sc.exe failureflag ContactHawkServer 1 | Out-Null
if (-not (Get-NetFirewallRule -DisplayName 'ContactHawk Server' -ErrorAction SilentlyContinue)) {
    New-NetFirewallRule -DisplayName 'ContactHawk Server' -Direction Inbound -Protocol TCP -LocalPort 8592 -Action Allow -Profile Private,Domain | Out-Null
}
Start-Service ContactHawkServer
Write-Host "ContactHawk Server is installed and running. Opening the web panel..."
Start-Process 'http://localhost:8592'
