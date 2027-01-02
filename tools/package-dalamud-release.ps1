[CmdletBinding()]
param(
    [ValidateSet("Release")]
    [string]$Configuration = "Release",
    [string]$OutZip = "",
    [string]$OutPluginMaster = "",
    [string]$RepoSlug = "",
    [string]$Version = "",
    # 可选构建输出根目录（默认 Output/<Configuration>）；用于隔离副本打包/回读验证。
    [string]$OutputDirectory = "",
    [switch]$IncludePdb,
    [switch]$Force
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$ConfigurationDir = if ([string]::IsNullOrWhiteSpace($OutputDirectory)) {
    Join-Path $RepoRoot "Output\$Configuration"
} else {
    [System.IO.Path]::GetFullPath($OutputDirectory)
}
$PluginSrcDir = Join-Path $ConfigurationDir "AEAssist4"
$AcrSrcDir = Join-Path $ConfigurationDir "ACR"
$PacksOfficialSrcDir = Join-Path $ConfigurationDir "Packs\_official"
$VersionFile = if ([string]::IsNullOrWhiteSpace($env:AEAssistVersionFile)) { Join-Path $RepoRoot "version.json" } else { $env:AEAssistVersionFile }

$EffectiveRepoSlug = if (-not [string]::IsNullOrWhiteSpace($RepoSlug)) {
    $RepoSlug.Trim().Trim('/')
} elseif (-not [string]::IsNullOrWhiteSpace($env:AEAssistRepoSlug)) {
    $env:AEAssistRepoSlug.Trim().Trim('/')
} else {
    "AEAssistDev/AEAssist"
}

foreach ($required in @(
    (Join-Path $PluginSrcDir "AEAssist4.dll"),
    (Join-Path $PluginSrcDir "AEAssist4.ContentPacks.dll"),
    (Join-Path $PluginSrcDir "AEAssist4.json"),
    (Join-Path $PluginSrcDir "AEAssist4.deps.json"),
    (Join-Path $PluginSrcDir "images\icon.png"),
    (Join-Path $PluginSrcDir "pack-combat-logs.bat"),
    $AcrSrcDir,
    (Join-Path $PacksOfficialSrcDir "pack.json"),
    (Join-Path $PacksOfficialSrcDir "duties"),
    (Join-Path $PacksOfficialSrcDir "global"),
    (Join-Path $PacksOfficialSrcDir "index")
)) {
    if (-not (Test-Path -LiteralPath $required)) {
        throw "Required build artifact not found: $required. Run build-release.bat first."
    }
}

# Validate staged official content-pack Merkle index with check-pack-hashes.mjs before zipping.
$CheckPackHashesScript = Join-Path $RepoRoot "tools\check-pack-hashes.mjs"
if (-not (Test-Path -LiteralPath $CheckPackHashesScript -PathType Leaf)) {
    throw "Required pack verification script not found: $CheckPackHashesScript"
}
$NodeCmd = Get-Command node -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
if (-not $NodeCmd) {
    throw "node is required to validate staged content-pack hashes before packaging."
}
$prevEap = $ErrorActionPreference
$ErrorActionPreference = "Continue"
try {
    $packCheckLines = @(& $NodeCmd.Source $CheckPackHashesScript --pack $PacksOfficialSrcDir 2>&1)
    $packCheckExit = $LASTEXITCODE
} finally {
    $ErrorActionPreference = $prevEap
}
if ($packCheckExit -ne 0) {
    $packCheckText = ($packCheckLines | ForEach-Object { [string]$_ }) -join "`n"
    $formatted = New-Object System.Collections.Generic.List[string]
    foreach ($line in $packCheckLines) {
        $s = [string]$line
        if ($s -match '^\s*ERR:\s*duty=([^\s]+)\s+jobShards\[\d+\]\s+\(([^)]+)\)\s+path=''[^'']+'':\s*(.+)$') {
            [void]$formatted.Add("jobShard '$($Matches[1])/$($Matches[2])' $($Matches[3])")
        } elseif ($s -match '^\s*ERR:\s*dutyIndexes\[\d+\]\s+\(([^)]+)\)\s+path=''[^'']+'':\s*(.+)$') {
            [void]$formatted.Add("dutyIndex '$($Matches[1])' $($Matches[2])")
        } elseif ($s -match '^\s*ERR:\s*dutyBuckets\[\d+\]\s+\(([^)]+)\)\s+path=''[^'']+'':\s*(.+)$') {
            [void]$formatted.Add("dutyBucket '$($Matches[1])' $($Matches[2])")
        } elseif ($s -match '^\s*ERR:\s*.*?entries\[\d+\]\s+\(([^)]+)\)\s+path=''[^'']+'':\s*(.+)$') {
            [void]$formatted.Add("content pack entry '$($Matches[1])' $($Matches[2])")
        }
    }
    $summary = if ($formatted.Count -gt 0) { ($formatted -join "; ") + "`n" } else { "" }
    throw "Staged content-pack hash verification failed ($packCheckExit) for $PacksOfficialSrcDir`: $summary$packCheckText"
}

$PluginManifestPath = Join-Path $PluginSrcDir "AEAssist4.json"
$PluginManifest = Get-Content -LiteralPath $PluginManifestPath -Raw -Encoding UTF8 | ConvertFrom-Json

if ([string]$PluginManifest.InternalName -ne "AEAssist4") {
    throw "Expected AEAssist4.json InternalName to be 'AEAssist4', got '$($PluginManifest.InternalName)'."
}

$ManifestAssemblyVersion = ([string]$PluginManifest.AssemblyVersion).Trim()
if ([string]::IsNullOrWhiteSpace($ManifestAssemblyVersion)) {
    throw "AEAssist4.json is missing AssemblyVersion."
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
    if ([string]::IsNullOrWhiteSpace($ResolvedVersion)) {
        throw "Invalid AEAssistReleaseVersion: '$($env:AEAssistReleaseVersion)'."
    }
}
if ([string]::IsNullOrWhiteSpace($ResolvedVersion)) {
    $ResolvedVersion = Resolve-SemVer3 $ManifestAssemblyVersion
}
if ([string]::IsNullOrWhiteSpace($ResolvedVersion) -and (Test-Path -LiteralPath $VersionFile)) {
    $parsedVer = Get-Content -LiteralPath $VersionFile -Raw -Encoding UTF8 | ConvertFrom-Json
    $ResolvedVersion = Resolve-SemVer3 ([string]$parsedVer.version)
}
if ([string]::IsNullOrWhiteSpace($ResolvedVersion)) {
    throw "Could not resolve a major.minor.patch release version from AEAssist4.json ('$ManifestAssemblyVersion') or version.json."
}

$ManifestSemVer = Resolve-SemVer3 $ManifestAssemblyVersion
if (-not [string]::IsNullOrWhiteSpace($ManifestSemVer) -and $ManifestSemVer -ne $ResolvedVersion) {
    throw "Version mismatch: target release version is '$ResolvedVersion', but AEAssist4.json AssemblyVersion is '$ManifestAssemblyVersion'. Rebuild with AEAssistReleaseVersion=$ResolvedVersion."
}

$EffectiveOutZip = if ([string]::IsNullOrWhiteSpace($OutZip)) {
    Join-Path $ConfigurationDir "AEAssist4.zip"
} else {
    [System.IO.Path]::GetFullPath($OutZip)
}

$EffectiveOutPluginMaster = if ([string]::IsNullOrWhiteSpace($OutPluginMaster)) {
    Join-Path $ConfigurationDir "pluginmaster.json"
} else {
    [System.IO.Path]::GetFullPath($OutPluginMaster)
}

function Test-ForbiddenHostAssembly {
    param([Parameter(Mandatory)][string]$FileName)
    $exactForbidden = @(
        "InteropGenerator.Runtime.dll",
        "Newtonsoft.Json.dll"
    )
    if ($exactForbidden -contains $FileName) { return $true }
    $prefixes = @(
        "Dalamud.",
        "Lumina",
        "FFXIVClientStructs",
        "Serilog",
        "TerraFX.",
        "AEAssist4.Loader"
    )
    if ($FileName -ieq "Dalamud.dll") { return $true }
    foreach ($prefix in $prefixes) {
        if ($FileName.StartsWith($prefix, [System.StringComparison]::OrdinalIgnoreCase)) {
            return $true
        }
    }
    return $false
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

function Copy-FilteredTree {
    param(
        [Parameter(Mandatory)][string]$SourceDir,
        [Parameter(Mandatory)][string]$DestDir,
        [Parameter(Mandatory)][System.Collections.Generic.HashSet[string]]$ExpectedRelPaths,
        [Parameter(Mandatory)][string]$StageRootFull,
        [string[]]$ExcludedExtensions = @(),
        [string[]]$ExcludedDirNames = @(".cache", "Log"),
        [switch]$ExcludeHostAssemblies
    )

    $srcFull = (Resolve-Path -LiteralPath $SourceDir).Path.TrimEnd('\', '/')
    if (-not (Test-Path -LiteralPath $DestDir)) {
        [void][System.IO.Directory]::CreateDirectory($DestDir)
    }

    $excludedDirSet = New-Object 'System.Collections.Generic.HashSet[string]' ([System.StringComparer]::OrdinalIgnoreCase)
    foreach ($d in $ExcludedDirNames) { [void]$excludedDirSet.Add($d) }

    Get-ChildItem -LiteralPath $srcFull -Recurse -File | ForEach-Object {
        $rel = $_.FullName.Substring($srcFull.Length).TrimStart('\', '/')
        $segments = $rel -split '[\\/]'
        for ($i = 0; $i -lt $segments.Length - 1; $i++) {
            if ($excludedDirSet.Contains($segments[$i])) {
                return
            }
        }
        if ($_.Name -like "*.tmp-*" -or $_.Extension -ieq ".log") {
            return
        }
        if ($ExcludedExtensions.Count -gt 0 -and ($ExcludedExtensions -contains $_.Extension.ToLowerInvariant())) {
            return
        }
        if ($ExcludeHostAssemblies -and (Test-ForbiddenHostAssembly $_.Name)) {
            return
        }
        $targetPath = Join-Path $DestDir $rel
        $stageRel = $targetPath.Substring($StageRootFull.Length).TrimStart('\', '/') -replace '\\', '/'
        [void]$ExpectedRelPaths.Add($stageRel)
        Copy-IfChanged -Source $_ -DestinationPath $targetPath
    }
}

$StageRoot = Join-Path $ConfigurationDir "DalamudPackage"
if (-not (Test-Path -LiteralPath $StageRoot)) {
    [void][System.IO.Directory]::CreateDirectory($StageRoot)
}
$StageRootFull = (Resolve-Path -LiteralPath $StageRoot).Path.TrimEnd('\', '/')
$ExpectedRelPaths = New-Object 'System.Collections.Generic.HashSet[string]' ([System.StringComparer]::OrdinalIgnoreCase)

# 1. Flat plugin root: AEAssist4.dll, AEAssist4.json, AEAssist4.deps.json, managed deps, pack-combat-logs.bat, images/icon.png.
$RootAllowedExtensions = if ($IncludePdb) { @(".dll", ".json", ".bat", ".pdb") } else { @(".dll", ".json", ".bat") }
Get-ChildItem -LiteralPath $PluginSrcDir -File | ForEach-Object {
    if ($RootAllowedExtensions -notcontains $_.Extension.ToLowerInvariant()) { return }
    if ($_.Name -like "*.tmp-*" -or $_.Extension -ieq ".log") { return }
    if (Test-ForbiddenHostAssembly $_.Name) { return }
    $targetPath = Join-Path $StageRoot $_.Name
    [void]$ExpectedRelPaths.Add($_.Name)
    Copy-IfChanged -Source $_ -DestinationPath $targetPath
}

$IconSrc = Get-Item -LiteralPath (Join-Path $PluginSrcDir "images\icon.png")
$IconDest = Join-Path $StageRoot "images\icon.png"
[void]$ExpectedRelPaths.Add("images/icon.png")
Copy-IfChanged -Source $IconSrc -DestinationPath $IconDest

# 2. Bundled built-in ACR packages (skip external repo-managed packages containing .acr-source.json).
$AcrDestRoot = Join-Path $StageRoot "ACR"
if (-not (Test-Path -LiteralPath $AcrDestRoot)) {
    [void][System.IO.Directory]::CreateDirectory($AcrDestRoot)
}
$AcrAllowedExtensions = if ($IncludePdb) { @(".dll", ".json", ".pdb") } else { @(".dll", ".json") }
$AcrForbiddenCore = @(
    "AEAssist4.dll",
    "AEAssist4.CombatRoutine.Contracts.dll",
    "AEAssist4.ContentPacks.dll",
    "AEAssist4.Jobs.dll",
    "AEAssist4.ImGuiEx.dll",
    "AEAssist4.Loader.dll"
)
$AcrPackages = @(Get-ChildItem -LiteralPath $AcrSrcDir -Directory | Sort-Object Name | Where-Object {
    (Test-Path -LiteralPath (Join-Path $_.FullName "$($_.Name).dll")) -and
    -not (Test-Path -LiteralPath (Join-Path $_.FullName ".acr-source.json"))
})
if ($AcrPackages.Count -eq 0) {
    throw "No built-in ACR packages (<Name>/<Name>.dll) found under $AcrSrcDir."
}
foreach ($pkg in $AcrPackages) {
    $pkgSrcFull = (Resolve-Path -LiteralPath $pkg.FullName).Path.TrimEnd('\', '/')
    $pkgDest = Join-Path $AcrDestRoot $pkg.Name
    if (-not (Test-Path -LiteralPath $pkgDest)) {
        [void][System.IO.Directory]::CreateDirectory($pkgDest)
    }
    Get-ChildItem -LiteralPath $pkgSrcFull -Recurse -File | ForEach-Object {
        if ($_.Name -ieq ".acr-source.json" -or $_.Name -like "*.tmp-*") { return }
        if ($AcrAllowedExtensions -notcontains $_.Extension.ToLowerInvariant()) { return }
        if (($AcrForbiddenCore -contains $_.Name) -or (Test-ForbiddenHostAssembly $_.Name)) { return }
        $rel = $_.FullName.Substring($pkgSrcFull.Length).TrimStart('\', '/')
        $targetPath = Join-Path $pkgDest $rel
        $stageRel = $targetPath.Substring($StageRootFull.Length).TrimStart('\', '/') -replace '\\', '/'
        [void]$ExpectedRelPaths.Add($stageRel)
        Copy-IfChanged -Source $_ -DestinationPath $targetPath
    }
}

# 3. Bundled official content pack (Packs/_official/{pack.json,index,global,duties}).
# Single source of runtime content: legacy standalone Duties/Timelines roots are no longer staged or shipped.
Copy-FilteredTree -SourceDir $PacksOfficialSrcDir -DestDir (Join-Path $StageRoot "Packs\_official") -ExpectedRelPaths $ExpectedRelPaths -StageRootFull $StageRootFull -ExcludedExtensions @(".pdb", ".xml")

# 5. Final hygiene sweep on staged tree (remove stale files no longer in source + transient dirs/logs).
Get-ChildItem -LiteralPath $StageRootFull -Recurse -File -ErrorAction SilentlyContinue | ForEach-Object {
    $stageRel = $_.FullName.Substring($StageRootFull.Length).TrimStart('\', '/') -replace '\\', '/'
    if ($stageRel -eq ".zip-stamp") { return }
    if (-not $ExpectedRelPaths.Contains($stageRel) -or $_.Extension -ieq ".log" -or $_.Name -like "*.tmp-*") {
        Remove-Item -LiteralPath $_.FullName -Force
    }
}
Get-ChildItem -LiteralPath $StageRootFull -Recurse -Directory -Filter "Log" -ErrorAction SilentlyContinue | Remove-Item -Recurse -Force
Get-ChildItem -LiteralPath $StageRootFull -Recurse -Directory -Filter ".cache" -ErrorAction SilentlyContinue | Remove-Item -Recurse -Force

# 7. Compute content stamp and skip re-zipping when staged content and metadata are unchanged.
$StageRootFull = (Resolve-Path -LiteralPath $StageRoot).Path.TrimEnd('\', '/')
$StagedFiles = @(Get-ChildItem -LiteralPath $StageRootFull -Recurse -File | Where-Object { $_.Name -ne ".zip-stamp" } | Sort-Object FullName)
$StampPath = Join-Path $StageRootFull ".zip-stamp"
$Sha256 = [System.Security.Cryptography.SHA256]::Create()
try {
    $StampBuilder = New-Object System.Text.StringBuilder
    [void]$StampBuilder.AppendLine("version=$ResolvedVersion")
    [void]$StampBuilder.AppendLine("assemblyVersion=$ManifestAssemblyVersion")
    [void]$StampBuilder.AppendLine("repoSlug=$EffectiveRepoSlug")
    [void]$StampBuilder.AppendLine("includePdb=$IncludePdb")
    foreach ($file in $StagedFiles) {
        $entryPath = $file.FullName.Substring($StageRootFull.Length).TrimStart('\', '/') -replace '\\', '/'
        [void]$StampBuilder.AppendLine("$entryPath|$($file.Length)|$($file.LastWriteTimeUtc.Ticks)")
    }
    $StampBytes = [System.Text.Encoding]::UTF8.GetBytes($StampBuilder.ToString())
    $StampHash = ([System.BitConverter]::ToString($Sha256.ComputeHash($StampBytes)) -replace '-', '').ToLowerInvariant()
} finally {
    $Sha256.Dispose()
}

$ExistingStamp = if (Test-Path -LiteralPath $StampPath) { (Get-Content -LiteralPath $StampPath -Raw -Encoding UTF8).Trim() } else { "" }
if (-not $Force -and $ExistingStamp -eq $StampHash -and (Test-Path -LiteralPath $EffectiveOutZip) -and (Test-Path -LiteralPath $EffectiveOutPluginMaster)) {
    $CachedZipInfo = Get-Item -LiteralPath $EffectiveOutZip
    Write-Host ("OK   Dalamud release unchanged (skipped re-zip) -> {0} ({1:N2} MB, {2} files, v{3})" -f `
        $CachedZipInfo.FullName, ($CachedZipInfo.Length / 1MB), $StagedFiles.Count, $ResolvedVersion)
    exit 0
}

# 8. Create FLAT ZIP with POSIX forward-slash entry paths (cross-platform safe under Windows PowerShell 5.1).
$ZipDir = Split-Path -Parent $EffectiveOutZip
if (-not [string]::IsNullOrWhiteSpace($ZipDir) -and -not (Test-Path -LiteralPath $ZipDir)) {
    New-Item -ItemType Directory -Force -Path $ZipDir | Out-Null
}
if (Test-Path -LiteralPath $EffectiveOutZip) {
    Remove-Item -LiteralPath $EffectiveOutZip -Force
}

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

# 8. Generate Dalamud Custom Repository pluginmaster.json (JSON array of 1 entry; omits Changelog because detailed notes live in GitHub Releases and the plugin's built-in changelog).
$DownloadUrl = "https://github.com/$EffectiveRepoSlug/releases/download/v$ResolvedVersion/AEAssist4.zip"
$LastUpdateUnix = [DateTimeOffset]::UtcNow.ToUnixTimeSeconds()

function Get-ManifestProp {
    param($Obj, [string]$PropName, $DefaultValue = $null)
    $p = $Obj.PSObject.Properties[$PropName]
    if ($null -ne $p -and $null -ne $p.Value) { return $p.Value }
    return $DefaultValue
}

$RepoUrlValue = [string](Get-ManifestProp $PluginManifest "RepoUrl" "https://github.com/$EffectiveRepoSlug")
if ([string]::IsNullOrWhiteSpace($RepoUrlValue)) {
    $RepoUrlValue = "https://github.com/$EffectiveRepoSlug"
}

$PluginEntry = [ordered]@{
    Author              = [string](Get-ManifestProp $PluginManifest "Author" "AE")
    Name                = [string](Get-ManifestProp $PluginManifest "Name" "AEAssist4")
    InternalName        = [string]$PluginManifest.InternalName
    AssemblyVersion     = $ManifestAssemblyVersion
    Description         = [string](Get-ManifestProp $PluginManifest "Description" "")
    Punchline           = [string](Get-ManifestProp $PluginManifest "Punchline" "")
    RepoUrl             = $RepoUrlValue
    IconUrl             = [string](Get-ManifestProp $PluginManifest "IconUrl" "https://raw.githubusercontent.com/$EffectiveRepoSlug/main/src/AEAssist4/images/icon.png")
    ApplicableVersion   = [string](Get-ManifestProp $PluginManifest "ApplicableVersion" "any")
    DalamudApiLevel     = [int](Get-ManifestProp $PluginManifest "DalamudApiLevel" 15)
    Tags                = @(Get-ManifestProp $PluginManifest "Tags" @("AE", "AEAssist"))
    IsHide              = $false
    IsTestingExclusive  = $false
    LoadRequiredState   = [int](Get-ManifestProp $PluginManifest "LoadRequiredState" 0)
    LoadSync            = [bool](Get-ManifestProp $PluginManifest "LoadSync" $false)
    CanUnloadAsync      = [bool](Get-ManifestProp $PluginManifest "CanUnloadAsync" $false)
    LoadPriority        = [int](Get-ManifestProp $PluginManifest "LoadPriority" 0)
    AcceptsFeedback     = [bool](Get-ManifestProp $PluginManifest "AcceptsFeedback" $true)
    DownloadLinkInstall = $DownloadUrl
    DownloadLinkUpdate  = $DownloadUrl
    DownloadLinkTesting = $DownloadUrl
    LastUpdate          = $LastUpdateUnix
}

$CategoryTagsValue = Get-ManifestProp $PluginManifest "CategoryTags" $null
if ($null -ne $CategoryTagsValue) {
    $PluginEntry["CategoryTags"] = @($CategoryTagsValue)
}

$PluginMasterDir = Split-Path -Parent $EffectiveOutPluginMaster
if (-not [string]::IsNullOrWhiteSpace($PluginMasterDir) -and -not (Test-Path -LiteralPath $PluginMasterDir)) {
    New-Item -ItemType Directory -Force -Path $PluginMasterDir | Out-Null
}
$PluginMasterJson = (ConvertTo-Json -InputObject @(, $PluginEntry) -Depth 6) -replace "`r`n", "`n"
$Utf8NoBom = [System.Text.UTF8Encoding]::new($false)
[System.IO.File]::WriteAllText($EffectiveOutPluginMaster, $PluginMasterJson + "`n", $Utf8NoBom)

# 9. Strict self-validation of flat ZIP and pluginmaster.json.
$VerifyArchive = [System.IO.Compression.ZipFile]::OpenRead($EffectiveOutZip)
try {
    $EntrySet = New-Object 'System.Collections.Generic.HashSet[string]' ([System.StringComparer]::OrdinalIgnoreCase)
    $AcrEntryDllCount = 0
    foreach ($entry in $VerifyArchive.Entries) {
        $name = $entry.FullName
        if ($name.Contains('\')) {
            throw "ZIP validation failed: entry uses backslash path separator: $name"
        }
        if ($name.StartsWith("AEAssist4/", [System.StringComparison]::OrdinalIgnoreCase)) {
            throw "ZIP validation failed: top-level AEAssist4/ wrapper directory is forbidden in Dalamud plugin ZIP: $name"
        }
        if ($name -match '(^|/)AEAssist4\.Loader(\.|$)') {
            throw "ZIP validation failed: legacy AEAssist4.Loader file found: $name"
        }
        if ($name -notmatch '/' -and (Test-ForbiddenHostAssembly $name)) {
            throw "ZIP validation failed: forbidden Dalamud host assembly at plugin root: $name"
        }
        if ($name -match '^ACR/([^/]+)/([^/]+\.dll)$' -and ($Matches[2] -ieq "$($Matches[1]).dll")) {
            $AcrEntryDllCount++
        }
        if ($name -match '^(Duties|Timelines)/') {
            throw "ZIP validation failed: legacy root must not be shipped in the release package: $name (content belongs under Packs/_official/)."
        }
        if ($name -match '^Packs/_official/(shards|timeline)/') {
            throw "ZIP validation failed: legacy Pack v1 directory must not be shipped in the release package: $name (Pack v2 uses Packs/_official/{index,global,duties}/)."
        }
        [void]$EntrySet.Add($name)
    }

    $RequiredEntries = @(
        "AEAssist4.dll",
        "AEAssist4.ContentPacks.dll",
        "AEAssist4.json",
        "AEAssist4.deps.json",
        "images/icon.png",
        "pack-combat-logs.bat",
        "Packs/_official/pack.json"
    )
    foreach ($reqEntry in $RequiredEntries) {
        if (-not $EntrySet.Contains($reqEntry)) {
            throw "ZIP validation failed: missing required entry '$reqEntry'."
        }
    }
    if ($EntrySet | Where-Object { $_.StartsWith("TimelineSkills/", [System.StringComparison]::OrdinalIgnoreCase) }) {
        throw "ZIP validation failed: TimelineSkills/ must be shipped in AEAssist4-Tools.zip, not AEAssist4.zip."
    }
    foreach ($entryName in $EntrySet) {
        if ($entryName -match '(^|/)(_bmr_drafts|drafts|job-profiles)(/|$)' -or $entryName -match '(^|/)\.cache(/|$)' -or $entryName -like '*.tmp-*') {
            throw "ZIP validation failed: draft/cache artifact leaked into release package: $entryName"
        }
    }
    if ($AcrEntryDllCount -lt 1) {
        throw "ZIP validation failed: no bundled ACR entry assemblies found under ACR/<Name>/<Name>.dll."
    }

    # Official content-pack v2 readback: every L0 -> L1 -> L2 index and every leaf/folded file must be present
    # in the ZIP with matching sha256. Missing files/hash drift hard-fail packaging instead of shipping an incomplete pack.
    $PackIndexFile = Join-Path $PacksOfficialSrcDir "pack.json"
    $PackDoc = Get-Content -LiteralPath $PackIndexFile -Raw -Encoding UTF8 | ConvertFrom-Json
    if ([string]$PackDoc.schema -ne "aeassist4-content-pack-v2" -or [int]$PackDoc.schemaVersion -ne 2) {
        throw "ZIP validation failed: unsupported content pack schema '$($PackDoc.schema)' v$($PackDoc.schemaVersion)."
    }
    $PackEntries = New-Object System.Collections.Generic.List[object]
    foreach ($staticEntry in @($PackDoc.static)) {
        [void]$PackEntries.Add($staticEntry)
    }
    $DutyIndexCount = 0
    $BucketCount = 0
    $JobShardCount = 0
    function Get-PackZipRelativePath {
        param($PackEntry, [string]$RelativePath)
        # Pack v2: all entries use root='bundle' with path relative to pack root under global/ or duties/.
        if ([string]$PackEntry.root -ne "bundle") {
            throw "ZIP validation failed: content pack entry root must be 'bundle' (got '$([string]$PackEntry.root)'); regenerate the index with DutyDataGen index --pack data/packs/_official."
        }
        if ([string]::IsNullOrWhiteSpace($RelativePath) -or $RelativePath.StartsWith('/') -or $RelativePath.Contains('\') -or $RelativePath -match '(^|/)\.\.(/|$)') {
            throw "ZIP validation failed: unsafe content pack path '$RelativePath'."
        }
        if ($RelativePath -notmatch '^(duties|global|index)/') {
            throw "ZIP validation failed: content pack path '$RelativePath' must start with 'duties/', 'global/', or 'index/' (bundle relative)."
        }
        return "Packs/_official/$RelativePath"
    }
    function Get-ZipEntrySha256 {
        param($Archive, [string]$EntryName, [string]$Context)
        $zipEntry = $Archive.GetEntry($EntryName)
        if ($null -eq $zipEntry) {
            throw "ZIP validation failed: content pack entry $Context is missing file '$EntryName'."
        }
        $stream = $zipEntry.Open()
        try {
            return ([System.BitConverter]::ToString($PackSha256.ComputeHash($stream)) -replace '-', '').ToLowerInvariant()
        } finally {
            $stream.Dispose()
        }
    }
    function Read-ZipVerifiedJson {
        param($Archive, [string]$RelativePath, [string]$RequiredPrefix, [string]$ExpectedSha, [string]$Context)
        if ([string]::IsNullOrWhiteSpace($RelativePath) -or -not $RelativePath.StartsWith($RequiredPrefix, [System.StringComparison]::Ordinal) -or $RelativePath.Contains('\') -or $RelativePath -match '(^|/)\.\.(/|$)') {
            throw "ZIP validation failed: unsafe content pack $Context path '$RelativePath'."
        }
        $zipRel = "Packs/_official/$RelativePath"
        $actualSha = Get-ZipEntrySha256 $Archive $zipRel $Context
        if ($actualSha -ne $ExpectedSha) {
            throw "ZIP validation failed: content pack $Context sha256 mismatch (zip=$actualSha, index=$ExpectedSha)."
        }
        $zipEntry = $Archive.GetEntry($zipRel)
        $stream = $zipEntry.Open()
        $reader = New-Object System.IO.StreamReader($stream, [System.Text.Encoding]::UTF8)
        try {
            return $reader.ReadToEnd() | ConvertFrom-Json
        } finally {
            $reader.Dispose()
            $stream.Dispose()
        }
    }
    function Get-ScriptGroupSha256 {
        param([object[]]$Files)
        $sorted = New-Object System.Collections.Generic.List[object]
        foreach ($item in $Files) {
            [void]$sorted.Add($item)
        }
        $sorted.Sort([System.Comparison[object]]{
            param($a, $b)
            [string]::CompareOrdinal([string]$a.path, [string]$b.path)
        })
        $sb = New-Object System.Text.StringBuilder
        foreach ($f in $sorted) {
            [void]$sb.Append([string]$f.path).Append([char]0).Append([string]$f.sha256).Append("`n")
        }
        $bytes = [System.Text.Encoding]::UTF8.GetBytes($sb.ToString())
        return ([System.BitConverter]::ToString($PackSha256.ComputeHash($bytes)) -replace '-', '').ToLowerInvariant()
    }
    $PackSha256 = [System.Security.Cryptography.SHA256]::Create()
    try {
        foreach ($dutyDesc in @($PackDoc.dutyIndexes)) {
            $dutyKey = [string]$dutyDesc.dutyKey
            $dutyRel = [string]$dutyDesc.path
            $dutyDoc = Read-ZipVerifiedJson $VerifyArchive $dutyRel "index/duties/" ([string]$dutyDesc.sha256) "dutyIndex '$dutyKey'"
            if ([string]$dutyDoc.schema -ne "aeassist4-content-pack-duty-v2" -or [int]$dutyDoc.schemaVersion -ne 2) {
                throw "ZIP validation failed: unsupported duty index schema '$($dutyDoc.schema)' in '$dutyKey'."
            }
            if ([string]$dutyDoc.dutyKey -ne $dutyKey) {
                throw "ZIP validation failed: duty index dutyKey mismatch in '$dutyRel' (expected '$dutyKey', actual '$($dutyDoc.dutyKey)')."
            }
            $dutyEntries = @($dutyDoc.entries)
            if ($dutyEntries.Count -ne [int]$dutyDesc.entryCount) {
                throw "ZIP validation failed: duty index '$dutyKey' entryCount mismatch (declared=$([int]$dutyDesc.entryCount), actual=$($dutyEntries.Count))."
            }
            foreach ($entry in $dutyEntries) {
                [void]$PackEntries.Add($entry)
            }
            $dutyJobShards = @($dutyDoc.jobShards)
            if ($dutyJobShards.Count -ne [int]$dutyDesc.jobShardCount) {
                throw "ZIP validation failed: duty index '$dutyKey' jobShardCount mismatch (declared=$([int]$dutyDesc.jobShardCount), actual=$($dutyJobShards.Count))."
            }
            foreach ($jobShardDesc in $dutyJobShards) {
                $acrId = [string]$jobShardDesc.acrId
                $shardRel = [string]$jobShardDesc.path
                $shardDoc = Read-ZipVerifiedJson $VerifyArchive $shardRel "index/timeline/" ([string]$jobShardDesc.sha256) "jobShard '$dutyKey/$acrId'"
                if ([string]$shardDoc.schema -ne "aeassist4-content-pack-job-shard-v2" -or [int]$shardDoc.schemaVersion -ne 2) {
                    throw "ZIP validation failed: unsupported job shard schema '$($shardDoc.schema)' in '$dutyKey/$acrId'."
                }
                if ([string]$shardDoc.dutyKey -ne $dutyKey -or [string]$shardDoc.acrId -ne $acrId) {
                    throw "ZIP validation failed: job shard identity mismatch in '$shardRel' (expected '$dutyKey/$acrId', actual '$($shardDoc.dutyKey)/$($shardDoc.acrId)')."
                }
                $shardEntries = @($shardDoc.entries)
                if ($shardEntries.Count -ne [int]$jobShardDesc.entryCount) {
                    throw "ZIP validation failed: job shard '$dutyKey/$acrId' entryCount mismatch (declared=$([int]$jobShardDesc.entryCount), actual=$($shardEntries.Count))."
                }
                foreach ($shardEntry in $shardEntries) {
                    [void]$PackEntries.Add($shardEntry)
                }
                $JobShardCount++
            }
            $DutyIndexCount++
        }
        foreach ($bucketDesc in @($PackDoc.dutyBuckets)) {
            $bucketId = [string]$bucketDesc.id
            $bucketRel = [string]$bucketDesc.path
            $bucketDoc = Read-ZipVerifiedJson $VerifyArchive $bucketRel "index/duties/bucket-" ([string]$bucketDesc.sha256) "dutyBucket '$bucketId'"
            if ([string]$bucketDoc.schema -ne "aeassist4-content-pack-bucket-v2" -or [int]$bucketDoc.schemaVersion -ne 2) {
                throw "ZIP validation failed: unsupported duty bucket schema '$($bucketDoc.schema)' in '$bucketId'."
            }
            if ([string]$bucketDoc.bucketId -ne $bucketId) {
                throw "ZIP validation failed: duty bucket id mismatch in '$bucketRel' (expected '$bucketId', actual '$($bucketDoc.bucketId)')."
            }
            $bucketEntries = @($bucketDoc.entries)
            if ($bucketEntries.Count -ne [int]$bucketDesc.entryCount) {
                throw "ZIP validation failed: duty bucket '$bucketId' entryCount mismatch (declared=$([int]$bucketDesc.entryCount), actual=$($bucketEntries.Count))."
            }
            foreach ($bucketEntry in $bucketEntries) {
                [void]$PackEntries.Add($bucketEntry)
            }
            $BucketCount++
        }
        if ($PackEntries.Count -lt 1) {
            throw "ZIP validation failed: content pack index has no entries."
        }
        $LeafFilesVerified = 0
        foreach ($packEntry in $PackEntries) {
            $EntryContext = "'$($packEntry.dutyKey)/$($packEntry.role)/$($packEntry.variant)'"
            $expected = [string]$packEntry.sha256
            $role = [string]$packEntry.role
            if ($role -in @("encounterScript", "overworldScript")) {
                $packFiles = @($packEntry.files)
                if ($packFiles.Count -eq 0) {
                    throw "ZIP validation failed: content pack entry $EntryContext has no files[]."
                }
                foreach ($packFile in $packFiles) {
                    $zipRel = Get-PackZipRelativePath $packEntry ([string]$packFile.path)
                    $actual = Get-ZipEntrySha256 $VerifyArchive $zipRel "$EntryContext file '$($packFile.path)'"
                    if ($actual -ne [string]$packFile.sha256) {
                        throw "ZIP validation failed: content pack entry $EntryContext file '$($packFile.path)' sha256 mismatch (zip=$actual, index=$($packFile.sha256))."
                    }
                    $LeafFilesVerified++
                }
                $actualGroupHash = Get-ScriptGroupSha256 $packFiles
                if ($actualGroupHash -ne $expected) {
                    throw "ZIP validation failed: content pack entry $EntryContext group sha256 mismatch (computed=$actualGroupHash, index=$expected)."
                }
            } elseif ($role -eq "jobAxis") {
                $zipRel = Get-PackZipRelativePath $packEntry ([string]$packEntry.path)
                $actual = Get-ZipEntrySha256 $VerifyArchive $zipRel $EntryContext
                if ($actual -ne $expected) {
                    throw "ZIP validation failed: content pack entry $EntryContext sha256 mismatch (zip=$actual, index=$expected)."
                }
                $LeafFilesVerified++
                $foldedFiles = @($packEntry.files)
                if ($foldedFiles.Count -eq 0) {
                    throw "ZIP validation failed: content pack jobAxis $EntryContext has no folded files[]."
                }
                foreach ($packFile in $foldedFiles) {
                    $fileZipRel = Get-PackZipRelativePath $packEntry ([string]$packFile.path)
                    $actualFileSha = Get-ZipEntrySha256 $VerifyArchive $fileZipRel "$EntryContext script '$($packFile.path)'"
                    if ($actualFileSha -ne [string]$packFile.sha256) {
                        throw "ZIP validation failed: content pack entry $EntryContext script '$($packFile.path)' sha256 mismatch (zip=$actualFileSha, index=$($packFile.sha256))."
                    }
                    $LeafFilesVerified++
                }
            } else {
                $zipRel = Get-PackZipRelativePath $packEntry ([string]$packEntry.path)
                $actual = Get-ZipEntrySha256 $VerifyArchive $zipRel $EntryContext
                if ($actual -ne $expected) {
                    throw "ZIP validation failed: content pack entry $EntryContext sha256 mismatch (zip=$actual, index=$expected)."
                }
                $LeafFilesVerified++
            }
        }
        Write-Host ("OK   release ZIP content-pack readback: {0} entries, {1} files verified (presence + sha256; {2} dutyIndexes, {3} buckets, {4} jobShards)" -f $PackEntries.Count, $LeafFilesVerified, $DutyIndexCount, $BucketCount, $JobShardCount)
    } finally {
        $PackSha256.Dispose()
    }
} finally {
    $VerifyArchive.Dispose()
}

$ParsedMasterRaw = Get-Content -LiteralPath $EffectiveOutPluginMaster -Raw -Encoding UTF8 | ConvertFrom-Json
$ParsedMaster = @($ParsedMasterRaw)
if ($ParsedMaster.Count -ne 1) {
    throw "pluginmaster.json validation failed: expected 1-element array, got $($ParsedMaster.Count)."
}
$FirstEntry = $ParsedMaster[0]
if ([string]$FirstEntry.InternalName -ne "AEAssist4") {
    throw "pluginmaster.json validation failed: InternalName mismatch ('$($FirstEntry.InternalName)')."
}
if ([string]$FirstEntry.AssemblyVersion -ne $ManifestAssemblyVersion) {
    throw "pluginmaster.json validation failed: AssemblyVersion mismatch ('$($FirstEntry.AssemblyVersion)' vs '$ManifestAssemblyVersion')."
}
if ([int]$FirstEntry.DalamudApiLevel -lt 15) {
    throw "pluginmaster.json validation failed: DalamudApiLevel ($($FirstEntry.DalamudApiLevel)) must be >= 15."
}
if ([string]$FirstEntry.DownloadLinkInstall -ne $DownloadUrl -or [string]$FirstEntry.DownloadLinkUpdate -ne $DownloadUrl) {
    throw "pluginmaster.json validation failed: download links do not match '$DownloadUrl'."
}
if ($null -ne $FirstEntry.PSObject.Properties['Changelog']) {
    throw "pluginmaster.json validation failed: Changelog field must be omitted."
}

[System.IO.File]::WriteAllText($StampPath, $StampHash + "`n", $Utf8NoBom)
$ZipInfo = Get-Item -LiteralPath $EffectiveOutZip
Write-Host ("OK   packaged Dalamud release -> {0} ({1:N2} MB, {2} files, {3} ACR packages, v{4} / AssemblyVersion {5})" -f `
    $ZipInfo.FullName, ($ZipInfo.Length / 1MB), $StagedFiles.Count, $AcrPackages.Count, $ResolvedVersion, $ManifestAssemblyVersion)
Write-Host ("OK   generated pluginmaster   -> {0} ({1})" -f $EffectiveOutPluginMaster, $DownloadUrl)
