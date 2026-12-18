# Runs the CI gate steps in .github/workflows/gate.yml order, recording exit codes.
# Writes artifacts/gate-run.log; prints a summary table at the end.
#
# 与 gate.yml 的**唯一**差异：测试步骤走 xunit v3 的 in-process runner，不走 `dotnet test`。
# 本机 VSTest testhost 一启动就 `Win32Exception (5): 拒绝访问`（ProcessManager.OpenProcess →
# Process.EnsureWatchingForExit），各测试工程全撞，与代码无关；in-process runner 不做进程监视，
# 同一批用例能跑完。CI 的 self-hosted 机器上 `dotnet test` 是可用的，所以 gate.yml 不动。
#
# ── 四档，按"这一轮改了什么"选，不要一律跑满 ────────────────────────────────
#
# 门禁里**Benchmark 与 Perf & GC gate 在判性能/分配/GC 基线**，其余都是"改了 A 会不会碰坏 B"的免疫检查。
# 把它们串起来跑，等于让最慢的一步决定每次改动的反馈周期。现在按依赖关系并行 + 分档：
#
#   -Tier quick  仅宿主构建 + ACR 构建 + 并行测试套件（Test host / Test ACR / Timeline schema verify）：
#                改一处局部逻辑时用（跳过 Verify ACR、Perf & GC gate 与 Benchmark gate）。
#   -Tier perf   构建 + Perf & GC gate（宿主零分配/复杂度/ALC 门禁）+ 权威 Benchmark gate（10k/100k 帧），
#                跳过全量单元测试与 verify-acr：专攻热路径/内存/GC 改动时快速验证。
#   -Tier std    quick + verify-acr + Perf & GC gate + 权威 Benchmark gate（10k/100k 帧）：日常提交用。
#   -Tier full   全部（当前与 std 覆盖一致，发布前全量门禁）。
# ── 两条半边，按"这次改的是谁"选；抽仓后它们就是两个仓各自的 CI ──────────────
#
#   -Subset host  本体骨架：宿主构建 + 宿主套件（+ perf/std/full 下的 Perf & GC gate）。
#   -Subset acr   职业内容：宿主构建（ACR 对它 ProjectReference，必须先构建）+
#                 ACR 构建 + Timeline schema verify + ACR 套件 + verify-acr（+ perf/std/full 下的 Benchmark）。
#   -Subset all   两边都跑（单仓开发时的默认，等同抽仓前的整条门禁）。
#
# 分边的意义不只是"少跑几步"：`host` 那一条里没有任何一步读 ACR 的源码或产物，
# `acr` 那一条里的每个产物都只经宿主编译产物（`Output/` 下的 DLL + 夹具）入场。
param(
    [ValidateSet('quick', 'perf', 'std', 'full')]
    [string]$Tier = 'std',
    [ValidateSet('host', 'acr', 'all')]
    [string]$Subset = 'all'
)

$ErrorActionPreference = 'Continue'
# 所有相对路径以仓库根为基准（脚本位于 tools/gate/）。
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
Set-Location $repoRoot
$log = 'artifacts/gate-run.log'
New-Item -ItemType Directory -Force -Path artifacts, 'artifacts/codegen', 'artifacts/reports/kpi', 'artifacts/CombatRoutineBenchmarks' | Out-Null
Remove-Item $log -ErrorAction SilentlyContinue
$results = New-Object System.Collections.ArrayList
$script:failed = $false

# 本机 %TEMP% 对测试进程可能存在 ACL 限制，重定向到仓内临时目录。
$env:TEMP = Join-Path $repoRoot '.tmp\ae4test'
$env:TMP = $env:TEMP
New-Item -ItemType Directory -Force -Path $env:TEMP | Out-Null

function Record([string]$name, [int]$code, [int]$seconds) {
    Add-Content $log "=== END $name exit=$code seconds=$seconds ==="
    [void]$results.Add([pscustomobject]@{ Step = $name; Exit = $code; Seconds = $seconds })
    if ($code -ne 0) { $script:failed = $true }
}

function Step([string]$name, [scriptblock]$body) {
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    Add-Content $log "=== BEGIN $name ==="
    & $body 2>&1 | Tee-Object -FilePath $log -Append | Out-Null
    $code = $LASTEXITCODE
    $sw.Stop()
    $secs = [int]$sw.Elapsed.TotalSeconds
    Record $name $code $secs
    Write-Host ("{0,-32} exit={1} {2}s" -f $name, $code, $secs)
}

# 第 0 条：PowerShell AST 静态门禁（毫秒级，在编译之前拦下语法与作用域陷阱）。
Step 'PowerShell AST gate' { powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'check-powershell.ps1') }

# **用真进程而不是 `Start-Job` 做并行。**
#
# 第一版用了 `Start-Job`，结果每个 job 的日志都是 0 字节：`Receive-Job` 拿到的是
# 空流，因为它接的是 job 自己 PowerShell 会话的输出，而那个会话里的 `& $scriptblock`
# 起的是**外部进程**（`dotnet` / 测试 exe），输出没被 job 的流接住。
# 现在改成 `System.Diagnostics.Process` 直连 `dotnet`：stdout/stderr 各自重定向到文件，
# 退出码由 `ExitCode` 给出——这正是判据要的那三个东西（输出、退出码、耗时）。
function StartGateProcess([string]$name, [string]$file, [string[]]$arguments) {
    $stdout = "artifacts/gate-parallel/$name.out.log"
    $stderr = "artifacts/gate-parallel/$name.err.log"
    $info = New-Object System.Diagnostics.ProcessStartInfo
    $info.FileName = $file
    $info.Arguments = ($arguments | ForEach-Object { if ($_ -match '\s') { '"' + $_ + '"' } else { $_ } }) -join ' '
    $info.WorkingDirectory = (Get-Location).Path
    $info.UseShellExecute = $false
    $info.RedirectStandardOutput = $true
    $info.RedirectStandardError = $true
    $info.CreateNoWindow = $true
    $process = New-Object System.Diagnostics.Process
    $process.StartInfo = $info
    [void]$process.Start()
    # 异步读，避免大输出把管道写满导致子进程阻塞（Test 步骤有 ~1400 行 JSON）。
    $out = $process.StandardOutput.ReadToEndAsync()
    $err = $process.StandardError.ReadToEndAsync()
    return [pscustomobject]@{
        Name = $name
        Process = $process
        OutTask = $out
        ErrTask = $err
        Stdout = $stdout
        Stderr = $stderr
    }
}

function WaitGateProcesses([object[]]$handles) {
    foreach ($h in $handles) {
        # **无参 `WaitForExit()` 会等到 stdout/stderr 的重定向流也关闭**，而重定向流是
        # 整个进程组共享的句柄：先退出的子进程会一直等最后一个退出的那一刻才返回，
        # 于是秒列全是同一个数（第一版实测 Fidelity / Planner / Analyzers 都记 63 秒，
        # 而那三个套件分别只要 1 / 39 / 1 秒）。改用 `.ExitTime - .StartTime` 记真实时长。
        $h.Process.WaitForExit()
        $h.OutTask.Wait()
        $h.ErrTask.Wait()
        [System.IO.File]::WriteAllText((Join-Path (Get-Location) $h.Stdout), $h.OutTask.Result)
        [System.IO.File]::WriteAllText((Join-Path (Get-Location) $h.Stderr), $h.ErrTask.Result)
        $code = $h.Process.ExitCode
        # `ExitTime` 在部分启动方式下会抛（进程已回收），回退 0 不影响判定，只影响秒列。
        $secs = try { [int]($h.Process.ExitTime - $h.Process.StartTime).TotalSeconds } catch { 0 }
        $h.Process.Dispose()
        Add-Content $log "=== BEGIN $($h.Name) ==="
        Add-Content $log (Get-Content $h.Stdout -Raw)
        if ((Get-Item $h.Stderr).Length -gt 0) { Add-Content $log (Get-Content $h.Stderr -Raw) }
        Record $h.Name $code $secs
        Write-Host ("{0,-32} exit={1} {2}s" -f $h.Name, $code, $secs)
    }
}

# 第 1 条：宿主构建。**这一步不能省，也不能省 `-p:Platform=x64`**。
#
# 漏掉它会得到一个看不出原因的红：测试步骤读的是 `bin/x64/Release/`，而裸 `dotnet build`
# 只写 `bin/Release/`。两份产物同时存在时，`bin/x64/Release` 里那份可能是几天前的旧 DLL，
# 于是"测试挂了"实际上是"测试跑的是旧二进制"。2026-11-02 实测：`Contracts.dll` 停在
# 11-01 18:00、`IntentBuild.Ogcd` 少了新加的 `prePull` 参数，`MissingMethodException` 被
# resolver 的异常隔离吞成 `NoDecision`，读数长成"删掉固定起手后一发 GCD 都不出"。
# 同一个坑 `gate.yml` 的 Test 步骤也点名过（"bin/ 下同时有两份产物"）。
Step 'Build host' { dotnet build AEAssist4.sln -c Release -p:Platform=x64 -t:Rebuild }

$runHost = $Subset -in @('host', 'all')
$runAcr = $Subset -in @('acr', 'all')

# 第 2 条：ACR 半边。它对宿主工程全部 ProjectReference，所以必须排在宿主之后。
# 上一步已对 AEAssist4.sln 执行全量 Rebuild，这里不再传 -t:Rebuild，避免经 ProjectReference 把宿主工程重复 Rebuild 一遍；
# 刚刷新的宿主 DLL 时间戳最新，MSBuild 会跳过已最新的宿主工程并基于新宿主产物重编所有 ACR 工程。
if ($runAcr) {
    Step 'Build ACR' { dotnet build acr/AEAssist.ACR.sln -c Release -p:Platform=x64 }
}

if ($script:failed) {
    Write-Host ''
    Write-Host 'Build failed; skipping every downstream step (same fail-fast as CI).' -ForegroundColor Red
    $results | Format-Table -AutoSize | Out-String | Write-Host
    exit 1
}

New-Item -ItemType Directory -Force -Path artifacts/gate-parallel | Out-Null

# ── 第一组：只依赖 Build 的六个判据，全部互不依赖 ──────────────────────────
#
# 串行时它们是 0 + 0 + 13 + 53 + 1 + 39 + 1 = 107 秒；并行后是其中最慢那一步（53 秒）。
# 为什么可以并行：每个都是独立进程、读 `Build` 产出的 DLL，彼此没有共享可写状态
# （`KPI read-only` 只写 `artifacts/reports/kpi/ci.json`、`Facts export` 只写
# `artifacts/codegen/facts.json`、测试工程各写自己的临时目录）。
# `Facts export` 与 `Codegen verify` 之间有数据依赖（后者读前者写出的 facts.json），
# 所以合成**一个**进程顺序跑，而不是当两个并行项。
$group = @()

if ($Tier -ne 'perf') {
    if ($runAcr) {
        $group += StartGateProcess 'Timeline schema verify' 'dotnet' @(
            'Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll', '--dir', 'test/AEAssist4.Simulation/Schedules')

        # 分片跑：run-tests.ps1 用 xunit v3 进程内 runner 按类/方法切多进程（1277 例 ~19 分钟 -> ~3 分钟）。
        # 单进程 `-automated` 串行是旧路径，只在排查分片问题时用 -Shards 1。
        $acrTestArgs = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Join-Path $repoRoot '.agents/scripts/run-tests.ps1'),
            '-Dll', 'acr/test/AEAssist4.CombatRoutine.AcrTests/bin/x64/Release/AEAssist4.CombatRoutine.AcrTests.dll')
        # quick 档跳 `suite=slow`（23 个策略基准类 + Timeline L4/Studio 重例，~25% 时长）；std/full 全跑。
        if ($Tier -eq 'quick') { $acrTestArgs += @('-TraitNot', 'suite=slow') }
        $group += StartGateProcess 'Test ACR' 'powershell' $acrTestArgs
    }

    if ($runHost) {
        # 与 gate.yml 的 Test host 步同口径：经 run-tests.ps1 分片并隔离重试并发抖动；
        # 非 quick 档下 Perf & GC gate 会单独跑 RuntimePerfGateTests，此处用 -TraitNot gate=perf 去重。
        $hostTestArgs = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Join-Path $repoRoot '.agents/scripts/run-tests.ps1'),
            '-Dll', 'test/AEAssist4.CombatRoutine.Tests/bin/x64/Release/AEAssist4.CombatRoutine.Tests.dll', '-Shards', '4')
        if ($Tier -in @('std', 'full')) { $hostTestArgs += @('-TraitNot', 'gate=perf') }
        $group += StartGateProcess 'Test host' 'powershell' $hostTestArgs
    }
}

WaitGateProcesses $group

# ── 第二组：verify-acr 无头加载与战斗烟雾自检 ────────────────────────────
$second = @()

if ($Tier -in @('std', 'full') -and $runAcr) {
    $second += StartGateProcess 'Verify ACR' 'dotnet' @(
        'Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll', 'verify-acr', '--acr=BardAI', '--duration-sec=10')
}

WaitGateProcesses $second

# ── Perf & GC gate：宿主零分配 / 复杂度 / ALC 门禁（非 quick 档均跑） ────────
if ($Tier -in @('perf', 'std', 'full') -and $runHost) {
    Step 'Perf & GC gate' { dotnet test/AEAssist4.CombatRoutine.Tests/bin/x64/Release/AEAssist4.CombatRoutine.Tests.dll -class AEAssist4.CombatRoutine.Tests.RuntimePerfGateTests -automated -noColor }
} elseif ($runHost) {
    Write-Host ("{0,-32} skipped (Tier={1})" -f 'Perf & GC gate', $Tier)
    Add-Content $log "=== END Perf & GC gate exit=0 seconds=0 (skipped, Tier=$Tier) ==="
}

# ── Benchmark：perf/std/full 均跑权威全量档（10k/100k 帧）；仅 quick 跳过 ────
if ($Tier -in @('perf', 'std', 'full') -and $runAcr) {
    Step 'Benchmark gate' { dotnet acr/test/AEAssist4.CombatRoutine.Benchmarks/bin/x64/Release/AEAssist4.CombatRoutine.Benchmarks.dll --output artifacts/CombatRoutineBenchmarks }
} else {
    Write-Host ("{0,-32} skipped (Tier={1})" -f 'Benchmark gate', $Tier)
    Add-Content $log "=== END Benchmark gate exit=0 seconds=0 (skipped, Tier=$Tier) ==="
}

Write-Host ''
$results | Format-Table -AutoSize | Out-String | Write-Host
$results | Format-Table -AutoSize | Out-String | Add-Content $log

exit ($(if ($script:failed) { 1 } else { 0 }))
