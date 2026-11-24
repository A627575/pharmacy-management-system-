@echo off
REM Builds the application into the folder "PharmacyApp" (next to this file).
REM Needs the .NET 8 SDK on this computer.
cd /d "%~dp0Pharmacy"
dotnet publish -c Release -o "%~dp0PharmacyApp"
if errorlevel 1 (
  echo.
  echo Build failed. Read the error above.
  pause
  exit /b 1
)
copy /y "%~dp0deploy\start-pharmacy.bat" "%~dp0PharmacyApp\start-pharmacy.bat" >nul
copy /y "%~dp0deploy\backup-now.bat" "%~dp0PharmacyApp\backup-now.bat" >nul
echo.
echo Done. Copy the folder PharmacyApp to the shop computer (see DEPLOY.md).
pause
