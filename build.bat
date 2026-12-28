@echo off
setlocal
cd /d "%~dp0"

echo Building Snegopad (self-contained win-x64)...
dotnet publish Snegopad.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish
if errorlevel 1 (
    echo Build failed.
    exit /b 1
)
echo.
echo Done: "%~dp0publish\Snegopad.exe"
endlocal
