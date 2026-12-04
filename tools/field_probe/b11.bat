@echo off
setlocal enabledelayedexpansion
for /f "usebackq tokens=*" %%i in (`"%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath`) do set "VS_PATH=%%i"
if defined VS_PATH call "!VS_PATH!\VC\Auxiliary\Build\vcvarsall.bat" x86 >nul
cl /nologo /EHsc /MT /std:c++20 /I"%~dp0..\..\reference\YRpp" off11.cpp /Fe:offsets11.exe
