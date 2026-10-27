@echo off
rem Deadlock eBay - starts a Deadworks server with the eBay plugin.
rem Put this file into  Deadlock\game\bin\win64  (next to deadworks.exe) and double-click it.
rem Join from the game: press F7 and type   connect localhost:27016   (friends: your IP or the steamid from "status")
cd /d "%~dp0"
if not exist deadworks.exe (
  echo deadworks.exe not found. Put this file into Deadlock\game\bin\win64 and install Deadworks first.
  pause
  exit /b 1
)
if exist "%~dp0server.cfg" copy /y "%~dp0server.cfg" "%~dp0..\..\citadel\cfg\server.cfg" >nul
start "Deadworks eBay server" /high deadworks.exe -dedicated -console -insecure -allow_no_lobby_connect -usercon -condebug +tv_citadel_auto_record 0 +spec_replay_enable 0 +tv_enable 0 +citadel_upload_replay_enabled 0 +hostport 27016 +map dl_midtown
