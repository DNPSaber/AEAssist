[CmdletBinding()]
param(
    [ValidateSet("Release")]
    [string]$Configuration = "Release",
    # 兼容旧调用：源目录语义为官方内容包目录（默认 data/packs/_official）。
    [string]$SourceDir = "",
    # 目标位置兼容两种调用：
    #   - 旧调用传 `<Output>/<Config>/Timelines`：Packs 仍落在其兄弟目录 `<Output>/<Config>/Packs`；
    #   - 新调用传 `<Output>/<Config>`（或任意输出根）：Packs 落在 `<DestinationRoot>/Packs`。
    [string]$DestinationRoot = "",
    # 强制在 staging 目标目录执行 DutyDataGen index --if-stale（源目录缺少 pack.json 时亦会自动启用）。
    [switch]$GenerateIndex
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

$EffectiveConfigurationRoot = if ([string]::IsNullOrWhiteSpace($DestinationRoot)) {
    Join-Path $RepoRoot "Output\$Configuration"
} else {
    [System.IO.Path]::GetFullPath($DestinationRoot)
}
# 兼容旧调用：`-DestinationRoot <Config>/Timelines` 时取父目录为配置输出根。
if ((Split-Path -Leaf $EffectiveConfigurationRoot).TrimEnd('\', '/') -ieq "Timelines") {
    $EffectiveConfigurationRoot = Split-Path -Parent $EffectiveConfigurationRoot
}

function Get-PackLinkTarget([System.IO.FileSystemInfo]$Item) {
    $attributes = $Item.Attributes
    if ([int]$attributes -eq -1 -or -not ($attributes -band [System.IO.FileAttributes]::ReparsePoint)) {
        return
    }
    if ($Item.PSObject.Methods['ResolveLinkTarget']) {
        $target = $Item.ResolveLinkTarget($true)
        if ($null -ne $target) { return $target.FullName }
        return
    }

    # Windows PowerShell returns an empty collection for cloud placeholders and null on lookup failure.
    $targets = $Item.Target
    if ($null -eq $targets) { throw "Cannot inspect content-pack path: $($Item.FullName)" }
    if (@($targets).Count -gt 0) { return [string]@($targets)[0] }
}

function Resolve-PackDirectory([System.IO.DirectoryInfo]$Directory, [int]$LinkDepth = 0) {
    if ($null -eq $Directory.Parent) { return $Directory.FullName }

    # Resolve parents first, including when the final output directory does not exist yet.
    $parent = Resolve-PackDirectory $Directory.Parent $LinkDepth
    $current = [System.IO.DirectoryInfo]::new([System.IO.Path]::Combine($parent, $Directory.Name))
    $target = Get-PackLinkTarget $current
    if (-not $target) { return $current.FullName }
    if ($LinkDepth -ge 32) { throw "Too many directory links: $($current.FullName)" }
    return Resolve-PackDirectory ([System.IO.Path]::Combine($parent, $target)) ($LinkDepth + 1)
}

$EffectiveSourceDir = Resolve-PackDirectory $EffectiveSourceDir
$EffectiveConfigurationRoot = Resolve-PackDirectory $EffectiveConfigurationRoot
$PacksRoot = Join-Path $EffectiveConfigurationRoot "Packs"
$PackDestination = Join-Path $PacksRoot "_official"
$LegacyDuties = Join-Path $EffectiveConfigurationRoot "Duties"
$LegacyTimelines = Join-Path $EffectiveConfigurationRoot "Timelines"
$LegacyBaseline = Join-Path $LegacyTimelines "_baseline"

# Only the official pack and the two legacy build directories are owned by staging.
$Separator = [System.IO.Path]::DirectorySeparatorChar
$SourcePrefix = $EffectiveSourceDir.TrimEnd($Separator) + $Separator
foreach ($root in @($PackDestination, $LegacyDuties, $LegacyBaseline)) {
    $prefix = $root + $Separator
    if ($prefix.StartsWith($SourcePrefix, [StringComparison]::OrdinalIgnoreCase) -or
        $SourcePrefix.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) {
        throw "Content-pack source and staging paths overlap: $EffectiveSourceDir and $root"
    }
}

if (-not (Test-Path -LiteralPath (Join-Path $EffectiveSourceDir "duties") -PathType Container)) {
    throw "Official content-pack duties/ directory not found: $EffectiveSourceDir\duties."
}
if (-not (Test-Path -LiteralPath (Join-Path $EffectiveSourceDir "global") -PathType Container)) {
    throw "Official content-pack global/ directory not found: $EffectiveSourceDir\global."
}
$SourceHasPackJson = Test-Path -LiteralPath (Join-Path $EffectiveSourceDir "pack.json") -PathType Leaf
$ShouldGenerateIndex = $GenerateIndex.IsPresent -or (-not $SourceHasPackJson)
foreach ($root in @($PacksRoot, $PackDestination, $LegacyDuties, $LegacyTimelines, $LegacyBaseline)) {
    if (Get-PackLinkTarget ([System.IO.DirectoryInfo]::new($root))) {
        throw "Content-pack staging cannot use a linked output directory: $root"
    }
}

function Get-PackTreeEntries {
    param([System.IO.DirectoryInfo]$Directory, [switch]$FilterSource)
    foreach ($entry in $Directory.EnumerateFileSystemInfos()) {
        $isDirectory = $entry -is [System.IO.DirectoryInfo]
        if ($FilterSource -and (($isDirectory -and $entry.Name -eq ".cache") -or
            (-not $isDirectory -and $entry.Name -like "*.tmp-*"))) {
            continue
        }
        if (($entry.Attributes -band [System.IO.FileAttributes]::ReparsePoint) -and (Get-PackLinkTarget $entry)) {
            throw "Content-pack staging cannot follow a link: $($entry.FullName)"
        }
        $entry
        if ($isDirectory) {
            Get-PackTreeEntries -Directory $entry -FilterSource:$FilterSource
        }
    }
}

function Invoke-PortablePackMirror {
    param([switch]$PreserveGeneratedIndex)
    # Copy beside the current pack so copy failures leave it intact and stale files cannot survive.
    $next = "$PackDestination.stage-$([guid]::NewGuid().ToString('N'))"
    $previous = "$next.old"
    try {
        [void][System.IO.Directory]::CreateDirectory($next)
        foreach ($entry in (Get-PackTreeEntries -Directory $EffectiveSourceDir -FilterSource)) {
            $rel = $entry.FullName.Substring($SourcePrefix.Length)
            if ($PreserveGeneratedIndex -and (
                $rel -ieq "pack.json" -or
                $rel -ieq "index" -or
                $rel.StartsWith("index" + $Separator, [StringComparison]::OrdinalIgnoreCase))) {
                continue
            }
            $target = [System.IO.Path]::Combine($next, $rel)
            if ($entry -is [System.IO.DirectoryInfo]) {
                [void][System.IO.Directory]::CreateDirectory($target)
            } else {
                [System.IO.File]::Copy($entry.FullName, $target)
            }
        }
        # When source lacks pack.json, preserve the previously generated index so --if-stale keeps mtimes.
        if ($PreserveGeneratedIndex -and [System.IO.Directory]::Exists($PackDestination)) {
            $existingPackJson = Join-Path $PackDestination "pack.json"
            if (Test-Path -LiteralPath $existingPackJson -PathType Leaf) {
                [System.IO.File]::Copy($existingPackJson, (Join-Path $next "pack.json"), $true)
            }
            $existingIndexDir = Join-Path $PackDestination "index"
            if (Test-Path -LiteralPath $existingIndexDir -PathType Container) {
                $existingIndexInfo = [System.IO.DirectoryInfo]::new($existingIndexDir)
                $nextIndexDir = Join-Path $next "index"
                [void][System.IO.Directory]::CreateDirectory($nextIndexDir)
                $indexPrefix = $existingIndexInfo.FullName.TrimEnd($Separator) + $Separator
                foreach ($entry in (Get-PackTreeEntries -Directory $existingIndexInfo)) {
                    $target = [System.IO.Path]::Combine($nextIndexDir, $entry.FullName.Substring($indexPrefix.Length))
                    if ($entry -is [System.IO.DirectoryInfo]) {
                        [void][System.IO.Directory]::CreateDirectory($target)
                    } else {
                        [System.IO.File]::Copy($entry.FullName, $target, $true)
                    }
                }
            }
        }
        if ([System.IO.Directory]::Exists($PackDestination)) {
            $null = Get-PackTreeEntries -Directory $PackDestination
            [System.IO.Directory]::Move($PackDestination, $previous)
        }
        try {
            [System.IO.Directory]::Move($next, $PackDestination)
        } catch {
            if ([System.IO.Directory]::Exists($previous)) {
                [System.IO.Directory]::Move($previous, $PackDestination)
            }
            throw
        }
        if ([System.IO.Directory]::Exists($previous)) {
            Remove-Item -LiteralPath $previous -Recurse -Force
        }
    } finally {
        if ([System.IO.Directory]::Exists($next)) {
            Remove-Item -LiteralPath $next -Recurse -Force
        }
    }
}

$Robocopy = Get-Command robocopy -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
if ($Robocopy) {
    [void][System.IO.Directory]::CreateDirectory($PackDestination)
    if ($SourceHasPackJson) {
        & $Robocopy.Source $EffectiveSourceDir $PackDestination /MIR /XJ /XD ".cache" /XF "*.tmp-*" /NFL /NDL /NJH /NJS /NC /NS /NP | Out-Null
    } else {
        $SrcIndexRoot = Join-Path $EffectiveSourceDir "index"
        $DstIndexRoot = Join-Path $PackDestination "index"
        $SrcPackRootFile = Join-Path $EffectiveSourceDir "pack.json"
        $DstPackRootFile = Join-Path $PackDestination "pack.json"
        & $Robocopy.Source $EffectiveSourceDir $PackDestination /MIR /XJ /XD ".cache" $SrcIndexRoot $DstIndexRoot /XF "*.tmp-*" $SrcPackRootFile $DstPackRootFile /NFL /NDL /NJH /NJS /NC /NS /NP | Out-Null
    }
    if ($LASTEXITCODE -ge 8) {
        throw "robocopy failed ($LASTEXITCODE): $EffectiveSourceDir -> $PackDestination"
    }
} else {
    Invoke-PortablePackMirror -PreserveGeneratedIndex:(-not $SourceHasPackJson)
}

if ($ShouldGenerateIndex) {
    $DutyGenDll = Join-Path $RepoRoot "Output\Tools\DutyDataGen\AEAssist4.DutyDataGen.dll"
    if (-not (Test-Path -LiteralPath $DutyGenDll -PathType Leaf)) {
        $DutyGenProj = Join-Path $RepoRoot "tools\AEAssist4.DutyDataGen\AEAssist4.DutyDataGen.csproj"
        & dotnet build $DutyGenProj -c $Configuration -p:Platform=x64 -nologo -v:q
        if ($LASTEXITCODE -ne 0) {
            throw "DutyDataGen build failed ($LASTEXITCODE): $DutyGenProj"
        }
    }
    & dotnet $DutyGenDll index --pack $PackDestination --if-stale
    if ($LASTEXITCODE -ne 0) {
        throw "DutyDataGen index --if-stale failed ($LASTEXITCODE) for $PackDestination"
    }
}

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
foreach ($root in @($LegacyDuties, $LegacyBaseline)) {
    if ([System.IO.Directory]::Exists($root)) {
        $null = Get-PackTreeEntries -Directory $root
        Remove-Item -LiteralPath $root -Recurse -Force
    }
}
if ((Test-Path -LiteralPath $LegacyTimelines) -and -not (Get-ChildItem -LiteralPath $LegacyTimelines -Force -ErrorAction SilentlyContinue | Select-Object -First 1)) {
    Remove-Item -LiteralPath $LegacyTimelines -Force
}

Write-Host ("OK   staged official Packs -> {0} ({1} entries, {2} dutyIndexes, {3} buckets, {4} jobShards, encounterAxis={5}, jobAxis={6})" -f $PacksRoot, $PackEntryCount, $DutyIndexCount, $BucketCount, $JobShardCount, $EncounterAxisCount, $JobAxisCount)
