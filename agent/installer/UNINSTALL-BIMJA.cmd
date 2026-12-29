@echo off
rem Takes BIMja out for this Windows user: the app, the BIMja tab and the plugin. Your files in Documents\BIMja and your projects in the browser stay.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0install\install.ps1" -Uninstall %*
exit /b %errorlevel%
