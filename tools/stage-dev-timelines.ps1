[CmdletBinding()]
param(
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Release",
    # 兼容旧调用：源目录语义为官方内容包目录（默认 data/packs/_official）。
    [string]$SourceDir = "",
    # 目标位置兼容两种调用：
    #   - 旧调用传 `<Output>/<Config>/Timelines`：Packs 仍落在其兄弟目录 `<Output>/<Config>/Packs`；
    #   - 新调用传 `<Output>/<Config>`（或任意输出根）：Packs 落在 `<DestinationRoot>/Packs`。
    [string]$DestinationRoot = ""
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

# 全量迁移后官方运行时资产只在内容包布局中：`data/packs/_official/{pack.json,duties,timeline}`。
# 本脚本把包目录镜像到开发输出 `<Output>/<Config>/Packs/_official`，供从 `Output/<Config>/`
# 启动的宿主与模拟器读取；不再 staging 旧布局的独立时间轴/副本目录。

$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$EffectiveSourceDir = if ([string]::IsNullOrWhiteSpace($SourceDir)) {
    Join-Path $RepoRoot "data\packs\_official"
} else {
    [System.IO.Path]::GetFullPath($SourceDir)
}

if (-not (Test-Path -LiteralPath (Join-Path $EffectiveSourceDir "pack.json"))) {
    throw "Official content-pack index not found: $EffectiveSourceDir\pack.json. Run DutyDataGen index --pack data/packs/_official first."
}

$EffectiveConfigurationRoot = if ([string]::IsNullOrWhiteSpace($DestinationRoot)) {
    Join-Path $RepoRoot "Output\$Configuration"
} else {
    [System.IO.Path]::GetFullPath($DestinationRoot)
}
# 兼容旧调用：`-DestinationRoot <Config>/Timelines` 时取父目录为配置输出根。
if ((Split-Path -Leaf $EffectiveConfigurationRoot).TrimEnd('\', '/') -ieq "Timelines") {
    $EffectiveConfigurationRoot = Split-Path -Parent $EffectiveConfigurationRoot
}
$PacksRoot = Join-Path $EffectiveConfigurationRoot "Packs"
$PackDestination = Join-Path $PacksRoot "_official"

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

Invoke-RobocopyMirror -From $EffectiveSourceDir -To $PackDestination

$PackIndexPath = Join-Path $PackDestination "pack.json"
if (-not (Test-Path -LiteralPath $PackIndexPath)) {
    throw "Staged content-pack index is missing: $PackIndexPath"
}
$PackDoc = $null
try {
    $PackDoc = Get-Content -LiteralPath $PackIndexPath -Raw -Encoding UTF8 | ConvertFrom-Json
} catch {
    throw "Staged content-pack index is not valid JSON: $PackIndexPath"
}
$AllPackEntries = New-Object System.Collections.Generic.List[object]
foreach ($entry in @($PackDoc.entries)) {
    [void]$AllPackEntries.Add($entry)
}
$ShardCount = 0
if ($PackDoc.PSObject.Properties["shards"]) {
    foreach ($shard in @($PackDoc.shards)) {
        $shardRel = [string]$shard.path
        if ([string]::IsNullOrWhiteSpace($shardRel) -or -not $shardRel.StartsWith("shards/", [System.StringComparison]::Ordinal) -or $shardRel.Contains('\') -or $shardRel -match '(^|/)\.\.(/|$)') {
            throw "Staged content-pack shard path is invalid: '$shardRel' ($PackIndexPath)"
        }
        $shardPath = Join-Path $PackDestination ($shardRel -replace '/', [System.IO.Path]::DirectorySeparatorChar)
        if (-not (Test-Path -LiteralPath $shardPath -PathType Leaf)) {
            throw "Staged content-pack shard is missing: $shardPath"
        }
        $shardDoc = $null
        try {
            $shardDoc = Get-Content -LiteralPath $shardPath -Raw -Encoding UTF8 | ConvertFrom-Json
        } catch {
            throw "Staged content-pack shard is not valid JSON: $shardPath"
        }
        $shardEntries = @($shardDoc.entries)
        if ($shardEntries.Count -ne [int]$shard.entryCount) {
            throw "Staged content-pack shard entryCount mismatch for '$shardRel': declared=$([int]$shard.entryCount) actual=$($shardEntries.Count)"
        }
        foreach ($entry in $shardEntries) {
            [void]$AllPackEntries.Add($entry)
        }
        $ShardCount++
    }
}
$PackEntryCount = $AllPackEntries.Count
if ($PackEntryCount -lt 1) {
    throw "Staged content-pack index has no entries: $PackIndexPath"
}
$EncounterAxisCount = @($AllPackEntries | Where-Object { [string]$_.role -eq "encounterAxis" }).Count
$JobAxisCount = @($AllPackEntries | Where-Object { [string]$_.role -eq "jobAxis" }).Count
if ($EncounterAxisCount -lt 1 -or $JobAxisCount -lt 1) {
    throw "Staged content-pack index is incomplete: encounterAxis=$EncounterAxisCount jobAxis=$JobAxisCount ($PackIndexPath)"
}
foreach ($packRoot in @("duties", "timeline")) {
    $packRootPath = Join-Path $PackDestination $packRoot
    if (-not (Test-Path -LiteralPath $packRootPath -PathType Container)) {
        throw "Staged content-pack root missing: $packRootPath"
    }
}

# 清理旧布局在开发输出中留下的 build-owned 目录，确保运行时只从 Packs/_official 读取。
$LegacyDuties = Join-Path $EffectiveConfigurationRoot "Duties"
if (Test-Path -LiteralPath $LegacyDuties) {
    Remove-Item -LiteralPath $LegacyDuties -Recurse -Force
}
$LegacyBaseline = Join-Path (Join-Path $EffectiveConfigurationRoot "Timelines") "_baseline"
if (Test-Path -LiteralPath $LegacyBaseline) {
    Remove-Item -LiteralPath $LegacyBaseline -Recurse -Force
}
$LegacyTimelines = Join-Path $EffectiveConfigurationRoot "Timelines"
if ((Test-Path -LiteralPath $LegacyTimelines) -and -not (Get-ChildItem -LiteralPath $LegacyTimelines -Force -ErrorAction SilentlyContinue | Select-Object -First 1)) {
    Remove-Item -LiteralPath $LegacyTimelines -Force
}

Write-Host ("OK   staged official Packs -> {0} ({1} entries, {2} shards, encounterAxis={3}, jobAxis={4})" -f $PacksRoot, $PackEntryCount, $ShardCount, $EncounterAxisCount, $JobAxisCount)
