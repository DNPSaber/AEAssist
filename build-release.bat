@echo off
rem =====================================================================
rem  build-release.bat - build every AEAssist4 Release artifact in one go
rem
rem  Order is fixed: host AEAssist4.sln first, then acr\AEAssist.ACR.sln.
rem  ACR packages consume the host build output, so the host must be newer.
rem
rem  Usage:
rem    build-release.bat                        incremental build, Release/x64 (skips CLI smoke and zip)
rem    build-release.bat full                   full build including CLI smoke and zip (used by publish-release.ps1)
rem    build-release.bat smoke                  alias for full
rem    build-release.bat restore                force NuGet restore before building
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
set "DO_SMOKE=0"
set "FORCE_RESTORE=0"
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
if /i "%~1"=="full" (
  set "DO_SMOKE=1"
  shift
  goto parse
)
if /i "%~1"=="smoke" (
  set "DO_SMOKE=1"
  shift
  goto parse
)
if /i "%~1"=="restore" (
  set "FORCE_RESTORE=1"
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

set "HOST_RESTORE_ARG="
if "%DO_CLEAN%"=="0" if "%FORCE_RESTORE%"=="0" if exist "src\AEAssist4\obj\project.assets.json" set "HOST_RESTORE_ARG=--no-restore"
set "ACR_RESTORE_ARG="
if "%DO_CLEAN%"=="0" if "%FORCE_RESTORE%"=="0" if exist "acr\src\AEAssist.ACR.BardAI\obj\project.assets.json" if exist "acr\tools\AEAssist4.Timeline.Validator\obj\project.assets.json" set "ACR_RESTORE_ARG=--no-restore"
set "SKILLS_SMOKE_ARG=-SkipSmoke"
if "%DO_SMOKE%"=="1" set "SKILLS_SMOKE_ARG="

echo ============================================================
echo  AEAssist4 Release build
echo    repo    : %CD%
echo    config  : %CONFIG% / %PLATFORM%
echo    clean   : %DO_CLEAN%
echo    smoke   : %DO_SMOKE%
echo    restore : host=%HOST_RESTORE_ARG% acr=%ACR_RESTORE_ARG%
echo    extra   : %EXTRA%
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
echo === [1/5] AEAssist4.sln (host: AEAssist4 / ImGuiEx / Analyzers / Contracts / Jobs / Mechanics / DutyFlow / Scripting / Simulation / Mocks / Studio) ===
dotnet build AEAssist4.sln -c %CONFIG% -p:Platform=%PLATFORM% %HOST_RESTORE_ARG% -nologo -v:m %EXTRA%
if errorlevel 1 (
  echo.
  echo [ERR] host build failed; acr build skipped because it consumes host output.
  set "EXITCODE=1"
  goto done
)

echo.
echo === [2/5] acr\AEAssist.ACR.sln (ACR: all ACR entry packages / Common / tools) ===
dotnet build acr\AEAssist.ACR.sln -c %CONFIG% -p:Platform=%PLATFORM% %ACR_RESTORE_ARG% -nologo -v:m %EXTRA%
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
powershell -NoProfile -ExecutionPolicy Bypass -File tools\package-timeline-skills.ps1 -Configuration %CONFIG% %SKILLS_SMOKE_ARG%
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
  robocopy "data\duties" "Output\%CONFIG%\Duties" /MIR /XD ".cache" /XF "*.tmp-*" /NFL /NDL /NJH /NJS /NC /NS /NP >nul
  if errorlevel 8 (
    echo [ERR] dev Duties staging failed.
    set "EXITCODE=1"
    goto done
  )
) else (
  echo [ERR] data\duties\manifest.json not found.
  set "EXITCODE=1"
  goto done
)

if "%DO_SMOKE%"=="1" (
  echo.
  echo === [5/5] Package Dalamud plugin zip, studio tools zip, and pluginmaster.json ===
  powershell -NoProfile -ExecutionPolicy Bypass -File tools\package-dalamud-release.ps1 -Configuration %CONFIG%
  if errorlevel 1 (
    echo.
    echo [ERR] Dalamud release packaging failed.
    set "EXITCODE=1"
    goto done
  )
  powershell -NoProfile -ExecutionPolicy Bypass -File tools\package-studio-tools.ps1 -Configuration %CONFIG%
  if errorlevel 1 (
    echo.
    echo [ERR] Studio tools packaging failed.
    set "EXITCODE=1"
    goto done
  )
) else (
  echo.
  echo === [5/5] Skipped zip packaging in fast mode ^(run "build-release.bat full" to package AEAssist4.zip and AEAssist4-Tools.zip^) ===
)

echo.
echo ============================================================
echo  build finished
echo    plugin  Output\%CONFIG%\AEAssist4\  (AEAssist4.dll + AEAssist4.json + AEAssist4.deps.json)
echo    ACR     Output\%CONFIG%\ACR\  (23 built-in ACR packages)
echo    axes    Output\%CONFIG%\Timelines\_baseline\  (also used by the Simulator)
echo    duties  Output\%CONFIG%\Duties\  (declarative mechanics/strategies/waymarks/flows)
echo    skills  Output\%CONFIG%\TimelineSkills\
if "%DO_SMOKE%"=="1" (
echo    zip     Output\%CONFIG%\AEAssist4.zip  ^(flat Dalamud custom repo package^)
echo    tools   Output\%CONFIG%\AEAssist4-Tools.zip  ^(standalone Timeline Studio + AEAssist4.Studio bundle^)
echo    master  Output\%CONFIG%\pluginmaster.json
) else (
echo    zip     skipped ^(fast mode; pass "full" to create AEAssist4.zip and pluginmaster.json^)
)
echo    sim     Output\%CONFIG%\Simulator\
echo    tools   Output\Tools\
echo ============================================================

:done
if not "%EXITCODE%"=="0" echo exit code %EXITCODE%
if "%INTERACTIVE%"=="1" pause
endlocal & exit /b %EXITCODE%
