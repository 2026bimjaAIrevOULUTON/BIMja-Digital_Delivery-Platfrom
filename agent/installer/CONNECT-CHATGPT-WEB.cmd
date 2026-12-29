@echo off
rem Lets ChatGPT on the web work in Navisworks, Revit and AutoCAD on this PC, while this window is open. Your tunnel key is never saved.
title BIMja for ChatGPT on the web
if not exist "%~dp0web\connect.mjs" (
  echo Extract the whole zip first ^(right-click it, Extract All^), run INSTALL-BIMJA.cmd, then start this again.
  pause
  exit /b 1
)
set "BIMJA_NODE=%~dp0tools\node\node.exe"
if not exist "%BIMJA_NODE%" set "BIMJA_NODE=node"
"%BIMJA_NODE%" "%~dp0web\connect.mjs" %*
if not "%BIMJA_NOPAUSE%"=="1" pause
