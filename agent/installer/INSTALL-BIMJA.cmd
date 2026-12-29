@echo off
rem Installs BIMja for this Windows user: the app, the BIMja tab in Navisworks, Revit and AutoCAD, and the plugin for the chats. No administrator rights.
rem Run it again to update. It asks before it adds BIMja to a chat.
if not exist "%~dp0install\install.ps1" (
  echo Extract the whole zip first ^(right-click it, Extract All^), then run INSTALL-BIMJA.cmd from the extracted folder.
  pause
  exit /b 1
)
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0install\install.ps1" %*
exit /b %errorlevel%
