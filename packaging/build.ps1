[CmdletBinding()]
param(
    [string]$Version = '0.3.0',
    [string]$OutputDirectory = (Join-Path $PSScriptRoot 'out'),
    [string]$InnoCompiler
)
$ErrorActionPreference = 'Stop'
if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw 'Use major.minor.patch.' }
$root = Split-Path -Parent $PSScriptRoot
$OutputDirectory = [IO.Path]::GetFullPath($OutputDirectory)
$stage = Join-Path $OutputDirectory ('stage-'+[guid]::NewGuid().ToString('N'))
$desktop = Join-Path $stage 'desktop-publish'
$server = Join-Path $stage 'server-publish'
$dist = Join-Path $OutputDirectory 'dist'
New-Item -ItemType Directory -Force -Path $desktop,$server,$dist | Out-Null
if (!$InnoCompiler) {
    $command = Get-Command ISCC.exe -ErrorAction SilentlyContinue
    if ($command) { $InnoCompiler = $command.Source }
    else { $InnoCompiler = Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe' }
}
if (!(Test-Path -LiteralPath $InnoCompiler -PathType Leaf)) { throw 'Install Inno Setup 6.3+ on the build machine only.' }

function Invoke-Publish([string]$Project,[string]$Destination) {
    dotnet publish (Join-Path $root $Project) -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -p:PublishTrimmed=false "-p:Version=$Version" -o $Destination
    if ($LASTEXITCODE -ne 0) { throw "Publish failed: $Project" }
    if (!(Test-Path (Join-Path $Destination 'coreclr.dll'))) { throw 'Self-contained runtime missing.' }
}
Invoke-Publish 'src/UARMS.Desktop/UARMS.Desktop.csproj' $desktop
Invoke-Publish 'src/UARMS.Server/UARMS.Server.csproj' $server
if (!(Test-Path (Join-Path $desktop 'UARMS.Desktop.exe')) -or !(Test-Path (Join-Path $server 'UARMS.Server.exe'))) { throw 'Published executable missing.' }

& $InnoCompiler "/DAppVersion=$Version" "/DPublishDir=$desktop" "/O$dist" (Join-Path $PSScriptRoot 'UARMS.iss')
if ($LASTEXITCODE -ne 0) { throw 'Installer compilation failed.' }
$setup = Join-Path $dist "UARMS-Desktop-Setup-$Version-win-x64.exe"
if (!(Test-Path $setup)) { throw 'Installer missing.' }
Copy-Item (Join-Path $PSScriptRoot 'Start-UarmsServer.ps1') $server -Force
Copy-Item (Join-Path $root 'docs/windows-installation.md') (Join-Path $server 'README.md') -Force
$serverZip = Join-Path $dist "UARMS-Server-$Version-win-x64.zip"
Compress-Archive -Path (Join-Path $server '*') -DestinationPath $serverZip -Force
@($setup,$serverZip) | ForEach-Object {
    $h = Get-FileHash -Algorithm SHA256 -LiteralPath $_
    "$($h.Hash.ToLowerInvariant())  $([IO.Path]::GetFileName($_))"
} | Set-Content -Path (Join-Path $dist 'SHA256SUMS.txt') -Encoding ascii
Get-ChildItem $dist | Select-Object Name,Length
