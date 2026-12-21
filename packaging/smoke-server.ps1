[CmdletBinding()]
param([string]$Version='0.3.0',[string]$Dist=(Join-Path $PSScriptRoot 'out\dist'))
$ErrorActionPreference='Stop'
$work=Join-Path $env:RUNNER_TEMP ('uarms-server-'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
Expand-Archive -Path (Join-Path $Dist "UARMS-Server-$Version-win-x64.zip") -DestinationPath $work
$exe=Join-Path $work 'UARMS.Server.exe'
if (!(Test-Path $exe) -or !(Test-Path (Join-Path $work 'coreclr.dll'))) { throw 'Server executable/runtime missing.' }
$cert=$null
$app=$null
$keys=@('ASPNETCORE_ENVIRONMENT','DOTNET_ENVIRONMENT','ASPNETCORE_URLS','Database__Provider','ConnectionStrings__Uarms','AllowedHosts','Kestrel__Certificates__Default__Path','Kestrel__Certificates__Default__Password')
$old=@{}; foreach($key in $keys){$old[$key]=[Environment]::GetEnvironmentVariable($key,'Process')}
try {
    $cert=New-SelfSignedCertificate -DnsName localhost -CertStoreLocation Cert:\CurrentUser\My -KeyExportPolicy Exportable -NotAfter (Get-Date).AddDays(1)
    $password=[guid]::NewGuid().ToString('N')
    $secure=ConvertTo-SecureString $password -AsPlainText -Force
    $pfx=Join-Path $work 'smoke-test.pfx'
    Export-PfxCertificate -Cert $cert -FilePath $pfx -Password $secure | Out-Null
    # Trust only the ephemeral localhost certificate for this specific curl request.
    # Never add it to Windows Trusted Root (which can prompt interactively).
    $pem=Join-Path $work 'smoke-test-ca.pem'
    @('-----BEGIN CERTIFICATE-----',[Convert]::ToBase64String($cert.RawData,[Base64FormattingOptions]::InsertLineBreaks),'-----END CERTIFICATE-----') |
        Set-Content -Path $pem -Encoding ascii
    $listener=[Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback,0)
    $listener.Start()
    $port=([Net.IPEndPoint]$listener.LocalEndpoint).Port
    $listener.Stop()
    $env:ASPNETCORE_ENVIRONMENT='Development';$env:DOTNET_ENVIRONMENT='Development'
    $env:ASPNETCORE_URLS="https://localhost:$port"
    $env:Database__Provider='Sqlite';$env:ConnectionStrings__Uarms="Data Source=$(Join-Path $work 'smoke.db')"
    $env:AllowedHosts='localhost'
    $env:Kestrel__Certificates__Default__Path=$pfx
    $env:Kestrel__Certificates__Default__Password=$password
    $app=Start-Process -FilePath $exe -WorkingDirectory $work -PassThru -RedirectStandardOutput (Join-Path $work 'server.log') -RedirectStandardError (Join-Path $work 'server-error.log')
    $healthy=$false
    for($i=0;$i -lt 30;$i++){
        $app.Refresh()
        if($app.HasExited){break}
        try {
            $body=& curl.exe --noproxy '*' --cacert $pem --connect-timeout 2 --max-time 4 --fail --silent "https://localhost:$port/api/health"
            if($LASTEXITCODE -eq 0){
                $response=$body|ConvertFrom-Json
                if($response.status -eq 'ok' -and $response.application -eq 'UARMS'){$healthy=$true;break}
            }
            Start-Sleep -Seconds 1
        } catch { Start-Sleep -Seconds 1 }
    }
    if(!$healthy) {
        Get-Content (Join-Path $work 'server.log'),(Join-Path $work 'server-error.log') -ErrorAction SilentlyContinue
        throw 'Self-contained HTTPS server health check failed.'
    }
    Write-Host 'Self-contained server HTTPS health check passed.'
}
finally{
    if($app -and !$app.HasExited){Stop-Process -Id $app.Id -Force}
    foreach($key in $keys){[Environment]::SetEnvironmentVariable($key,$old[$key],'Process')}
    if($cert){
        Remove-Item "Cert:\CurrentUser\My\$($cert.Thumbprint)" -ErrorAction SilentlyContinue
    }
    # The temp folder contains a synthetic database and a short-lived test certificate.
    Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue
}
