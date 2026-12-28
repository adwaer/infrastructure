param(
    [string]$Configuration = 'Release',
    [string]$NatsServerPath
)

$ErrorActionPreference = 'Stop'
$repository = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$temp = Join-Path ([System.IO.Path]::GetTempPath()) ('cqrs-flow-' + [Guid]::NewGuid().ToString('N'))
$server = $null
$previousUrl = $env:NATS_TEST_URL
New-Item -ItemType Directory -Path $temp | Out-Null

try {
    if (-not $NatsServerPath) {
        $installed = Get-Command nats-server -ErrorAction SilentlyContinue
        if ($installed) {
            $NatsServerPath = $installed.Source
        } else {
            # AppVeyor's Windows x64 worker.
            $version = '2.15.4'
            $archive = Join-Path $temp 'nats.zip'
            $asset = "nats-server-v$version-windows-amd64.zip"
            Invoke-WebRequest -UseBasicParsing -Uri "https://github.com/nats-io/nats-server/releases/download/v$version/$asset" -OutFile $archive
            $expected = '77775B4A249EACEB3C582C3332CD8861AD0588FBDFAEF07107CACB8AB601530E'
            if ((Get-FileHash $archive -Algorithm SHA256).Hash -ne $expected) {
                throw 'NATS archive checksum does not match'
            }
            Expand-Archive $archive -DestinationPath $temp
            $NatsServerPath = (Get-ChildItem $temp -Recurse -Filter 'nats-server.exe' | Select-Object -First 1).FullName
        }
    }

    $listener = [System.Net.Sockets.TcpListener]::new([System.Net.IPAddress]::Loopback, 0)
    $listener.Start()
    $port = $listener.LocalEndpoint.Port
    $listener.Stop()
    $server = Start-Process -FilePath $NatsServerPath -ArgumentList @('-a', '127.0.0.1', '-p', "$port") -PassThru `
        -RedirectStandardOutput (Join-Path $temp 'nats.out.log') -RedirectStandardError (Join-Path $temp 'nats.err.log')
    $ready = $false
    for ($attempt = 0; $attempt -lt 50; $attempt++) {
        if ($server.HasExited) { throw 'NATS exited during startup' }
        $client = [System.Net.Sockets.TcpClient]::new()
        try {
            $client.Connect('127.0.0.1', $port)
            $ready = $true
            break
        } catch [System.Net.Sockets.SocketException] {
            Start-Sleep -Milliseconds 200
        } finally {
            $client.Dispose()
        }
    }
    if (-not $ready) { throw 'NATS did not become ready' }
    $env:NATS_TEST_URL = "nats://127.0.0.1:$port"

    & dotnet test (Join-Path $repository 'Infrastructure.sln') -c $Configuration
    if ($LASTEXITCODE -ne 0) { throw 'CQRS library tests failed' }
    & dotnet test (Join-Path $PSScriptRoot 'Cqrs.FlowTests/Cqrs.FlowTests.csproj') -c $Configuration
    if ($LASTEXITCODE -ne 0) { throw 'CQRS HTTP flow tests failed' }
} catch {
    $log = Join-Path $temp 'nats.err.log'
    if (Test-Path $log) { Get-Content $log | Write-Host }
    throw
} finally {
    if ($server -and -not $server.HasExited) {
        Stop-Process -Id $server.Id -Force
        $server.WaitForExit()
    }
    $env:NATS_TEST_URL = $previousUrl
    Remove-Item $temp -Recurse -Force
}
