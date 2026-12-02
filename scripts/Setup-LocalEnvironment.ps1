<#
.SYNOPSIS
    Prepares the machine for the local RushHour environment and starts the Compose stack (idempotent).
    Safe to run again at any time: whatever is already in place is kept.

.DESCRIPTION
    1. Checks Docker (CLI, Engine and Compose v2).
    2. Checks that the host ports published by the stack are free (8080, 8081, 8082, 5432, 6379).
    3. Checks the .NET 11 SDK (optional: only needed to run the API outside Docker).
    4. Creates the "rushhour" function in the PowerShell $PROFILE: a docker compose shortcut usable from any folder.
    5. Starts the stack with "docker compose up -d --build".

.PARAMETER SkipUp
    Prepares the machine without starting the stack.

.EXIT CODES
    0 - Success
    1 - Missing prerequisite (Docker, Compose v2, busy port or invalid Compose configuration)
    2 - Failed to start the stack

.EXAMPLE
    # From the repository root:
    powershell -ExecutionPolicy Bypass -File .\scripts\Setup-LocalEnvironment.ps1

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File .\scripts\Setup-LocalEnvironment.ps1 -SkipUp
#>

[CmdletBinding()]
param(
    [Parameter(Mandatory = $false)]
    [switch]$SkipUp
)

$ErrorActionPreference = 'Stop'

$ComposeFile = (Resolve-Path (Join-Path $PSScriptRoot '..\docker-compose.yml')).Path
$DockerPortOwners = @('com.docker.backend', 'wslrelay', 'vpnkit', 'docker-proxy')
$StackPorts = @(
    @{ Port = 8080; Service = 'lb (nginx)' }
    @{ Port = 8081; Service = 'api1' }
    @{ Port = 8082; Service = 'api2' }
    @{ Port = 5432; Service = 'postgres' }
    @{ Port = 6379; Service = 'redis' }
)

# -------------------------------------------------------
# Helpers
# -------------------------------------------------------

function Write-Step([string]$Message) {
    Write-Host "[Setup-RushHour] $Message"
}

function Write-Notice([string]$Message) {
    Write-Host "[Setup-RushHour] WARNING: $Message" -ForegroundColor Yellow
}

function Write-Failure([string]$Message) {
    Write-Host "[Setup-RushHour] ERROR: $Message" -ForegroundColor Red
}

# In Windows PowerShell 5.1, native stderr becomes an error record and, under Stop, aborts the script.
function Invoke-Quietly([scriptblock]$Command) {
    $previousPreference = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        & $Command *> $null
        return $LASTEXITCODE -eq 0
    }
    finally {
        $ErrorActionPreference = $previousPreference
    }
}

# -------------------------------------------------------
# 1. Docker
# -------------------------------------------------------

Write-Step 'Checking Docker...'

if (-not (Get-Command docker -ErrorAction SilentlyContinue)) {
    Write-Failure 'Docker CLI not found. Install Docker Desktop: https://www.docker.com/products/docker-desktop/'
    exit 1
}

if (-not (Invoke-Quietly { docker info })) {
    Write-Failure 'Docker Engine is not responding. Start Docker Desktop, wait until it is ready, then run this setup again.'
    exit 1
}

if (-not (Invoke-Quietly { docker compose version })) {
    Write-Failure 'Docker Compose v2 is unavailable. Update or repair Docker Desktop, then run this setup again.'
    exit 1
}

# -------------------------------------------------------
# 2. Host ports
# -------------------------------------------------------

Write-Step "Checking host ports $(($StackPorts | ForEach-Object { $_.Port }) -join ', ')..."

$busyPorts = foreach ($entry in $StackPorts) {
    $listener = Get-NetTCPConnection -LocalPort $entry.Port -State Listen -ErrorAction SilentlyContinue | Select-Object -First 1
    if (-not $listener) {
        continue
    }

    $ownerName = (Get-Process -Id $listener.OwningProcess -ErrorAction SilentlyContinue).ProcessName
    if ($ownerName -and $DockerPortOwners -notcontains $ownerName) {
        "Port $($entry.Port) ($($entry.Service)) is occupied by '$ownerName' (PID $($listener.OwningProcess))."
    }
}

if ($busyPorts) {
    $busyPorts | ForEach-Object { Write-Failure $_ }
    Write-Failure 'Stop those processes or services (e.g. a local PostgreSQL or Redis install), then run this setup again.'
    exit 1
}

# -------------------------------------------------------
# 3. .NET 11 SDK (optional)
# -------------------------------------------------------

Write-Step 'Checking the .NET 11 SDK (optional)...'

$hasDotnet11 = (Get-Command dotnet -ErrorAction SilentlyContinue) -and (dotnet --list-sdks | Where-Object { $_ -like '11.*' })
if (-not $hasDotnet11) {
    Write-Notice '.NET 11 SDK not found. The Docker stack does not need it; install it only to run the API on the host: https://dotnet.microsoft.com/download/dotnet/11.0'
}

# -------------------------------------------------------
# 4. "rushhour" function in $PROFILE
# -------------------------------------------------------

Write-Step "Configuring 'rushhour' in $PROFILE..."

$escapedComposeFile = $ComposeFile.Replace("'", "''")
$functionDefinition = "function rushhour { docker compose -f '$escapedComposeFile' @args }"

if (-not (Test-Path -LiteralPath $PROFILE)) {
    New-Item -ItemType File -Path $PROFILE -Force | Out-Null
}

$profileContent = [System.IO.File]::ReadAllText($PROFILE)
$functionPattern = '(?m)^function\s+rushhour\s*\{(?:[^\r\n]*\}|(?s:.*?^\}))'
$existingDefinition = [regex]::Match($profileContent, $functionPattern)

if ($existingDefinition.Success -and $existingDefinition.Value -eq $functionDefinition) {
    Write-Step "'rushhour' is already configured."
}
else {
    if ($existingDefinition.Success) {
        $profileContent = $profileContent.Remove($existingDefinition.Index, $existingDefinition.Length).Insert($existingDefinition.Index, $functionDefinition)
        Write-Step "'rushhour' updated to point to $ComposeFile."
    }
    else {
        if ($profileContent.Length -gt 0 -and -not $profileContent.EndsWith("`n")) {
            $profileContent += "`r`n"
        }
        $profileContent += $functionDefinition + "`r`n"
        Write-Step "'rushhour' created. Open a new PowerShell session to use it."
    }

    [System.IO.File]::WriteAllText($PROFILE, $profileContent, [System.Text.UTF8Encoding]::new($true))
}

$executionPolicy = Get-ExecutionPolicy
if ($executionPolicy -eq 'Restricted' -or $executionPolicy -eq 'AllSigned') {
    Write-Notice "The execution policy ('$executionPolicy') prevents PowerShell from loading `$PROFILE, so 'rushhour' will not be available."
    Write-Notice 'To allow local scripts for your account only: Set-ExecutionPolicy -Scope CurrentUser RemoteSigned'
}

Write-Notice "The function applies only to this PowerShell ($($PSVersionTable.PSEdition) $($PSVersionTable.PSVersion)). Windows PowerShell 5.1 and PowerShell 7 have separate profiles; run this setup in each one you use."

# -------------------------------------------------------
# 5. Start the stack
# -------------------------------------------------------

if ($SkipUp) {
    Write-Step 'Machine ready. Start the stack later with: rushhour up -d --build'
    exit 0
}

Write-Step 'Validating the Compose configuration...'
if (-not (Invoke-Quietly { docker compose -f $ComposeFile config --quiet })) {
    Write-Failure "Compose configuration is invalid. Inspect it with: docker compose -f '$ComposeFile' config"
    exit 1
}

Write-Step 'Starting the stack (the first run pulls images and builds the API, which can take a few minutes)...'

$previousPreference = $ErrorActionPreference
$ErrorActionPreference = 'Continue'
docker compose -f $ComposeFile up -d --build
$upExitCode = $LASTEXITCODE
$ErrorActionPreference = $previousPreference

if ($upExitCode -ne 0) {
    Write-Failure "docker compose up failed (exit code $upExitCode). Inspect the services with: rushhour logs"
    exit 2
}

Write-Step 'Stack is up.'
Write-Step '  Load balancer : http://localhost:8080 (round-robin over api1/api2)'
Write-Step '  api1          : http://localhost:8081'
Write-Step '  api2          : http://localhost:8082'
Write-Step '  PostgreSQL    : localhost:5432 | user/password/db: rushhour'
Write-Step '  Redis         : localhost:6379'
Write-Step "  Logs          : rushhour logs -f api1 api2"
exit 0
