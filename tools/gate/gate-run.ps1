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
$log = Join-Path $repoRoot 'artifacts\gate-run.log'
$parallelDir = Join-Path $repoRoot 'artifacts\gate-parallel'
$utf8NoBom = New-Object System.Text.UTF8Encoding($false)
New-Item -ItemType Directory -Force -Path artifacts, 'artifacts/CombatRoutineBenchmarks' | Out-Null
if (Test-Path $parallelDir) {
    Remove-Item -LiteralPath $parallelDir -Recurse -Force
}
Remove-Item $log -ErrorAction SilentlyContinue
$results = New-Object System.Collections.ArrayList
$script:failed = $false

function Append-Log([string]$text) {
    if ($null -eq $text) { return }
    [System.IO.File]::AppendAllText($log, $text + [Environment]::NewLine, $utf8NoBom)
}

# 本机 %TEMP% 对测试进程可能存在 ACL 限制，重定向到仓内临时目录。
$env:TEMP = Join-Path $repoRoot '.tmp\ae4test'
$env:TMP = $env:TEMP
New-Item -ItemType Directory -Force -Path $env:TEMP | Out-Null

function Record([string]$name, [int]$code, [int]$seconds) {
    Append-Log "=== END $name exit=$code seconds=$seconds ==="
    [void]$results.Add([pscustomobject]@{ Step = $name; Exit = $code; Seconds = $seconds })
    if ($code -ne 0) { $script:failed = $true }
}

function Step([string]$name, [scriptblock]$body) {
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    Append-Log "=== BEGIN $name ==="
    $global:LASTEXITCODE = 0
    $code = 0
    try {
        $output = & $body 2>&1
        $cmdOk = $?
        foreach ($item in $output) {
            Append-Log ([string]$item)
        }
        $nativeCode = if ($null -ne $global:LASTEXITCODE) { [int]$global:LASTEXITCODE } else { 0 }
        if ($nativeCode -ne 0) {
            $code = $nativeCode
        } elseif (-not $cmdOk) {
            $code = 1
        }
    } catch {
        Append-Log ([string]$_)
        $code = 1
    }
    $sw.Stop()
    $secs = [int]$sw.Elapsed.TotalSeconds
    Record $name $code $secs
    Write-Host ("{0,-32} exit={1} {2}s" -f $name, $code, $secs)
}

# 第 0 条：PowerShell AST 静态门禁（毫秒级，在编译之前拦下语法与作用域陷阱）。
Step 'PowerShell AST gate' { powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'check-powershell.ps1') }

# 第 0.5 条：UI 文案规范门禁（毫秒级，拦截缺键、占位符不一致、禁用术语、冗余套话与超长文本）。
Step 'UI copy gate' { node (Join-Path $repoRoot 'tools\check-ui-copy.mjs') }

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
        [System.IO.File]::WriteAllText((Join-Path (Get-Location) $h.Stdout), $h.OutTask.Result, $utf8NoBom)
        [System.IO.File]::WriteAllText((Join-Path (Get-Location) $h.Stderr), $h.ErrTask.Result, $utf8NoBom)
        $code = $h.Process.ExitCode
        # `ExitTime` 在部分启动方式下会抛（进程已回收），回退 0 不影响判定，只影响秒列。
        $secs = try { [int]($h.Process.ExitTime - $h.Process.StartTime).TotalSeconds } catch { 0 }
        $h.Process.Dispose()
        Append-Log "=== BEGIN $($h.Name) ==="
        if ($h.OutTask.Result) { Append-Log $h.OutTask.Result }
        if ($h.ErrTask.Result) { Append-Log $h.ErrTask.Result }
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

# 第 1.5 条：插件打包输出目录布局与卫生门禁（核对扁平 AEAssist4.dll、清单、deps.json、图标，禁遗留 Core/ 与 Loader 产物及日志）。
Step 'Plugin output layout gate' {
    $pluginDir = Join-Path $repoRoot 'Output\Release\AEAssist4'
    if (-not (Test-Path -LiteralPath $pluginDir -PathType Container)) {
        throw "Plugin output directory missing: Output/Release/AEAssist4"
    }
    $layoutViolations = New-Object System.Collections.Generic.List[string]
    if (-not (Test-Path -LiteralPath (Join-Path $pluginDir 'AEAssist4.dll') -PathType Leaf)) {
        $layoutViolations.Add('Output/Release/AEAssist4: missing AEAssist4.dll')
    }
    if (-not (Test-Path -LiteralPath (Join-Path $pluginDir 'AEAssist4.json') -PathType Leaf)) {
        $layoutViolations.Add('Output/Release/AEAssist4: missing AEAssist4.json')
    }
    if (-not (Test-Path -LiteralPath (Join-Path $pluginDir 'AEAssist4.deps.json') -PathType Leaf)) {
        $layoutViolations.Add('Output/Release/AEAssist4: missing AEAssist4.deps.json')
    }
    if (-not (Test-Path -LiteralPath (Join-Path $pluginDir 'images\icon.png') -PathType Leaf)) {
        $layoutViolations.Add('Output/Release/AEAssist4: missing images/icon.png')
    }
    if (Test-Path -LiteralPath (Join-Path $pluginDir 'Core\AEAssist4.dll') -PathType Leaf) {
        $layoutViolations.Add('Output/Release/AEAssist4: legacy Core/AEAssist4.dll must not exist in plugin output')
    }
    $loaderFiles = Get-ChildItem -LiteralPath $pluginDir -Filter 'AEAssist4.Loader.*' -File -Recurse
    foreach ($loaderFile in $loaderFiles) {
        $rel = $loaderFile.FullName.Substring($repoRoot.Length).TrimStart('\', '/').Replace('\', '/')
        $layoutViolations.Add("${rel}: legacy AEAssist4.Loader file must not exist in plugin output")
    }
    $logFiles = Get-ChildItem -LiteralPath $pluginDir -Filter '*.log' -File -Recurse
    foreach ($logFile in $logFiles) {
        $rel = $logFile.FullName.Substring($repoRoot.Length).TrimStart('\', '/').Replace('\', '/')
        $layoutViolations.Add("${rel}: unexpected log file in plugin output directory")
    }
    if ($layoutViolations.Count -gt 0) {
        throw ("Plugin output packaging layout hygiene violations:`n" + ($layoutViolations -join "`n"))
    }
    'Output/Release/AEAssist4 layout OK (AEAssist4.dll, AEAssist4.json, AEAssist4.deps.json, images/icon.png; no legacy Core/AEAssist4.dll, AEAssist4.Loader.*, or *.log).'
}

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

New-Item -ItemType Directory -Force -Path $parallelDir | Out-Null

# ── 第一组：只依赖 Build 的并行判据，彼此无共享可写状态 ─────────────────────
$group = @()

if ($Tier -ne 'perf') {
    if ($runAcr) {
        $group += StartGateProcess 'Timeline schema verify' 'dotnet' @(
            'Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll', '--dir', 'test/AEAssist4.Simulation/Schedules')
        $group += StartGateProcess 'Timeline sync overrides' 'python' @(
            'acr/config/timelines/tools/apply-sync-overrides.py', '--check')
        $group += StartGateProcess 'Timeline sync override tests' 'python' @(
            'acr/config/timelines/tools/test_apply_sync_overrides.py')

        # 分片跑：run-tests.ps1 用 xunit v3 进程内 runner 按类/方法切多进程。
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

        $nativeTestArgs = @('test/AEAssist4.NativeLayout.Tests/bin/x64/Release/AEAssist4.NativeLayout.Tests.dll', '-automated', '-noColor')
        if ($Tier -in @('std', 'full')) { $nativeTestArgs += @('-trait-', 'gate=perf') }
        $group += StartGateProcess 'Test native layout' 'dotnet' $nativeTestArgs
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
    Step 'Perf & GC gate' {
        dotnet test/AEAssist4.CombatRoutine.Tests/bin/x64/Release/AEAssist4.CombatRoutine.Tests.dll -class AEAssist4.CombatRoutine.Tests.RuntimePerfGateTests -automated -noColor
        if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
        dotnet test/AEAssist4.NativeLayout.Tests/bin/x64/Release/AEAssist4.NativeLayout.Tests.dll -trait gate=perf -automated -noColor
    }
} elseif ($runHost) {
    Write-Host ("{0,-32} skipped (Tier={1})" -f 'Perf & GC gate', $Tier)
    Append-Log "=== END Perf & GC gate exit=0 seconds=0 (skipped, Tier=$Tier) ==="
}

# ── Benchmark：perf/std/full 均跑权威全量档（10k/100k 帧）；仅 quick 跳过 ────
if ($Tier -in @('perf', 'std', 'full') -and $runAcr) {
    Step 'Benchmark gate' { dotnet acr/test/AEAssist4.CombatRoutine.Benchmarks/bin/x64/Release/AEAssist4.CombatRoutine.Benchmarks.dll --output artifacts/CombatRoutineBenchmarks }
} else {
    Write-Host ("{0,-32} skipped (Tier={1})" -f 'Benchmark gate', $Tier)
    Append-Log "=== END Benchmark gate exit=0 seconds=0 (skipped, Tier=$Tier) ==="
}

Write-Host ''
$results | Format-Table -AutoSize | Out-String | Write-Host
Append-Log ($results | Format-Table -AutoSize | Out-String)

exit ($(if ($script:failed) { 1 } else { 0 }))
