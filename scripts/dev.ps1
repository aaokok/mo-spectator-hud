param([switch]$Mock)
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot

$argsList = @()
if ($Mock) { $argsList += "--mock" }

Push-Location (Join-Path $root "host")
dotnet run --project src\MoHud.Desktop\MoHud.Desktop.csproj -- @argsList
Pop-Location
