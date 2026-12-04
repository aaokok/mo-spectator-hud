param(
    [ValidateSet("both", "standalone", "framework")]
    [string]$Mode = "both",
    [switch]$SkipTests
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot

function Invoke-Checked([string]$Label, [scriptblock]$Cmd) {
    & $Cmd
    if ($LASTEXITCODE -ne 0) {
        throw "[$Label] failed with exit code $LASTEXITCODE"
    }
}

# 从 host/Directory.Build.props 读取统一版本号
$propsPath = Join-Path $root "host\Directory.Build.props"
[xml]$propsXml = Get-Content -Path $propsPath -Encoding UTF8
$version = ($propsXml.Project.PropertyGroup.Version | Select-Object -First 1)
if ([string]::IsNullOrWhiteSpace($version)) {
    throw "未能从 $propsPath 读取 <Version>"
}
$version = $version.Trim()

Write-Host "====================================================" -ForegroundColor Cyan
Write-Host "  MO Spectator HUD v$version - 便携发布包构建器" -ForegroundColor Cyan
Write-Host "  打包模式: $Mode" -ForegroundColor Cyan
Write-Host "====================================================" -ForegroundColor Cyan

Write-Host "`n=== [1/4] 前端构建与校验 ===" -ForegroundColor Cyan
Push-Location (Join-Path $root "web")
if (-not $SkipTests) {
    Invoke-Checked "npm typecheck" { npm run typecheck }
    Invoke-Checked "npm test"      { npm run test }
}
Invoke-Checked "npm build" { npm run build }
Pop-Location

if (-not $SkipTests) {
    Write-Host "`n=== [2/4] 后端单元/集成测试 ===" -ForegroundColor Cyan
    Push-Location (Join-Path $root "host")
    Invoke-Checked "dotnet test" { dotnet test MoHud.sln --verbosity minimal }
    Pop-Location
}

$releaseRoot = Join-Path $root "release"
New-Item -ItemType Directory -Force -Path $releaseRoot | Out-Null

function Publish-Variant([string]$VariantName, [bool]$SelfContained, [string]$Desc) {
    $stageName = "MO-Spectator-HUD-v$version-win-x64-$VariantName"
    $stageDir = Join-Path $releaseRoot $stageName
    $zipPath = Join-Path $releaseRoot "$stageName.zip"

    Write-Host "`n--- 打包 $VariantName ($Desc) ---" -ForegroundColor Yellow
    if (Test-Path $stageDir) { Remove-Item -Path $stageDir -Recurse -Force }
    if (Test-Path $zipPath)  { Remove-Item -Path $zipPath -Force }
    New-Item -ItemType Directory -Force -Path $stageDir | Out-Null

    $proj = Join-Path $root "host\src\MoHud.Desktop\MoHud.Desktop.csproj"
    $publishArgs = @(
        "publish", $proj,
        "-c", "Release",
        "-r", "win-x64",
        "--self-contained", $(if ($SelfContained) { "true" } else { "false" }),
        "-p:PublishSingleFile=true",
        "-p:IncludeNativeLibrariesForSelfExtract=true",
        "-p:DebugType=None",
        "-p:DebugSymbols=false",
        "-o", $stageDir
    )
    if ($SelfContained) {
        $publishArgs += "-p:EnableCompressionInSingleFile=true"
    }
    Invoke-Checked "dotnet publish ($VariantName)" {
        & dotnet @publishArgs
    }

    # 清理非必要调试符号与 NuGet XML 文档文件
    Get-ChildItem -Path $stageDir -Filter *.pdb -Recurse -ErrorAction SilentlyContinue | Remove-Item -Force
    Get-ChildItem -Path $stageDir -Filter *.xml -File -ErrorAction SilentlyContinue | Remove-Item -Force

    # 同步前端产物
    $overlayOut = Join-Path $stageDir "wwwroot\overlay"
    $controlOut = Join-Path $stageDir "wwwroot\control"
    $assetsOut  = Join-Path $stageDir "assets"
    New-Item -ItemType Directory -Force -Path $overlayOut, $controlOut, $assetsOut | Out-Null

    robocopy (Join-Path $root "web\apps\overlay\dist") $overlayOut /MIR /NFL /NDL /NJH /NJS /NC /NS /NP | Out-Null
    if ($LASTEXITCODE -ge 8) { throw "Sync overlay dist failed ($LASTEXITCODE)" }
    robocopy (Join-Path $root "web\apps\console\dist") $controlOut /MIR /NFL /NDL /NJH /NJS /NC /NS /NP | Out-Null
    if ($LASTEXITCODE -ge 8) { throw "Sync console dist failed ($LASTEXITCODE)" }
    robocopy (Join-Path $root "assets") $assetsOut /MIR /NFL /NDL /NJH /NJS /NC /NS /NP `
        /XF _unique_icons.json morph_map.json _sw_manifest.json *.pcx | Out-Null
    if ($LASTEXITCODE -ge 8) { throw "Sync assets failed ($LASTEXITCODE)" }

    # 附带协议与简要使用说明
    Copy-Item -Path (Join-Path $root "LICENSE") -Destination (Join-Path $stageDir "LICENSE") -Force
    $usageText = @"
MO Spectator HUD v$version ($Desc)
================================================

快速启动：
1. 双击运行 MoHud.Desktop.exe（游戏需设置为窗口化或无边框窗口化）。
2. 无游戏预览：在命令行运行 MoHud.Desktop.exe --mock，或在控制台左下角切换「模拟演示」。
3. OBS 推流接入：在控制台右上角点击「复制 OBS 地址」，于 OBS 中添加「浏览器源」(1920x1080) 即可。
4. 运行时配置、日志与快照诊断记录均保存在程序同级 data/ 目录中。

项目主页：https://github.com/aaokok/mo-spectator-hud
"@
    Set-Content -Path (Join-Path $stageDir "使用说明.txt") -Value $usageText -Encoding UTF8

    Compress-Archive -Path $stageDir -DestinationPath $zipPath -CompressionLevel Optimal
    $sizeMb = [Math]::Round((Get-Item $zipPath).Length / 1MB, 2)
    Write-Host "  [OK] $zipPath ($sizeMb MB)" -ForegroundColor Green
}

Write-Host "`n=== [3/4] 发布并组装便携包 ===" -ForegroundColor Cyan
if ($Mode -in @("both", "standalone")) {
    Publish-Variant -VariantName "standalone" -SelfContained $true -Desc "独立便携版 · 免装 .NET 8 运行时（推荐）"
}
if ($Mode -in @("both", "framework")) {
    Publish-Variant -VariantName "framework" -SelfContained $false -Desc "轻量便携版 · 需安装 .NET 8 Desktop Runtime"
}

Write-Host "`n=== [4/4] 全部打包完成 ===" -ForegroundColor Green
Get-ChildItem -Path $releaseRoot -Filter "MO-Spectator-HUD-v$version-*.zip" |
    Select-Object Name, @{N='SizeMB';E={[Math]::Round($_.Length / 1MB, 2)}}, LastWriteTime |
    Format-Table -AutoSize
