@echo off
cd /d "%~dp0"
dotnet publish PatchKit.csproj -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish
if errorlevel 1 echo BUILD FAILED
pause
