@echo off
setlocal
"%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoLogo -NoProfile -File "%~dp0Build\package.ps1"
if not errorlevel 1 echo Local installer, matching source and checksums saved to Release. Review Build\RELEASE-CHECKLIST.md before publishing.
pause
