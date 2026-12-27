@echo off
rem One-shot wrapper for machines where PowerShell script execution is Restricted.
rem Uses a per-process ExecutionPolicy bypass; it does not change the system policy.
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0publish-singlefile.ps1" %*
exit /b %ERRORLEVEL%
