# Back up or restore the local (no Docker) database and uploaded files.
#   scripts/backup.ps1                              writes backups/<timestamp>/
#   scripts/backup.ps1 restore <database.dump>      restores into the database in .env
param([ValidateSet('backup', 'restore')][string]$Command = 'backup', [string]$Dump, [string]$Database = 'falcon')
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$bin = Join-Path $root '.devdata\venv\Lib\site-packages\pixeltable_pgserver\pginstall\bin'

$line = Get-Content (Join-Path $root '.env') | Where-Object { $_ -match '^OWNER_DB_PASSWORD=' } | Select-Object -First 1
$env:PGPASSWORD = ($line -replace '^OWNER_DB_PASSWORD=', '').Trim()
$connection = @('-h', '127.0.0.1', '-p', '5433', '-U', 'falcon_owner')

function Invoke-Checked([string]$exe, [string[]]$arguments) {
    & (Join-Path $bin $exe) @arguments
    if ($LASTEXITCODE -ne 0) { throw "$exe failed with exit code $LASTEXITCODE" }
}

if ($Command -eq 'restore') {
    if (-not $Dump) { throw 'Give the path of a database.dump file.' }
    Invoke-Checked 'pg_restore.exe' ($connection + @('--clean', '--if-exists', '-d', $Database, $Dump))
    Write-Output "Restored $Dump into $Database. Unzip uploads.zip from the same folder into uploads/."
    return
}
$target = Join-Path $root ('backups\' + (Get-Date -Format 'yyyyMMdd-HHmmss'))
New-Item -ItemType Directory -Force $target | Out-Null
Invoke-Checked 'pg_dump.exe' ($connection + @('-Fc', '-f', (Join-Path $target 'database.dump'), $Database))
$uploads = Join-Path $root 'uploads'
if (Test-Path "$uploads\*") { Compress-Archive -Path "$uploads\*" -DestinationPath (Join-Path $target 'uploads.zip') }
Write-Output "Backup written to $target"
