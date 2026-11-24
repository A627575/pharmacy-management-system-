@echo off
REM Takes a database backup without opening the application.
REM Change the database name / server below if yours are different.
set SERVER=.\SQLEXPRESS
set DB=PharmacyDb
set FOLDER=C:\PharmacyBackups
if not exist "%FOLDER%" mkdir "%FOLDER%"
set STAMP=%date:~-4%%date:~4,2%%date:~7,2%
sqlcmd -S %SERVER% -E -Q "BACKUP DATABASE [%DB%] TO DISK='%FOLDER%\%DB%_%STAMP%.bak' WITH INIT, CHECKSUM"
echo.
echo Backup saved in %FOLDER%. Copy it to a USB drive or Google Drive as well.
pause
