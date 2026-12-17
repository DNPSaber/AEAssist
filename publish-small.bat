@echo off
rem =====================================================================
rem  publish-small.bat - build and publish a small update (z + 1 only)
rem
rem  Thin double-click launcher delegating to tools\publish-small.ps1:
rem    1. build-release.bat (Release/x64 host + ACR + skills + OSS bundle)
rem    2. build tools\AEAssist4.ReleaseTool
rem    3. publish to COS with --bump patch (only z increments, e.g. 1.1.0 -> 1.1.1)
rem    4. commit + push the updated version.json to git
rem    5. show a final dialog: published / failed (with the error excerpt)
rem
rem  For regular releases (y + 1, z = 0), use publish-release.bat instead.
rem
rem  Usage:
rem    publish-small.bat                   publish small update (z + 1)
rem    publish-small.bat -NoPrompt         no final dialog (CI / scripting)
rem    publish-small.bat -ConfigFile x.json  use another release config
rem
rem  NOTE: keep this file ASCII-only. cmd.exe parses batch files with the
rem  OEM code page, so non-ASCII text here breaks the parser on some hosts.
rem =====================================================================
setlocal
cd /d "%~dp0"

set "EXITCODE=0"

where powershell >nul 2>nul
if errorlevel 1 (
  echo [ERR] powershell not found.
  set "EXITCODE=1"
  goto done
)

powershell -NoProfile -ExecutionPolicy Bypass -File "tools\publish-small.ps1" %*
set "EXITCODE=%ERRORLEVEL%"

:done
endlocal & exit /b %EXITCODE%
