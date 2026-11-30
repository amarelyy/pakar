<#
.SYNOPSIS
  Runs the API and the web app on this computer against the test database of infra/vm/.env. Prints no secret.
.DESCRIPTION
  Web: http://localhost:5184   API: http://localhost:5249   Stop with Ctrl+C.
  The AI worker is not started; use detection on the video monitor or enter free spaces by hand to see live values.
  Predictions need artifacts/local/local-model.onnx and .json, trained for the zones of the test database.
.EXAMPLE
  ./scripts/dev-test-db.ps1
#>
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

function Read-Settings($path) {
    $values = @{}
    if (Test-Path $path) {
        foreach ($line in Get-Content $path) {
            if ($line -match '^([A-Za-z_]+)=(.*)$') { $values[$Matches[1]] = $Matches[2] }
        }
    }
    return $values
}

$settings = Read-Settings "infra/vm/.env"
if (-not $settings["DATABASE_URL"]) { throw "infra/vm/.env needs DATABASE_URL of a test database." }
$production = (Read-Settings "infra/vm/.env.production")["DATABASE_URL"]
if ($production -and $settings["DATABASE_URL"] -eq $production) { throw "infra/vm/.env points at production. Use a test database." }

foreach ($name in "DATABASE_URL", "Jwt__Key", "Ingest__ApiKey", "Admin__Email", "Admin__Password") {
    Set-Item "env:$name" $settings[$name]
}
$env:ASPNETCORE_ENVIRONMENT = "Development"
$env:Database__ApplyMigrationsOnStartup = "false"
$env:Video__Root = Join-Path $root "artifacts/vm-assets/videos"
$model = Join-Path $root "artifacts/local/local-model.onnx"
if (Test-Path $model) { $env:Prediction__ModelPath = $model }

dotnet build Pakar.slnx --nologo -v q
if ($LASTEXITCODE -ne 0) { throw "The build failed." }

$env:ASPNETCORE_URLS = "http://localhost:5249"
$api = Start-Process dotnet -ArgumentList "run", "--no-build", "--no-launch-profile", "--project", "src/Pakar.Api" -PassThru -NoNewWindow
try {
    $env:ASPNETCORE_URLS = "http://localhost:5184"
    Write-Host "`nOpen http://localhost:5184 (Ctrl+C stops both)`n"
    dotnet run --no-build --no-launch-profile --project src/Pakar.Web
}
finally {
    taskkill /T /F /PID $api.Id 2>$null | Out-Null
}
