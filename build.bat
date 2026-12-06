@echo off
setlocal
pushd "%~dp0" || exit /b 1
set "framework=%WINDIR%\Microsoft.NET\Framework\v4.0.30319"
if not exist "build\." (
    mkdir "build" || goto failed
)
"%framework%\csc.exe" /nologo /target:winexe /optimize+ /out:build\LU4MarketTracker.exe /win32icon:tracker-icon.ico /resource:tracker-icon.ico,LU4MarketTracker.AppIcon /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Web.Extensions.dll Tracker.cs Crafting.cs Ui.cs SelfTest.cs
if errorlevel 1 goto failed
for %%F in (catalog.json equipment.json crafting.json icon_mapping.json craft_icons.json start.bat) do (
    copy /y "%%F" "build\%%F" >nul || goto failed
)
robocopy "icons" "build\icons" /E /R:2 /W:1 /NFL /NDL /NJH /NJS /NP >nul
if errorlevel 8 goto failed
echo Built: "%CD%\build\LU4MarketTracker.exe"
popd
exit /b 0

:failed
echo Build failed.
popd
exit /b 1
