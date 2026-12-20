@echo off
rem Builds DeskSpider.exe. Needs the .NET SDK (https://dot.net), any version 6 or newer.
dotnet build DeskSpider.csproj -c Release
if errorlevel 1 exit /b 1
echo.
echo Done: bin\Release\net48\DeskSpider.exe
