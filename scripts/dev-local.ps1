<#
.SYNOPSIS
  Starts the local parking demo with PostgreSQL, the API and the web app.

.NOTES
  Start Docker Desktop first. Use -LiveOnly to display only AI readings, or -NoDocker to use an existing database
  and API settings from user-secrets or environment variables.
#>
param([switch]$NoDocker, [switch]$LiveOnly)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot

function New-LocalKey {
    $bytes = [byte[]]::new(32)
    $random = [Security.Cryptography.RandomNumberGenerator]::Create()
    try { $random.GetBytes($bytes) } finally { $random.Dispose() }
    [Convert]::ToBase64String($bytes)
}

foreach ($port in @(5249, 5184)) {
    $listener = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback, $port)
    try { $listener.Start() }
    catch { throw "Port $port is already in use. Stop the local app using it and run this script again." }
    finally { $listener.Stop() }
}

$apiSettings = @{
    ASPNETCORE_ENVIRONMENT = 'Development'
    DOTNET_ENVIRONMENT = 'Development'
    ParkingDemo__Enabled = if ($LiveOnly) { 'false' } else { 'true' }
}

if (-not $NoDocker) {
    $envFile = Join-Path $root 'infra/.env'
    if (-not (Test-Path -LiteralPath $envFile)) {
        [IO.File]::WriteAllText($envFile, "POSTGRES_PASSWORD=$(New-LocalKey)$([Environment]::NewLine)")
    }

    $compose = @('compose', '--env-file', $envFile, '-f', (Join-Path $root 'infra/docker-compose.yml'))
    $config = & docker @compose config --format json
    if ($LASTEXITCODE -ne 0) { throw 'Could not read the local Docker Compose configuration.' }
    $postgres = (ConvertFrom-Json -InputObject ($config -join [Environment]::NewLine)).services.postgres.environment
    & docker @compose up -d --wait
    if ($LASTEXITCODE -ne 0) { throw 'Could not start local PostgreSQL. Check that Docker is running and port 5432 is free.' }

    $password = [Uri]::EscapeDataString([string]$postgres.POSTGRES_PASSWORD)
    $apiSettings.DATABASE_URL = "postgresql://$($postgres.POSTGRES_USER):$password@127.0.0.1:5432/$($postgres.POSTGRES_DB)?sslmode=disable"
    if (-not $LiveOnly) {
        $apiSettings.Jwt__Key = New-LocalKey
        $apiSettings.Ingest__ApiKey = New-LocalKey
    }
}

$runApp = {
    param($Directory, $Project, $Url, $Settings)
    Set-Location -LiteralPath $Directory
    foreach ($entry in $Settings.GetEnumerator()) {
        [Environment]::SetEnvironmentVariable($entry.Key, $entry.Value, 'Process')
    }
    dotnet run --project $Project --no-launch-profile --urls $Url
    if ($LASTEXITCODE -ne 0) { throw "$Project exited with code $LASTEXITCODE." }
}

$apiUrl = 'http://localhost:5249'
$webUrl = 'http://localhost:5184'
$jobs = @()
try {
    $apiJob = Start-Job -Name 'PAKAR API' -ScriptBlock $runApp -ArgumentList $root, 'src/Pakar.Api', $apiUrl, $apiSettings
    $jobs += $apiJob
    $deadline = [DateTime]::UtcNow.AddMinutes(4)
    do {
        Receive-Job -Job $apiJob
        if ($apiJob.State -in 'Completed', 'Failed', 'Stopped') { throw 'The parking API stopped during startup.' }
        try {
            $ready = (Invoke-WebRequest -Uri "$apiUrl/health/ready" -UseBasicParsing -TimeoutSec 2).StatusCode -eq 200
        } catch { $ready = $false }
        if (-not $ready) { Start-Sleep -Seconds 1 }
    } until ($ready -or [DateTime]::UtcNow -ge $deadline)
    if (-not $ready) { throw 'The parking API did not become ready. Check the API output above.' }

    $jobs += Start-Job -Name 'PAKAR Web' -ScriptBlock $runApp -ArgumentList $root, 'src/Pakar.Web', $webUrl, @{}
    Write-Host "API ready at $apiUrl. Starting the web app at $webUrl. Press Ctrl+C to stop the apps."
    while (-not (Wait-Job -Job $jobs -Any -Timeout 1)) { Receive-Job -Job $jobs }
    Receive-Job -Job $jobs
    throw 'A parking app stopped. Check the output above.'
} finally {
    if ($jobs.Count -gt 0) {
        Stop-Job -Job $jobs
        Remove-Job -Job $jobs
    }
}
