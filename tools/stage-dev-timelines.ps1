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
New-Item -ItemType Directory -Force -Path $Destination | Out-Null

function Invoke-RobocopyMirror {
    param(
        [Parameter(Mandatory)][string]$From,
        [Parameter(Mandatory)][string]$To
    )
    New-Item -ItemType Directory -Force -Path $To | Out-Null
    & robocopy $From $To /MIR /XD ".cache" /XF "*.tmp-*" /NFL /NDL /NJH /NJS /NC /NS /NP | Out-Null
    if ($LASTEXITCODE -ge 8) {
        throw "robocopy failed ($LASTEXITCODE): $From -> $To"
    }
}

$ManifestSrc = Join-Path $EffectiveSourceDir "timeline-repo.json"
$ManifestDst = Join-Path $Destination "timeline-repo.json"
$ManifestSrcInfo = Get-Item -LiteralPath $ManifestSrc
$NeedManifestCopy = -not (Test-Path -LiteralPath $ManifestDst)
if (-not $NeedManifestCopy) {
    $ManifestDstInfo = Get-Item -LiteralPath $ManifestDst
    $NeedManifestCopy = ($ManifestDstInfo.Length -ne $ManifestSrcInfo.Length) -or ($ManifestDstInfo.LastWriteTimeUtc -ne $ManifestSrcInfo.LastWriteTimeUtc)
}
if ($NeedManifestCopy) {
    Copy-Item -LiteralPath $ManifestSrc -Destination $ManifestDst -Force
}

foreach ($dirName in @("encounters", "i18n")) {
    $srcChild = Join-Path $EffectiveSourceDir $dirName
    if (-not (Test-Path -LiteralPath $srcChild)) {
        throw "Official baseline timeline content missing: $srcChild"
    }
    Invoke-RobocopyMirror -From $srcChild -To (Join-Path $Destination $dirName)
}
$JobsSource = Join-Path $EffectiveSourceDir "jobs"
$JobsDest = Join-Path $Destination "jobs"
if (Test-Path -LiteralPath $JobsSource) {
    Invoke-RobocopyMirror -From $JobsSource -To $JobsDest
} elseif (Test-Path -LiteralPath $JobsDest) {
    Remove-Item -LiteralPath $JobsDest -Recurse -Force
}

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
