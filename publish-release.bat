@echo off
rem =====================================================================
rem  publish-release.bat - publish a regular GitHub Release (cloud by default)
rem
rem  Thin double-click launcher; the whole flow lives in
rem  tools\publish-release.ps1:
rem    Default (cloud tag push):
rem      1. preflight git/commit notes -> Output\Release\ReleaseNotes-<ver>.md
rem      2. update version.json, commit, tag v<ver>, push (triggers GitHub Actions release.yml)
rem    With -Local:
rem      1. preflight git/dotnet/gh/commit notes
rem      2. build-release.bat release -> AEAssist4.zip + AEAssist4-Tools.zip + pluginmaster.json
rem      3. update version.json, commit, tag v<ver>, push, and gh release create v<ver>
rem    Final step: show a dialog (published / failed with the error excerpt)
rem
rem  Usage:
rem    publish-release.bat                   publish regular version (y + 1, z = 0) via cloud tag push
rem    publish-release.bat -Bump major       publish major version (x + 1, y = 0, z = 0) via cloud tag push
rem    publish-release.bat -DryRun           preview cloud tag push without git/GitHub changes
rem    publish-release.bat -Local            build, package, and publish locally via gh
rem    publish-release.bat -Local -DryRun    preview local build/package without git/GitHub changes
rem    publish-release.bat -NoPrompt         no final dialog (CI / scripting)
rem  For small updates (z + 1 only), use publish-small.bat instead.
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

powershell -NoProfile -ExecutionPolicy Bypass -File "tools\publish-release.ps1" %*
set "EXITCODE=%ERRORLEVEL%"

:done
endlocal & exit /b %EXITCODE%
