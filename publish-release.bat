@echo off
rem =====================================================================
rem  publish-release.bat - build every artifact and publish a regular version
rem
rem  Thin double-click launcher; the whole flow lives in
rem  tools\publish-release.ps1:
rem    1. build-release.bat (Release/x64 host + ACR + skills + OSS bundle)
rem    2. build tools\AEAssist4.ReleaseTool
rem    3. publish to COS with config\local\release.json (bumps y and resets z to 0)
rem    4. commit + push the updated version.json to git
rem    5. show a final dialog: published / failed (with the error excerpt)
rem
rem  Usage:
rem    publish-release.bat                   publish regular version (y + 1, z = 0)
rem    publish-release.bat -Bump major       publish major version (x + 1, y = 0, z = 0)
rem    publish-release.bat -NoPrompt         no final dialog (CI / scripting)
rem    publish-release.bat -ConfigFile x.json  use another release config
rem  For small updates (z + 1 only), use publish-small.bat instead.
rem
rem  Config (bucket / region / prefix / secretId / secretKey / source / acr):
rem    config\local\release.json
rem  Copy tools\AEAssist4.ReleaseTool\release.config.example.json and fill it in.
rem  Set AEASSIST4_RELEASE_CONFIG to use another path.
rem
rem  Version:
rem    version.json (schemaVersion 2) at the repo root records the LAST
rem    published version (e.g. 1.0.8). A regular publish increments y and
rem    resets z to 0 (1.1.0), then records 1.1.0 in version.json and commits
rem    + pushes it. Failed publishes leave version.json untouched for retry.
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

powershell -NoProfile -ExecutionPolicy Bypass -File "tools\publish-release.ps1" %*
set "EXITCODE=%ERRORLEVEL%"

:done
endlocal & exit /b %EXITCODE%
