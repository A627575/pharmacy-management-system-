@echo off
REM Starts the pharmacy system. Other computers in the shop open  http://THIS-PC-IP:5000
REM Keep this window open while the shop is working (or run it at Windows startup).
cd /d "%~dp0"
set ASPNETCORE_ENVIRONMENT=Production
set ASPNETCORE_URLS=http://0.0.0.0:5000
start "" http://localhost:5000/
Pharmacy.exe
pause
