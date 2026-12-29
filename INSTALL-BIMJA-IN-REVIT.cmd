@echo off
rem BIMja buttons for pyRevit in Revit: Project Standards and Revit handover. Copies one folder for this Windows user, no admin rights.
rem pyRevit must be installed already. Guide: revit\pyrevit\STANDARDS.md
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0revit\pyrevit\install.ps1"
pause
