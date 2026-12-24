[CmdletBinding()]
param(
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Release",
    [string]$OutZip = "",
    [string]$Version = "",
    [switch]$IncludePdb,
    [switch]$SkipSmoke
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$ConfigurationDir = Join-Path $RepoRoot "Output\$Configuration"
$PluginSrcDir = Join-Path $ConfigurationDir "AEAssist4"
$TimelineSkillsSrcDir = Join-Path $ConfigurationDir "TimelineSkills"
$ValidatorToolsDir = Join-Path $RepoRoot "Output\Tools\Timeline.Validator"
$StudioToolsDir = Join-Path $RepoRoot "Output\Tools\Studio"
$DutiesSrcDir = Join-Path $ConfigurationDir "Duties"
$VersionFile = if ([string]::IsNullOrWhiteSpace($env:AEAssistVersionFile)) { Join-Path $RepoRoot "version.json" } else { $env:AEAssistVersionFile }

foreach ($required in @(
    (Join-Path $TimelineSkillsSrcDir "cli\AEAssist4.Timeline.Validator.dll"),
    (Join-Path $StudioToolsDir "AEAssist4.Studio.dll"),
    (Join-Path $StudioToolsDir "AEAssist4.Studio.deps.json"),
    (Join-Path $StudioToolsDir "AEAssist4.Studio.runtimeconfig.json"),
    (Join-Path $ValidatorToolsDir "Microsoft.CodeAnalysis.dll"),
    (Join-Path $ValidatorToolsDir "Microsoft.CodeAnalysis.CSharp.dll")
)) {
    if (-not (Test-Path -LiteralPath $required)) {
        throw "Required tools build artifact not found: $required. Run build-release.bat first."
    }
}

function Resolve-SemVer3 {
    param([string]$Candidate)
    if ([string]::IsNullOrWhiteSpace($Candidate)) { return "" }
    $trimmed = $Candidate.Trim()
    if ($trimmed -match '^(0|[1-9][0-9]{0,8})\.(0|[1-9][0-9]{0,8})\.(0|[1-9][0-9]{0,8})(?:\.0)?$') {
        return "{0}.{1}.{2}" -f $Matches[1], $Matches[2], $Matches[3]
    }
    return ""
}

$ResolvedVersion = Resolve-SemVer3 $Version
if ([string]::IsNullOrWhiteSpace($ResolvedVersion) -and -not [string]::IsNullOrWhiteSpace($env:AEAssistReleaseVersion)) {
    $ResolvedVersion = Resolve-SemVer3 $env:AEAssistReleaseVersion
}
$PluginManifestPath = Join-Path $PluginSrcDir "AEAssist4.json"
if ([string]::IsNullOrWhiteSpace($ResolvedVersion) -and (Test-Path -LiteralPath $PluginManifestPath)) {
    $manifest = Get-Content -LiteralPath $PluginManifestPath -Raw -Encoding UTF8 | ConvertFrom-Json
    $ResolvedVersion = Resolve-SemVer3 ([string]$manifest.AssemblyVersion)
}
if ([string]::IsNullOrWhiteSpace($ResolvedVersion) -and (Test-Path -LiteralPath $VersionFile)) {
    $parsedVer = Get-Content -LiteralPath $VersionFile -Raw -Encoding UTF8 | ConvertFrom-Json
    $ResolvedVersion = Resolve-SemVer3 ([string]$parsedVer.version)
}
if ([string]::IsNullOrWhiteSpace($ResolvedVersion)) {
    throw "Could not resolve a major.minor.patch version for AEAssist4-Tools.zip."
}

$EffectiveOutZip = if ([string]::IsNullOrWhiteSpace($OutZip)) {
    Join-Path $ConfigurationDir "AEAssist4-Tools.zip"
} else {
    [System.IO.Path]::GetFullPath($OutZip)
}

$StageRoot = Join-Path $ConfigurationDir "ToolsPackage"
if (Test-Path -LiteralPath $StageRoot) {
    Remove-Item -LiteralPath $StageRoot -Recurse -Force
}
[void][System.IO.Directory]::CreateDirectory($StageRoot)

# Shared assemblies carried once for both TimelineSkills/cli and Studio (runs standalone outside plugin dir).
$SharedDir = Join-Path $StageRoot "shared"
[void][System.IO.Directory]::CreateDirectory($SharedDir)
$SharedAssemblies = @(
    "Microsoft.CodeAnalysis.dll",
    "Microsoft.CodeAnalysis.CSharp.dll"
)
foreach ($asm in $SharedAssemblies) {
    $srcAsm = Join-Path $ValidatorToolsDir $asm
    if (-not (Test-Path -LiteralPath $srcAsm)) {
        $srcAsm = Join-Path $StudioToolsDir $asm
    }
    Copy-Item -LiteralPath $srcAsm -Destination (Join-Path $SharedDir $asm) -Force
}

# Copy TimelineSkills bundle.
$SkillsDest = Join-Path $StageRoot "TimelineSkills"
$SkillsSrcFull = (Resolve-Path -LiteralPath $TimelineSkillsSrcDir).Path.TrimEnd('\', '/')
Get-ChildItem -LiteralPath $SkillsSrcFull -Recurse -File | ForEach-Object {
    $rel = $_.FullName.Substring($SkillsSrcFull.Length).TrimStart('\', '/')
    $segments = $rel -split '[\\/]'
    for ($i = 0; $i -lt $segments.Length - 1; $i++) {
        if ($segments[$i] -ieq "Log" -or $segments[$i] -ieq ".cache") { return }
    }
    if ($_.Name -like "*.tmp-*" -or $_.Extension -ieq ".log" -or $_.Extension -ieq ".xml") { return }
    if (-not $IncludePdb -and $_.Extension -ieq ".pdb") { return }
    $target = Join-Path $SkillsDest $rel
    $targetParent = Split-Path -Parent $target
    if (-not (Test-Path -LiteralPath $targetParent)) {
        [void][System.IO.Directory]::CreateDirectory($targetParent)
    }
    Copy-Item -LiteralPath $_.FullName -Destination $target -Force
}

# Copy AEAssist4.Studio with the same runtime-only trim list as package-timeline-skills.ps1.
$StudioDroppedAssemblies = @(
    "TerraFX.Interop.Windows.dll",
    "0Harmony.dll",
    "Iced.dll",
    "BCnEncoder.dll",
    "Reloaded.Hooks.Definitions.dll",
    "Reloaded.Memory.dll",
    "HexaGen.Runtime.dll",
    "ModelContextProtocol.Core.dll",
    "Microsoft.Extensions.AI.Abstractions.dll",
    "System.Reactive.dll",
    "Microsoft.Extensions.ObjectPool.dll",
    "Dalamud.Bindings.ImPlot.dll",
    "Dalamud.Bindings.ImGuizmo.dll",
    "Microsoft.CodeAnalysis.dll",
    "Microsoft.CodeAnalysis.CSharp.dll"
)
$StudioDest = Join-Path $StageRoot "Studio"
[void][System.IO.Directory]::CreateDirectory($StudioDest)
Get-ChildItem -LiteralPath $StudioToolsDir -File | ForEach-Object {
    if ($_.Name -like "*.tmp-*" -or $_.Extension -ieq ".log" -or $_.Extension -ieq ".xml") { return }
    if (-not $IncludePdb -and $_.Extension -ieq ".pdb") { return }
    if ($StudioDroppedAssemblies -contains $_.Name) { return }
    Copy-Item -LiteralPath $_.FullName -Destination (Join-Path $StudioDest $_.Name) -Force
}

# Write tools-manifest.json.
$ManifestObj = [ordered]@{
    schemaVersion       = 1
    version             = $ResolvedVersion
    timelineStudioEntry = "TimelineSkills/cli/AEAssist4.Timeline.Validator.dll"
    dutyFlowStudioEntry = "Studio/AEAssist4.Studio.dll"
}
$Utf8NoBom = [System.Text.UTF8Encoding]::new($false)
$ManifestJson = (($ManifestObj | ConvertTo-Json -Depth 4) -replace "`r`n", "`n") + "`n"
[System.IO.File]::WriteAllText((Join-Path $StageRoot "tools-manifest.json"), $ManifestJson, $Utf8NoBom)

# Standalone smoke check for both Studios directly out of ToolsPackage/.
if (-not $SkipSmoke) {
    function Test-HttpStudio {
        param(
            [Parameter(Mandatory)][string]$Name,
            [Parameter(Mandatory)][string[]]$ArgList
        )
        $portArgIndex = [Array]::IndexOf($ArgList, "--port")
        $port = [int]$ArgList[$portArgIndex + 1]
        $proc = Start-Process -FilePath "dotnet" -ArgumentList $ArgList -PassThru -WindowStyle Hidden
        try {
            $ready = $false
            for ($attempt = 0; $attempt -lt 30; $attempt++) {
                Start-Sleep -Milliseconds 500
                if ($proc.HasExited) {
                    throw "Tools smoke failed: $Name exited early with code $($proc.ExitCode)."
                }
                try {
                    $resp = Invoke-WebRequest -UseBasicParsing -Uri "http://127.0.0.1:$port/" -TimeoutSec 2
                    if ($resp.StatusCode -eq 200) {
                        $ready = $true
                        break
                    }
                } catch {
                    # Wait for listener startup.
                }
            }
            if (-not $ready) {
                throw "Tools smoke failed: $Name did not respond HTTP 200 on http://127.0.0.1:$port/."
            }
        } finally {
            if (-not $proc.HasExited) {
                Stop-Process -Id $proc.Id -Force -ErrorAction SilentlyContinue
            }
        }
    }

    $TimelineCli = Join-Path $SkillsDest "cli\AEAssist4.Timeline.Validator.dll"
    $TimelinePort = Get-Random -Minimum 54100 -Maximum 54500
    Test-HttpStudio -Name "Timeline Studio" -ArgList @("`"$TimelineCli`"", "studio", "--no-open", "--port", "$TimelinePort")

    $StudioDll = Join-Path $StudioDest "AEAssist4.Studio.dll"
    $StudioPort = Get-Random -Minimum 54501 -Maximum 54900
    $StudioArgs = @("`"$StudioDll`"", "--no-browser", "--port", "$StudioPort")
    if (Test-Path -LiteralPath (Join-Path $DutiesSrcDir "manifest.json")) {
        $StudioArgs += @("--duties-dir", "`"$DutiesSrcDir`"")
    }
    Test-HttpStudio -Name "AEAssist4.Studio" -ArgList $StudioArgs

    Write-Host "OK   tools smoke: Timeline Studio + AEAssist4.Studio responded HTTP 200 standalone"
}

# Cleanup any transient logs created during smoke.
Get-ChildItem -LiteralPath $StageRoot -Recurse -Directory -Filter "Log" -ErrorAction SilentlyContinue | Remove-Item -Recurse -Force
Get-ChildItem -LiteralPath $StageRoot -Recurse -File -Filter "*.log" -ErrorAction SilentlyContinue | Remove-Item -Force

# Pack POSIX-slash ZIP.
$ZipDir = Split-Path -Parent $EffectiveOutZip
if (-not [string]::IsNullOrWhiteSpace($ZipDir) -and -not (Test-Path -LiteralPath $ZipDir)) {
    New-Item -ItemType Directory -Force -Path $ZipDir | Out-Null
}
if (Test-Path -LiteralPath $EffectiveOutZip) {
    Remove-Item -LiteralPath $EffectiveOutZip -Force
}

$StageRootFull = (Resolve-Path -LiteralPath $StageRoot).Path.TrimEnd('\', '/')
$StagedFiles = @(Get-ChildItem -LiteralPath $StageRootFull -Recurse -File | Sort-Object FullName)
$Archive = [System.IO.Compression.ZipFile]::Open($EffectiveOutZip, [System.IO.Compression.ZipArchiveMode]::Create)
try {
    foreach ($file in $StagedFiles) {
        $entryPath = $file.FullName.Substring($StageRootFull.Length).TrimStart('\', '/') -replace '\\', '/'
        [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
            $Archive,
            $file.FullName,
            $entryPath,
            [System.IO.Compression.CompressionLevel]::Optimal
        ) | Out-Null
    }
} finally {
    $Archive.Dispose()
}

# Self-validate ZIP entries.
$VerifyArchive = [System.IO.Compression.ZipFile]::OpenRead($EffectiveOutZip)
try {
    $EntrySet = New-Object 'System.Collections.Generic.HashSet[string]' ([System.StringComparer]::OrdinalIgnoreCase)
    foreach ($entry in $VerifyArchive.Entries) {
        if ($entry.FullName.Contains('\')) {
            throw "Tools ZIP validation failed: backslash path separator: $($entry.FullName)"
        }
        [void]$EntrySet.Add($entry.FullName)
    }

    foreach ($req in @(
        "tools-manifest.json",
        "shared/Microsoft.CodeAnalysis.dll",
        "shared/Microsoft.CodeAnalysis.CSharp.dll",
        "TimelineSkills/cli/AEAssist4.Timeline.Validator.dll",
        "Studio/AEAssist4.Studio.dll",
        "Studio/AEAssist4.Studio.deps.json",
        "Studio/AEAssist4.Studio.runtimeconfig.json"
    )) {
        if (-not $EntrySet.Contains($req)) {
            throw "Tools ZIP validation failed: missing required entry '$req'."
        }
    }
} finally {
    $VerifyArchive.Dispose()
}

$ZipInfo = Get-Item -LiteralPath $EffectiveOutZip
Write-Host ("OK   packaged studio tools    -> {0} ({1:N2} MB, {2} files, v{3})" -f `
    $ZipInfo.FullName, ($ZipInfo.Length / 1MB), $StagedFiles.Count, $ResolvedVersion)
