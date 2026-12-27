@echo off
rem Launch the self-contained single-file build via `start` (CreateProcess, no console hold).
setlocal
set "EXE=%~dp0..\dist\CDiezMusic-singlefile\CDiezMusic.exe"
if not exist "%EXE%" (
  echo Single-file build not found; publishing first...
  powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0publish-singlefile.ps1"
  if errorlevel 1 exit /b %ERRORLEVEL%
)
start "" "%EXE%"
exit /b 0
