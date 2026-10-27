@echo off
rem Server mode: x10. Parks the eBay plugin in managed\plugins_disabled (Deadworks loads every dll in managed\plugins).
rem Restart the server afterwards with the x10 project's start_deadworks.bat (it copies x10's server.cfg).
set M=D:\Steam\steamapps\common\Deadlock\game\bin\win64\managed
if not exist "%M%\plugins_disabled" mkdir "%M%\plugins_disabled"
if exist "%M%\plugins\EBayPlugin.dll" move /y "%M%\plugins\EBayPlugin.dll" "%M%\plugins_disabled\" >nul
if exist "%M%\plugins_disabled\X10ServerPlugin.dll" move /y "%M%\plugins_disabled\X10ServerPlugin.dll" "%M%\plugins\" >nul
echo x10 mode. Plugins loaded by the server:
dir /b "%M%\plugins"
echo.
echo Restart the server with start_deadworks.bat in the Deadlock x10 folder.
pause
