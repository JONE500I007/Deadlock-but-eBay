@echo off
rem Starts the Deadworks server (dedicated server + plugins) on this PC with the eBay plugin.
rem Join from the game: press F7 and type   connect localhost:27016
rem Plugin settings: <Deadlock>\game\bin\win64\configs\EBayPlugin\EBayPlugin.jsonc
rem After editing them, type  dw_reloadconfig  in the server window (no restart needed).
rem No "-dev": with -dev the server pops up "Code Assertion Failed" windows that freeze it until clicked.
set "DEADLOCK_DIR=C:\Program Files (x86)\Steam\steamapps\common\Deadlock"
if exist "%~dp0local.bat" call "%~dp0local.bat"
copy /y "%~dp0server.cfg" "%DEADLOCK_DIR%\game\citadel\cfg\server.cfg" >nul
cd /d "%DEADLOCK_DIR%\game\bin\win64"
start "Deadworks eBay server" /high deadworks.exe -dedicated -console -insecure -allow_no_lobby_connect -usercon -condebug +tv_citadel_auto_record 0 +spec_replay_enable 0 +tv_enable 0 +citadel_upload_replay_enabled 0 +hostport 27016 +map dl_midtown
