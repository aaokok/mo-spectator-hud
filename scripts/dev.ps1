param([switch]$Mock)
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot

if (-not $env:MOHUD_DEV_ORIGINS) {
  $env:MOHUD_DEV_ORIGINS = "http://localhost:5173,http://127.0.0.1:5173,http://localhost:5174,http://127.0.0.1:5174"
}

$argsList = @()
if ($Mock) { $argsList += "--mock" }

Push-Location (Join-Path $root "host")
dotnet run --project src\MoHud.Desktop\MoHud.Desktop.csproj -- @argsList
Pop-Location
