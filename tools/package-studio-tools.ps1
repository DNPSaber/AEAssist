[CmdletBinding()]
param(
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Release",
    [string]$OutZip = "",
    [string]$Version = "",
    [switch]$IncludePdb,
    [switch]$SkipSmoke,
    [switch]$SkipTimelineStudioSmoke,
    [switch]$Force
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
$PacksRootDir = Join-Path $ConfigurationDir "Packs"
$VersionFile = if ([string]::IsNullOrWhiteSpace($env:AEAssistVersionFile)) { Join-Path $RepoRoot "version.json" } else { $env:AEAssistVersionFile }

foreach ($required in @(
    (Join-Path $TimelineSkillsSrcDir "cli\AEAssist4.Timeline.Validator.dll"),
    (Join-Path $TimelineSkillsSrcDir "cli\AEAssist4.ContentPacks.dll"),
    (Join-Path $StudioToolsDir "AEAssist4.Studio.dll"),
    (Join-Path $StudioToolsDir "AEAssist4.ContentPacks.dll"),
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

function Copy-IfChanged {
    param(
        [Parameter(Mandatory)][System.IO.FileInfo]$Source,
        [Parameter(Mandatory)][string]$DestinationPath
    )
    if (Test-Path -LiteralPath $DestinationPath) {
        $dstInfo = [System.IO.FileInfo]::new($DestinationPath)
        if ($dstInfo.Length -eq $Source.Length -and $dstInfo.LastWriteTimeUtc -eq $Source.LastWriteTimeUtc) {
            return
        }
    } else {
        $targetDir = Split-Path -Parent $DestinationPath
        if (-not (Test-Path -LiteralPath $targetDir)) {
            [void][System.IO.Directory]::CreateDirectory($targetDir)
        }
    }
    [System.IO.File]::Copy($Source.FullName, $DestinationPath, $true)
}

$StageRoot = Join-Path $ConfigurationDir "ToolsPackage"
if ($Force -and (Test-Path -LiteralPath $StageRoot)) {
    Remove-Item -LiteralPath $StageRoot -Recurse -Force
}
if (-not (Test-Path -LiteralPath $StageRoot)) {
    [void][System.IO.Directory]::CreateDirectory($StageRoot)
}
$StageRootFull = (Resolve-Path -LiteralPath $StageRoot).Path.TrimEnd('\', '/')
$ExpectedRelPaths = New-Object 'System.Collections.Generic.HashSet[string]' ([System.StringComparer]::OrdinalIgnoreCase)

# Shared assemblies carried once for both TimelineSkills/cli and Studio (runs standalone outside plugin dir).
$SharedDir = Join-Path $StageRoot "shared"
if (-not (Test-Path -LiteralPath $SharedDir)) {
    [void][System.IO.Directory]::CreateDirectory($SharedDir)
}
$SharedAssemblies = @(
    "Microsoft.CodeAnalysis.dll",
    "Microsoft.CodeAnalysis.CSharp.dll"
)
foreach ($asm in $SharedAssemblies) {
    $srcAsm = Join-Path $ValidatorToolsDir $asm
    if (-not (Test-Path -LiteralPath $srcAsm)) {
        $srcAsm = Join-Path $StudioToolsDir $asm
    }
    $targetPath = Join-Path $SharedDir $asm
    [void]$ExpectedRelPaths.Add("shared/$asm")
    Copy-IfChanged -Source (Get-Item -LiteralPath $srcAsm) -DestinationPath $targetPath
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
    if ($_.Name -like "*.tmp-*" -or $_.Extension -ieq ".log" -or $_.Extension -ieq ".xml" -or $_.Name -ieq ".stamp") { return }
    if (-not $IncludePdb -and $_.Extension -ieq ".pdb") { return }
    $target = Join-Path $SkillsDest $rel
    $stageRel = $target.Substring($StageRootFull.Length).TrimStart('\', '/') -replace '\\', '/'
    [void]$ExpectedRelPaths.Add($stageRel)
    Copy-IfChanged -Source $_ -DestinationPath $target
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
if (-not (Test-Path -LiteralPath $StudioDest)) {
    [void][System.IO.Directory]::CreateDirectory($StudioDest)
}
Get-ChildItem -LiteralPath $StudioToolsDir -File | ForEach-Object {
    if ($_.Name -like "*.tmp-*" -or $_.Extension -ieq ".log" -or $_.Extension -ieq ".xml") { return }
    if (-not $IncludePdb -and $_.Extension -ieq ".pdb") { return }
    if ($StudioDroppedAssemblies -contains $_.Name) { return }
    $targetPath = Join-Path $StudioDest $_.Name
    [void]$ExpectedRelPaths.Add("Studio/$($_.Name)")
    Copy-IfChanged -Source $_ -DestinationPath $targetPath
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
$ManifestPath = Join-Path $StageRoot "tools-manifest.json"
[void]$ExpectedRelPaths.Add("tools-manifest.json")
$ExistingManifest = if (Test-Path -LiteralPath $ManifestPath) { [System.IO.File]::ReadAllText($ManifestPath, $Utf8NoBom) } else { "" }
if ($ExistingManifest -ne $ManifestJson) {
    [System.IO.File]::WriteAllText($ManifestPath, $ManifestJson, $Utf8NoBom)
}

# Prune stale files before stamping/smoke/zipping.
Get-ChildItem -LiteralPath $StageRootFull -Recurse -File -ErrorAction SilentlyContinue | ForEach-Object {
    $stageRel = $_.FullName.Substring($StageRootFull.Length).TrimStart('\', '/') -replace '\\', '/'
    if ($stageRel -eq ".zip-stamp") { return }
    if (-not $ExpectedRelPaths.Contains($stageRel) -or $_.Extension -ieq ".log" -or $_.Name -like "*.tmp-*") {
        Remove-Item -LiteralPath $_.FullName -Force
    }
}

# Compute content stamp to skip redundant smoke & zip creation when nothing changed.
$StagedFiles = @(Get-ChildItem -LiteralPath $StageRootFull -Recurse -File | Where-Object { $_.Name -ne ".zip-stamp" } | Sort-Object FullName)
$StampPath = Join-Path $StageRootFull ".zip-stamp"
$Sha256 = [System.Security.Cryptography.SHA256]::Create()
try {
    $StampBuilder = New-Object System.Text.StringBuilder
    [void]$StampBuilder.AppendLine("version=$ResolvedVersion")
    [void]$StampBuilder.AppendLine("includePdb=$IncludePdb")
    foreach ($file in $StagedFiles) {
        $entryPath = $file.FullName.Substring($StageRootFull.Length).TrimStart('\', '/') -replace '\\', '/'
        [void]$StampBuilder.AppendLine("$entryPath|$($file.Length)|$($file.LastWriteTimeUtc.Ticks)")
    }
    $StampHash = ([System.BitConverter]::ToString($Sha256.ComputeHash([System.Text.Encoding]::UTF8.GetBytes($StampBuilder.ToString()))) -replace '-', '').ToLowerInvariant()
} finally {
    $Sha256.Dispose()
}

$ExistingHash = ""
$PrevStudioSmoked = $false
$PrevTimelineSmoked = $false
if (Test-Path -LiteralPath $StampPath) {
    foreach ($line in (Get-Content -LiteralPath $StampPath -Encoding UTF8)) {
        if ($line -match '^hash=(.+)$') { $ExistingHash = $Matches[1].Trim() }
        elseif ($line -match '^studioSmoked=(.+)$') { $PrevStudioSmoked = ($Matches[1].Trim() -eq 'true') }
        elseif ($line -match '^timelineSmoked=(.+)$') { $PrevTimelineSmoked = ($Matches[1].Trim() -eq 'true') }
    }
}
$HashMatched = (-not $Force -and $ExistingHash -eq $StampHash -and (Test-Path -LiteralPath $EffectiveOutZip))
$NeedStudioSmoke = (-not $SkipSmoke) -and (-not ($HashMatched -and $PrevStudioSmoked))
$NeedTimelineSmoke = (-not $SkipSmoke) -and (-not $SkipTimelineStudioSmoke) -and (-not ($HashMatched -and $PrevTimelineSmoked))
if ($HashMatched -and -not $NeedStudioSmoke -and -not $NeedTimelineSmoke) {
    $CachedZipInfo = Get-Item -LiteralPath $EffectiveOutZip
    Write-Host ("OK   studio tools unchanged (skipped re-zip) -> {0} ({1:N2} MB, {2} files, v{3})" -f `
        $CachedZipInfo.FullName, ($CachedZipInfo.Length / 1MB), $StagedFiles.Count, $ResolvedVersion)
    exit 0
}
$NewStudioSmoked = ($HashMatched -and $PrevStudioSmoked) -or (-not $SkipSmoke)
$NewTimelineSmoked = ($HashMatched -and $PrevTimelineSmoked) -or (-not $SkipSmoke -and -not $SkipTimelineStudioSmoke)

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

    if (-not $SkipTimelineStudioSmoke) {
        $TimelineCli = Join-Path $SkillsDest "cli\AEAssist4.Timeline.Validator.dll"
        $TimelinePort = Get-Random -Minimum 54100 -Maximum 54500
        $TimelinePacksRoot = if (Test-Path -LiteralPath (Join-Path $PacksRootDir "_official\pack.json")) { $PacksRootDir } else { Join-Path $RepoRoot "data\packs" }
        $TimelineUserPacks = Join-Path ([System.IO.Path]::GetTempPath()) ("ae4-tools-smoke-packs-" + [System.Guid]::NewGuid().ToString("N"))
        New-Item -ItemType Directory -Force -Path $TimelineUserPacks | Out-Null
        try {
            Test-HttpStudio -Name "Timeline Studio" -ArgList @("`"$TimelineCli`"", "studio", "--no-open", "--port", "$TimelinePort", "--packs-dir", "`"$TimelineUserPacks`"", "--bundled-packs-dir", "`"$TimelinePacksRoot`"")
        } finally {
            if (Test-Path -LiteralPath $TimelineUserPacks) { Remove-Item -LiteralPath $TimelineUserPacks -Recurse -Force -ErrorAction SilentlyContinue }
        }
    }

    $StudioDll = Join-Path $StudioDest "AEAssist4.Studio.dll"
    $StudioPort = Get-Random -Minimum 54501 -Maximum 54900
    $StudioPacksRoot = if (Test-Path -LiteralPath (Join-Path $PacksRootDir "_official\pack.json")) { $PacksRootDir } else { Join-Path $RepoRoot "data\packs" }
    $StudioUserPacks = Join-Path ([System.IO.Path]::GetTempPath()) ("ae4-tools-smoke-dutypacks-" + [System.Guid]::NewGuid().ToString("N"))
    New-Item -ItemType Directory -Force -Path $StudioUserPacks | Out-Null
    try {
        # 全量迁移：Studio 只从 Packs 布局读取（用户可写 Packs 根 + 只读内置 Packs 根），不再传旧 duty 选项。
        $StudioArgs = @("`"$StudioDll`"", "--no-browser", "--port", "$StudioPort", "--packs-dir", "`"$StudioUserPacks`"", "--bundled-packs-dir", "`"$StudioPacksRoot`"")
        Test-HttpStudio -Name "AEAssist4.Studio" -ArgList $StudioArgs
    } finally {
        if (Test-Path -LiteralPath $StudioUserPacks) { Remove-Item -LiteralPath $StudioUserPacks -Recurse -Force -ErrorAction SilentlyContinue }
    }

    if ($SkipTimelineStudioSmoke) {
        Write-Host "OK   tools smoke: AEAssist4.Studio responded HTTP 200 standalone (Timeline Studio already smoked)"
    } else {
        Write-Host "OK   tools smoke: Timeline Studio + AEAssist4.Studio responded HTTP 200 standalone"
    }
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
$StagedFiles = @(Get-ChildItem -LiteralPath $StageRootFull -Recurse -File | Where-Object { $_.Name -ne ".zip-stamp" } | Sort-Object FullName)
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
        "TimelineSkills/cli/AEAssist4.ContentPacks.dll",
        "Studio/AEAssist4.Studio.dll",
        "Studio/AEAssist4.ContentPacks.dll",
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

$StampContent = "hash=$StampHash`nstudioSmoked=$($NewStudioSmoked.ToString().ToLowerInvariant())`ntimelineSmoked=$($NewTimelineSmoked.ToString().ToLowerInvariant())`n"
[System.IO.File]::WriteAllText($StampPath, $StampContent, $Utf8NoBom)
$ZipInfo = Get-Item -LiteralPath $EffectiveOutZip
Write-Host ("OK   packaged studio tools    -> {0} ({1:N2} MB, {2} files, v{3})" -f `
    $ZipInfo.FullName, ($ZipInfo.Length / 1MB), $StagedFiles.Count, $ResolvedVersion)
