# Local PostgreSQL (with pgvector) on port 5433, for machines without Docker.
#   scripts/db.ps1          start it (creates .env and downloads PostgreSQL on the first run)
#   scripts/db.ps1 stop     stop it
param([ValidateSet('start', 'stop')][string]$Command = 'start')
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$dev = Join-Path $root '.devdata'
$data = Join-Path $dev 'pg'
$venv = Join-Path $dev 'venv'
$bin = Join-Path $venv 'Lib\site-packages\pixeltable_pgserver\pginstall\bin'

function Invoke-Checked([string]$exe, [string[]]$arguments) {
    & $exe @arguments
    if ($LASTEXITCODE -ne 0) { throw "$exe failed with exit code $LASTEXITCODE" }
}

function New-Password {
    $bytes = New-Object byte[] 24
    [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
    ([BitConverter]::ToString($bytes) -replace '-', '').ToLower()
}

if ($Command -eq 'stop') { Invoke-Checked "$bin\pg_ctl.exe" @('-D', $data, 'stop'); return }

$envFile = Join-Path $root '.env'
if (-not (Test-Path $envFile)) {
    $text = (Get-Content (Join-Path $root '.env.example') -Raw)
    $text = $text.Replace('change-me-long-random', (New-Password)).Replace('change-me-different-long-random', (New-Password))
    [IO.File]::WriteAllText($envFile, $text)
}

if (-not (Test-Path "$bin\pg_ctl.exe")) {
    New-Item -ItemType Directory -Force $dev | Out-Null
    Invoke-Checked 'python' @('-m', 'venv', $venv)
    Invoke-Checked "$venv\Scripts\python.exe" @('-m', 'pip', 'install', '--quiet', 'pixeltable-pgserver==0.7.2')
}

if (-not (Test-Path (Join-Path $data 'PG_VERSION'))) {
    $line = Get-Content $envFile | Where-Object { $_ -like 'OWNER_DB_PASSWORD=*' } | Select-Object -First 1
    $passwordFile = Join-Path $dev 'pw'
    [IO.File]::WriteAllText($passwordFile, $line.Substring('OWNER_DB_PASSWORD='.Length).Trim())
    try {
        Invoke-Checked "$bin\initdb.exe" @('-D', $data, '-U', 'falcon_owner', '-E', 'UTF8', '--locale=C',
            '--auth=scram-sha-256', "--pwfile=$passwordFile")
    } finally { Remove-Item $passwordFile }
}

& "$bin\pg_ctl.exe" -D $data status | Out-Null
if ($LASTEXITCODE -ne 0) {
    # Not piped: the server would inherit the pipe and the script would never finish.
    $log = Join-Path $dev 'postgres.log'
    $start = Start-Process "$bin\pg_ctl.exe" -PassThru -WindowStyle Hidden -ArgumentList `
        "-D `"$data`" -l `"$log`" -o `"-p 5433 -c listen_addresses=127.0.0.1`" -w start"
    $start.WaitForExit()
}
& "$bin\pg_isready.exe" -h 127.0.0.1 -p 5433
if ($LASTEXITCODE -ne 0) { throw "PostgreSQL did not start; see $dev\postgres.log" }

# The "falcon" database itself is created by the first migration run (EF Core creates it).
