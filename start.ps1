# Uruchamia Budżet na tym komputerze: http://localhost:5080
# Dane (baza SQLite) leżą w %LOCALAPPDATA%\BudgetInsights\budget.db – poza repozytorium.
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

$web = Join-Path $PSScriptRoot 'web'
$index = Join-Path $PSScriptRoot 'src\Api\wwwroot\index.html'
$newestSource = Get-ChildItem (Join-Path $web 'src'), (Join-Path $web 'index.html') -Recurse -File | Sort-Object LastWriteTime -Descending | Select-Object -First 1
if (-not (Test-Path $index) -or $newestSource.LastWriteTime -gt (Get-Item $index).LastWriteTime) {
    Write-Host 'Budowanie interfejsu...' -ForegroundColor Cyan
    Push-Location $web
    if (-not (Test-Path 'node_modules')) { npm install --silent }
    npm run build
    Pop-Location
}

Write-Host 'Start: http://localhost:5080 (zamknij to okno, zeby zatrzymac)' -ForegroundColor Green
Start-Job { Start-Sleep 6; Start-Process 'http://localhost:5080' } | Out-Null
dotnet run --project src/Api -c Release --no-launch-profile -- --urls http://localhost:5080
