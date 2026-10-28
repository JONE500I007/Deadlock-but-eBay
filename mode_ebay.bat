@echo off
rem Server mode: eBay. Parks the x10 plugin in managed\plugins_disabled (Deadworks loads every dll in managed\plugins).
rem Restart the server afterwards: start_server.bat
set "DEADLOCK_DIR=C:\Program Files (x86)\Steam\steamapps\common\Deadlock"
if exist "%~dp0local.bat" call "%~dp0local.bat"
set "M=%DEADLOCK_DIR%\game\bin\win64\managed"
if not exist "%M%\plugins_disabled" mkdir "%M%\plugins_disabled"
if exist "%M%\plugins\X10ServerPlugin.dll" move /y "%M%\plugins\X10ServerPlugin.dll" "%M%\plugins_disabled\" >nul
if exist "%M%\plugins_disabled\EBayPlugin.dll" move /y "%M%\plugins_disabled\EBayPlugin.dll" "%M%\plugins\" >nul
echo eBay mode. Plugins loaded by the server:
dir /b "%M%\plugins"
echo.
echo Restart the server with start_server.bat (this folder).
pause
