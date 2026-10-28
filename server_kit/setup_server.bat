@echo off
rem Deadlock eBay server setup (run once, and again after updating the kit or Deadworks)
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0setup_server.ps1"
