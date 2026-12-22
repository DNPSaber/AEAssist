[CmdletBinding()]
param(
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Release",
    [string]$SourceDir = "",
    [string]$DestinationRoot = ""
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

# Stage the official baseline timeline repository into the local development runtime layout
# (`Output/<Config>/Timelines/_baseline`), so a plugin or simulator launched from
# `Output/<Config>/` sees the same timelines the release package ships.

$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$EffectiveSourceDir = if ([string]::IsNullOrWhiteSpace($SourceDir)) {
    Join-Path $RepoRoot "acr\config\timelines\_baseline"
} else {
    [System.IO.Path]::GetFullPath($SourceDir)
}
$EffectiveDestinationRoot = if ([string]::IsNullOrWhiteSpace($DestinationRoot)) {
    Join-Path $RepoRoot "Output\$Configuration\Timelines"
} else {
    [System.IO.Path]::GetFullPath($DestinationRoot)
}

if (-not (Test-Path -LiteralPath (Join-Path $EffectiveSourceDir "timeline-repo.json"))) {
    throw "Official baseline timeline repository not found: $EffectiveSourceDir. Expected timeline-repo.json under acr/config/timelines/_baseline."
}

# `_baseline` is the only build-owned repository. Third-party repositories a developer installed
# next to it are preserved, so re-running the build never deletes hand-installed timelines.
$Destination = Join-Path $EffectiveDestinationRoot "_baseline"
if (Test-Path -LiteralPath $Destination) {
    Remove-Item -LiteralPath $Destination -Recurse -Force
}
New-Item -ItemType Directory -Force -Path $Destination | Out-Null

foreach ($child in @("timeline-repo.json", "encounters", "i18n")) {
    $srcChild = Join-Path $EffectiveSourceDir $child
    if (-not (Test-Path -LiteralPath $srcChild)) {
        throw "Official baseline timeline content missing: $srcChild"
    }
    Copy-Item -LiteralPath $srcChild -Destination $Destination -Recurse -Force
}
$JobsSource = Join-Path $EffectiveSourceDir "jobs"
if (Test-Path -LiteralPath $JobsSource) {
    Copy-Item -LiteralPath $JobsSource -Destination $Destination -Recurse -Force
}

# Strip any transient caches/temp files.
Get-ChildItem -LiteralPath $Destination -Recurse -Directory -Filter ".cache" -ErrorAction SilentlyContinue | Remove-Item -Recurse -Force
Get-ChildItem -LiteralPath $Destination -Recurse -File -Filter "*.tmp-*" -ErrorAction SilentlyContinue | Remove-Item -Force

if (-not (Test-Path -LiteralPath (Join-Path $Destination "timeline-repo.json"))) {
    throw "Staged dev timeline repository is incomplete: $Destination"
}

$EncounterCount = @(Get-ChildItem -LiteralPath (Join-Path $Destination "encounters") -Recurse -File -Filter "*.encounter.json").Count
if ($EncounterCount -lt 1) {
    throw "Staged dev timeline repository has no encounter axes: $Destination"
}
$JobCount = 0
$JobsDirectory = Join-Path $Destination "jobs"
if (Test-Path -LiteralPath $JobsDirectory) {
    $JobCount = @(Get-ChildItem -LiteralPath $JobsDirectory -Recurse -File -Filter "*.job.json").Count
}

Write-Host ("OK   staged dev Timelines -> {0} ({1} encounter axes, {2} job axes)" -f $EffectiveDestinationRoot, $EncounterCount, $JobCount)
