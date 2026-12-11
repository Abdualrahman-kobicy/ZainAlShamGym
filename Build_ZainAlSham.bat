@echo off
chcp 65001 >nul
setlocal enabledelayedexpansion

REM Always switch to the folder where this .bat file is located (fixes "Run as Administrator")
cd /d "%~dp0"

echo ========================================================
echo   ZainAlSham Gym - Auto Build and Installer Script
echo ========================================================
echo Current folder: %cd%
echo.

REM 1. Automatically locate ZainAlShamGym.csproj (supports root folder OR subfolder)
set "CSPROJ="
if exist "ZainAlShamGym\ZainAlShamGym.csproj" set "CSPROJ=ZainAlShamGym\ZainAlShamGym.csproj"
if not defined CSPROJ if exist "ZainAlShamGym.csproj" set "CSPROJ=ZainAlShamGym.csproj"
if not defined CSPROJ (
    for /r %%F in (*.csproj) do (
        if not defined CSPROJ set "CSPROJ=%%F"
    )
)

if not defined CSPROJ (
    echo [ERROR] Could not find any .csproj file in this folder!
    echo.
    echo This usually means you placed Build_ZainAlSham.bat inside the downloaded
    echo AI Studio web app folder instead of your ORIGINAL Windows WPF project folder
    echo ^(the one from your PC or GitHub that contains ZainAlShamGym.sln and ZainAlShamGym.csproj^).
    echo.
    echo Please copy Build_ZainAlSham.bat into your ORIGINAL ZainAlShamGym folder
    echo and double-click it again.
    echo.
    pause
    exit /b 1
)

echo [1/4] Found project: %CSPROJ%

REM 2. Check that .NET SDK is installed
where dotnet >nul 2>&1
if errorlevel 1 (
    echo.
    echo [ERROR] .NET SDK is not installed on this computer.
    echo Please install ".NET 8.0 SDK (Windows x64)" from:
    echo   https://dotnet.microsoft.com/download/dotnet/8.0
    echo Then double-click this script again.
    echo.
    pause
    exit /b 1
)

REM 3. Detect x86 vs x64 from .csproj (important for ZKTeco libzkfp.dll)
set "RID=win-x64"
findstr /I "<PlatformTarget>x86</PlatformTarget>" "%CSPROJ%" >nul 2>&1
if not errorlevel 1 (
    set "RID=win-x86"
)
echo [2/4] Detected target architecture: %RID%
echo.

REM 4. Clean previous output and publish self-contained build
if exist "publish_output" rmdir /s /q "publish_output"
echo [3/4] Publishing self-contained release into "publish_output"...
dotnet publish "%CSPROJ%" -c Release -r %RID% --self-contained true -o "publish_output"
if errorlevel 1 (
    echo.
    echo [ERROR] dotnet publish failed. Please copy or screenshot the error above and send it to me.
    echo.
    pause
    exit /b 1
)

echo.
echo [SUCCESS] Ready-to-run folder created at: "%cd%\publish_output"
echo You can copy the entire "publish_output" folder to C:\ZainAlSham on the client laptop!
echo.

REM 5. Optionally build ZainAlSham_Setup.exe if Inno Setup 6 and ZainAlSham_Setup.iss are present
set "ISCC="
if exist "C:\Program Files (x86)\Inno Setup 6\ISCC.exe" set "ISCC=C:\Program Files (x86)\Inno Setup 6\ISCC.exe"
if exist "C:\Program Files\Inno Setup 6\ISCC.exe" set "ISCC=C:\Program Files\Inno Setup 6\ISCC.exe"

if defined ISCC (
    if exist "ZainAlSham_Setup.iss" (
        echo [4/4] Found Inno Setup! Building ZainAlSham_Setup.exe...
        "%ISCC%" "ZainAlSham_Setup.iss"
        if not errorlevel 1 (
            echo.
            echo [SUCCESS] Installer created at: "%cd%\installer_output\ZainAlSham_Setup.exe"
        ) else (
            echo [WARNING] Inno Setup compilation failed, but "publish_output" is still ready to copy!
        )
    ) else (
        echo [4/4] Skipping Setup.exe ^(ZainAlSham_Setup.iss not found in this folder^).
    )
) else (
    echo [4/4] Inno Setup not installed - skipping Setup.exe.
    echo You do NOT need Setup.exe: just copy "publish_output" to C:\ZainAlSham on the client laptop.
)

echo.
echo ========================================================
echo   DONE!
echo ========================================================
pause
