@echo off
rem =====================================================================
rem  build-release.bat - build every AEAssist4 Release artifact in one go
rem
rem  Order is fixed: host AEAssist4.sln first, then acr\AEAssist.ACR.sln.
rem  ACR packages consume the host build output, so the host must be newer.
rem
rem  Usage:
rem    build-release.bat                        incremental build, Release/x64
rem    build-release.bat clean                  dotnet clean both solutions first
rem    build-release.bat pause                  keep the window open at the end
rem    build-release.bat /p:NuGetAudit=false    extra args go to dotnet build
rem
rem  Output: Output\Release\ (AEAssist4\, ACR\, Simulator\, Timelines\, Duties\,
rem  TimelineSkills\, AEAssist4.zip, pluginmaster.json), tools in Output\Tools\.
rem
rem  NOTE: keep this file ASCII-only. cmd.exe parses batch files with the
rem  OEM code page, so non-ASCII text here breaks the parser on some hosts.
rem =====================================================================
setlocal
cd /d "%~dp0"

set "CONFIG=Release"
set "PLATFORM=x64"
set "EXITCODE=0"
set "DO_CLEAN=0"
set "EXTRA="

rem Pause is opt-in ("pause" argument) so automation never blocks on stdin.
set "INTERACTIVE=0"

:parse
if "%~1"=="" goto run
if /i "%~1"=="clean" (
  set "DO_CLEAN=1"
  shift
  goto parse
)
if /i "%~1"=="pause" (
  set "INTERACTIVE=1"
  shift
  goto parse
)
set "EXTRA=%EXTRA% %~1"
shift
goto parse

:run
where dotnet >nul 2>nul
if errorlevel 1 (
  echo [ERR] dotnet not found. Install the .NET 10 SDK and put it on PATH.
  set "EXITCODE=1"
  goto done
)

echo ============================================================
echo  AEAssist4 Release build
echo    repo   : %CD%
echo    config : %CONFIG% / %PLATFORM%
echo    clean  : %DO_CLEAN%
echo    extra  : %EXTRA%
echo ============================================================

if "%DO_CLEAN%"=="1" (
  echo.
  echo === [clean 1/2] AEAssist4.sln ===
  dotnet clean AEAssist4.sln -c %CONFIG% -p:Platform=%PLATFORM% -nologo -v:q
  if errorlevel 1 (
    echo [ERR] host clean failed.
    set "EXITCODE=1"
    goto done
  )
  echo === [clean 2/2] acr\AEAssist.ACR.sln ===
  dotnet clean acr\AEAssist.ACR.sln -c %CONFIG% -p:Platform=%PLATFORM% -nologo -v:q
  if errorlevel 1 (
    echo [ERR] acr clean failed.
    set "EXITCODE=1"
    goto done
  )
  if exist "Output\%CONFIG%\AEAssist4" rmdir /s /q "Output\%CONFIG%\AEAssist4"
)

rem Remove pre-migration legacy nested Core/ and AEAssist4.Loader.* artifacts so incremental builds stay layout-clean.
if exist "Output\%CONFIG%\AEAssist4\Core" rmdir /s /q "Output\%CONFIG%\AEAssist4\Core"
if exist "Output\%CONFIG%\AEAssist4\AEAssist4.Loader.*" del /f /q "Output\%CONFIG%\AEAssist4\AEAssist4.Loader.*"

echo.
echo === [1/5] AEAssist4.sln (host: AEAssist4 / ImGuiEx / Analyzers / Contracts / Jobs / Mechanics / DutyFlow / Scripting / Simulation / Mocks) ===
dotnet build AEAssist4.sln -c %CONFIG% -p:Platform=%PLATFORM% -nologo -v:m %EXTRA%
if errorlevel 1 (
  echo.
  echo [ERR] host build failed; acr build skipped because it consumes host output.
  set "EXITCODE=1"
  goto done
)

echo.
echo === [1b/5] tools\AEAssist4.Studio (interactive DutyFlow and replay studio) ===
dotnet build tools\AEAssist4.Studio\AEAssist4.Studio.csproj -c %CONFIG% -p:Platform=%PLATFORM% -nologo -v:m %EXTRA%
if errorlevel 1 (
  echo.
  echo [ERR] AEAssist4.Studio build failed.
  set "EXITCODE=1"
  goto done
)

echo.
echo === [2/5] acr\AEAssist.ACR.sln (ACR: all ACR entry packages / Common / tools) ===
dotnet build acr\AEAssist.ACR.sln -c %CONFIG% -p:Platform=%PLATFORM% -nologo -v:m %EXTRA%
if errorlevel 1 (
  echo.
  echo [ERR] acr build failed.
  set "EXITCODE=1"
  goto done
)

if exist "Output\Tools\Timeline.Validator\AEAssist4.Timeline.Validator.dll" (
  echo.
  echo === [2b/5] Export ACR timeline API docs ===
  dotnet exec Output\Tools\Timeline.Validator\AEAssist4.Timeline.Validator.dll export-api --acr-dir Output\%CONFIG%\ACR
  if errorlevel 1 (
    echo.
    echo [ERR] export-api failed.
    set "EXITCODE=1"
    goto done
  )
)

echo.
echo === [3/5] Package TimelineSkills bundle ===
powershell -NoProfile -ExecutionPolicy Bypass -File tools\package-timeline-skills.ps1 -Configuration %CONFIG%
if errorlevel 1 (
  echo.
  echo [ERR] TimelineSkills packaging failed.
  set "EXITCODE=1"
  goto done
)

echo.
echo === [4/5] Stage official timelines and declarative duty data ===
powershell -NoProfile -ExecutionPolicy Bypass -File tools\stage-dev-timelines.ps1 -Configuration %CONFIG%
if errorlevel 1 (
  echo.
  echo [ERR] dev Timelines staging failed.
  set "EXITCODE=1"
  goto done
)

if exist "data\duties\manifest.json" (
  powershell -NoProfile -ExecutionPolicy Bypass -Command "$ErrorActionPreference='Stop'; $src=(Resolve-Path 'data\duties').Path; $dst=Join-Path $PWD 'Output\%CONFIG%\Duties'; if (Test-Path $dst) { Remove-Item -Recurse -Force $dst }; New-Item -ItemType Directory -Force -Path $dst | Out-Null; Get-ChildItem -Path $src -Recurse -File | Where-Object { $_.FullName -notmatch '[\\/]\.cache([\\/]|$)' -and $_.Name -notlike '*.tmp-*' } | ForEach-Object { $rel=$_.FullName.Substring($src.Length).TrimStart('\','/'); $to=Join-Path $dst $rel; $dir=Split-Path -Parent $to; if (-not (Test-Path $dir)) { New-Item -ItemType Directory -Force -Path $dir | Out-Null }; Copy-Item -Path $_.FullName -Destination $to -Force }"
  if errorlevel 1 (
    echo.
    echo [ERR] dev Duties staging failed.
    set "EXITCODE=1"
    goto done
  )
) else (
  echo [ERR] data\duties\manifest.json not found.
  set "EXITCODE=1"
  goto done
)

echo.
echo === [5/5] Package Dalamud plugin zip and pluginmaster.json ===
powershell -NoProfile -ExecutionPolicy Bypass -File tools\package-dalamud-release.ps1 -Configuration %CONFIG%
if errorlevel 1 (
  echo.
  echo [ERR] Dalamud release packaging failed.
  set "EXITCODE=1"
  goto done
)

echo.
echo ============================================================
echo  build finished
echo    plugin  Output\%CONFIG%\AEAssist4\  (AEAssist4.dll + AEAssist4.json + AEAssist4.deps.json)
echo    ACR     Output\%CONFIG%\ACR\  (23 built-in ACR packages)
echo    axes    Output\%CONFIG%\Timelines\_baseline\  (also used by the Simulator)
echo    duties  Output\%CONFIG%\Duties\  (declarative mechanics/strategies/waymarks/flows)
echo    skills  Output\%CONFIG%\TimelineSkills\
echo    zip     Output\%CONFIG%\AEAssist4.zip  (flat Dalamud custom repo package)
echo    master  Output\%CONFIG%\pluginmaster.json
echo    sim     Output\%CONFIG%\Simulator\
echo    tools   Output\Tools\
echo ============================================================

:done
if not "%EXITCODE%"=="0" echo exit code %EXITCODE%
if "%INTERACTIVE%"=="1" pause
endlocal & exit /b %EXITCODE%
