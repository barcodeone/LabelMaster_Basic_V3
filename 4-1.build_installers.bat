@echo off
chcp 65001 >nul
cd /d "%~dp0"
setlocal enabledelayedexpansion

set "APP_VERSION=1.2.6"
if exist "%~dp0version.txt" (
    set /p APP_VERSION=<"%~dp0version.txt"
)

set "MSBUILD_PATH=C:\Program Files\Microsoft Visual Studio\2022\Community\MSBuild\Current\Bin\MSBuild.exe"
if not exist "%MSBUILD_PATH%" (
    echo [ERROR] MSBuild.exe not found: "%MSBUILD_PATH%"
    goto FAIL
)

echo [1/4] Building Release (AnyCPU)...
"%MSBUILD_PATH%" "%~dp0BarcodePrint.csproj" /p:Configuration=Release /p:Platform=AnyCPU /p:UseSharedCompilation=false /nr:false /t:Build /v:minimal
if %errorlevel% neq 0 goto FAIL

echo [1.5/4] Running Obfuscar (if installed)...
where obfuscar.console >nul 2>nul
if %errorlevel% equ 0 (
    obfuscar.console "%~dp0obfuscar.xml"
    if !errorlevel! neq 0 (
        if exist "%~dp0bin\Release\Obfuscated\LabelMaster.exe" del /f /q "%~dp0bin\Release\Obfuscated\LabelMaster.exe"
    )
) else (
    if exist "%~dp0bin\Release\Obfuscated\LabelMaster.exe" del /f /q "%~dp0bin\Release\Obfuscated\LabelMaster.exe"
)

echo [2/4] Packaging portable ZIP (package_deploy.py)...
python "%~dp0package_deploy.py"
if %errorlevel% neq 0 goto FAIL

echo [3/4] Building Microsoft Store MSIX (build_msix.py)...
python "%~dp0build_msix.py"
if %errorlevel% neq 0 goto FAIL

echo [4/4] Building Inno Setup installer (LabelMaster_Setup_v%APP_VERSION%.exe)...
"C:\Program Files (x86)\Inno Setup 6\ISCC.exe" /DAppVersion=%APP_VERSION% "%~dp0LabelMaster_Setup.iss"
if %errorlevel% neq 0 goto FAIL

echo.
echo [SUCCESS] All installers built:
echo   - bin\LabelMaster_v%APP_VERSION%.zip
echo   - bin\LabelMaster_v%APP_VERSION%.msix
echo   - bin\LabelMaster_Setup_v%APP_VERSION%.exe
echo.
pause
exit /b 0

:FAIL
set "EXIT_CODE=%errorlevel%"
if "%EXIT_CODE%"=="0" set "EXIT_CODE=1"
echo.
echo [ERROR] Build/packaging failed (code: %EXIT_CODE%).
pause
exit /b %EXIT_CODE%
