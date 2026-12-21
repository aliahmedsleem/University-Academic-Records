[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][ValidatePattern('^[A-Za-z0-9.-]+$')][string]$ServerName,
    [Parameter(Mandatory=$true)][string]$CertificatePath,
    [ValidateRange(1024,65535)][int]$Port=7243,
    [string]$DatabasePath=(Join-Path $env:LOCALAPPDATA 'UARMS.Server\Data\uarms.db'),
    [switch]$InitializeAdmin
)
$ErrorActionPreference='Stop'
$exe=Join-Path $PSScriptRoot 'UARMS.Server.exe'
if (!(Test-Path -LiteralPath $exe -PathType Leaf)) { throw 'Server executable missing; extract the complete server ZIP.' }
$cert=(Resolve-Path -LiteralPath $CertificatePath).Path
$db=[IO.Path]::GetFullPath($DatabasePath)
if ($db.Contains(';') -or $db.Contains('"')) { throw 'Use a database path without semicolons or quotation marks.' }
New-Item -ItemType Directory -Force -Path (Split-Path -Parent $db) | Out-Null
$secure=Read-Host 'Server certificate PFX password' -AsSecureString
$secret=[Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure)
$vars=@('ASPNETCORE_ENVIRONMENT','ASPNETCORE_URLS','DOTNET_ENVIRONMENT','Database__Provider','ConnectionStrings__Uarms','AllowedHosts','Kestrel__Certificates__Default__Path','Kestrel__Certificates__Default__Password')
$old=@{}
foreach ($name in $vars) { $old[$name]=[Environment]::GetEnvironmentVariable($name,'Process') }
Push-Location $PSScriptRoot
try {
    # This version intentionally remains a controlled development/pilot deployment.
    $env:ASPNETCORE_ENVIRONMENT='Development'
    $env:DOTNET_ENVIRONMENT='Development'
    $env:ASPNETCORE_URLS="https://0.0.0.0:$Port"
    $env:Database__Provider='Sqlite'
    $env:ConnectionStrings__Uarms="Data Source=$db"
    $env:AllowedHosts="$ServerName;localhost"
    $env:Kestrel__Certificates__Default__Path=$cert
    $env:Kestrel__Certificates__Default__Password=[Runtime.InteropServices.Marshal]::PtrToStringBSTR($secret)
    if ($InitializeAdmin) { & $exe --initialize-admin }
    else {
        Write-Host "Client address: https://${ServerName}:$Port"
        Write-Host "Database: $db"
        & $exe
    }
    if ($LASTEXITCODE -ne 0) { throw "Server exited with code $LASTEXITCODE" }
}
finally {
    foreach ($name in $vars) { [Environment]::SetEnvironmentVariable($name,$old[$name],'Process') }
    [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($secret)
    Pop-Location
}
