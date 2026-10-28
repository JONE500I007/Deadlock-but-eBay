@echo off
rem Starts the Deadlock eBay server on this PC (run setup_server.bat once first)
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0start_ebay_server.ps1"
