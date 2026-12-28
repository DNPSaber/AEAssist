[CmdletBinding()]
param(
    [ValidateSet("Debug", "Release")]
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
    (Join-Path $PluginSrcDir "AEAssist4.json"),
    (Join-Path $PluginSrcDir "AEAssist4.deps.json"),
    (Join-Path $PluginSrcDir "images\icon.png"),
    (Join-Path $PluginSrcDir "pack-combat-logs.bat"),
    $AcrSrcDir,
    (Join-Path $PacksOfficialSrcDir "pack.json"),
    (Join-Path $PacksOfficialSrcDir "duties"),
    (Join-Path $PacksOfficialSrcDir "timeline")
)) {
    if (-not (Test-Path -LiteralPath $required)) {
        throw "Required build artifact not found: $required. Run build-release.bat first."
    }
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

# 3. Bundled official content pack (Packs/_official/{pack.json,duties,timeline}).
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
        [void]$EntrySet.Add($name)
    }

    $RequiredEntries = @(
        "AEAssist4.dll",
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

    # Official content-pack readback: every indexed entry must be present in the ZIP with matching sha256.
    # Missing files/hash drift hard-fail packaging instead of shipping a silently incomplete pack.
    $PackIndexFile = Join-Path $PacksOfficialSrcDir "pack.json"
    $PackDoc = Get-Content -LiteralPath $PackIndexFile -Raw -Encoding UTF8 | ConvertFrom-Json
    if ([string]$PackDoc.schema -ne "aeassist4-content-pack-v1") {
        throw "ZIP validation failed: unsupported content pack schema '$($PackDoc.schema)'."
    }
    $PackEntries = New-Object System.Collections.Generic.List[object]
    foreach ($rootEntry in @($PackDoc.entries)) {
        [void]$PackEntries.Add($rootEntry)
    }
    $PackShardCount = 0
    function Get-PackZipRelativePath {
        param($PackEntry, [string]$RelativePath)
        # 全量迁移：所有条目 root=bundle，path 相对包根且已含 duties/ 或 timeline/ 前缀。
        if ([string]$PackEntry.root -ne "bundle") {
            throw "ZIP validation failed: content pack entry root must be 'bundle' (got '$([string]$PackEntry.root)'); regenerate the index with DutyDataGen index --pack data/packs/_official."
        }
        if ([string]::IsNullOrWhiteSpace($RelativePath) -or $RelativePath.StartsWith('/') -or $RelativePath.Contains('\') -or $RelativePath -match '(^|/)\.\.(/|$)') {
            throw "ZIP validation failed: unsafe content pack path '$RelativePath'."
        }
        if ($RelativePath -notmatch '^(duties|timeline)/') {
            throw "ZIP validation failed: content pack path '$RelativePath' must start with 'duties/' or 'timeline/' (bundle relative)."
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
    $PackSha256 = [System.Security.Cryptography.SHA256]::Create()
    try {
        if ($PackDoc.PSObject.Properties["shards"]) {
            foreach ($shard in @($PackDoc.shards)) {
                $shardRel = [string]$shard.path
                $shardId = [string]$shard.id
                if ([string]::IsNullOrWhiteSpace($shardRel) -or -not $shardRel.StartsWith("shards/", [System.StringComparison]::Ordinal) -or $shardRel.Contains('\') -or $shardRel -match '(^|/)\.\.(/|$)') {
                    throw "ZIP validation failed: unsafe content pack shard path '$shardRel'."
                }
                $shardZipRel = "Packs/_official/$shardRel"
                $actualShardSha = Get-ZipEntrySha256 $VerifyArchive $shardZipRel "shard '$shardId'"
                if ($actualShardSha -ne [string]$shard.sha256) {
                    throw "ZIP validation failed: content pack shard '$shardId' sha256 mismatch (zip=$actualShardSha, index=$($shard.sha256))."
                }
                $shardZipEntry = $VerifyArchive.GetEntry($shardZipRel)
                $shardStream = $shardZipEntry.Open()
                $shardReader = New-Object System.IO.StreamReader($shardStream, [System.Text.Encoding]::UTF8)
                try {
                    $shardDoc = $shardReader.ReadToEnd() | ConvertFrom-Json
                } finally {
                    $shardReader.Dispose()
                    $shardStream.Dispose()
                }
                if ([string]$shardDoc.schema -ne "aeassist4-content-pack-shard-v1" -or [int]$shardDoc.schemaVersion -ne 1) {
                    throw "ZIP validation failed: unsupported content pack shard schema '$($shardDoc.schema)' in '$shardId'."
                }
                if ([string]$shardDoc.shardId -ne $shardId) {
                    throw "ZIP validation failed: content pack shardId mismatch in '$shardRel' (expected '$shardId', actual '$($shardDoc.shardId)')."
                }
                $shardEntries = @($shardDoc.entries)
                if ($shardEntries.Count -ne [int]$shard.entryCount) {
                    throw "ZIP validation failed: content pack shard '$shardId' entryCount mismatch (declared=$([int]$shard.entryCount), actual=$($shardEntries.Count))."
                }
                foreach ($shardEntry in $shardEntries) {
                    [void]$PackEntries.Add($shardEntry)
                }
                $PackShardCount++
            }
        }
        if ($PackEntries.Count -lt 1) {
            throw "ZIP validation failed: content pack index has no entries."
        }
        foreach ($packEntry in $PackEntries) {
            $EntryContext = "'$($packEntry.dutyKey)/$($packEntry.role)/$($packEntry.variant)'"
            $expected = [string]$packEntry.sha256
            if ([string]$packEntry.role -eq "encounterScript") {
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
                }
            } else {
                $zipRel = Get-PackZipRelativePath $packEntry ([string]$packEntry.path)
                $actual = Get-ZipEntrySha256 $VerifyArchive $zipRel $EntryContext
                if ($actual -ne $expected) {
                    throw "ZIP validation failed: content pack entry $EntryContext sha256 mismatch (zip=$actual, index=$expected)."
                }
            }
        }
        Write-Host ("OK   release ZIP content-pack readback: {0} entries verified (presence + sha256; {1} shards)" -f $PackEntries.Count, $PackShardCount)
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
