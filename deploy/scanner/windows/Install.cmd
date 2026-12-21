@echo off
rem Installs Gebeta Scan for the Windows user who runs this. No administrator is needed.
rem For many PCs, from a script: Install.cmd https://erp.example.et
setlocal
set "SITE=%~1"
if "%SITE%"=="" set /p "SITE=Address of Gebeta, as in the browser (for example https://erp.example.et): "
start "" /wait "%~dp0GebetaScan.exe" install "%SITE%"
if errorlevel 1 (
  echo Gebeta Scan was NOT installed. Type the whole address, starting with https://
  if "%~1"=="" pause
  exit /b 1
)
echo Gebeta Scan is installed and running. It starts by itself when you sign in to Windows.
if "%~1"=="" pause
