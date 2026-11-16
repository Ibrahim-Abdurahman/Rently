@echo off
setlocal
title Rently
cd /d "%~dp0"

echo.
echo  ===============================================
echo   Rently - UAE's Rental Marketplace
echo  ===============================================
echo.

where dotnet >nul 2>nul
if errorlevel 1 (
  echo  [!] The .NET SDK was not found.
  echo      Install the .NET 10 SDK from https://dotnet.microsoft.com/download/dotnet/10.0 and run this file again.
  pause
  exit /b 1
)

for /f "tokens=1 delims=." %%v in ('dotnet --version') do set DOTNET_MAJOR=%%v
if %DOTNET_MAJOR% LSS 10 (
  echo  [!] .NET %DOTNET_MAJOR% found. Rently needs the .NET 10 SDK.
  pause
  exit /b 1
)

if not exist "Rently\App_Data" mkdir "Rently\App_Data"

echo  [1/3] Restoring packages from NuGet...
dotnet restore Rently.sln
if errorlevel 1 (
  echo  [!] Package restore failed. Check your internet connection or NuGet access.
  pause
  exit /b 1
)

echo  [2/3] Building...
dotnet build Rently.sln -c Debug --no-restore
if errorlevel 1 (
  echo  [!] Build failed. See the errors above.
  pause
  exit /b 1
)

echo  [3/3] Starting Rently on https://localhost:5001
echo.
echo   - Database: the connection string is in Rently\appsettings.json (ConnectionStrings:Rently)
echo     or in user secrets. Run the scripts in the Database folder first (see DATABASE-SETUP.md).
echo   - First run: open https://localhost:5001/setup and enter the code from
echo     Rently\App_Data\setup-token.txt to create the first administrator.
echo   - Logs: Rently\App_Data\logs
echo   - Press Ctrl+C to stop.
echo.
set ASPNETCORE_ENVIRONMENT=Development
dotnet dev-certs https --check --trust >nul 2>nul || dotnet dev-certs https --trust
start "" cmd /c "timeout /t 8 >nul & start https://localhost:5001"
dotnet run --project Rently\Rently.csproj --no-build --urls "https://localhost:5001;http://localhost:5000"
endlocal
