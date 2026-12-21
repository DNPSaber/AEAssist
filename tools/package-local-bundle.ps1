[CmdletBinding()]
param(
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Release",
    [string]$OutZip = ""
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$ConfigurationDir = Join-Path $RepoRoot "Output\$Configuration"
$LoaderDir = Join-Path $ConfigurationDir "AEAssist4"
$OssDir = Join-Path $ConfigurationDir "OssRelease"
$AcrDir = Join-Path $ConfigurationDir "ACR"
$VersionFile = if ([string]::IsNullOrWhiteSpace($env:AEAssistVersionFile)) { Join-Path $RepoRoot "version.json" } else { $env:AEAssistVersionFile }

foreach ($required in @(
    (Join-Path $LoaderDir "AEAssist4.Loader.dll"),
    (Join-Path $OssDir "Core\AEAssist4.dll"),
    (Join-Path $OssDir "Core\pack-combat-logs.bat"),
    (Join-Path $OssDir "TimelineSkills"),
    (Join-Path $OssDir "Timelines"),
    $AcrDir
)) {
    if (-not (Test-Path $required)) {
        throw "Required artifact not found: $required. Run build-release.bat first."
    }
}

$Version = "dev"
if (-not [string]::IsNullOrWhiteSpace($env:AEAssistReleaseVersion)) {
    if ($env:AEAssistReleaseVersion.Trim() -notmatch '^(0|[1-9][0-9]{0,8})\.(0|[1-9][0-9]{0,8})\.(0|[1-9][0-9]{0,8})$') {
        throw "Invalid AEAssistReleaseVersion: '$($env:AEAssistReleaseVersion)'."
    }
    $Version = $env:AEAssistReleaseVersion.Trim()
} elseif (Test-Path $VersionFile) {
    $parsed = Get-Content -Path $VersionFile -Raw -Encoding UTF8 | ConvertFrom-Json
    $verProp = $parsed.PSObject.Properties['version']
    if (-not $verProp -or [string]::IsNullOrWhiteSpace([string]$verProp.Value)) {
        throw "Invalid version file '$VersionFile': missing non-empty 'version'."
    }
    $rawVer = ([string]$verProp.Value).Trim()
    $schemaProp = $parsed.PSObject.Properties['schemaVersion']
    $schemaVersion = if ($schemaProp) { [int]$schemaProp.Value } else { 1 }
    if ($schemaVersion -eq 2 -and $rawVer -match '^(0|[1-9][0-9]{0,8})\.(0|[1-9][0-9]{0,8})\.(0|[1-9][0-9]{0,8})$') {
        $bump = if ([string]::IsNullOrWhiteSpace($env:AEAssistReleaseBump)) { "minor" } else { $env:AEAssistReleaseBump.Trim().ToLowerInvariant() }
        $major = [int]$Matches[1]
        $minor = [int]$Matches[2]
        $patch = [int]$Matches[3]
        $Version = switch ($bump) {
            "major" { "{0}.0.0" -f ($major + 1) }
            "minor" { "{0}.{1}.0" -f $major, ($minor + 1) }
            "patch" { "{0}.{1}.{2}" -f $major, $minor, ($patch + 1) }
            default { throw "Invalid AEAssistReleaseBump: '$bump'." }
        }
    } elseif ($rawVer -match '^(0|[1-9][0-9]{0,8})\.(0|[1-9][0-9]{0,8})\.(0|[1-9][0-9]{0,8})$') {
        $Version = $rawVer
    } else {
        throw "Invalid version '$rawVer' in '$VersionFile'."
    }
}
$VersionTag = ($Version -replace '[^0-9A-Za-z._-]', '-')

if ([string]::IsNullOrWhiteSpace($OutZip)) {
    $OutZip = Join-Path $ConfigurationDir "AEAssist4-$VersionTag-win-x64.zip"
} else {
    $OutZip = [System.IO.Path]::GetFullPath($OutZip)
}

$StageRoot = Join-Path $ConfigurationDir "LocalBundle"
$PluginRoot = Join-Path $StageRoot "AEAssist4"
if (Test-Path $StageRoot) {
    Remove-Item -Recurse -Force $StageRoot
}
New-Item -ItemType Directory -Force -Path $PluginRoot | Out-Null

# 1. Loader 根目录：只带运行时文件（无 pdb/xml），以及可选图标 images\icon.png。
Get-ChildItem -Path $LoaderDir -File |
    Where-Object { $_.Extension -in @(".dll", ".json") -and $_.Name -notlike "*.pdb" } |
    Copy-Item -Destination $PluginRoot -Force

$LoaderIcon = Join-Path $LoaderDir "images\icon.png"
if (Test-Path $LoaderIcon) {
    $ImagesDest = Join-Path $PluginRoot "images"
    New-Item -ItemType Directory -Force -Path $ImagesDest | Out-Null
    Copy-Item -Path $LoaderIcon -Destination (Join-Path $ImagesDest "icon.png") -Force
}

# 2. Core / TimelineSkills / Timelines 取 OSS staging，保证与发布包一致；并将打包脚本复制一份到包根目录便于双击使用。
foreach ($name in @("Core", "TimelineSkills", "Timelines")) {
    Copy-Item -Path (Join-Path $OssDir $name) -Destination $PluginRoot -Recurse -Force
}
Copy-Item -Path (Join-Path $OssDir "Core\pack-combat-logs.bat") -Destination (Join-Path $PluginRoot "pack-combat-logs.bat") -Force

# 3. ACR 包：跳过外部仓库托管包（.acr-source.json），递归保留子目录结构，只带运行时 dll/json。
$AcrRoot = Join-Path $PluginRoot "ACR"
New-Item -ItemType Directory -Force -Path $AcrRoot | Out-Null
$packages = @(Get-ChildItem -Path $AcrDir -Directory | Where-Object {
    (Test-Path (Join-Path $_.FullName "$($_.Name).dll")) -and
    -not (Test-Path (Join-Path $_.FullName ".acr-source.json"))
})
foreach ($package in $packages) {
    $dest = Join-Path $AcrRoot $package.Name
    New-Item -ItemType Directory -Force -Path $dest | Out-Null
    $pkgRoot = $package.FullName.TrimEnd('\', '/')
    Get-ChildItem -Path $pkgRoot -Recurse -File |
        Where-Object {
            $_.Name -ne ".acr-source.json" -and
            $_.Extension -in @(".dll", ".json") -and
            $_.Name -notlike "*.pdb"
        } |
        ForEach-Object {
            $rel = $_.FullName.Substring($pkgRoot.Length).TrimStart('\', '/')
            $targetPath = Join-Path $dest $rel
            $targetDir = Split-Path -Parent $targetPath
            if (-not (Test-Path $targetDir)) {
                New-Item -ItemType Directory -Force -Path $targetDir | Out-Null
            }
            Copy-Item -Path $_.FullName -Destination $targetPath -Force
        }
}

# 4. 去掉任何误入的运行日志/临时文件。
Get-ChildItem -Path $PluginRoot -Recurse -Directory -Filter "Log" | Remove-Item -Recurse -Force
Get-ChildItem -Path $PluginRoot -Recurse -File -Include "*.log", "*.tmp-*" | Remove-Item -Force

if (Test-Path $OutZip) {
    Remove-Item -Force $OutZip
}
Add-Type -AssemblyName System.IO.Compression.FileSystem
[System.IO.Compression.ZipFile]::CreateFromDirectory(
    $StageRoot,
    $OutZip,
    [System.IO.Compression.CompressionLevel]::Optimal,
    $false
)

$zipInfo = Get-Item $OutZip
Write-Host ("OK   packaged local bundle -> {0} ({1:N2} MB, {2} ACR packages, version {3})" -f `
    $zipInfo.FullName, ($zipInfo.Length / 1MB), $packages.Count, $Version)
