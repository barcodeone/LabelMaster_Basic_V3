@echo off
chcp 65001 >nul
cd /d "%~dp0"
setlocal enabledelayedexpansion

echo ==================================================
echo [0/6] 실행 중인 LabelMaster 및 컴파일러 프로세스 정리...
taskkill /f /im LabelMaster.exe >nul 2>nul
taskkill /f /im LabelMaster_Basic_v2.exe >nul 2>nul
taskkill /f /im LabelMaster_Basic.exe >nul 2>nul
taskkill /f /im VBCSCompiler.exe >nul 2>nul
taskkill /f /im msbuild.exe >nul 2>nul
taskkill /f /im obfuscar.console.exe >nul 2>nul

:: Clear obj temp files to prevent defender lock conflicts
del /f /q "%~dp0obj\Release\*.exe" >nul 2>nul
del /f /q "%~dp0obj\Release\*.pdb" >nul 2>nul

echo ==================================================
echo [1/6] 현재 버전 확인 및 매뉴얼 문서 최신화...
:: 필요 시 아래 줄의 주석을 해제하여 빌드 버전을 자동 증가시킬 수 있습니다.
:: python "%~dp0update_version.py"
python "%~dp0update_docs.py"

:: Read Version from version.txt
set "APP_VERSION=2.0.0"
if exist "%~dp0version.txt" (
    set /p APP_VERSION=<"%~dp0version.txt"
)
echo [INFO] 현재 빌드 버전: v!APP_VERSION!

echo ==================================================
echo [2/6] MSBuild 경로 검색 및 Release 컴파일...
set MSBUILD_PATH=
set "VSWHERE=%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe"

if not exist "%VSWHERE%" goto CHECK_STATIC_MSBUILD
for /f "usebackq tokens=*" %%i in (`"%VSWHERE%" -latest -requires Microsoft.Component.MSBuild -find MSBuild\**\Bin\MSBuild.exe`) do (
    set "MSBUILD_PATH=%%i"
)

:CHECK_STATIC_MSBUILD
if "%MSBUILD_PATH%"=="" (
    if exist "C:\Program Files\Microsoft Visual Studio\2022\Community\MSBuild\Current\Bin\MSBuild.exe" (
        set "MSBUILD_PATH=C:\Program Files\Microsoft Visual Studio\2022\Community\MSBuild\Current\Bin\MSBuild.exe"
    )
)
if "%MSBUILD_PATH%"=="" (
    if exist "C:\Program Files (x86)\Microsoft Visual Studio\2019\Community\MSBuild\Current\Bin\MSBuild.exe" (
        set "MSBUILD_PATH=C:\Program Files (x86)\Microsoft Visual Studio\2019\Community\MSBuild\Current\Bin\MSBuild.exe"
    )
)

if "%MSBUILD_PATH%"=="" (
    echo [ERROR] MSBuild.exe를 찾을 수 없습니다!
    pause
    exit /b 1
)

echo [INFO] MSBuild 위치: "%MSBUILD_PATH%"
echo [2/6] 프로젝트 릴리즈 빌드 시작 (Release / AnyCPU)...
"%MSBUILD_PATH%" "%~dp0BarcodePrint.csproj" /p:Configuration=Release /p:Platform=AnyCPU /p:UseSharedCompilation=false /nr:false /t:Build

if %errorlevel% neq 0 (
    echo [WARNING] 빌드 잠금 재시도 중...
    timeout /t 2 >nul
    "%MSBUILD_PATH%" "%~dp0BarcodePrint.csproj" /p:Configuration=Release /p:Platform=AnyCPU /p:UseSharedCompilation=false /nr:false /t:Build
)

if %errorlevel% neq 0 (
    echo [ERROR] 빌드에 실패했습니다!
    pause
    exit /b %errorlevel%
)

echo ==================================================
echo [3/6] Obfuscar 코드 난독화 및 역컴파일 방지 적용...
where obfuscar.console >nul 2>nul
if %errorlevel% equ 0 (
    obfuscar.console "%~dp0obfuscar.xml"
    if !errorlevel! neq 0 (
        echo [WARNING] 난독화 실패. 기존 구버전 방지를 위해 Obfuscated 출력을 정리하고 원본 Release 빌드를 사용합니다.
        if exist "%~dp0bin\Release\Obfuscated\LabelMaster.exe" del /f /q "%~dp0bin\Release\Obfuscated\LabelMaster.exe"
    ) else (
        echo [SUCCESS] 난독화 및 문자열 암호화 완료!
    )
) else (
    echo [WARNING] obfuscar가 환경변수에 없습니다. 원본 Release 빌드를 사용합니다.
    if exist "%~dp0bin\Release\Obfuscated\LabelMaster.exe" del /f /q "%~dp0bin\Release\Obfuscated\LabelMaster.exe"
)

echo ==================================================
echo [4/6] ZIP / Microsoft Store MSIX / Windows Setup.exe 패키징...
python "%~dp0package_deploy.py"
if %errorlevel% neq 0 (
    echo [ERROR] 포터블 ZIP 패키징 실패!
    pause
    exit /b %errorlevel%
)

python "%~dp0build_msix.py"
if %errorlevel% neq 0 (
    echo [ERROR] Microsoft Store MSIX 패키징 실패!
    pause
    exit /b %errorlevel%
)

set "ISCC_PATH=C:\Program Files (x86)\Inno Setup 6\ISCC.exe"
if not exist "%ISCC_PATH%" (
    echo [ERROR] Inno Setup 6 ^(ISCC.exe^)를 찾을 수 없습니다: "%ISCC_PATH%"
    pause
    exit /b 1
)
"%ISCC_PATH%" "/DAppVersion=!APP_VERSION!" "%~dp0LabelMaster_Setup.iss"
if %errorlevel% neq 0 (
    echo [ERROR] Windows Setup.exe 생성 실패!
    pause
    exit /b %errorlevel%
)

echo ==================================================
echo [5/6] Cloudflare R2 버킷 자동 업로드 (버전명 파일만 신규 업로드 / 기존 파일 보존)...
python "%~dp0upload_to_r2.py" --versioned-only
if %errorlevel% neq 0 (
    echo [ERROR] Cloudflare R2 업로드 실패!
    pause
    exit /b %errorlevel%
)

:: [6/6] xpix.co.kr 서버 동기화 및 Google Drive 공식 배포 폴더 업로드 (기존 파일 무변경)
if not exist "%~dp0bin\LabelMaster_v!APP_VERSION!.zip" goto SKIP_XPIX

echo.
echo ==================================================
echo [6/6] xpix.co.kr 원격 서버 업로드 진행 (버전명 파일만 추가)...
echo [안내] Windows 전용 배포 경로: /root/labelmaster/windows
echo [안내] xpix 서버 디렉터리 확인을 위해 root@xpix.co.kr 비밀번호를 입력해주세요.
ssh root@xpix.co.kr "mkdir -p /root/labelmaster/windows"
if %errorlevel% neq 0 (
    echo [INFO] xpix.co.kr 동기화 생략 또는 실패 [Cloudflare R2 및 Google Drive 배포를 계속 진행합니다]
    goto SKIP_XPIX
)

echo [안내] 버전명 파일 업로드 (LabelMaster_v!APP_VERSION!.zip, LabelMaster_Setup_v!APP_VERSION!.exe)를 위해 비밀번호를 한 번 더 입력해주세요.
scp -O "%~dp0bin\LabelMaster_v!APP_VERSION!.zip" "%~dp0bin\LabelMaster_Setup_v!APP_VERSION!.exe" root@xpix.co.kr:/root/labelmaster/windows/
if %errorlevel% neq 0 (
    echo [INFO] xpix.co.kr 업로드 생략 또는 실패 [Cloudflare R2 및 Google Drive 배포를 계속 진행합니다]
    goto SKIP_XPIX
)
echo [INFO] xpix.co.kr Windows 경로 (/root/labelmaster/windows) 버전 파일 추가 완료!

:SKIP_XPIX

:: Google Drive 공식 배포 폴더 자동 업로드 (Windows 버전명 파일만)
echo.
echo ==================================================
echo [6/6] Google Drive 배포 폴더 동기화 진행 (Windows 전용 / 버전명 파일)...
python "%~dp0upload_all_to_gdrive.py" --windows-only --versioned-only
if %errorlevel% neq 0 (
    echo [WARNING] Google Drive 업로드 실패 또는 인증 필요
) else (
    echo [INFO] Google Drive Windows 버전 동기화 완료
)

echo ==================================================
echo [SUCCESS] LabelMaster v!APP_VERSION! 빌드, 설치파일/스토어 패키징 및 서버 배포 완료!
echo.
echo [로컬 생성 파일 확인]
echo - 로컬 배포 폴더:    bin\LabelMaster
echo - 포터블 ZIP 파일:   bin\LabelMaster_v!APP_VERSION!.zip
echo - 오프라인 Setup:    bin\LabelMaster_Setup_v!APP_VERSION!.exe
echo - 스토어 업로드 MSIX: bin\LabelMaster_v!APP_VERSION!.msix
echo.
echo [1. Cloudflare R2 다운로드 주소]
echo - ZIP:   https://pub-50e160c2ce5d41f6a4e2edcf7267f555.r2.dev/LabelMaster_v!APP_VERSION!.zip
echo - Setup: https://pub-50e160c2ce5d41f6a4e2edcf7267f555.r2.dev/LabelMaster_Setup_v!APP_VERSION!.exe
echo.
echo [2. xpix.co.kr 다운로드 주소]
echo - https://xpix.co.kr/labelmaster/windows/download
echo.
echo [3. Google Drive 공식 배포 폴더 주소]
echo - https://drive.google.com/drive/u/0/folders/18Ee0vrvlibAwPf9lP0HNeXpE2DENZv-h
echo.
pause
exit /b 0
