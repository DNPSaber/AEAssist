@echo off
rem =====================================================================
rem  publish-small.bat - publish a small update (z + 1 only, cloud by default)
rem
rem  Thin double-click launcher delegating to tools\publish-small.ps1:
rem    Default (cloud tag push):
rem      1. preflight git/commit notes -> Output\Release\ReleaseNotes-<ver>.md
rem      2. update version.json, commit, tag v<ver>, push (triggers GitHub Actions release.yml)
rem    With -Local:
rem      1. preflight git/dotnet/gh/commit notes
rem      2. build-release.bat release -> AEAssist4.zip + AEAssist4-Tools.zip + pluginmaster.json
rem      3. update version.json, commit, tag v<ver>, push, and gh release create v<ver>
rem    Final step: show a dialog (published / failed with the error excerpt)
rem
rem  For regular releases (y + 1, z = 0), use publish-release.bat instead.
rem
rem  Usage:
rem    publish-small.bat                   publish small update (z + 1) via cloud tag push
rem    publish-small.bat -DryRun           preview cloud tag push without git/GitHub changes
rem    publish-small.bat -Local            build, package, and publish locally via gh
rem    publish-small.bat -Local -DryRun    preview local build/package without git/GitHub changes
rem    publish-small.bat -NoPrompt         no final dialog (CI / scripting)
rem
rem  NOTE: keep this file ASCII-only. cmd.exe parses batch files with the
rem  OEM code page, so non-ASCII text here breaks the parser on some hosts.
rem =====================================================================
setlocal
set "AEASSIST4_RELEASE_DEFAULT_CLOUD=1"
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
