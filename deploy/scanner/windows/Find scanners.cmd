@echo off
rem Shows the scanners Gebeta Scan finds on this PC.
echo Looking for scanners. This can take some seconds.
start "" /wait "%~dp0GebetaScan.exe" list "%TEMP%\gebeta-scanners.txt"
type "%TEMP%\gebeta-scanners.txt"
del "%TEMP%\gebeta-scanners.txt"
echo.
pause
