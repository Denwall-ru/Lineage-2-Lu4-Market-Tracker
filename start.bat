@echo off
setlocal
set "appDir=%~dp0"
if not exist "%~dp0LU4MarketTracker.exe" if exist "%~dp0build\LU4MarketTracker.exe" set "appDir=%~dp0build"
pushd "%appDir%" || (pause & exit /b 1)
if not exist "LU4MarketTracker.exe" (
    echo LU4MarketTracker.exe is missing. Run build.bat from the source folder.
    popd
    pause
    exit /b 1
)
start "" /wait "%CD%\LU4MarketTracker.exe" %*
set "result=%errorlevel%"
if not "%result%"=="0" (
    echo LU4 Market Tracker exited with code %result%.
    if exist "startup-error.log" echo Details: "%CD%\startup-error.log"
    pause
)
popd
exit /b %result%
