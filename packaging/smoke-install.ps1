[CmdletBinding()]
param([string]$Version='0.3.0',[string]$Dist=(Join-Path $PSScriptRoot 'out\dist'))
$ErrorActionPreference='Stop'
$setup=Join-Path $Dist "UARMS-Desktop-Setup-$Version-win-x64.exe"
$install=Join-Path $env:RUNNER_TEMP ('uarms-install-'+[guid]::NewGuid().ToString('N'))
$log=Join-Path $env:RUNNER_TEMP 'uarms-setup-smoke.log'
$proc=Start-Process -FilePath $setup -ArgumentList @('/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART',('/DIR="'+$install+'"'),('/LOG="'+$log+'"')) -Wait -PassThru
if ($proc.ExitCode -ne 0) { throw "Setup returned $($proc.ExitCode)" }
$exe=Join-Path $install 'UARMS.Desktop.exe'
if (!(Test-Path $exe) -or !(Test-Path (Join-Path $install 'coreclr.dll'))) { throw 'Installed application/runtime missing.' }
$app=Start-Process -FilePath $exe -WorkingDirectory $install -PassThru
try {
    Start-Sleep -Seconds 5
    $app.Refresh()
    if($app.HasExited) { throw "Desktop application exited at startup: $($app.ExitCode)" }
    Write-Host 'Installed desktop app started successfully.'
}
finally { if (!$app.HasExited) { Stop-Process -Id $app.Id -Force } }
$uninstall=Join-Path $install 'unins000.exe'
$p=Start-Process -FilePath $uninstall -ArgumentList '/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART' -Wait -PassThru
if ($p.ExitCode -ne 0 -or (Test-Path $exe)) { throw 'Uninstall smoke test failed.' }
Write-Host 'Installer and uninstall smoke tests passed.'
