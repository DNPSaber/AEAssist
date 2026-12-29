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

# Pack v2 官方运行时资产布局：`data/packs/_official/{pack.json,index,global,duties}`。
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
if ([string]$PackDoc.schema -ne "aeassist4-content-pack-v2" -or [int]$PackDoc.schemaVersion -ne 2) {
    throw "Staged content-pack index has unsupported schema '$($PackDoc.schema)' v$($PackDoc.schemaVersion) ($PackIndexPath)"
}

function Read-StagedIndexJson {
    param(
        [Parameter(Mandatory)][string]$RelativePath,
        [Parameter(Mandatory)][string]$RequiredPrefix,
        [Parameter(Mandatory)][string]$KindLabel
    )
    if ([string]::IsNullOrWhiteSpace($RelativePath) -or -not $RelativePath.StartsWith($RequiredPrefix, [System.StringComparison]::Ordinal) -or $RelativePath.Contains('\') -or $RelativePath -match '(^|/)\.\.(/|$)') {
        throw "Staged content-pack $KindLabel path is invalid: '$RelativePath' ($PackIndexPath)"
    }
    $fullPath = Join-Path $PackDestination ($RelativePath -replace '/', [System.IO.Path]::DirectorySeparatorChar)
    if (-not (Test-Path -LiteralPath $fullPath -PathType Leaf)) {
        throw "Staged content-pack $KindLabel is missing: $fullPath"
    }
    try {
        return Get-Content -LiteralPath $fullPath -Raw -Encoding UTF8 | ConvertFrom-Json
    } catch {
        throw "Staged content-pack $KindLabel is not valid JSON: $fullPath"
    }
}

$AllPackEntries = New-Object System.Collections.Generic.List[object]
foreach ($entry in @($PackDoc.static)) {
    [void]$AllPackEntries.Add($entry)
}

$DutyIndexCount = 0
$JobShardCount = 0
foreach ($dutyDesc in @($PackDoc.dutyIndexes)) {
    $dutyRel = [string]$dutyDesc.path
    $dutyDoc = Read-StagedIndexJson -RelativePath $dutyRel -RequiredPrefix "index/duties/" -KindLabel "duty index"
    if ([string]$dutyDoc.schema -ne "aeassist4-content-pack-duty-v2" -or [int]$dutyDoc.schemaVersion -ne 2) {
        throw "Staged content-pack duty index has unsupported schema '$($dutyDoc.schema)' in '$dutyRel'"
    }
    $dutyEntries = @($dutyDoc.entries)
    if ($dutyEntries.Count -ne [int]$dutyDesc.entryCount) {
        throw "Staged content-pack duty index entryCount mismatch for '$dutyRel': declared=$([int]$dutyDesc.entryCount) actual=$($dutyEntries.Count)"
    }
    foreach ($entry in $dutyEntries) {
        [void]$AllPackEntries.Add($entry)
    }
    $dutyJobShards = @($dutyDoc.jobShards)
    if ($dutyJobShards.Count -ne [int]$dutyDesc.jobShardCount) {
        throw "Staged content-pack duty index jobShardCount mismatch for '$dutyRel': declared=$([int]$dutyDesc.jobShardCount) actual=$($dutyJobShards.Count)"
    }
    foreach ($jobShardDesc in $dutyJobShards) {
        $shardRel = [string]$jobShardDesc.path
        $shardDoc = Read-StagedIndexJson -RelativePath $shardRel -RequiredPrefix "index/timeline/" -KindLabel "job shard"
        if ([string]$shardDoc.schema -ne "aeassist4-content-pack-job-shard-v2" -or [int]$shardDoc.schemaVersion -ne 2) {
            throw "Staged content-pack job shard has unsupported schema '$($shardDoc.schema)' in '$shardRel'"
        }
        $shardEntries = @($shardDoc.entries)
        if ($shardEntries.Count -ne [int]$jobShardDesc.entryCount) {
            throw "Staged content-pack job shard entryCount mismatch for '$shardRel': declared=$([int]$jobShardDesc.entryCount) actual=$($shardEntries.Count)"
        }
        foreach ($entry in $shardEntries) {
            [void]$AllPackEntries.Add($entry)
        }
        $JobShardCount++
    }
    $DutyIndexCount++
}

$BucketCount = 0
foreach ($bucketDesc in @($PackDoc.dutyBuckets)) {
    $bucketRel = [string]$bucketDesc.path
    $bucketDoc = Read-StagedIndexJson -RelativePath $bucketRel -RequiredPrefix "index/duties/bucket-" -KindLabel "duty bucket"
    if ([string]$bucketDoc.schema -ne "aeassist4-content-pack-bucket-v2" -or [int]$bucketDoc.schemaVersion -ne 2) {
        throw "Staged content-pack duty bucket has unsupported schema '$($bucketDoc.schema)' in '$bucketRel'"
    }
    $bucketEntries = @($bucketDoc.entries)
    if ($bucketEntries.Count -ne [int]$bucketDesc.entryCount) {
        throw "Staged content-pack duty bucket entryCount mismatch for '$bucketRel': declared=$([int]$bucketDesc.entryCount) actual=$($bucketEntries.Count)"
    }
    foreach ($entry in $bucketEntries) {
        [void]$AllPackEntries.Add($entry)
    }
    $BucketCount++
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
foreach ($packRoot in @("duties", "global", "index")) {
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

Write-Host ("OK   staged official Packs -> {0} ({1} entries, {2} dutyIndexes, {3} buckets, {4} jobShards, encounterAxis={5}, jobAxis={6})" -f $PacksRoot, $PackEntryCount, $DutyIndexCount, $BucketCount, $JobShardCount, $EncounterAxisCount, $JobAxisCount)
