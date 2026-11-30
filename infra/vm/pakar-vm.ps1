<#
.SYNOPSIS
  Deploys and operates PAKAR on the virtual machine from this computer. Creates and changes no Azure resource and
  prints no secret.
.EXAMPLE
  ./infra/vm/pakar-vm.ps1 -Address <label>.<region>.cloudapp.azure.com -User <user> -Latest
  Deploys the newest commit of the azure branch (its images workflow must be green). The AI is left stopped.
.EXAMPLE
  ./infra/vm/pakar-vm.ps1 -Address <address> -User <user> -Action start-ai
  Other actions: stop-ai, status, and check (web checks only, no sign-in to the machine).
#>
param(
    [Parameter(Mandatory)][string]$Address,
    [string]$User,
    [string]$Key = "$HOME/.ssh/id_ed25519",
    [ValidateSet("deploy", "start-ai", "stop-ai", "status", "check")][string]$Action = "deploy",
    # With deploy: use the newest commit of the azure branch on GitHub (its images workflow must be green).
    [switch]$Latest
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
Set-Location $root
$Address = $Address.Trim() -replace '^https?://', '' -replace '/+$', ''
if ($Address -notmatch '^[a-z0-9.-]+\.[a-z]{2,}$') { throw "Address must be a host name such as pakar.southeastasia.cloudapp.azure.com" }

# The address is looked up on a public DNS server too, because a home router may not know a new name yet.
# The machine is then reached by its IP, while the web app keeps the name.
$ip = $null
foreach ($server in $null, "1.1.1.1", "8.8.8.8") {
    try {
        $answer = if ($server) { Resolve-DnsName $Address -Type A -Server $server -DnsOnly -ErrorAction Stop } else { Resolve-DnsName $Address -Type A -ErrorAction Stop }
        $ip = ($answer | Where-Object IPAddress | Select-Object -First 1).IPAddress
    } catch { }
    if ($ip) { break }
}
if (-not $ip) { throw "$Address does not resolve. Check the DNS name label on the public IP and your connection." }
$resolve = @("--resolve", "${Address}:443:$ip", "--resolve", "${Address}:80:$ip")

function Invoke-Remote($script) {
    if (-not $User) { throw "-User is needed for this action." }
    # Windows PowerShell can put a byte order mark in front of piped text, so the script is sent as base64.
    $encoded = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes(($script -replace "`r", "")))
    # Progress messages of the machine arrive as normal output; only the exit code decides success.
    $ErrorActionPreference = "Continue"
    ssh -i $Key -o ConnectTimeout=20 -o BatchMode=yes -o ServerAliveInterval=15 -o ServerAliveCountMax=4 -o StrictHostKeyChecking=accept-new "$User@$ip" "echo $encoded | base64 -d | bash 2>&1"
    if ($LASTEXITCODE -ne 0) { throw "The command on the machine failed (exit $LASTEXITCODE)." }
}

function Test-Site {
    Write-Host "`n== Web checks https://$Address"
    $ready = curl.exe -s @resolve --max-time 30 --retry 8 --retry-delay 5 --retry-all-errors "https://$Address/health/ready"
    Write-Host "health/ready : $ready   (want Healthy)"
    foreach ($path in "test-db", "swagger/v1/swagger.json") {
        $code = curl.exe -s @resolve -o NUL --max-time 20 -w "%{http_code}" "https://$Address/$path"
        Write-Host "$path : $code   (want 404)"
    }
    $zones = curl.exe -s @resolve --max-time 20 "https://$Address/api/parking/zones" | ConvertFrom-Json
    Write-Host "zones : $(@($zones).Count)   (want 4)"
    @($zones) | ForEach-Object { Write-Host "  $($_.name): $($_.status), free $($_.availableSpots), taken $($_.occupiedSpots), unknown $($_.unknownSpots)" }
}

$compose = "docker compose -f /opt/pakar/compose.yml"
switch ($Action) {
    "check" { Test-Site }
    "status" { Invoke-Remote "sg docker -c '$compose ps; docker stats --no-stream'; df -h / | tail -1; free -h | head -2"; Test-Site }
    "start-ai" { Invoke-Remote "sg docker -c '$compose start ai'"; Start-Sleep -Seconds 60; Test-Site }
    "stop-ai" { Invoke-Remote "sg docker -c '$compose stop ai'"; Write-Host "AI stopped." }
    "deploy" {
        $envFile = "infra/vm/.env.production"
        if (-not (Test-Path $envFile)) { throw "$envFile is missing." }
        if (-not (Test-Path $Key)) { throw "SSH key not found: $Key" }

        if ($Latest) {
            $line = git ls-remote origin refs/heads/azure
            if ($LASTEXITCODE -ne 0 -or -not $line) { throw "Could not read the azure branch from GitHub." }
            $tag = ($line -split '\s+')[0]
            (Get-Content $envFile) -replace '^IMAGE_TAG=.*', "IMAGE_TAG=$tag" | Set-Content -Encoding ascii $envFile
            Write-Host "Version: $tag"
        }

        # 1. Address into the production settings.
        (Get-Content $envFile) -replace '^SITE_ADDRESS=.*', "SITE_ADDRESS=$Address" -replace '^SITE_URL=.*', "SITE_URL=https://$Address" |
            Set-Content -Encoding ascii $envFile
        $empty = Get-Content $envFile | Where-Object { $_ -match '^[A-Za-z_]+=\s*$' } | ForEach-Object { $_.Split('=')[0] }
        if ($empty) { throw "Empty values in ${envFile}: $($empty -join ', ')" }

        # 2. The name must resolve and SSH must answer before anything is copied.
        Write-Host "$Address -> $ip"
        Invoke-Remote "echo connected as `$(whoami); . /etc/os-release; echo `$PRETTY_NAME; nproc; free -h | head -2; df -h / | tail -1"

        # 3. Upload, set up and start (runbook steps 3 and 4).
        $timer = [Diagnostics.Stopwatch]::StartNew()
        & "$root/infra/vm/upload.ps1" -VmHost $ip -User $User -Key $Key
        Invoke-Remote @'
set -e
cd ~/pakar-upload
sed -i 's/\r$//' setup.sh deploy.sh compose.yml .env
bash setup.sh
cp compose.yml deploy.sh /opt/pakar/
install -m 600 .env /opt/pakar/.env && rm .env
cp -r vm-assets/. /opt/pakar/assets/
'@
        Invoke-Remote "sg docker -c 'bash /opt/pakar/deploy.sh'"

        # 4. Stop the AI so the machine collects CPU credits until the presentation.
        Invoke-Remote "sg docker -c '$compose stop ai'"
        Write-Host "`nDeployed in $([int]$timer.Elapsed.TotalSeconds) s. The AI is stopped on purpose; use -Action start-ai before presenting."
        Test-Site
    }
}
