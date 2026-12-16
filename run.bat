@echo off
cd /d "%~dp0"
dotnet run --project src\GBXAssistant\GBXAssistant.csproj -c Debug
