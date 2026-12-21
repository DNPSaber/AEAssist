<#
.SYNOPSIS
    把 `WORLD` 探针日志汇总成"真机 vs 离线模拟"的对照表。

.DESCRIPTION
    输入是真机或模拟器產出的 `Log-*.log`（可以给多个文件/目录/通配符）。
    脚本只读日志，不跑游戏、不改任何东西。输出四张表：
      1. Actions   —— 每个动作在日志里出现过的复唱/读条/射程/充能/组号（去重后的取值）。
      2. Locks     —— 每段动画锁的峰值与时长，以及它有没有把 GCD 推后。
      3. GCDs      —— 每发 GCD 的间隔（仅 use 行 + gcd 字段能看得出，用于对照模拟器的空转）。
      4. Statuses  —— 观察到的状态 id / 最长剩余 / 层数 / 来源。
    另附 tick / flags / gauge / accept / blocked / miss 的计数摘要。

    给 `-Compare <另一个日志>` 时再出一节 Diff：按动作 id 对比两个环境里的 dur/cast/range/grp，
    并点名"真机有动画锁、模拟器没有"的动作——这两类差异正是模拟环境最需要补的地方。

.PARAMETER LogPath
    日志文件、目录或通配符。相对路径按当前目录解析。默认取 Output 下最新的 Log-*.log。

.PARAMETER Compare
    可选：另一份日志（通常是模拟器 --combat-run 的產物），用来逐字段比对。

.PARAMETER Top
    每张表最多显示多少行，默认 40。

.PARAMETER Json
    可选：把摘要另存为 JSON（默认写到第一份日志旁边的 `<firstLog>.probe.json`）。

.EXAMPLE
    pwsh tools/probe-report.ps1 -LogPath 'Output/Release/Log/Simulator/Log-20261018*.log'

.EXAMPLE
    pwsh tools/probe-report.ps1 -LogPath 'real.log' -Compare 'sim.log'
#>
[CmdletBinding()]
param(
    [string[]] $LogPath,
    [string] $Compare,
    [int] $Top = 40,
    [switch] $Json
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

function Resolve-ProbeFiles {
    param([string[]] $Paths)

    if (-not $Paths -or $Paths.Count -eq 0) {
        $latest = Get-ChildItem -Path (Join-Path $PSScriptRoot '..\Output') -Recurse -Filter 'Log-*.log' -File -ErrorAction SilentlyContinue |
            Sort-Object LastWriteTime -Descending | Select-Object -First 1
        if (-not $latest) { throw 'No Log-*.log found under Output/; pass -LogPath explicitly.' }
        return @($latest.FullName)
    }

    $files = foreach ($path in $Paths) {
        if (Test-Path -LiteralPath $path -PathType Container) {
            Get-ChildItem -LiteralPath $path -Filter 'Log-*.log' -File
        } elseif (Test-Path -LiteralPath $path) {
            Get-Item -LiteralPath $path
        } else {
            Get-ChildItem -Path $path -File
        }
    }

    $resolved = @($files | ForEach-Object { $_.FullName } | Select-Object -Unique)
    if ($resolved.Count -eq 0) { throw "No log file matched: $($Paths -join ', ')" }
    return $resolved
}

function Read-ProbeRows {
    param([string] $File)

    $lineNumber = 0
    foreach ($line in [System.IO.File]::ReadLines($File)) {
        $lineNumber++
        if ($line.IndexOf('| WORLD ', [System.StringComparison]::Ordinal) -lt 0) { continue }
        if ($line -notmatch '\| WORLD (?<kind>[A-Za-z]+) \| (?<rest>.*)$') { continue }

        $fields = @{}
        foreach ($part in $Matches['rest'] -split ' \| ') {
            $equals = $part.IndexOf('=')
            if ($equals -lt 0) { continue }
            $fields[$part.Substring(0, $equals)] = $part.Substring($equals + 1)
        }

        [pscustomobject]@{
            Kind = $Matches['kind']
            T    = if ($fields.ContainsKey('t')) { [long]$fields['t'] } else { 0 }
            File = $File
            Line = $lineNumber
            F    = $fields
        }
    }
}

function Get-Field {
    param($Row, [string] $Name, [string] $Default = '-')
    if ($Row.F.ContainsKey($Name)) { return [string]$Row.F[$Name] }
    return $Default
}

function Split-Values {
    param($Rows, [string] $Name)
    @($Rows | ForEach-Object { Get-Field $_ $Name } | Where-Object { $_ -ne '-' -and $_ -ne '' } | Sort-Object -Unique)
}

function Convert-Ratio {
    param([string] $Value)
    if ($Value -match '^(?<a>-?[0-9.]+)/(?<b>-?[0-9.]+)$') {
        return [pscustomobject]@{ Left = [double]$Matches['a']; Right = [double]$Matches['b'] }
    }
    return $null
}

$files = @(Resolve-ProbeFiles -Paths $LogPath)
$rows = @(foreach ($file in $files) { Read-ProbeRows -File $file })
if ($rows.Count -eq 0) { throw "No WORLD lines found in: $($files -join ', ')" }

$session = $rows | Where-Object Kind -eq 'start' | Select-Object -First 1
$stop = $rows | Where-Object Kind -eq 'stop' | Select-Object -Last 1
$uses = @($rows | Where-Object Kind -eq 'use')
$accepts = @($rows | Where-Object Kind -eq 'accept')
$misses = @($rows | Where-Object Kind -eq 'miss')
$blocked = @($rows | Where-Object Kind -eq 'blocked')
$locks = @($rows | Where-Object Kind -eq 'lock')
$ticks = @($rows | Where-Object Kind -eq 'tick')
$cds = @($rows | Where-Object Kind -eq 'cd')
$flags = @($rows | Where-Object Kind -eq 'flags')
$gauges = @($rows | Where-Object Kind -eq 'gauge')
$statuses = @($rows | Where-Object Kind -eq 'status')

Write-Host ''
Write-Host '=== WORLD probe report ===' -ForegroundColor Cyan
Write-Host ("files      : {0}" -f ($files -join '; '))
Write-Host ("lines      : {0} (tick {1}, use {2}, accept {3}, lock {4}, blocked {5}, miss {6})" -f $rows.Count, $ticks.Count, $uses.Count, $accepts.Count, $locks.Count, $blocked.Count, $misses.Count)
if ($session) {
    Write-Host ("session    : version={0} intervalMs={1} env={2}" -f (Get-Field $session 'version'), (Get-Field $session 'intervalMs'), (Get-Field $session 'env'))
    Write-Host ("baseDir    : {0}" -f (Get-Field $session 'baseDir'))
}
if ($stop) {
    Write-Host ("summary    : ticks={0} uses={1} accepts={2} misses={3} gapMaxMs={4}" -f (Get-Field $stop 'ticks'), (Get-Field $stop 'uses'), (Get-Field $stop 'accepts'), (Get-Field $stop 'misses'), (Get-Field $stop 'gapMaxMs'))
}

# ── tick：帧间隔与战斗事实 ──────────────────────────────────────────
if ($ticks.Count -gt 0) {
    $gaps = @($ticks | ForEach-Object { [double](Get-Field $_ 'gapMaxMs' '0') })
    $jobs = @($ticks | ForEach-Object { Get-Field $_ 'job' } | Sort-Object -Unique) -join ','
    $levels = @($ticks | ForEach-Object { Get-Field $_ 'lvl' } | Sort-Object -Unique) -join ','
    $inCombat = @($ticks | Where-Object { (Get-Field $_ 'inCombat') -eq '1' }).Count
    $gcdDurations = @($ticks | ForEach-Object {
        $ratio = Convert-Ratio (Get-Field $_ 'gcd')
        if ($null -ne $ratio) { $ratio.Right }
    } | Where-Object { $_ -gt 0 } | Sort-Object -Unique)
    Write-Host ''
    Write-Host '--- Tick ---' -ForegroundColor Green
    Write-Host ("ticks={0} inCombat={1} jobs={2} levels={3} frameGap max={4:F0}ms avg={5:F1}ms" -f `
        $ticks.Count, $inCombat, $jobs, $levels, ($gaps | Measure-Object -Maximum).Maximum, ($gaps | Measure-Object -Average).Average)
    Write-Host ("gcd durations observed: {0}" -f (($gcdDurations | ForEach-Object { '{0:F0}' -f $_ }) -join ', '))
}

# ── actions：每个动作的原始读数 ────────────────────────────────────
$actionRows = @(foreach ($group in ($uses | Group-Object { Get-Field $_ 'id' })) {
    $first = $group.Group[0]
    $groupRows = @($group.Group)
    [pscustomobject]@{
        id       = $group.Name
        key      = (@(Split-Values $groupRows 'key') -join ',')
        n        = $group.Count
        ok       = @($groupRows | Where-Object { (Get-Field $_ 'ok') -eq '1' }).Count
        fail     = (@(Split-Values $groupRows 'fail') -join ',')
        dur      = (@(Split-Values $groupRows 'dur') -join ',')
        cast     = (@(Split-Values $groupRows 'cast') -join ',')
        range    = (@(Split-Values $groupRows 'range') -join ',')
        grp      = (@(Split-Values $groupRows 'grp') -join ',')
        charges  = (@(Split-Values $groupRows 'chg') -join ',')
        checks   = (@(Split-Values $groupRows 'rangeCheck') -join ',')
        notReady = @($groupRows | Where-Object { (Get-Field $_ 'ready') -eq '0' }).Count
    }
})
if ($actionRows.Count -gt 0) {
    Write-Host ''
    Write-Host '--- Actions (from `use` lines) ---' -ForegroundColor Green
    $actionRows | Sort-Object { [int]$_.n } -Descending | Select-Object -First $Top | Format-Table -AutoSize
}

# ── locks：动画锁与 GCD 推后 ──────────────────────────────────────
$lockRows = @(foreach ($group in ($locks | Group-Object { Get-Field $_ 'id' })) {
    $groupRows = @($group.Group)
    $peaks = @($groupRows | ForEach-Object { [double](Get-Field $_ 'peak' '0') })
    $spans = @($groupRows | ForEach-Object { [double](Get-Field $_ 'spanMs' '0') })
    $pushed = 0
    foreach ($row in $groupRows) {
        $start = Convert-Ratio (Get-Field $row 'gcdStart')
        $end = Convert-Ratio (Get-Field $row 'gcdEnd')
        $span = [double](Get-Field $row 'spanMs' '0')
        if ($null -eq $start -or $null -eq $end) { continue }
        # 没有动画锁时 GCD 剩余应恰好减少 span；显著多减说明这一发把 GCD 推后了。
        if (($start.Left - $span) - $end.Left -gt 250) { $pushed++ }
    }

    [pscustomobject]@{
        id       = $group.Name
        key      = (@(Split-Values $groupRows 'key') -join ',')
        n        = $groupRows.Count
        peakMin  = ($peaks | Measure-Object -Minimum).Minimum
        peakMax  = ($peaks | Measure-Object -Maximum).Maximum
        spanAvg  = [math]::Round(($spans | Measure-Object -Average).Average, 0)
        pushes   = $pushed
    }
})
if ($lockRows.Count -gt 0) {
    Write-Host ''
    Write-Host '--- Animation locks (from `lock` lines) ---' -ForegroundColor Green
    $lockRows | Sort-Object n -Descending | Select-Object -First $Top | Format-Table -AutoSize
}

# ── GCD 间隔：相邻两发 GCD 的 use 时间差 ──────────────────────────
$gcdUses = @($uses | Where-Object { (Get-Field $_ 'lane') -eq 'Gcd' -and (Get-Field $_ 'ok') -eq '1' } | Sort-Object T)
if ($gcdUses.Count -gt 1) {
    $intervals = for ($index = 1; $index -lt $gcdUses.Count; $index++) {
        $gcdUses[$index].T - $gcdUses[$index - 1].T
    }
    $intervals = @($intervals)
    Write-Host ''
    Write-Host '--- GCD intervals (from successful Gcd `use` lines) ---' -ForegroundColor Green
    Write-Host ("count={0} min={1}ms avg={2:F0}ms max={3}ms" -f $intervals.Count, ($intervals | Measure-Object -Minimum).Minimum, ($intervals | Measure-Object -Average).Average, ($intervals | Measure-Object -Maximum).Maximum)
    Write-Host ("values: {0}" -f (($intervals | Group-Object | Sort-Object { [int]$_.Name } | ForEach-Object { '{0}ms x{1}' -f $_.Name, $_.Count }) -join ', '))
}

# ── statuses：观察到的状态时长 ────────────────────────────────────
$statusStats = @{}
foreach ($row in $statuses) {
    foreach ($owner in @('player', 'target')) {
        $value = Get-Field $row $owner '-'
        if ($value -eq '-' -or $value -eq 'none') { continue }
        foreach ($entry in $value -split ',') {
            if ($entry -eq '...' -or $entry -eq '') { continue }
            $parts = $entry -split ':'
            if ($parts.Count -lt 4) { continue }
            $id = $parts[0]
            $remaining = if ($parts[1] -match '^-?\d+$') { [long]$parts[1] } else { -1 }
            $stacks = $parts[2]
            $source = $parts[3]
            $key = "$owner/$id"
            if (-not $statusStats.ContainsKey($key)) {
                $statusStats[$key] = [pscustomobject]@{ owner = $owner; id = $id; sightings = 0; maxRemain = -1; stacks = @{}; sources = @{} }
            }
            $entryStat = $statusStats[$key]
            $entryStat.sightings++
            if ($remaining -gt $entryStat.maxRemain) { $entryStat.maxRemain = $remaining }
            $entryStat.stacks[$stacks] = $true
            $entryStat.sources[$source] = $true
        }
    }
}
if ($statusStats.Count -gt 0) {
    Write-Host ''
    Write-Host '--- Statuses observed (max remaining per id) ---' -ForegroundColor Green
    $statusStats.Values |
        Select-Object owner, id, sightings, maxRemain,
            @{ n = 'stacks'; e = { ($_.stacks.Keys | Sort-Object) -join ',' } },
            @{ n = 'src'; e = { ($_.sources.Keys | Sort-Object) -join ',' } } |
        Sort-Object owner, { [int]$_.id } | Select-Object -First $Top | Format-Table -AutoSize
}

# ── blocked / accepts / flags / gauge ────────────────────────────
if ($blocked.Count -gt 0) {
    Write-Host ''
    Write-Host '--- Blocked submissions ---' -ForegroundColor Green
    $blocked | Group-Object { Get-Field $_ 'code' } |
        Select-Object Name, Count, @{ n = 'actions'; e = { (@($_.Group | ForEach-Object { Get-Field $_ 'key' } | Sort-Object -Unique)) -join ',' } } |
        Format-Table -AutoSize
}
if ($accepts.Count -gt 0) {
    $lags = @($accepts | ForEach-Object { Get-Field $_ 'lagMs' } | Where-Object { $_ -ne '-' } | ForEach-Object { [double]$_ })
    $matched = @($accepts | Where-Object { (Get-Field $_ 'pending') -eq '1' }).Count
    Write-Host ''
    Write-Host '--- Accepts ---' -ForegroundColor Green
    if ($lags.Count -gt 0) {
        $lagStats = $lags | Measure-Object -Minimum -Average -Maximum
        Write-Host ("n={0} matchedToOurSubmit={1} lag min={2}ms avg={3:F0}ms max={4}ms" -f `
            $accepts.Count, $matched, $lagStats.Minimum, $lagStats.Average, $lagStats.Maximum)
    } else {
        Write-Host ("n={0} matchedToOurSubmit={1} lag n/a" -f $accepts.Count, $matched)
    }
}
if ($flags.Count -gt 0) {
    Write-Host ''
    Write-Host '--- Encounter flags timeline ---' -ForegroundColor Green
    $flags | Select-Object -First 20 | ForEach-Object {
        "t={0,-8} territory={1} duty={2} inCombat={3} boss={4} occupied={5} countdown={6}" -f `
            (Get-Field $_ 't'), (Get-Field $_ 'territory'), (Get-Field $_ 'duty'), (Get-Field $_ 'inCombat'),
            (Get-Field $_ 'boss'), (Get-Field $_ 'occupied'), (Get-Field $_ 'countdown')
    }
    if ($flags.Count -gt 20) { Write-Host ("... {0} more" -f ($flags.Count - 20)) }
}
if ($gauges.Count -gt 0) {
    Write-Host ''
    Write-Host '--- Gauge changes ---' -ForegroundColor Green
    Write-Host ("n={0}" -f $gauges.Count)
    $gauges | Select-Object -First 10 | ForEach-Object { "t={0,-8} {1}" -f (Get-Field $_ 't'), (Get-Field $_ 'gauge') }
    if ($gauges.Count -gt 10) { Write-Host ("... {0} more" -f ($gauges.Count - 10)) }
}

# ── Diff：真机 vs 模拟器 ─────────────────────────────────────────
if ($Compare) {
    $compareFiles = Resolve-ProbeFiles -Paths @($Compare)
    $otherRows = @(foreach ($file in $compareFiles) { Read-ProbeRows -File $file })
    $otherUses = @($otherRows | Where-Object Kind -eq 'use')
    $otherLocks = @($otherRows | Where-Object Kind -eq 'lock')

    $otherById = @{}
    foreach ($group in ($otherUses | Group-Object { Get-Field $_ 'id' })) {
        $otherById[$group.Name] = $group.Group
    }

    Write-Host ''
    Write-Host "=== Diff vs $($compareFiles -join '; ') ===" -ForegroundColor Cyan
    $diffRows = @(foreach ($group in ($uses | Group-Object { Get-Field $_ 'id' })) {
        $id = $group.Name
        $mine = @($group.Group)
        if (-not $otherById.ContainsKey($id)) {
            [pscustomobject]@{ id = $id; key = (@(Split-Values $mine 'key') -join ','); field = 'missing'; real = '-'; sim = 'not used' }
            continue
        }

        $theirs = @($otherById[$id])
        foreach ($field in @('dur', 'cast', 'range', 'grp', 'chg')) {
            $realValues = Split-Values $mine $field
            $simValues = Split-Values $theirs $field
            if (($realValues -join ',') -ne ($simValues -join ',')) {
                [pscustomobject]@{
                    id    = $id
                    key   = (@(Split-Values $mine 'key') -join ',')
                    field = $field
                    real  = ($realValues -join ',')
                    sim   = ($simValues -join ',')
                }
            }
        }
    })

    if ($diffRows) {
        Write-Host '--- Field differences (actions present on both sides) ---' -ForegroundColor Green
        $diffRows | Select-Object -First ($Top * 2) | Format-Table -AutoSize
    } else {
        Write-Host 'No field differences on shared actions.' -ForegroundColor Green
    }

    $realLockIds = @($locks | ForEach-Object { Get-Field $_ 'id' } | Sort-Object -Unique)
    $simLockIds = @($otherLocks | ForEach-Object { Get-Field $_ 'id' } | Sort-Object -Unique)
    $missingLocks = @($realLockIds | Where-Object { $simLockIds -notcontains $_ })
    if ($missingLocks.Count -gt 0) {
        Write-Host ''
        Write-Host '--- Animation lock present in real log but missing in simulator ---' -ForegroundColor Yellow
        Write-Host ($missingLocks -join ', ')
        Write-Host '（这是模拟环境最直接的一处保真度缺口：动画锁默认 0。）' -ForegroundColor Yellow
    }
}

if ($Json) {
    $out = [System.IO.Path]::Combine(
        [System.IO.Path]::GetDirectoryName($files[0]),
        [System.IO.Path]::GetFileNameWithoutExtension($files[0]) + '.probe.json')
    $payload = [pscustomobject]@{
        files   = $files
        counts  = [pscustomobject]@{ tick = $ticks.Count; use = $uses.Count; accept = $accepts.Count; lock = $locks.Count; blocked = $blocked.Count; miss = $misses.Count }
        actions = @($actionRows)
        locks   = @($lockRows)
        status  = @($statusStats.Values)
    }
    $payload | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $out -Encoding utf8
    Write-Host ''
    Write-Host "JSON written: $out" -ForegroundColor Cyan
}

