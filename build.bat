@echo off
rem Builds everything: item list from the game -> plugin -> out\Deadlock_eBay.zip (for GameBanana)
cd /d "%~dp0"
dotnet run --project "tools\ebaytool" -c Release -- items || goto :fail
dotnet build "tools\ebayplugin" -c Release || goto :fail
dotnet run --project "tools\ebaytool" -c Release -- pack %INSTALL% || goto :fail
echo.
echo Done: out\Deadlock_eBay.zip
pause
exit /b 0
:fail
echo.
echo BUILD FAILED
pause
exit /b 1
