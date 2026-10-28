@echo off
rem Builds everything: item list from the game -> plugin -> out\Deadlock_eBay.zip + out\Deadlock_eBay_Server.zip
rem Deadlock folder: local.bat (copy local.example.bat), else the default Steam folder
cd /d "%~dp0"
if not defined DEADLOCK_DIR set "DEADLOCK_DIR=C:\Program Files (x86)\Steam\steamapps\common\Deadlock"
if exist "%~dp0local.bat" call "%~dp0local.bat"
dotnet run --project "tools\ebaytool" -c Release -- items || goto :fail
dotnet build "tools\ebayplugin" -c Release || goto :fail
dotnet run --project "tools\ebaytool" -c Release -- pack %INSTALL% || goto :fail
echo.
echo Done: out\Deadlock_eBay.zip and out\Deadlock_eBay_ServerKit.zip
pause
exit /b 0
:fail
echo.
echo BUILD FAILED
pause
exit /b 1
