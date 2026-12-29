@echo off
cd /d "%~dp0"
where dotnet >nul 2>nul
if errorlevel 1 (
    if exist "C:\Program Files\dotnet\dotnet.exe" (
        set "PATH=C:\Program Files\dotnet;%PATH%"
    ) else (
        echo .NET 8 SDK not found. Installing via winget...
        winget install -e --id Microsoft.DotNet.SDK.8 --accept-package-agreements --accept-source-agreements
        if errorlevel 1 (
            echo Failed to install .NET 8 SDK. Install it from https://dotnet.microsoft.com/download/dotnet/8.0
            pause
            exit /b 1
        )
        set "PATH=C:\Program Files\dotnet;%PATH%"
    )
)
dotnet publish PatchBolt.csproj -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish
if errorlevel 1 echo BUILD FAILED
pause
