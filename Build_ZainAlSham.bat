@echo off
chcp 65001 >nul
setlocal enabledelayedexpansion

echo ========================================================
echo   ZainAlSham Gym - Auto Build & Installer Script
echo ========================================================
echo.

REM 1. Check that we are in the original WPF repository folder
set "CSPROJ=ZainAlShamGym\ZainAlShamGym.csproj"
if not exist "%CSPROJ%" (
    echo [ERROR] Could not find "%CSPROJ%".
    echo Please copy this file into the root folder of your original ZainAlShamGym project
    echo ^(the same folder that contains ZainAlShamGym.sln^) and double-click it again.
    echo.
    pause
    exit /b 1
)

REM 2. Check that .NET SDK is installed
where dotnet >nul 2>&1
if errorlevel 1 (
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
echo [1/3] Detected target architecture: %RID%
echo.

REM 4. Clean previous output and publish self-contained build
if exist "publish_output" rmdir /s /q "publish_output"
echo [2/3] Publishing self-contained release into "publish_output"...
dotnet publish "%CSPROJ%" -c Release -r %RID% --self-contained true -o "publish_output"
if errorlevel 1 (
    echo.
    echo [ERROR] dotnet publish failed. Please copy the error message above and send it to me.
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
        echo [3/3] Found Inno Setup! Building ZainAlSham_Setup.exe...
        "%ISCC%" "ZainAlSham_Setup.iss"
        if not errorlevel 1 (
            echo.
            echo [SUCCESS] Installer created at: "%cd%\installer_output\ZainAlSham_Setup.exe"
        ) else (
            echo [WARNING] Inno Setup compilation failed, but "publish_output" is still ready to copy!
        )
    ) else (
        echo [3/3] Skipping Setup.exe ^(ZainAlSham_Setup.iss not found in this folder^).
    )
) else (
    echo [3/3] Inno Setup not installed - skipping Setup.exe.
    echo You do NOT need Setup.exe: just copy "publish_output" to C:\ZainAlSham on the client laptop.
)

echo.
echo ========================================================
echo   DONE!
echo ========================================================
pause
