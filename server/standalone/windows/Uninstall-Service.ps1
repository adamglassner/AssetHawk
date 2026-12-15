# Removes the AssetHawk Server Windows service set up by Install-Service.ps1.
# Your data in C:\ProgramData\AssetHawk Server is kept unless you add -DeleteData.
# (If you used the Setup installer, uninstall from Settings > Apps or the Start Menu instead.)
param([switch]$DeleteData)
$ErrorActionPreference = 'SilentlyContinue'
if (-not ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    $extra = if ($DeleteData) { ' -DeleteData' } else { '' }
    Start-Process powershell -Verb RunAs -ArgumentList "-ExecutionPolicy Bypass -File `"$PSCommandPath`"$extra"
    exit
}
Stop-Service AssetHawkServer -Force
Start-Sleep -Seconds 2
sc.exe delete AssetHawkServer | Out-Null
Remove-NetFirewallRule -DisplayName 'AssetHawk Server'
Remove-Item (Join-Path $env:ProgramFiles 'AssetHawk Server') -Recurse -Force
$data = Join-Path $env:ProgramData 'AssetHawk Server'
if ($DeleteData) {
    Remove-Item $data -Recurse -Force
    Write-Host "AssetHawk Server and its data were removed."
} else {
    Write-Host "AssetHawk Server removed. Your data is still in $data (run with -DeleteData to remove it too)."
}
