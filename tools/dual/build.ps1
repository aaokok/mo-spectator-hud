param([Parameter(Mandatory)][string]$Engine, [switch]$SkipBuild, [switch]$SetupOnly)
$ErrorActionPreference = 'Stop'
$project = (Resolve-Path "$PSScriptRoot\..\..").Path
$vera = (Resolve-Path "$project\..\vera20k-MO").Path
$build = "$project\release\dual"
$stage = "$build\files"
$zip = "$build\payload.zip"
$setup = "$build\MO336-Dual-Setup.exe"
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
function Compile-Program($name, $out, $extra) {
    & $csc /nologo /codepage:65001 /optimize+ /platform:x64 /target:winexe "/out:$out" "/win32icon:$project\assets\app\icon.ico" /r:System.IO.Compression.dll /r:Microsoft.CSharp.dll "$PSScriptRoot\Common.cs" "$PSScriptRoot\$name.cs" @extra
    if ($LASTEXITCODE) { throw "Compiler failed: $name" }
}
if (!$SetupOnly) {
    if (!$SkipBuild) { & "$project\scripts\build_all.ps1" }
    if (Test-Path $stage) { $stage = "$build\files-$([Guid]::NewGuid().ToString('N'))" }
    New-Item -ItemType Directory -Path "$stage\Rust\tools" -Force | Out-Null
    dotnet publish "$project\host\src\MoHud.Desktop" -c Release -r win-x64 --self-contained true -o "$stage\HUD"
    if ($LASTEXITCODE) { throw 'Publish failed' }
    $outDir = "$project\host\src\MoHud.Desktop\bin\Release\net8.0-windows"
    foreach ($dir in 'assets','wwwroot') { Copy-Item -LiteralPath "$outDir\$dir" -Destination "$stage\HUD" -Recurse }
    Copy-Item -LiteralPath $Engine -Destination "$stage\Rust\vera20k.exe"
    Copy-Item -LiteralPath "$PSScriptRoot\config.toml","$vera\LICENSE-GPL","$vera\LICENSES" -Destination "$stage\Rust" -Recurse
    Copy-Item -LiteralPath "$project\LICENSE" -Destination "$stage\HUD"
    Copy-Item -LiteralPath "$PSScriptRoot\使用说明.txt" -Destination $stage
    $dash = "$vera\tools\telemetry-dashboard"
    New-Item -ItemType Directory "$stage\Rust\tools\telemetry-dashboard" | Out-Null
    Copy-Item -Path "$dash\*.js","$dash\*.css","$dash\*.html","$dash\vendor" -Destination "$stage\Rust\tools\telemetry-dashboard" -Recurse
    Compile-Program Start "$stage\MOStart.exe"
    Compile-Program Bridge "$stage\Rust\MOBridge.exe"
    if (Test-Path "$stage\HUD\data") { throw "Unexpected local HUD data" }
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    if (Test-Path $zip) { Remove-Item -LiteralPath $zip }
    [IO.Compression.ZipFile]::CreateFromDirectory($stage, $zip, 'Optimal', $false)
}
Compile-Program Setup $setup @("/resource:$zip,payload")
Get-FileHash -LiteralPath $setup | Format-List
