@echo off
rem =====================================================================
rem  build-release.bat - build AEAssist4 Release artifacts
rem
rem  Default fast mode builds only the Dalamud plugin host and built-in
rem  ACR runtime packages in a single parallel MSBuild graph, skipping
rem  tests, offline tools, export-api, CLI smoke, and zip packaging.
rem  Full mode builds both complete solutions, exports API docs, packages
rem  TimelineSkills with CLI smoke, and builds all release zips.
rem
rem  Usage:
rem    build-release.bat                        fast incremental build (host + ACRs + data staging)
rem    build-release.bat host                   fast build, host plugin only (+ data staging)
rem    build-release.bat acr                    fast build, ACR packages only (+ data staging)
rem    build-release.bat release                release build (host + ACRs + Studio/Validator + zips, no tests)
rem    build-release.bat full                   full build including tests/tools, smoke, and zips
rem    build-release.bat smoke                  alias for full
rem    build-release.bat restore                force NuGet restore before building
rem    build-release.bat clean                  clean build outputs before building
rem    build-release.bat rebuild                rebuild without incremental compilation
rem    build-release.bat pause                  keep the window open at the end
rem    build-release.bat /p:NuGetAudit=false    extra args go to dotnet msbuild / build
rem
rem  NOTE: host and acr apply to fast mode only (full always builds all).
rem  NOTE: keep this file ASCII-only. cmd.exe parses batch files with the
rem  OEM code page, so non-ASCII text here breaks the parser on some hosts.
rem =====================================================================
setlocal
cd /d "%~dp0"

set "DOTNET_CLI_TELEMETRY_OPTOUT=1"
set "DOTNET_NOLOGO=1"

set "CONFIG=Release"
set "PLATFORM=x64"
set "EXITCODE=0"
set "DO_CLEAN=0"
set "DO_RELEASE=0"
set "DO_FULL=0"
set "DO_REBUILD=0"
set "FORCE_RESTORE=0"
set "FAST_SCOPE=all"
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
if /i "%~1"=="release" (
  set "DO_RELEASE=1"
  shift
  goto parse
)
if /i "%~1"=="full" (
  set "DO_FULL=1"
  shift
  goto parse
)
if /i "%~1"=="smoke" (
  set "DO_FULL=1"
  shift
  goto parse
)
if /i "%~1"=="host" (
  set "FAST_SCOPE=host"
  shift
  goto parse
)
if /i "%~1"=="acr" (
  set "FAST_SCOPE=acr"
  shift
  goto parse
)
if /i "%~1"=="restore" (
  set "FORCE_RESTORE=1"
  shift
  goto parse
)
if /i "%~1"=="rebuild" (
  set "DO_REBUILD=1"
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

if "%DO_FULL%"=="1" goto run_full
if "%DO_RELEASE%"=="1" goto run_release

rem =====================================================================
rem  Fast mode (default): tools\build-fast.proj + direct robocopy staging
rem =====================================================================
set "NEED_FAST_RESTORE=0"
if "%DO_CLEAN%"=="1" set "NEED_FAST_RESTORE=1"
if "%FORCE_RESTORE%"=="1" set "NEED_FAST_RESTORE=1"
if "%NEED_FAST_RESTORE%"=="0" (
  powershell -NoProfile -ExecutionPolicy Bypass -Command "$scope='%FAST_SCOPE%'; $ps=@(); if($scope -ne 'acr'){$ps+='src\AEAssist4\AEAssist4.csproj'}; if($scope -ne 'host'){$ps+='acr\src\AEAssist4.ACR.Common\AEAssist4.ACR.Common.csproj'; $ps+=@(Get-ChildItem 'acr\src\AEAssist.ACR.*' -Directory -ErrorAction SilentlyContinue | ForEach-Object { Get-ChildItem $_.FullName -Filter '*.csproj' -File | Select-Object -First 1 -ExpandProperty FullName })}; $stale=$false; foreach($p in $ps){ if(-not $p -or -not (Test-Path -LiteralPath $p)){continue}; $a=Join-Path (Split-Path $p -Parent) 'obj\project.assets.json'; if(-not (Test-Path -LiteralPath $a) -or ((Get-Item -LiteralPath $p).LastWriteTimeUtc -gt (Get-Item -LiteralPath $a).LastWriteTimeUtc)){ $stale=$true; break } }; if($stale){exit 1}else{exit 0}" >nul 2>nul
  if errorlevel 1 set "NEED_FAST_RESTORE=1"
)

set "FAST_TARGET=Build"
if "%DO_REBUILD%"=="1" if "%DO_CLEAN%"=="0" set "FAST_TARGET=Rebuild"

echo ============================================================
echo  AEAssist4 Release build ^(fast mode^)
echo    repo    : %CD%
echo    config  : %CONFIG% / %PLATFORM%
echo    scope   : %FAST_SCOPE%
echo    clean   : %DO_CLEAN%
echo    rebuild : %DO_REBUILD%
echo    restore : %NEED_FAST_RESTORE%
echo    extra   : %EXTRA%
echo ============================================================

if "%DO_CLEAN%"=="1" (
  echo.
  echo === [clean] tools\build-fast.proj ^(scope=%FAST_SCOPE%^) ===
  dotnet msbuild tools\build-fast.proj -t:Clean -m -nologo -v:q -p:Configuration=%CONFIG% -p:Platform=%PLATFORM% -p:FastScope=%FAST_SCOPE%
  if errorlevel 1 (
    echo [ERR] fast clean failed.
    set "EXITCODE=1"
    goto done
  )
  if /i not "%FAST_SCOPE%"=="acr" if exist "Output\%CONFIG%\AEAssist4" rmdir /s /q "Output\%CONFIG%\AEAssist4"
  if /i not "%FAST_SCOPE%"=="host" if exist "Output\%CONFIG%\ACR" rmdir /s /q "Output\%CONFIG%\ACR"
)

rem Remove pre-migration legacy nested Core/ and AEAssist4.Loader.* artifacts so incremental builds stay layout-clean.
if exist "Output\%CONFIG%\AEAssist4\Core" rmdir /s /q "Output\%CONFIG%\AEAssist4\Core"
if exist "Output\%CONFIG%\AEAssist4\AEAssist4.Loader.*" del /f /q "Output\%CONFIG%\AEAssist4\AEAssist4.Loader.*"

if "%NEED_FAST_RESTORE%"=="1" (
  echo.
  echo === [restore] tools\build-fast.proj ^(scope=%FAST_SCOPE%^) ===
  dotnet msbuild tools\build-fast.proj -t:Restore -m -nologo -v:m -p:Configuration=%CONFIG% -p:Platform=%PLATFORM% -p:FastScope=%FAST_SCOPE%
  if errorlevel 1 (
    echo [ERR] fast restore failed.
    set "EXITCODE=1"
    goto done
  )
)

echo.
echo === [1/2] Build runtime graph ^(tools\build-fast.proj, scope=%FAST_SCOPE%, target=%FAST_TARGET%^) ===
dotnet msbuild tools\build-fast.proj -t:%FAST_TARGET% -m -nologo -v:q /clp:Summary -p:Configuration=%CONFIG% -p:Platform=%PLATFORM% -p:FastScope=%FAST_SCOPE% %EXTRA%
if errorlevel 1 (
  echo.
  echo [ERR] fast build failed.
  set "EXITCODE=1"
  goto done
)

echo.
echo === [2/2] Stage official timelines and declarative duty data ===
if not exist "acr\config\timelines\_baseline\timeline-repo.json" (
  echo [ERR] acr\config\timelines\_baseline\timeline-repo.json not found.
  set "EXITCODE=1"
  goto done
)
if not exist "Output\%CONFIG%\Timelines\_baseline" mkdir "Output\%CONFIG%\Timelines\_baseline"

robocopy "acr\config\timelines\_baseline" "Output\%CONFIG%\Timelines\_baseline" "timeline-repo.json" /NFL /NDL /NJH /NJS /NC /NS /NP >nul
if errorlevel 8 (
  echo [ERR] baseline timeline-repo.json staging failed.
  set "EXITCODE=1"
  goto done
)
robocopy "acr\config\timelines\_baseline\encounters" "Output\%CONFIG%\Timelines\_baseline\encounters" /MIR /XD ".cache" /XF "*.tmp-*" /NFL /NDL /NJH /NJS /NC /NS /NP >nul
if errorlevel 8 (
  echo [ERR] baseline encounters staging failed.
  set "EXITCODE=1"
  goto done
)
robocopy "acr\config\timelines\_baseline\i18n" "Output\%CONFIG%\Timelines\_baseline\i18n" /MIR /XD ".cache" /XF "*.tmp-*" /NFL /NDL /NJH /NJS /NC /NS /NP >nul
if errorlevel 8 (
  echo [ERR] baseline i18n staging failed.
  set "EXITCODE=1"
  goto done
)
if exist "acr\config\timelines\_baseline\jobs" (
  robocopy "acr\config\timelines\_baseline\jobs" "Output\%CONFIG%\Timelines\_baseline\jobs" /MIR /XD ".cache" /XF "*.tmp-*" /NFL /NDL /NJH /NJS /NC /NS /NP >nul
  if errorlevel 8 (
    echo [ERR] baseline jobs staging failed.
    set "EXITCODE=1"
    goto done
  )
) else (
  if exist "Output\%CONFIG%\Timelines\_baseline\jobs" rmdir /s /q "Output\%CONFIG%\Timelines\_baseline\jobs"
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

echo.
echo ============================================================
echo  fast build finished ^(scope=%FAST_SCOPE%^)
if /i not "%FAST_SCOPE%"=="acr" echo    plugin  Output\%CONFIG%\AEAssist4\  ^(AEAssist4.dll + AEAssist4.json + AEAssist4.deps.json^)
if /i not "%FAST_SCOPE%"=="host" echo    ACR     Output\%CONFIG%\ACR\  ^(23 built-in ACR packages + BaseClassAI^)
echo    axes    Output\%CONFIG%\Timelines\_baseline\
echo    duties  Output\%CONFIG%\Duties\
echo    skip    tests, tools ^(Simulator/Studio/TimelineSkills^), export-api, smoke, zips
echo            ^(pass "full" to run the complete release build and package zips^)
echo ============================================================
goto done

:run_release
rem =====================================================================
rem  Release mode ("release"): host + ACRs + Validator + Studio in one
rem  parallel MSBuild graph, batched export-api, data staging, and zips
rem  (skips tests, benchmarks, and Simulator).
rem =====================================================================
set "NEED_REL_RESTORE=0"
if "%DO_CLEAN%"=="1" set "NEED_REL_RESTORE=1"
if "%FORCE_RESTORE%"=="1" set "NEED_REL_RESTORE=1"
if "%NEED_REL_RESTORE%"=="0" (
  powershell -NoProfile -ExecutionPolicy Bypass -Command "$ps=@('src\AEAssist4\AEAssist4.csproj','acr\src\AEAssist4.ACR.Common\AEAssist4.ACR.Common.csproj','acr\tools\AEAssist4.Timeline.Validator\AEAssist4.Timeline.Validator.csproj','tools\AEAssist4.Studio\AEAssist4.Studio.csproj'); $ps+=@(Get-ChildItem 'acr\src\AEAssist.ACR.*' -Directory -ErrorAction SilentlyContinue | ForEach-Object { Get-ChildItem $_.FullName -Filter '*.csproj' -File | Select-Object -First 1 -ExpandProperty FullName }); $stale=$false; foreach($p in $ps){ if(-not $p -or -not (Test-Path -LiteralPath $p)){continue}; $a=Join-Path (Split-Path $p -Parent) 'obj\project.assets.json'; if(-not (Test-Path -LiteralPath $a) -or ((Get-Item -LiteralPath $p).LastWriteTimeUtc -gt (Get-Item -LiteralPath $a).LastWriteTimeUtc)){ $stale=$true; break } }; if($stale){exit 1}else{exit 0}" >nul 2>nul
  if errorlevel 1 set "NEED_REL_RESTORE=1"
)

set "REL_TARGET=Build"
if "%DO_REBUILD%"=="1" if "%DO_CLEAN%"=="0" set "REL_TARGET=Rebuild"

echo ============================================================
echo  AEAssist4 Release build ^(release mode, no tests/benchmarks^)
echo    repo    : %CD%
echo    config  : %CONFIG% / %PLATFORM%
echo    clean   : %DO_CLEAN%
echo    rebuild : %DO_REBUILD%
echo    restore : %NEED_REL_RESTORE%
echo    extra   : %EXTRA%
echo ============================================================

if "%DO_CLEAN%"=="1" (
  echo.
  echo === [clean] tools\build-fast.proj ^(BuildReleaseTools=true^) ===
  dotnet msbuild tools\build-fast.proj -t:Clean -m -nologo -v:q -p:Configuration=%CONFIG% -p:Platform=%PLATFORM% -p:FastScope=all -p:BuildReleaseTools=true
  if errorlevel 1 (
    echo [ERR] release clean failed.
    set "EXITCODE=1"
    goto done
  )
  if exist "Output\%CONFIG%\AEAssist4" rmdir /s /q "Output\%CONFIG%\AEAssist4"
  if exist "Output\%CONFIG%\ACR" rmdir /s /q "Output\%CONFIG%\ACR"
)

if exist "Output\%CONFIG%\AEAssist4\Core" rmdir /s /q "Output\%CONFIG%\AEAssist4\Core"
if exist "Output\%CONFIG%\AEAssist4\AEAssist4.Loader.*" del /f /q "Output\%CONFIG%\AEAssist4\AEAssist4.Loader.*"

if "%NEED_REL_RESTORE%"=="1" (
  echo.
  echo === [restore] tools\build-fast.proj ^(BuildReleaseTools=true^) ===
  dotnet msbuild tools\build-fast.proj -t:Restore -m -nologo -v:m -p:Configuration=%CONFIG% -p:Platform=%PLATFORM% -p:FastScope=all -p:BuildReleaseTools=true
  if errorlevel 1 (
    echo [ERR] release restore failed.
    set "EXITCODE=1"
    goto done
  )
)

echo.
echo === [1/4] Build runtime + release tools graph ^(tools\build-fast.proj, target=%REL_TARGET%^) ===
dotnet msbuild tools\build-fast.proj -t:%REL_TARGET% -m -nologo -v:q /clp:Summary -p:Configuration=%CONFIG% -p:Platform=%PLATFORM% -p:FastScope=all -p:BuildReleaseTools=true %EXTRA%
if errorlevel 1 (
  echo.
  echo [ERR] release build failed.
  set "EXITCODE=1"
  goto done
)

if exist "Output\Tools\Timeline.Validator\AEAssist4.Timeline.Validator.dll" (
  echo.
  echo === [1b/4] Export ACR timeline API docs ^(single batched pass^) ===
  dotnet exec Output\Tools\Timeline.Validator\AEAssist4.Timeline.Validator.dll export-api --acr-dir Output\%CONFIG%\ACR
  if errorlevel 1 (
    echo.
    echo [ERR] export-api failed.
    set "EXITCODE=1"
    goto done
  )
)

echo.
echo === [2/4] Package TimelineSkills bundle ===
powershell -NoProfile -ExecutionPolicy Bypass -File tools\package-timeline-skills.ps1 -Configuration %CONFIG%
if errorlevel 1 (
  echo.
  echo [ERR] TimelineSkills packaging failed.
  set "EXITCODE=1"
  goto done
)

echo.
echo === [3/4] Stage official timelines and declarative duty data ===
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

echo.
echo === [4/4] Package Dalamud plugin zip, studio tools zip, and pluginmaster.json ===
powershell -NoProfile -ExecutionPolicy Bypass -File tools\package-dalamud-release.ps1 -Configuration %CONFIG%
if errorlevel 1 (
  echo.
  echo [ERR] Dalamud release packaging failed.
  set "EXITCODE=1"
  goto done
)
powershell -NoProfile -ExecutionPolicy Bypass -File tools\package-studio-tools.ps1 -Configuration %CONFIG% -SkipTimelineStudioSmoke
if errorlevel 1 (
  echo.
  echo [ERR] Studio tools packaging failed.
  set "EXITCODE=1"
  goto done
)

echo.
echo ============================================================
echo  release build finished
echo    plugin  Output\%CONFIG%\AEAssist4\
echo    ACR     Output\%CONFIG%\ACR\
echo    axes    Output\%CONFIG%\Timelines\_baseline\
echo    duties  Output\%CONFIG%\Duties\
echo    skills  Output\%CONFIG%\TimelineSkills\
echo    zip     Output\%CONFIG%\AEAssist4.zip
echo    tools   Output\%CONFIG%\AEAssist4-Tools.zip
echo    master  Output\%CONFIG%\pluginmaster.json
echo    skip    tests, benchmarks, Simulator ^(pass "full" to build complete solutions^)
echo ============================================================
goto done

:run_full
rem =====================================================================
rem  Full mode ("full" / "smoke"): complete solutions, smoke, and zips
rem =====================================================================
set "NEED_HOST_RESTORE=0"
set "NEED_ACR_RESTORE=0"
if "%DO_CLEAN%"=="1" (
  set "NEED_HOST_RESTORE=1"
  set "NEED_ACR_RESTORE=1"
)
if "%FORCE_RESTORE%"=="1" (
  set "NEED_HOST_RESTORE=1"
  set "NEED_ACR_RESTORE=1"
)
if "%NEED_HOST_RESTORE%"=="0" (
  powershell -NoProfile -ExecutionPolicy Bypass -Command "$ps=@(git ls-files 'src/*.csproj' 'test/*.csproj' 'tools/*.csproj' 2>$null); $stale=$false; foreach($p in $ps){ if(-not $p -or -not (Test-Path -LiteralPath $p)){continue}; $a=Join-Path (Split-Path $p -Parent) 'obj\project.assets.json'; if(-not (Test-Path -LiteralPath $a) -or ((Get-Item -LiteralPath $p).LastWriteTimeUtc -gt (Get-Item -LiteralPath $a).LastWriteTimeUtc)){ $stale=$true; break } }; if($stale){exit 1}else{exit 0}" >nul 2>nul
  if errorlevel 1 set "NEED_HOST_RESTORE=1"
)
if "%NEED_ACR_RESTORE%"=="0" (
  powershell -NoProfile -ExecutionPolicy Bypass -Command "$ps=@(git ls-files 'acr/*.csproj' 2>$null); $stale=$false; foreach($p in $ps){ if(-not $p -or -not (Test-Path -LiteralPath $p)){continue}; $a=Join-Path (Split-Path $p -Parent) 'obj\project.assets.json'; if(-not (Test-Path -LiteralPath $a) -or ((Get-Item -LiteralPath $p).LastWriteTimeUtc -gt (Get-Item -LiteralPath $a).LastWriteTimeUtc)){ $stale=$true; break } }; if($stale){exit 1}else{exit 0}" >nul 2>nul
  if errorlevel 1 set "NEED_ACR_RESTORE=1"
)
set "HOST_RESTORE_ARG=--no-restore"
if "%NEED_HOST_RESTORE%"=="1" set "HOST_RESTORE_ARG="
set "ACR_RESTORE_ARG=--no-restore"
if "%NEED_ACR_RESTORE%"=="1" set "ACR_RESTORE_ARG="
set "REBUILD_ARG="
if "%DO_REBUILD%"=="1" if "%DO_CLEAN%"=="0" set "REBUILD_ARG=--no-incremental"

echo ============================================================
echo  AEAssist4 Release build ^(full mode^)
echo    repo    : %CD%
echo    config  : %CONFIG% / %PLATFORM%
echo    clean   : %DO_CLEAN%
echo    rebuild : %DO_REBUILD%
echo    restore : host=%NEED_HOST_RESTORE% acr=%NEED_ACR_RESTORE%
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
dotnet build AEAssist4.sln -c %CONFIG% -p:Platform=%PLATFORM% %HOST_RESTORE_ARG% %REBUILD_ARG% -nologo -v:m %EXTRA%
if errorlevel 1 (
  echo.
  echo [ERR] host build failed; acr build skipped because it consumes host output.
  set "EXITCODE=1"
  goto done
)

echo.
echo === [2/5] acr\AEAssist.ACR.sln (ACR: all ACR entry packages / Common / tools) ===
dotnet build acr\AEAssist.ACR.sln -c %CONFIG% -p:Platform=%PLATFORM% -p:GenerateTimelineApiDocs=false %ACR_RESTORE_ARG% %REBUILD_ARG% -nologo -v:m %EXTRA%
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

echo.
echo === [5/5] Package Dalamud plugin zip, studio tools zip, and pluginmaster.json ===
powershell -NoProfile -ExecutionPolicy Bypass -File tools\package-dalamud-release.ps1 -Configuration %CONFIG%
if errorlevel 1 (
  echo.
  echo [ERR] Dalamud release packaging failed.
  set "EXITCODE=1"
  goto done
)
powershell -NoProfile -ExecutionPolicy Bypass -File tools\package-studio-tools.ps1 -Configuration %CONFIG% -SkipTimelineStudioSmoke
if errorlevel 1 (
  echo.
  echo [ERR] Studio tools packaging failed.
  set "EXITCODE=1"
  goto done
)

echo.
echo ============================================================
echo  build finished
echo    plugin  Output\%CONFIG%\AEAssist4\  ^(AEAssist4.dll + AEAssist4.json + AEAssist4.deps.json^)
echo    ACR     Output\%CONFIG%\ACR\  ^(23 built-in ACR packages^)
echo    axes    Output\%CONFIG%\Timelines\_baseline\  ^(also used by the Simulator^)
echo    duties  Output\%CONFIG%\Duties\  ^(declarative mechanics/strategies/waymarks/flows^)
echo    skills  Output\%CONFIG%\TimelineSkills\
echo    zip     Output\%CONFIG%\AEAssist4.zip  ^(flat Dalamud custom repo package^)
echo    tools   Output\%CONFIG%\AEAssist4-Tools.zip  ^(standalone Timeline Studio + AEAssist4.Studio bundle^)
echo    master  Output\%CONFIG%\pluginmaster.json
echo    sim     Output\%CONFIG%\Simulator\
echo    tools   Output\Tools\
echo ============================================================

:done
if not "%EXITCODE%"=="0" echo exit code %EXITCODE%
if "%INTERACTIVE%"=="1" pause
endlocal & exit /b %EXITCODE%
