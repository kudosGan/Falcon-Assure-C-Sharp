# Run everything locally without Docker (Windows). API :8100, app :5273.
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

./scripts/db.ps1
dotnet tool restore --tool-manifest backend/dotnet-tools.json
dotnet run --project backend/src/Falcon.Api -- setup   # schema, NIST catalogue, demo data when DEMO_MODE=true
if ($LASTEXITCODE -ne 0) { throw 'Setup failed' }
if (-not (Test-Path frontend/node_modules)) { npm.cmd --prefix frontend ci }

function Start-Window([string]$folder, [string]$command) {
    Start-Process powershell -WorkingDirectory (Join-Path $PSScriptRoot $folder) -ArgumentList '-NoExit', '-Command', $command
}
# Garnet: a Redis-compatible server from Microsoft, for development only.
Start-Window 'backend' 'dotnet garnet-server --port 6380 --bind 127.0.0.1'
Start-Window 'backend' 'dotnet watch --project src/Falcon.Api run'
Start-Window 'backend' 'dotnet watch --project src/Falcon.Worker run'

if ($PSScriptRoot.Contains('#')) {
    # Vite's dev server cannot serve a path containing "#", so rebuild on change and serve the build.
    Start-Window 'frontend' 'npx.cmd vite build --watch'
    Start-Sleep 5
    npx.cmd --prefix frontend vite preview frontend --port 5273 --strictPort
} else {
    npm.cmd --prefix frontend run dev
}
