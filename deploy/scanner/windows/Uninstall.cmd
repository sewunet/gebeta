@echo off
start "" /wait "%LOCALAPPDATA%\Programs\GebetaScan\GebetaScan.exe" uninstall
rmdir /s /q "%LOCALAPPDATA%\Programs\GebetaScan"
echo Gebeta Scan was removed.
pause
