@echo off
rem Same as build.bat, then copies the plugin into Deadworks' plugins folder on this PC
set INSTALL=--install
call "%~dp0build.bat"
