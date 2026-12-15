# Installs AssetHawk Server as a Windows service that starts with Windows.
# Right-click → Run with PowerShell (it asks for administrator rights). Data: C:\ProgramData\AssetHawk Server
$ErrorActionPreference = 'Stop'
if (-not ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    Start-Process powershell -Verb RunAs -ArgumentList "-ExecutionPolicy Bypass -File `"$PSCommandPath`""
    exit
}
$dest = Join-Path $env:ProgramFiles 'AssetHawk Server'
$data = Join-Path $env:ProgramData 'AssetHawk Server'
New-Item -ItemType Directory -Force $dest, $data | Out-Null
if (Get-Service AssetHawkServer -ErrorAction SilentlyContinue) { Stop-Service AssetHawkServer -Force; Start-Sleep 2 }
Copy-Item (Join-Path $PSScriptRoot 'AssetHawkServer.exe') $dest -Force
Copy-Item (Join-Path $PSScriptRoot 'wwwroot') $dest -Recurse -Force
$settings = Join-Path $dest 'appsettings.json'
if (-not (Test-Path $settings)) {
    @{ AssetHawk = @{ Port = 8594; DataFolder = $data } } | ConvertTo-Json | Set-Content $settings -Encoding UTF8
}
if (-not (Get-Service AssetHawkServer -ErrorAction SilentlyContinue)) {
    sc.exe create AssetHawkServer binPath= "`"$dest\AssetHawkServer.exe`"" start= delayed-auto DisplayName= "AssetHawk Server" | Out-Null
    sc.exe description AssetHawkServer "Shared asset list for AssetHawk (web panel on port 8594)." | Out-Null
}
# Restart it if it stops unexpectedly (and when restarted from the web panel)
sc.exe failure AssetHawkServer reset= 86400 actions= restart/3000/restart/3000/restart/10000 | Out-Null
sc.exe failureflag AssetHawkServer 1 | Out-Null
if (-not (Get-NetFirewallRule -DisplayName 'AssetHawk Server' -ErrorAction SilentlyContinue)) {
    New-NetFirewallRule -DisplayName 'AssetHawk Server' -Direction Inbound -Protocol TCP -LocalPort 8594 -Action Allow -Profile Private,Domain | Out-Null
}
Start-Service AssetHawkServer
Write-Host "AssetHawk Server is installed and running. Opening the web panel..."
Start-Process 'http://localhost:8594'
