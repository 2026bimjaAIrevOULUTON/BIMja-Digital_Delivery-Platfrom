@echo off
rem Opens the BIMja app on this PC. No internet is needed, and nothing has to be installed first.
if not exist "%~dp0app\plugin\chatgpt\open.mjs" (
  echo Extract the whole zip first ^(right-click it, Extract All^), then start this again.
  pause
  exit /b 1
)
set "BIMJA_NODE=%~dp0tools\node\node.exe"
if not exist "%BIMJA_NODE%" set "BIMJA_NODE=node"
"%BIMJA_NODE%" "%~dp0app\plugin\chatgpt\open.mjs"
