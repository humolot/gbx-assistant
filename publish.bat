@echo off
cd /d "%~dp0"
dotnet publish src\GBXAssistant\GBXAssistant.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish
echo.
echo Done: publish\GBXAssistant.exe
pause
