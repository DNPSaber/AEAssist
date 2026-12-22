@echo off
setlocal
set "ROOT_DIR=%~dp0"
set "STUDIO_DLL=%ROOT_DIR%Output\Tools\Studio\AEAssist4.Studio.dll"
set "STUDIO_PROJ=%ROOT_DIR%tools\AEAssist4.Studio\AEAssist4.Studio.csproj"
set "CONFIG=Release"
set "DO_REBUILD=0"
set "NO_BUILD=0"
set "PASS_ARGS="

:parse_args
if "%~1"=="" goto done_args
if /I "%~1"=="--rebuild" (
    set "DO_REBUILD=1"
    shift
    goto parse_args
)
if /I "%~1"=="--no-build" (
    set "NO_BUILD=1"
    shift
    goto parse_args
)
if /I "%~1"=="--debug" (
    set "CONFIG=Debug"
    shift
    goto parse_args
)
set "PASS_ARGS=%PASS_ARGS% %1"
shift
goto parse_args

:done_args
if "%NO_BUILD%"=="1" (
    if exist "%STUDIO_DLL%" goto launch
)

if "%DO_REBUILD%"=="1" (
    echo [Studio] Rebuilding AEAssist4.Studio ^(%CONFIG% x64^)...
    dotnet build "%STUDIO_PROJ%" -c %CONFIG% -p:Platform=x64 --no-incremental
) else (
    echo [Studio] Building AEAssist4.Studio incrementally ^(%CONFIG% x64^)...
    dotnet build "%STUDIO_PROJ%" -c %CONFIG% -p:Platform=x64
)
if errorlevel 1 (
    echo [ERROR] Failed to build AEAssist4.Studio.
    pause
    exit /b 1
)

:launch
echo [Studio] Launching AEAssist4 Studio...
dotnet "%STUDIO_DLL%" %PASS_ARGS%
set "EXIT_CODE=%ERRORLEVEL%"
if not "%EXIT_CODE%"=="0" pause
exit /b %EXIT_CODE%
