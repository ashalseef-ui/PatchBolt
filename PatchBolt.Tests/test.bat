@echo off
where dotnet >nul 2>nul
if errorlevel 1 (
    if exist "C:\Program Files\dotnet\dotnet.exe" set "PATH=C:\Program Files\dotnet;%PATH%"
)
dotnet test "%~dp0PatchBolt.Tests.csproj"
pause
