@echo off
setlocal enabledelayedexpansion
title CMF Web Portal Launcher

REM Resolve the folder containing this .bat file (strip trailing backslash)
set "PORTAL_DIR=%~dp0"
if "%PORTAL_DIR:~-1%"=="\" set "PORTAL_DIR=%PORTAL_DIR:~0,-1%"

echo ============================================================
echo   CMF Web Portal - Local Launcher
echo ============================================================
echo Portal folder: %PORTAL_DIR%
echo.

REM Ensure Web.config exists (fall back to Web.config.example if missing)
if not exist "%PORTAL_DIR%\Web.config" (
    if exist "%PORTAL_DIR%\Web.config.example" (
        echo [INFO] Web.config not found. Creating Web.config from Web.config.example...
        copy /Y "%PORTAL_DIR%\Web.config.example" "%PORTAL_DIR%\Web.config" >nul
        echo [WARN] Please update GNAI:ApiKey and SQL connectionString in Web.config if needed.
        echo.
    ) else (
        echo [ERROR] Neither Web.config nor Web.config.example was found in %PORTAL_DIR%.
        pause
        exit /b 1
    )
)

REM Locate IIS Express (Program Files, Program Files x86, PATH, or local folder)
:FIND_IIS
set "IIS_EXE="
if exist "%ProgramFiles%\IIS Express\iisexpress.exe" set "IIS_EXE=%ProgramFiles%\IIS Express\iisexpress.exe"
if not defined IIS_EXE if exist "%ProgramFiles(x86)%\IIS Express\iisexpress.exe" set "IIS_EXE=%ProgramFiles(x86)%\IIS Express\iisexpress.exe"
if not defined IIS_EXE if exist "%PORTAL_DIR%\iisexpress\iisexpress.exe" set "IIS_EXE=%PORTAL_DIR%\iisexpress\iisexpress.exe"
if not defined IIS_EXE (
    for /f "delims=" %%I in ('where iisexpress.exe 2^>nul') do (
        if not defined IIS_EXE set "IIS_EXE=%%I"
    )
)

if defined IIS_EXE goto IIS_FOUND

echo [WARN] Microsoft IIS Express is not installed or not found on this machine.
echo        IIS Express 10.0 is required to host the ASP.NET CMF Web Portal locally.
echo.

where winget >nul 2>&1
if "%ERRORLEVEL%"=="0" (
    echo Choose an option:
    echo   [1] Install IIS Express automatically via winget ^(recommended^)
    echo   [2] Open the Microsoft IIS Express 10.0 download page in browser
    echo   [3] Exit
    echo.
    set /p "IIS_CHOICE=Enter choice (1/2/3): "
    if "!IIS_CHOICE!"=="1" (
        echo.
        echo Installing Microsoft IIS Express via winget...
        winget install --id Microsoft.IISExpress --exact --accept-package-agreements --accept-source-agreements
        echo.
        echo Re-checking for IIS Express...
        goto FIND_IIS
    )
    if "!IIS_CHOICE!"=="2" (
        start "" "https://www.microsoft.com/en-us/download/details.aspx?id=48264"
        echo.
        echo Download and install IIS Express 10.0, then press any key here to retry launching...
        pause >nul
        goto FIND_IIS
    )
    exit /b 1
) else (
    echo winget is not available on this machine.
    echo Press any key to open the official Microsoft IIS Express 10.0 download page...
    pause >nul
    start "" "https://www.microsoft.com/en-us/download/details.aspx?id=48264"
    echo.
    echo After installing IIS Express 10.0, press any key here to retry launching...
    pause >nul
    goto FIND_IIS
)

:IIS_FOUND
echo [OK] Found IIS Express: "%IIS_EXE%"

REM Stop any existing IIS Express instance so default port 8080 is free
tasklist /FI "IMAGENAME eq iisexpress.exe" 2>nul | find /I "iisexpress.exe" >nul
if "%ERRORLEVEL%"=="0" (
    echo Stopping existing IIS Express instance...
    taskkill /F /IM iisexpress.exe >nul 2>&1
    timeout /t 1 /nobreak >nul
)

REM Find an available local port starting at 8080 (fallback 8081..8090 if busy)
set "PORT="
for %%P in (8080 8081 8082 8083 8084 8085 8086 8087 8088 8089 8090) do (
    if not defined PORT (
        netstat -ano 2>nul | findstr /R /C:":%%P .*LISTENING" >nul
        if errorlevel 1 set "PORT=%%P"
    )
)
if not defined PORT set "PORT=8080"

set "URL=http://localhost:%PORT%/CMF_Web_portal.aspx"

echo.
echo Starting CMF Web Portal...
echo Portal URL: %URL%
echo (Keep this window open while using the portal. Press Q or close window to stop.)
echo.

REM Open the portal in the default browser after IIS Express binds
start "" /B cmd /c "timeout /t 3 /nobreak >nul && start "" "%URL%""

REM Run IIS Express in this window
"%IIS_EXE%" /path:"%PORTAL_DIR%" /port:%PORT%

if errorlevel 1 (
    echo.
    echo [ERROR] IIS Express exited with an error. Check messages above.
    pause
)

endlocal
