<#
.SYNOPSIS
  xunit v3 in-process runner 的分片包装：把测试类按时长贪心装箱，起 N 个进程并行跑，汇总结果。

.DESCRIPTION
  ACR 套件在大规模用例下于单进程串行耗时过长，根因是本工程唯一允许改进程静态的独占集合
  （`CoreLoggerSinkCollection`，`DisableParallelization = true`）— 全部职业端到端用例都挂在里面。
  进程隔离天然切断静态共享，所以按类/方法切片起多个进程即可并行加速（本机 20 核实测 8 片 202s，
  16 片 223s；进程内加线程没有收益，见 -MaxThreads 注释）。

  · 分片表来自 `artifacts/test-runs/<assembly>.timings.json`（上次运行 -xml 报告里每个用例的耗时）；
    没有缓存时按 0.5s/用例估。运行后自动回写，分片越跑越准。
  · 单类远高于理想负载时按方法切到**专属分片**（机工 214 例/257s 这类尾部靠这个压平）。xunit 的
    `-class` 与 `-method` 混用取交集，所以每个分片只能用其中一种过滤器。
  · 估时总和低于 -MinShardSeconds 时退回单进程（宿主套件 6 秒，分片反而多花启动时间）。
  · 并发负载下偶发的时序型失败（collectible ALC/GC 压力）在汇总后会用空闲进程隔离重试失败方法，
    只把「隔离重试仍失败」算作失败。

.EXAMPLE
  powershell -NoProfile -File .agents/scripts/run-tests.ps1 -Dll acr/test/AEAssist4.CombatRoutine.AcrTests/bin/x64/Debug/AEAssist4.CombatRoutine.AcrTests.dll
  powershell -NoProfile -File .agents/scripts/run-tests.ps1 -Dll <dll> -TraitNot 'suite=slow'   # 跳慢档（benchmark / Timeline L4）
  powershell -NoProfile -File .agents/scripts/run-tests.ps1 -Dll <dll> -Class '*Machinist*'    # 定向，不分片
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Dll,
    # 0 = 自动（按 CPU 数，上限 8；实测 8 片 202s 且稳定，16 片墙钟不更快还更容易触发并发 flaky）。
    [int]$Shards = 0,
    [string[]]$Class = @(),
    [string]$Method = '',
    [string[]]$Trait = @(),
    [string[]]$TraitNot = @(),
    [string]$LogDir = 'artifacts/test-runs',
    [string]$TimingsPath = '',
    [switch]$NoShard,
    # 单进程估时低于该秒数就不分片。
    [int]$MinShardSeconds = 20,
    # 只跑不写回分片耗时缓存（门禁里跑 Release 产物时用，避免污染 Debug 的缓存口径）。
    [switch]$NoTimingUpdate,
    [int]$MaxFailures = 20,
    # 每分片 xunit 的最大并行线程数，0 = 用 runner 默认（不传 -maxThreads）。
    # 实测本机 20 核：8 片默认 202s、每片 6 线程 259s、每片 3 线程 291s —— 收窄线程只会拖慢墙钟，
    # 因为套件绝大多数用例挂在 `DisableParallelization` 的独占集合里，进程内本就没有并行度可压。
    # 所以并行度全部靠分片进程数；偶发并发 flaky 交给隔离重试。
    [int]$MaxThreads = 0
)

$ErrorActionPreference = 'Stop'
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
Set-Location $repoRoot
$Dll = (Resolve-Path $Dll).Path
$asm = [IO.Path]::GetFileNameWithoutExtension($Dll)
New-Item -ItemType Directory -Force -Path $LogDir | Out-Null
if (-not $TimingsPath) { $TimingsPath = Join-Path $LogDir "$asm.timings.json" }
$stamp = Get-Date -Format 'HHmmss'
$runDir = Join-Path $LogDir "$asm-$stamp"
New-Item -ItemType Directory -Force -Path $runDir | Out-Null

$script:maxFailures = $MaxFailures

function Show-Failures([string[]]$lines, [string[]]$extraLogs) {
    $fails = @($lines | Where-Object { $_ -match '\[FAIL\]' } | ForEach-Object { $_.Trim() } | Sort-Object -Unique)
    $fails | Select-Object -First $script:maxFailures | ForEach-Object { Write-Host "  $_" }
    if ($fails.Count -gt $script:maxFailures) { Write-Host "  ... $($fails.Count - $script:maxFailures) more" }
    if (-not $fails.Count) {
        $lines | Where-Object { $_ -match 'error CS|Unhandled|Exception' } | Select-Object -Last 10 | ForEach-Object { Write-Host "  $_" }
    }
    foreach ($l in $extraLogs) {
        if (-not (Test-Path $l)) { continue }
        $tail = @(Get-Content -LiteralPath $l -Tail 40 | Where-Object { $_ -match '\[FAIL\]|Exception|error|Assert' } | Select-Object -First 10)
        if ($tail) { Write-Host "  -- $(Split-Path -Leaf $l) --"; $tail | ForEach-Object { Write-Host "  $_" } }
    }
}

# ── 一次 runner 调用（同步、流式显示、返回全部输出行） ────────────────────
function Invoke-Runner([string[]]$argv) {
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = 'dotnet'
    $psi.Arguments = (@($Dll) + $argv | ForEach-Object { if ($_ -match '\s') { '"' + $_ + '"' } else { $_ } }) -join ' '
    $psi.WorkingDirectory = $repoRoot
    $psi.UseShellExecute = $false
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $p = [System.Diagnostics.Process]::Start($psi)
    $out = $p.StandardOutput.ReadToEnd()
    $err = $p.StandardError.ReadToEnd()
    $p.WaitForExit()
    $lines = @()
    if ($out) { $lines += $out -split "`r?`n" }
    if ($err) { $lines += $err -split "`r?`n" }
    $lines = @($lines | Where-Object { $_ -ne '' })
    foreach ($l in $lines) {
        if ($l -match '^(test |  )') { Write-Host $l }
    }
    return [pscustomobject]@{ Lines = $lines; ExitCode = $p.ExitCode }
}

# ── 定向模式：-Class / -Method 直接用 runner 的过滤器，不分片 ─────────────
# powershell -File 传 -Class 'A','B' 或 -Class 'A,B' 时会绑定为单个逗号分隔字符串，这里统一拆分。
$Class = @($Class | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
if ($Class.Count -gt 0 -or $Method -or $NoShard) {
    $argv = @('-noColor', '-xml', (Join-Path $runDir 'single.xml'))
    if ($Method) {
        if ($Class.Count -gt 0) {
            Write-Warning "Both -Class and -Method specified; xUnit filters intersect unexpectedly, using -Method only."
        }
        $argv += @('-method', $Method)
    } else {
        foreach ($c in $Class) { $argv += @('-class', $c) }
    }
    foreach ($t in $Trait) { $argv += @('-trait', $t) }
    foreach ($t in $TraitNot) { $argv += @('-trait-', $t) }
    if ($MaxThreads -gt 0) { $argv += @('-maxThreads', "$MaxThreads") }
    $sw = [Diagnostics.Stopwatch]::StartNew()
    $r = Invoke-Runner $argv
    $sw.Stop()
    [IO.File]::WriteAllText((Join-Path $runDir 'single.log'), ($r.Lines -join "`n"))
    if ($r.ExitCode -ne 0) { Show-Failures $r.Lines @() }
    $summary = @($r.Lines | Where-Object { $_ -match '^Total: ' }) | Select-Object -Last 1
    Write-Host ("test  {0}  {1}s  {2}" -f $asm, [int]$sw.Elapsed.TotalSeconds, $(if ($summary) { $summary } else { "exit=$($r.ExitCode)" }))
    exit $r.ExitCode
}

# ── 分片模式 ───────────────────────────────────────────────────────────
$timings = $null
$cached = $false
if (Test-Path $TimingsPath) {
    try { $timings = Get-Content -Raw -LiteralPath $TimingsPath | ConvertFrom-Json; $cached = $true } catch { $timings = $null }
}

$cpu = [Environment]::ProcessorCount
# 每分片目标时长（秒）；类/方法按耗时装箱，类耗时 > 0.85 倍目标且方法 >= 4 时按方法拆到专用分片。
# 默认分片数 8：本机 20 核实测 8 分片 202s 且零 flaky；12 分片 168s 但每轮 2-3 例在并发负载下偶发失败
# （collectible ALC/GC 压力），需要隔离重试补 ~56s，总时长反而更长、更不稳定。
$n = if ($Shards -gt 0) { $Shards } else { [Math]::Min(8, [Math]::Max(2, $cpu)) }

$classLoad = @{}
$methodLoad = @{}
$derivedClassLoad = @{}
if ($cached) {
    foreach ($p in $timings.PSObject.Properties) {
        $v = $p.Value
        $t = [double]$v.time
        $c = [string]$v.class; $m = [string]$v.method
        if (-not $m) {
            if (-not $c) { $c = [string]$p.Name }
            $classLoad[$c] = [double]($classLoad[$c] + $t)
        } else {
            $methodLoad[$m] = [double]($methodLoad[$m] + $t)
            # 仅在缺少类级汇总时，从方法全名推导类耗时（去掉最后一段方法名，忽略旧缓存里被截断的 class 字段）。
            $idx = $m.LastIndexOf('.')
            $derivedCls = if ($idx -gt 0) { $m.Substring(0, $idx) } else { $c }
            if ($derivedCls) { $derivedClassLoad[$derivedCls] = [double]($derivedClassLoad[$derivedCls] + $t) }
        }
    }
    foreach ($dc in $derivedClassLoad.Keys) {
        if (-not $classLoad.ContainsKey($dc)) { $classLoad[$dc] = $derivedClassLoad[$dc] }
    }
}

$listArgs = @('-list', 'classes', '-noColor')
foreach ($t in $Trait) { $listArgs += @('-trait', $t) }
foreach ($t in $TraitNot) { $listArgs += @('-trait-', $t) }
$psi = New-Object System.Diagnostics.ProcessStartInfo
$psi.FileName = 'dotnet'
$psi.Arguments = (@($Dll) + $listArgs | ForEach-Object { if ($_ -match '\s') { '"' + $_ + '"' } else { $_ } }) -join ' '
$psi.WorkingDirectory = $repoRoot
$psi.UseShellExecute = $false
$psi.RedirectStandardOutput = $true
$psi.RedirectStandardError = $true
$p = [System.Diagnostics.Process]::Start($psi)
$listOutTask = $p.StandardOutput.ReadToEndAsync()
$listErrTask = $p.StandardError.ReadToEndAsync()
$p.WaitForExit()
$listOut = @($listOutTask.Result -split "`r?`n" | Where-Object { $_ -ne '' -and $_ -notmatch '^(test|Total|  )' })
if ($p.ExitCode -ne 0 -and $listErrTask.Result) {
    Write-Warning ("-list classes stderr: {0}" -f $listErrTask.Result.Trim())
}

$classes = New-Object System.Collections.Generic.List[string]
foreach ($l in $listOut) {
    $t = $l.Trim()
    if ($t -match '^(class|Class)$') { continue }
    if ($t -match '^[A-Za-z_][\w\.\+]*$') { $classes.Add($t) }
}
if ($classes.Count -eq 0) { Write-Host ("test  {0}  no test classes found" -f $asm); exit 1 }

$totalEst = 0.0
foreach ($c in $classes) { $totalEst += [double]$(if ($classLoad.ContainsKey($c)) { $classLoad[$c] } else { 0.5 }) }

if ($totalEst -lt $MinShardSeconds) { $n = 1 }
$target = [Math]::Max(2.0, $totalEst / $n)

$pool = New-Object System.Collections.Generic.List[object]
$dedicated = New-Object System.Collections.Generic.List[object]
foreach ($c in $classes) {
    $load = [double]$(if ($classLoad.ContainsKey($c)) { $classLoad[$c] } else { 0.5 })
    $methods = @($methodLoad.Keys | Where-Object { $_.StartsWith($c + '.') })
    if ($n -gt 1 -and $load -gt [Math]::Max(0.85 * $target, 8) -and $methods.Count -ge 4) {
        $dedicated.Add([pscustomobject]@{ Load = $load; Name = $c; Units = @([pscustomobject]@{ Kind = 'class'; Name = $c }) })
    } else {
        $pool.Add([pscustomobject]@{ Load = $load; Units = @([pscustomobject]@{ Kind = 'class'; Name = $c }) })
    }
}

function Pack-Bins([object[]]$items, [int]$count) {
    $sorted = @($items | Sort-Object -Property Load -Descending)
    $bins = @()
    for ($i = 0; $i -lt $count; $i++) { $bins += [pscustomobject]@{ Units = @(); Load = 0.0 } }
    foreach ($it in $sorted) {
        $min = 0
        for ($i = 1; $i -lt $bins.Count; $i++) { if ($bins[$i].Load -lt $bins[$min].Load) { $min = $i } }
        $bins[$min].Units += $it.Units
        $bins[$min].Load += $it.Load
    }
    return @($bins | Where-Object { $_.Units.Count -gt 0 })
}

$bins = @()
if ($dedicated.Count -gt 0) {
    # 查询专用类当前真实的测试方法列表，避免新增方法漏跑或已删除方法导致异常。
    $mArgs = @('-list', 'methods', '-noColor')
    foreach ($d in $dedicated) { $mArgs += @('-class', $d.Name) }
    foreach ($t in $Trait) { $mArgs += @('-trait', $t) }
    foreach ($t in $TraitNot) { $mArgs += @('-trait-', $t) }
    $mPsi = New-Object System.Diagnostics.ProcessStartInfo
    $mPsi.FileName = 'dotnet'
    $mPsi.Arguments = (@($Dll) + $mArgs | ForEach-Object { if ($_ -match '\s') { '"' + $_ + '"' } else { $_ } }) -join ' '
    $mPsi.WorkingDirectory = $repoRoot
    $mPsi.UseShellExecute = $false
    $mPsi.RedirectStandardOutput = $true
    $mPsi.RedirectStandardError = $true
    $mp = [System.Diagnostics.Process]::Start($mPsi)
    $mOutTask = $mp.StandardOutput.ReadToEndAsync()
    $mErrTask = $mp.StandardError.ReadToEndAsync()
    $mp.WaitForExit()
    $mLines = @($mOutTask.Result -split "`r?`n" | ForEach-Object { $_.Trim() } | Where-Object { $_ -match '^[A-Za-z_][\w\.\+]*\.[A-Za-z_][\w]*$' })
    if ($mp.ExitCode -ne 0 -and $mErrTask.Result) {
        Write-Warning ("-list methods stderr: {0}" -f $mErrTask.Result.Trim())
    }

    $dedicatedMethodItems = New-Object System.Collections.Generic.List[object]
    $dedicatedLoad = 0.0
    if ($mLines.Count -gt 0) {
        foreach ($m in ($mLines | Sort-Object -Unique)) {
            $ml = if ($methodLoad.ContainsKey($m)) { [double]$methodLoad[$m] } else { 0.5 }
            $dedicatedLoad += $ml
            $dedicatedMethodItems.Add([pscustomobject]@{ Load = $ml; Units = @([pscustomobject]@{ Kind = 'method'; Name = $m }) })
        }
    } else {
        foreach ($d in $dedicated) {
            foreach ($m in @($methodLoad.Keys | Where-Object { $_.StartsWith($d.Name + '.') })) {
                $ml = [double]$methodLoad[$m]
                $dedicatedLoad += $ml
                $dedicatedMethodItems.Add([pscustomobject]@{ Load = $ml; Units = @([pscustomobject]@{ Kind = 'method'; Name = $m }) })
            }
        }
    }

    $poolLoad = 0.0
    foreach ($pi in $pool) { $poolLoad += $pi.Load }

    if ($pool.Count -eq 0) {
        $dShards = [Math]::Min($n, [Math]::Max(1, $dedicatedMethodItems.Count))
        $bins += @(Pack-Bins $dedicatedMethodItems.ToArray() $dShards)
    } else {
        # 在总分片数 $n 内求最优分配 (dShards, pShards)，最小化 max(dedicatedLoad/d, poolLoad/p)。
        $maxD = [Math]::Min($n - 1, [Math]::Max(1, $dedicatedMethodItems.Count))
        $bestD = 1
        $bestMax = [double]::PositiveInfinity
        for ($dTry = 1; $dTry -le $maxD; $dTry++) {
            $pTry = [Math]::Min($pool.Count, [Math]::Max(1, $n - $dTry))
            $estMax = [Math]::Max($dedicatedLoad / $dTry, $poolLoad / $pTry)
            if ($estMax -lt $bestMax) { $bestMax = $estMax; $bestD = $dTry }
        }
        $usedDedicatedShards = $bestD
        $bins += @(Pack-Bins $dedicatedMethodItems.ToArray() $usedDedicatedShards)
        $remainShards = [Math]::Max(1, $n - $usedDedicatedShards)
        $bins += @(Pack-Bins $pool.ToArray() $remainShards)
    }
} elseif ($pool.Count -gt 0) {
    $bins += @(Pack-Bins $pool.ToArray() $n)
}
for ($i = 0; $i -lt $bins.Count; $i++) { $bins[$i] | Add-Member -NotePropertyName Index -NotePropertyValue $i -Force }

# ── 并行跑分片（真进程 + 文件重定向；`dotnet <dll>` 而非 apphost exe） ──────
$procs = @()
$swAll = [Diagnostics.Stopwatch]::StartNew()
foreach ($b in $bins) {
    $argv = @('-noColor', '-xml', (Join-Path $runDir ("shard-{0:D2}.xml" -f $b.Index)))
    foreach ($u in $b.Units) {
        if ($u.Kind -eq 'class') { $argv += @('-class', $u.Name) } else { $argv += @('-method', $u.Name) }
    }
    foreach ($t in $Trait) { $argv += @('-trait', $t) }
    foreach ($t in $TraitNot) { $argv += @('-trait-', $t) }
    if ($MaxThreads -gt 0) { $argv += @('-maxThreads', "$MaxThreads") }
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = 'dotnet'
    $psi.Arguments = (@($Dll) + $argv | ForEach-Object { if ($_ -match '\s') { '"' + $_ + '"' } else { $_ } }) -join ' '
    $psi.WorkingDirectory = $repoRoot
    $psi.UseShellExecute = $false
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $proc = [System.Diagnostics.Process]::Start($psi)
    $procs += [pscustomobject]@{
        Proc = $proc
        OutTask = $proc.StandardOutput.ReadToEndAsync()
        ErrTask = $proc.StandardError.ReadToEndAsync()
        Index = $b.Index
    }
}

$results = @()
foreach ($sh in $procs) {
    $sh.Proc.WaitForExit()
    $lines = @(($sh.OutTask.Result + "`n" + $sh.ErrTask.Result) -split "`r?`n" | Where-Object { $_ -ne '' })
    $xml = Join-Path $runDir ("shard-{0:D2}.xml" -f $sh.Index)
    $result = [pscustomobject]@{
        Index = $sh.Index
        Log = Join-Path $runDir ("shard-{0:D2}.log" -f $sh.Index)
        Lines = $lines
        Xml = $xml
        ExitCode = $sh.Proc.ExitCode
        Failed = @()
    }
    [IO.File]::WriteAllText($result.Log, ($lines -join "`n"))
    $results += $result
}
$swAll.Stop()

# ── 汇总（以 -xml 报告为准，退出码兜底） ────────────────────────────────────
$total = 0; $failed = 0; $skipped = 0
$failedNames = New-Object System.Collections.Generic.List[string]
$broken = New-Object System.Collections.Generic.List[object]
$newTimings = [ordered]@{}
foreach ($r in $results) {
    $cases = 0; $fails = 0
    if (Test-Path $r.Xml) {
        try {
            [xml]$x = Get-Content -Raw -LiteralPath $r.Xml
            $nodes = @($x.SelectNodes('//test'))
            if ($nodes.Count -eq 0) { $nodes = @($x.SelectNodes('//*[local-name()="test"]')) }
            foreach ($t in $nodes) {
                $cases++
                $name = [string]$t.GetAttribute('name')
                $testMethod = [string]$t.GetAttribute('method')
                $type = [string]$t.GetAttribute('type')
                $time = 0.0
                [void][double]::TryParse($t.GetAttribute('time'), [Globalization.NumberStyles]::Float, [Globalization.CultureInfo]::InvariantCulture, [ref]$time)
                $full = if ($type -and $testMethod) { "$type.$testMethod" } else { "$type" }
                $key = if ($type -and $testMethod) { "$type|$testMethod|$name" } else { "$type|$name" }
                $newTimings[$key] = [ordered]@{
                    class = $type
                    method = $(if ($testMethod) { "$type.$testMethod" } else { '' })
                    name = $full
                    time = $time
                }
                $res = [string]$t.GetAttribute('result')
                if ($res -eq 'Fail' -or $res -eq 'Failed') {
                    $fails++
                    if (-not ($failedNames -contains "$full|$name")) { $failedNames.Add("$full|$name") }
                } elseif ($res -eq 'Skip' -or $res -eq 'Skipped') { $skipped++ }
            }
            $total += $cases
            $failed += $fails
            $r.Failed = @($nodes | Where-Object { $t = $_; ([string]$t.GetAttribute('result')) -in @('Fail', 'Failed') } | ForEach-Object { $_.GetAttribute('name') })
        } catch { }
    }
    $traitFiltered = $Trait.Count -gt 0 -or $TraitNot.Count -gt 0
    if (($cases -eq 0 -and -not ($traitFiltered -and $r.ExitCode -eq 0 -and (Test-Path $r.Xml))) -or ($r.ExitCode -ne 0 -and $fails -eq 0)) {
        $broken.Add($r)
        $r | Add-Member -NotePropertyName NoReport -NotePropertyValue $true -Force
    }
}

foreach ($r in $results) {
    $noReport = $r.PSObject.Properties['NoReport'] -and $r.NoReport
    if ($r.Failed.Count -gt 0 -or $noReport) {
        Write-Host "  -- shard $($r.Index) (exit $($r.ExitCode)) --"
        Show-Failures $r.Lines @($r.Log)
    }
}

$retryRan = $false
$retryStill = 0
if ($failedNames.Count -gt 0) {
    # xUnit v3 `-method` 要求完整 `Namespace.Class.Method`，不可经 `MethodOf` 裁掉命名空间。
    $methods = @($failedNames | ForEach-Object { $_.Split('|')[0] } | Where-Object { $_ } | Sort-Object -Unique)
    if ($methods.Count -gt 0) {
        $retryRan = $true
        $retryXml = Join-Path $runDir 'retry.xml'
        $retryLog = Join-Path $runDir 'retry.log'
        $argv = @('-noColor', '-xml', $retryXml)
        foreach ($m in $methods) { $argv += @('-method', $m) }
        if ($MaxThreads -gt 0) { $argv += @('-maxThreads', "$MaxThreads") }
        $swRetry = [Diagnostics.Stopwatch]::StartNew()
        $r = Invoke-Runner $argv
        $swRetry.Stop()
        [IO.File]::WriteAllText($retryLog, ($r.Lines -join "`n"))
        $retryFailed = 0; $retryCases = 0
        if (Test-Path $retryXml) {
            try {
                [xml]$rx = Get-Content -Raw -LiteralPath $retryXml
                $nodes = @($rx.SelectNodes('//test'))
                $retryCases = $nodes.Count
                $retryFailed = @($nodes | Where-Object { ([string]$_.GetAttribute('result')) -in @('Fail', 'Failed') }).Count
            } catch {
                if ($r.ExitCode -ne 0) { $retryFailed = $methods.Count }
            }
        } elseif ($r.ExitCode -ne 0) {
            $retryFailed = $methods.Count
        }
        if ($retryCases -eq 0 -and $retryFailed -eq 0) { $retryFailed = [Math]::Max(1, $methods.Count) }
        if ($retryFailed -gt 0) { Show-Failures $r.Lines @($retryLog) }
        Write-Host ("      isolated retry: {0} case(s) in {1} method(s) -> failed {2} ({3}s)" -f $retryCases, $methods.Count, $retryFailed, [int]$swRetry.Elapsed.TotalSeconds)
        $retryStill = $retryFailed
    }
}

# ── 写回转生成的耗时缓存 ───────────────────────────────────────────────────
if (-not $NoTimingUpdate) {
    try {
        $byClass = [ordered]@{}; $byMethod = [ordered]@{}; $methodClass = @{}
        foreach ($e in $newTimings.Values) {
            if ($e.class) { $byClass[$e.class] = [double]($byClass[$e.class] + $e.time) }
            if ($e.method) {
                $byMethod[$e.method] = [double]($byMethod[$e.method] + $e.time)
                if ($e.class) { $methodClass[$e.method] = $e.class }
            }
        }
        $keys = [ordered]@{}
        # 带 trait 过滤（如 -Fast）时保留未跑到的历史耗时，避免覆盖掉慢用例数据。
        if ($cached -and ($Trait.Count -gt 0 -or $TraitNot.Count -gt 0)) {
            foreach ($p in $timings.PSObject.Properties) {
                $v = $p.Value
                $m = [string]$v.method
                if (-not $m) {
                    $c = if ($v.class) { [string]$v.class } else { [string]$p.Name }
                    if (-not $byClass.Contains($c)) { $keys[$c] = [ordered]@{ class = $c; method = ''; name = $c; time = [double]$v.time } }
                } elseif (-not $byMethod.Contains($m)) {
                    $idx = $m.LastIndexOf('.')
                    $cls = if ($idx -gt 0) { $m.Substring(0, $idx) } else { [string]$v.class }
                    $keys[$m] = [ordered]@{ class = $cls; method = $m; name = $m; time = [double]$v.time }
                }
            }
        }
        foreach ($c in $byClass.Keys) { $keys[$c] = [ordered]@{ class = $c; method = ''; name = $c; time = $byClass[$c] } }
        foreach ($m in $byMethod.Keys) {
            $cls = if ($methodClass.ContainsKey($m)) { $methodClass[$m] } else {
                $idx = $m.LastIndexOf('.')
                if ($idx -gt 0) { $m.Substring(0, $idx) } else { $m }
            }
            $keys[$m] = [ordered]@{ class = $cls; method = $m; name = $m; time = $byMethod[$m] }
        }
        $utf8NoBom = New-Object System.Text.UTF8Encoding($false)
        [IO.File]::WriteAllText($TimingsPath, ($keys | ConvertTo-Json -Depth 4), $utf8NoBom)
    } catch {
        Write-Warning ("Failed to write timings cache '{0}': {1}" -f $TimingsPath, $_.Exception.Message)
    }
}

$shardCount = $bins.Count
$wall = [int]$swAll.Elapsed.TotalSeconds
$failsTotal = $failed
if ($retryRan) { $failsTotal = $retryStill }
$retried = ""
if ($failedNames.Count -gt 0 -and $retryStill -eq 0) { $retried = ", $($failedNames.Count) retried on isolated rerun" }
if ($broken.Count -gt 0) {
    Write-Host ("test  {0}  BROKEN  {1} shard(s) without report" -f $asm, $broken.Count)
    exit 1
}
if ($failsTotal -gt 0 -or ($retryRan -and $retryStill -gt 0)) {
    Write-Host ("test  {0}  FAILED  {1}s  Total: {2}, Failed: {3}, Skipped: {4}" -f $asm, $wall, $total, $failsTotal, $skipped)
    exit 1
}
if ($skipped -gt 0) {
    Write-Host ("test  {0}  ok  {1}s  Total: {2}, Failed: 0, Skipped: {3}{4} ({5} shards)" -f $asm, $wall, $total, $skipped, $retried, $shardCount)
} else {
    Write-Host ("test  {0}  ok  {1}s  Total: {2}, Failed: 0, Skipped: 0{3} ({4} shards)" -f $asm, $wall, $total, $retried, $shardCount)
}
exit 0
