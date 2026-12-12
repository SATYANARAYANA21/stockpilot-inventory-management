$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location -LiteralPath $root
try {
    npm.cmd ci --prefix web
    if ($LASTEXITCODE -ne 0) { throw 'Frontend dependency installation failed.' }
    npm.cmd run build --prefix web
    if ($LASTEXITCODE -ne 0) { throw 'Frontend build failed.' }

    $output = 'artifacts/app-' + [Guid]::NewGuid().ToString('N')
    dotnet publish api/StockPilot.Api.csproj -c Release -p:UseAppHost=false -o $output
    if ($LASTEXITCODE -ne 0) { throw 'API publish failed.' }
    $assets = Join-Path $output 'wwwroot'
    New-Item -ItemType Directory -Path $assets -Force | Out-Null
    Copy-Item -Path 'web/dist/*' -Destination $assets -Recurse
    Compress-Archive -Path "$output/*" -DestinationPath 'artifacts/stockpilot.zip' -Force
    Write-Output (Join-Path $root 'artifacts/stockpilot.zip')
} finally {
    Pop-Location
}
