@echo off
title MercuryChecker - single file build
cd /d "%~dp0"

echo.
echo  Building a single MercuryChecker.exe ...
echo.

powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0tools\publish.ps1"
set "RESULT=%ERRORLEVEL%"

echo.
if not "%RESULT%"=="0" goto failed

echo  DONE. The file is in the "dist" folder.
goto done

:failed
echo  FAILED. Read the messages above.

:done
echo.
pause
