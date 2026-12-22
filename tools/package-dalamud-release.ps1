[CmdletBinding()]
param(
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Release",
    [string]$OutZip = "",
    [string]$OutPluginMaster = "",
    [string]$RepoSlug = "",
    [string]$ReleaseNotesFile = "",
    [string]$Version = "",
    [switch]$IncludePdb
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$ConfigurationDir = Join-Path $RepoRoot "Output\$Configuration"
$PluginSrcDir = Join-Path $ConfigurationDir "AEAssist4"
$AcrSrcDir = Join-Path $ConfigurationDir "ACR"
$TimelinesBaselineSrcDir = Join-Path $ConfigurationDir "Timelines\_baseline"
$DutiesSrcDir = Join-Path $ConfigurationDir "Duties"
$TimelineSkillsSrcDir = Join-Path $ConfigurationDir "TimelineSkills"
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
    (Join-Path $TimelinesBaselineSrcDir "timeline-repo.json"),
    (Join-Path $DutiesSrcDir "manifest.json"),
    (Join-Path $TimelineSkillsSrcDir "cli\AEAssist4.Timeline.Validator.dll")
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

function Copy-FilteredTree {
    param(
        [Parameter(Mandatory)][string]$SourceDir,
        [Parameter(Mandatory)][string]$DestDir,
        [string[]]$ExcludedExtensions = @(),
        [string[]]$ExcludedDirNames = @(".cache", "Log"),
        [switch]$ExcludeHostAssemblies
    )

    $srcFull = (Resolve-Path -LiteralPath $SourceDir).Path.TrimEnd('\', '/')
    New-Item -ItemType Directory -Force -Path $DestDir | Out-Null

    Get-ChildItem -LiteralPath $srcFull -Recurse -File | ForEach-Object {
        $rel = $_.FullName.Substring($srcFull.Length).TrimStart('\', '/')
        $segments = $rel -split '[\\/]'
        foreach ($dirName in $ExcludedDirNames) {
            if (@($segments | Where-Object { $_ -ieq $dirName }).Count -gt 0) {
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
        $targetDir = Split-Path -Parent $targetPath
        if (-not (Test-Path -LiteralPath $targetDir)) {
            New-Item -ItemType Directory -Force -Path $targetDir | Out-Null
        }
        Copy-Item -LiteralPath $_.FullName -Destination $targetPath -Force
    }
}

$StageRoot = Join-Path $ConfigurationDir "DalamudPackage"
if (Test-Path -LiteralPath $StageRoot) {
    Remove-Item -LiteralPath $StageRoot -Recurse -Force
}
New-Item -ItemType Directory -Force -Path $StageRoot | Out-Null

# 1. Flat plugin root: AEAssist4.dll, AEAssist4.json, AEAssist4.deps.json, managed deps, pack-combat-logs.bat, images/icon.png.
$RootAllowedExtensions = if ($IncludePdb) { @(".dll", ".json", ".bat", ".pdb") } else { @(".dll", ".json", ".bat") }
Get-ChildItem -LiteralPath $PluginSrcDir -File | ForEach-Object {
    if ($RootAllowedExtensions -notcontains $_.Extension.ToLowerInvariant()) { return }
    if ($_.Name -like "*.tmp-*" -or $_.Extension -ieq ".log") { return }
    if (Test-ForbiddenHostAssembly $_.Name) { return }
    Copy-Item -LiteralPath $_.FullName -Destination (Join-Path $StageRoot $_.Name) -Force
}

$ImagesDest = Join-Path $StageRoot "images"
New-Item -ItemType Directory -Force -Path $ImagesDest | Out-Null
Copy-Item -LiteralPath (Join-Path $PluginSrcDir "images\icon.png") -Destination (Join-Path $ImagesDest "icon.png") -Force

# 2. Bundled built-in ACR packages (skip external repo-managed packages containing .acr-source.json).
$AcrDestRoot = Join-Path $StageRoot "ACR"
New-Item -ItemType Directory -Force -Path $AcrDestRoot | Out-Null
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
    New-Item -ItemType Directory -Force -Path $pkgDest | Out-Null
    Get-ChildItem -LiteralPath $pkgSrcFull -Recurse -File | ForEach-Object {
        if ($_.Name -ieq ".acr-source.json" -or $_.Name -like "*.tmp-*") { return }
        if ($AcrAllowedExtensions -notcontains $_.Extension.ToLowerInvariant()) { return }
        if (($AcrForbiddenCore -contains $_.Name) -or (Test-ForbiddenHostAssembly $_.Name)) { return }
        $rel = $_.FullName.Substring($pkgSrcFull.Length).TrimStart('\', '/')
        $targetPath = Join-Path $pkgDest $rel
        $targetDir = Split-Path -Parent $targetPath
        if (-not (Test-Path -LiteralPath $targetDir)) {
            New-Item -ItemType Directory -Force -Path $targetDir | Out-Null
        }
        Copy-Item -LiteralPath $_.FullName -Destination $targetPath -Force
    }
}

# 3. Bundled official baseline timelines (Timelines/_baseline/).
Copy-FilteredTree -SourceDir $TimelinesBaselineSrcDir -DestDir (Join-Path $StageRoot "Timelines\_baseline") -ExcludedExtensions @(".pdb", ".xml")

# 4. Bundled declarative duty data (Duties/).
Copy-FilteredTree -SourceDir $DutiesSrcDir -DestDir (Join-Path $StageRoot "Duties") -ExcludedExtensions @(".pdb", ".xml")

# 5. Bundled TimelineSkills (TimelineSkills/). Note: cli/ intentionally carries Dalamud/FFXIVClientStructs/Lumina for offline L5 validation.
$SkillsExcludedExt = if ($IncludePdb) { @(".xml") } else { @(".xml", ".pdb") }
Copy-FilteredTree -SourceDir $TimelineSkillsSrcDir -DestDir (Join-Path $StageRoot "TimelineSkills") -ExcludedExtensions $SkillsExcludedExt

# 6. Final hygiene sweep on staged tree.
# Note: in Windows PowerShell 5.1, Get-ChildItem -LiteralPath ignores -Include and returns every file; always filter with Where-Object.
Get-ChildItem -LiteralPath $StageRoot -Recurse -Directory -Filter "Log" -ErrorAction SilentlyContinue | Remove-Item -Recurse -Force
Get-ChildItem -LiteralPath $StageRoot -Recurse -Directory -Filter ".cache" -ErrorAction SilentlyContinue | Remove-Item -Recurse -Force
Get-ChildItem -LiteralPath $StageRoot -Recurse -File -ErrorAction SilentlyContinue |
    Where-Object { $_.Extension -ieq ".log" -or $_.Name -like "*.tmp-*" } |
    Remove-Item -Force

# 7. Create FLAT ZIP with POSIX forward-slash entry paths (cross-platform safe under Windows PowerShell 5.1).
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

# 8. Resolve Changelog string for pluginmaster.json.
$ChangelogText = ""
$CandidateNotesPath = $ReleaseNotesFile
if ([string]::IsNullOrWhiteSpace($CandidateNotesPath) -and -not [string]::IsNullOrWhiteSpace($env:AEAssistReleaseNotesFile)) {
    $CandidateNotesPath = $env:AEAssistReleaseNotesFile
}
if ([string]::IsNullOrWhiteSpace($CandidateNotesPath)) {
    $defaultNotesPath = Join-Path $ConfigurationDir "ReleaseNotes-$ResolvedVersion.md"
    if (Test-Path -LiteralPath $defaultNotesPath) {
        $CandidateNotesPath = $defaultNotesPath
    }
}
if (-not [string]::IsNullOrWhiteSpace($CandidateNotesPath) -and (Test-Path -LiteralPath $CandidateNotesPath)) {
    $ChangelogText = (Get-Content -LiteralPath $CandidateNotesPath -Raw -Encoding UTF8).Trim()
} else {
    $runNode = Join-Path $RepoRoot "tools\run-node.cmd"
    $notesScript = Join-Path $RepoRoot "tools\generate-release-notes.mjs"
    if ((Test-Path -LiteralPath $runNode) -and (Test-Path -LiteralPath $notesScript) -and (Test-Path -LiteralPath $VersionFile)) {
        $prevPref = $ErrorActionPreference
        $ErrorActionPreference = "Continue"
        try {
            $generated = & $runNode $notesScript $VersionFile --markdown - --version $ResolvedVersion 2>$null
            if ($LASTEXITCODE -eq 0 -and $null -ne $generated) {
                $ChangelogText = (($generated -join "`n").Trim())
            }
        } finally {
            $ErrorActionPreference = $prevPref
        }
    }
}

# 9. Generate Dalamud Custom Repository pluginmaster.json (JSON array of 1 entry).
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
    Changelog           = $ChangelogText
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

# 10. Strict self-validation of flat ZIP and pluginmaster.json.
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
        [void]$EntrySet.Add($name)
    }

    $RequiredEntries = @(
        "AEAssist4.dll",
        "AEAssist4.json",
        "AEAssist4.deps.json",
        "images/icon.png",
        "pack-combat-logs.bat",
        "Timelines/_baseline/timeline-repo.json",
        "Duties/manifest.json",
        "TimelineSkills/cli/AEAssist4.Timeline.Validator.dll"
    )
    foreach ($reqEntry in $RequiredEntries) {
        if (-not $EntrySet.Contains($reqEntry)) {
            throw "ZIP validation failed: missing required entry '$reqEntry'."
        }
    }
    if ($AcrEntryDllCount -lt 1) {
        throw "ZIP validation failed: no bundled ACR entry assemblies found under ACR/<Name>/<Name>.dll."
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

$ZipInfo = Get-Item -LiteralPath $EffectiveOutZip
Write-Host ("OK   packaged Dalamud release -> {0} ({1:N2} MB, {2} files, {3} ACR packages, v{4} / AssemblyVersion {5})" -f `
    $ZipInfo.FullName, ($ZipInfo.Length / 1MB), $StagedFiles.Count, $AcrPackages.Count, $ResolvedVersion, $ManifestAssemblyVersion)
Write-Host ("OK   generated pluginmaster   -> {0} ({1})" -f $EffectiveOutPluginMaster, $DownloadUrl)
