@echo off
setlocal DisableDelayedExpansion
if "%~1"=="" goto choose
if not "%~2"=="" goto single
"%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoLogo -NoProfile -File "%~dp0scripts\make.ps1" -Model "%~f1" -Interactive
if errorlevel 1 goto failed
exit /b 0
:choose
"%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoLogo -NoProfile -File "%~dp0scripts\make.ps1" -Interactive
if errorlevel 1 goto failed
exit /b 0
:single
echo Please drop one FBX at a time.
:failed
echo The app was not created. See the message above.
pause
exit /b 1
