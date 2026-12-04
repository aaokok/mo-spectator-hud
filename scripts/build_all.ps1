$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot

function Invoke-Checked([string]$Label, [scriptblock]$Cmd) {
    & $Cmd
    if ($LASTEXITCODE -ne 0) {
        throw "[$Label] failed with exit code $LASTEXITCODE"
    }
}

Write-Host "=== [1/3] 前端类型检查、单元测试与构建 ===" -ForegroundColor Cyan
Push-Location (Join-Path $root "web")
Invoke-Checked "npm typecheck" { npm run typecheck }
Invoke-Checked "npm test"      { npm run test }
Invoke-Checked "npm build"     { npm run build }
Pop-Location

Write-Host "`n=== [2/3] 后端编译与单元/集成测试 ===" -ForegroundColor Cyan
Push-Location (Join-Path $root "host")
Invoke-Checked "dotnet test"  { dotnet test MoHud.sln --verbosity minimal }
Invoke-Checked "dotnet build" { dotnet build src\MoHud.Desktop\MoHud.Desktop.csproj -c Release }
Pop-Location

Write-Host "`n=== [3/3] 同步前端产物与资产至 Release 输出目录 ===" -ForegroundColor Cyan
$outDir = Join-Path $root "host\src\MoHud.Desktop\bin\Release\net8.0-windows"
New-Item -ItemType Directory -Force -Path (Join-Path $outDir "wwwroot\overlay") | Out-Null
New-Item -ItemType Directory -Force -Path (Join-Path $outDir "wwwroot\control") | Out-Null
robocopy (Join-Path $root "web\apps\overlay\dist") (Join-Path $outDir "wwwroot\overlay") /MIR /NFL /NDL /NJH /NJS /NC /NS /NP | Out-Null
robocopy (Join-Path $root "web\apps\console\dist") (Join-Path $outDir "wwwroot\control") /MIR /NFL /NDL /NJH /NJS /NC /NS /NP | Out-Null
robocopy (Join-Path $root "assets") (Join-Path $outDir "assets") /MIR /NFL /NDL /NJH /NJS /NC /NS /NP | Out-Null

Write-Host "`n[SUCCESS] 全部构建与测试通过！可执行文件位于:" -ForegroundColor Green
Write-Host "  $outDir\MoHud.Desktop.exe"
Write-Host "  无游戏预览可执行: & '$outDir\MoHud.Desktop.exe' --mock"
