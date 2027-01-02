# Runs the CI gate steps in .github/workflows/gate.yml order, recording exit codes.
# Writes artifacts/gate-run.log; prints a summary table at the end.
#
# 与 gate.yml 的**唯一**差异：测试步骤走 xunit v3 的 in-process runner，不走 `dotnet test`。
# 本机 VSTest testhost 一启动就 `Win32Exception (5): 拒绝访问`（ProcessManager.OpenProcess →
# Process.EnsureWatchingForExit），各测试工程全撞，与代码无关；in-process runner 不做进程监视，
# 同一批用例能跑完。CI 的 self-hosted 机器上 `dotnet test` 是可用的，所以 gate.yml 保留 NativeLayout.Tests 的 `dotnet test`。
#
# ── 四档，按"这一轮改了什么"选，不要一律跑满 ────────────────────────────────
#
# 门禁里**Benchmark 与 Perf & GC gate 在判性能/分配/GC 基线**，其余都是"改了 A 会不会碰坏 B"的免疫检查。
# 现在按依赖关系并行 + 分档（所有 AEAS0001–0015 分析器均为 Error 级别、生成器均为 IIncrementalGenerator，
# 增量构建会自动重跑受影响的编译单元；`-t:Rebuild` 仅在 `-Tier full` 或显式 `-Rebuild` 时启用）：
#
#   -Tier quick  增量构建 + 第一组并行检查（Test host / Test ACR / Timeline schema verify）：
#                改一处局部逻辑时用（跳过 Verify ACR、Perf & GC gate 与 Benchmark gate）。
#   -Tier perf   增量构建 + Perf & GC gate（宿主零分配/复杂度/ALC 门禁）+ 权威 Benchmark gate（10k/100k 帧），
#                跳过全量单元测试与 Verify ACR：专攻热路径/内存/GC 改动时快速验证。
#   -Tier std    增量构建 + quick + Verify ACR + Perf & GC gate + 权威 Benchmark gate（10k/100k 帧）：日常提交用。
#   -Tier full   默认全量 `-t:Rebuild` + std 全部步骤：发布前干净重建与警告基线门禁。
# ── 两条半边 + auto 自动路由 ──────────────────────────────────────────────────
#
#   -Subset host  本体骨架：宿主构建 + 布局门禁 + 宿主套件（+ perf/std/full 下的 Perf & GC gate）。
#   -Subset acr   职业内容：直接构建 `acr/AEAssist.ACR.sln`（自动编其依赖的 13 个宿主工程，跳过 9 个宿主专属工程，
#                 且传 `-p:GenerateTimelineApiDocs=false`）+ Timeline 校验 + ACR 套件 + Verify ACR（+ Benchmark）。
#   -Subset all   两边都跑（默认，兼容旧调用；先编宿主再增量编 ACR，避免重复 Rebuild 宿主工程）。
#   -Subset auto  按 git diff 自动路由（docs/md 仅跑适用轻量静态检查；
#                 纯 `data/packs/**` 走 content-pack-only 窄跑（宿主 + ACR 两侧内容包校验；全量迁移后唯一运行时内容根）；
#                 纯作者规划源 `acr/config/timelines/{tools,plans}/**` 走 timeline-only 窄跑（ACR 套件 + 规划源检查 + 两侧包校验）；
#                 host-only → host；acr/timeline-only → acr；
#                 全局构建触发文件如 Directory.Build.*/Analyzers/Contracts/Jobs/*.sln → all；`-Tier full` 不窄化）。
#   -Changed      `-Subset auto -Incremental` 的快捷开关（若未显式指定 `-Subset`）。
#   -BaseRef      指定 `-Subset auto` 的 git diff 基准（默认 `HEAD` 并包含未跟踪文件）。
#   -Incremental  强制增量构建（跳过 `-t:Rebuild`）；-Rebuild 强制 `-t:Rebuild`；-NoBuild 跳过编译直跑测试。
param(
    [ValidateSet('quick', 'perf', 'std', 'full')]
    [string]$Tier = 'std',
    [ValidateSet('host', 'acr', 'all', 'auto')]
    [string]$Subset = 'all',
    [switch]$Changed,
    [string]$BaseRef = '',
    [switch]$Incremental,
    [switch]$Rebuild,
    [switch]$NoBuild,
    # 仅用于路由验证/复现：逗号或换行分隔的变更文件列表，覆盖 git diff 探测（不写盘、不改工作区）。
    [Alias('ChangedFiles')]
    [string[]]$ChangedFileProbe = @()
)

$ErrorActionPreference = 'Continue'
# 所有相对路径以仓库根为基准（脚本位于 tools/gate/）。
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
Set-Location $repoRoot

if (($Rebuild -and $Incremental) -or ($Rebuild -and $NoBuild) -or ($Incremental -and $NoBuild)) {
    Write-Host 'ERROR: -Rebuild, -Incremental, and -NoBuild are mutually exclusive.' -ForegroundColor Red
    exit 1
}

# 解析有效 Subset 与构建模式（避免对强类型参数名做不同大小写的局部赋值）。
$effectiveSubset = $Subset
if ($Changed -and -not $PSBoundParameters.ContainsKey('Subset')) {
    $effectiveSubset = 'auto'
}

$buildMode = if ($NoBuild) {
    'no-build'
} elseif ($Rebuild) {
    'rebuild'
} elseif ($Incremental) {
    'incremental'
} elseif ($Changed) {
    'incremental'
} elseif ($Tier -eq 'full') {
    'rebuild'
} else {
    'incremental'
}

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

function Resolve-AutoScope([string]$diffBase) {
    $diffTarget = if ([string]::IsNullOrWhiteSpace($diffBase)) { 'HEAD' } else { $diffBase }
    $fileSet = New-Object System.Collections.Generic.HashSet[string]([System.StringComparer]::OrdinalIgnoreCase)
    if ($ChangedFileProbe.Count -gt 0) {
        foreach ($entry in $ChangedFileProbe) {
            foreach ($item in @($entry -split '[,\r\n]+')) {
                $norm = ($item -as [string]).Trim().Replace('\', '/')
                if ($norm) { [void]$fileSet.Add($norm) }
            }
        }
        $diffTarget = 'probe'
    } else {
        $global:LASTEXITCODE = 0
        $diffLines = @(git diff --name-only $diffTarget 2>$null)
        if ($LASTEXITCODE -ne 0) {
            return [pscustomobject]@{
                Subset = 'all'
                RunPsCheck = $true
                RunUiCopy = $true
                Narrow = ''
                Reason = "git diff '$diffTarget' failed; falling back to all"
            }
        }
        foreach ($line in $diffLines) {
            $norm = ($line -as [string]).Trim().Replace('\', '/')
            if ($norm) { [void]$fileSet.Add($norm) }
        }
        if ([string]::IsNullOrWhiteSpace($diffBase)) {
            $untracked = @(git ls-files --others --exclude-standard 2>$null)
            foreach ($line in $untracked) {
                $norm = ($line -as [string]).Trim().Replace('\', '/')
                if ($norm) { [void]$fileSet.Add($norm) }
            }
        }
    }
    if ($fileSet.Count -eq 0) {
        return [pscustomobject]@{
            Subset = 'none'
            RunPsCheck = $false
            RunUiCopy = $false
            Narrow = ''
            Reason = "no changed files vs '$diffTarget'"
        }
    }

    # 纯内容包变更（data/packs/**，不含 md）：content-pack-only 窄跑，两侧分别校验索引与分层绑定（含 axis/forecast）。
    $packDataFiles = @($fileSet | Where-Object { $_ -like 'data/packs/*' -and $_ -notmatch '\.md$' })
    $effectiveNonPack = @($fileSet | Where-Object {
            $_ -notlike 'data/packs/*' -and
            $_ -notmatch '(^docs/|^openspec/|^acr/docs/|^acr/openspec/|\.md$)' -and
            $_ -notmatch '^(tools/check-ui-copy(\.test)?\.mjs|tools/gate/check-powershell\.ps1)$'
        })
    if ($packDataFiles.Count -gt 0 -and $effectiveNonPack.Count -eq 0) {
        return [pscustomobject]@{
            # Subset=all：-Tier full 时窄跑被关闭后会走全量两侧构建与两侧内容包校验，不会漏掉 ACR 侧的 --pack。
            Subset = 'all'
            RunPsCheck = $true
            RunUiCopy = $false
            Narrow = 'content-pack-only'
            Reason = "content-pack-only changes ($($packDataFiles.Count) file(s) vs '$diffTarget')"
        }
    }

    $hasGlobal = $false
    $hasHost = $false
    $hasAcr = $false
    $hasTimeline = $false
    $hasOtherThanTimeline = $false
    $runPs = $false
    $runUi = $false
    $globalSample = ''

    foreach ($p in $fileSet) {
        if ($p -match '^(tools/|\.agents/scripts/|\.agents/skills/).*\.ps1$') { $runPs = $true }
        if ($p -match '^(src/AEAssist4/Config/loc/.*\.json|acr/src/[^/]+/loc/.*\.json|templates/.*/loc/.*\.json|tools/check-ui-copy(\.test)?\.mjs|src/AEAssist4/.*\.cs)$') {
            $runUi = $true
        }

        # 文档 / openspec / Markdown 不触发编译与测试。
        if ($p -match '(^docs/|^openspec/|^acr/docs/|^acr/openspec/|\.md$)') {
            continue
        }
        # 纯静态脚本校验文件本身不触发 .NET 编译。
        if ($p -match '^(tools/check-ui-copy(\.test)?\.mjs|tools/gate/check-powershell\.ps1)$') {
            continue
        }

        # 全局构建触发器 → all。
        if ($p -match '^(Directory\.Build\.(props|targets)|Directory\.Packages\.props|\.editorconfig|global\.json|NuGet\.config|AEAssist4\.sln|AEAssist4\.Headless\.slnf|acr/AEAssist\.ACR\.sln|acr/Directory\.Build\.(props|targets))$' -or
            $p -match '^(src/AEAssist4\.Analyzers/|src/AEAssist4\.CombatRoutine\.Contracts/|src/AEAssist4\.ContentPacks/|src/AEAssist4\.Jobs/)') {
            $hasGlobal = $true
            $hasOtherThanTimeline = $true
            if (-not $globalSample) { $globalSample = $p }
            continue
        }

        # 内容包与其它代码混合变更：保守回退为 all（两侧工具都会构建，再跑两侧内容包校验）。
        if ($p -match '^data/packs/') {
            $hasGlobal = $true
            $hasOtherThanTimeline = $true
            if (-not $globalSample) { $globalSample = $p }
            continue
        }

        # 作者规划源根（tools/plans/guides/reports/fights.*）→ acr (timeline-only 候选；纯此目录时) 。
        if ($p -match '^acr/config/timelines/') {
            $hasAcr = $true
            $hasTimeline = $true
            continue
        }

        # 其余 ACR / 时间轴夹具 / 外部 ACR 模板 → acr。
        if ($p -match '^(acr/|templates/ExternalAcr/|test/AEAssist4\.Simulation/Schedules/)') {
            $hasAcr = $true
            $hasOtherThanTimeline = $true
            continue
        }

        # 其余宿主 / 宿主测试 / 宿主工具 → host。
        if ($p -match '^(src/AEAssist4/|src/AEAssist4\.(ImGuiEx|CombatReplay\.Core|Scripting|Mechanics|DutyFlow)/|test/AEAssist4\.(CombatRoutine|NativeLayout|Mechanics|DutyFlow|DutyDataGen)\.Tests/|test/AEAssist4\.Simulator/|tools/AEAssist4\.)') {
            $hasHost = $true
            $hasOtherThanTimeline = $true
            continue
        }

        # 共享模拟基础设施或未知文件：保守回退为 all。
        if ($p -match '^test/AEAssist4\.(Simulation|Simulator\.Mocks|HostTestKit)/') {
            $hasGlobal = $true
            $hasOtherThanTimeline = $true
            if (-not $globalSample) { $globalSample = $p }
            continue
        }
        if ($p -match '^(tools/|\.agents/scripts/|\.agents/skills/)') {
            continue
        }
        $hasGlobal = $true
        $hasOtherThanTimeline = $true
        if (-not $globalSample) { $globalSample = $p }
    }

    if ($hasGlobal) {
        return [pscustomobject]@{
            Subset = 'all'
            RunPsCheck = ($runPs -or $true)
            RunUiCopy = ($runUi -or $true)
            Narrow = ''
            Reason = "global trigger '$globalSample' ($($fileSet.Count) file(s) vs '$diffTarget')"
        }
    }
    if ($hasHost -and $hasAcr) {
        return [pscustomobject]@{
            Subset = 'all'
            RunPsCheck = $runPs
            RunUiCopy = $runUi
            Narrow = ''
            Reason = "both host and acr files changed ($($fileSet.Count) file(s) vs '$diffTarget')"
        }
    }
    if ($hasHost) {
        return [pscustomobject]@{
            Subset = 'host'
            RunPsCheck = $runPs
            RunUiCopy = $runUi
            Narrow = ''
            Reason = "host-only changes ($($fileSet.Count) file(s) vs '$diffTarget')"
        }
    }
    if ($hasTimeline -and -not $hasOtherThanTimeline) {
        return [pscustomobject]@{
            Subset = 'acr'
            RunPsCheck = $runPs
            RunUiCopy = $runUi
            Narrow = 'timeline-only'
            Reason = "timeline-only changes ($($fileSet.Count) file(s) vs '$diffTarget')"
        }
    }
    if ($hasAcr) {
        return [pscustomobject]@{
            Subset = 'acr'
            RunPsCheck = $runPs
            RunUiCopy = $runUi
            Narrow = ''
            Reason = "acr/timeline-only changes ($($fileSet.Count) file(s) vs '$diffTarget')"
        }
    }
    return [pscustomobject]@{
        Subset = 'none'
        RunPsCheck = $runPs
        RunUiCopy = $runUi
        Narrow = ''
        Reason = "docs/static-only changes ($($fileSet.Count) file(s) vs '$diffTarget')"
    }
}

$resolvedSubset = $effectiveSubset
$runPsCheck = $true
$runUiCopy = $true
$narrowMode = ''
$autoReason = 'explicit'

if ($effectiveSubset -eq 'auto') {
    $autoScope = Resolve-AutoScope $BaseRef
    $resolvedSubset = $autoScope.Subset
    $runPsCheck = $autoScope.RunPsCheck
    $runUiCopy = $autoScope.RunUiCopy
    $autoReason = $autoScope.Reason
    if ($Tier -ne 'full') {
        $narrowMode = $autoScope.Narrow
    }
}

# 内容包索引/预报/旧轴：两侧独立校验（宿主 DutyDataGen validate-pack + ACR Timeline validate --pack）。
# 构建与 staging 阶段支持通过 `stage-dev-timelines.ps1 -GenerateIndex` / `DutyDataGen index --pack <dir> --if-stale` 按需增量生成索引；
# 若源码未提交索引（`pack.json` 缺失），可用 `node tools/check-pack-hashes.mjs --allow-unindexed-source` 跳过源码哈希检查，并在发布前校验已 staging 的索引。
# 仅当官方索引存在且本轮涉及 acr/all 或窄跑（content-pack-only/timeline-only）时执行。
$contentPackPath = 'data/packs/_official'
$hasOfficialPackIndex = Test-Path -LiteralPath (Join-Path $repoRoot "$contentPackPath/pack.json")
$runPackValidate = $hasOfficialPackIndex -and (
    $narrowMode -in @('content-pack-only', 'timeline-only') -or
    $resolvedSubset -in @('acr', 'all'))

$narrowLabel = if ($narrowMode) { " Narrow=$narrowMode" } else { '' }
$planMsg = "Gate plan: Tier=$Tier Subset=$resolvedSubset BuildMode=$buildMode$narrowLabel Reason=$autoReason"
Write-Host $planMsg -ForegroundColor Cyan
Append-Log $planMsg

# 第 0 条：PowerShell AST 静态门禁（毫秒级，在编译之前拦下语法与作用域陷阱）。
if ($runPsCheck) {
    Step 'PowerShell AST gate' { powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'check-powershell.ps1') }
} else {
    Write-Host ("{0,-32} skipped (auto)" -f 'PowerShell AST gate')
    Append-Log '=== END PowerShell AST gate exit=0 seconds=0 (skipped, auto) ==='
}

# 第 0.5 条：UI 文案规范门禁（毫秒级，拦截缺键、占位符不一致、禁用术语、冗余套话与超长文本）。
if ($runUiCopy) {
    Step 'UI copy gate' { node (Join-Path $repoRoot 'tools\check-ui-copy.mjs') }
} else {
    Write-Host ("{0,-32} skipped (auto)" -f 'UI copy gate')
    Append-Log '=== END UI copy gate exit=0 seconds=0 (skipped, auto) ==='
}

if ($resolvedSubset -eq 'none') {
    Write-Host ''
    Write-Host 'No code changes requiring build/tests; skipping compilation and test suites.' -ForegroundColor Green
    $results | Format-Table -AutoSize | Out-String | Write-Host
    Append-Log ($results | Format-Table -AutoSize | Out-String)
    exit ($(if ($script:failed) { 1 } else { 0 }))
}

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

# ── 纯 data/packs/** 窄跑：两侧工具分别校验索引（validate-pack）与分层/预报/旧轴（validate --pack），跳过全量测试与布局门禁 ──
if ($narrowMode -eq 'content-pack-only') {
    $dutyGenDll = Join-Path $repoRoot 'Output\Tools\DutyDataGen\AEAssist4.DutyDataGen.dll'
    $validatorDll = Join-Path $repoRoot 'Output\Tools\Timeline.Validator\AEAssist4.Timeline.Validator.dll'
    $missingTools = @()
    if (-not (Test-Path -LiteralPath $dutyGenDll -PathType Leaf)) { $missingTools += 'tools/AEAssist4.DutyDataGen/AEAssist4.DutyDataGen.csproj' }
    if (-not (Test-Path -LiteralPath $validatorDll -PathType Leaf)) { $missingTools += 'acr/tools/AEAssist4.Timeline.Validator/AEAssist4.Timeline.Validator.csproj' }
    if ($missingTools.Count -gt 0) {
        if ($buildMode -eq 'no-build') {
            Write-Host 'ERROR: content-pack validator binaries missing under -NoBuild.' -ForegroundColor Red
            exit 1
        }
        foreach ($toolProj in $missingTools) {
            $toolArgs = @('build', $toolProj, '-c', 'Release', '-p:Platform=x64')
            if ($buildMode -eq 'rebuild') { $toolArgs += '-t:Rebuild' }
            Step "Build $(Split-Path -Leaf (Split-Path -Parent $toolProj))" { dotnet @toolArgs }
        }
        if ($script:failed) {
            Write-Host ''
            Write-Host 'Build failed; skipping content-pack validation.' -ForegroundColor Red
            $results | Format-Table -AutoSize | Out-String | Write-Host
            exit 1
        }
    } else {
        Write-Host ("{0,-32} skipped (content-pack-only, binaries present)" -f 'Build content-pack tools')
        Append-Log '=== END Build content-pack tools exit=0 seconds=0 (skipped, content-pack-only, binaries present) ==='
    }

    Step 'ContentPack validate-pack' { dotnet $dutyGenDll validate-pack --pack data/packs/_official }
    Step 'Duty data validate' { dotnet $dutyGenDll validate --data data/packs/_official --strict-warnings }
    Step 'Timeline pack validate' { dotnet $validatorDll validate --level=all --pack data/packs/_official }

    Write-Host ("{0,-32} skipped (Narrow=content-pack-only)" -f 'Host/ACR test suites')
    Append-Log '=== END Host/ACR test suites exit=0 seconds=0 (skipped, Narrow=content-pack-only) ==='
    Write-Host ''
    $results | Format-Table -AutoSize | Out-String | Write-Host
    Append-Log ($results | Format-Table -AutoSize | Out-String)
    exit ($(if ($script:failed) { 1 } else { 0 }))
}

$runHost = $resolvedSubset -in @('host', 'all')
$runAcr = $resolvedSubset -in @('acr', 'all')

# 第 1 条：宿主构建。**`-p:Platform=x64` 不能省**：bin/ 下可能同时有 bin/Release 与 bin/x64/Release。
# 仅 `-Tier full` 或显式 `-Rebuild` 时传 `-t:Rebuild`；`-Subset acr` 跳过 AEAssist4.sln，直接编 acr/AEAssist.ACR.sln。
if ($narrowMode -eq 'timeline-only') {
    $validatorDll = Join-Path $repoRoot 'Output\Tools\Timeline.Validator\AEAssist4.Timeline.Validator.dll'
    $acrTestsDll = Join-Path $repoRoot 'acr\test\AEAssist4.CombatRoutine.AcrTests\bin\x64\Release\AEAssist4.CombatRoutine.AcrTests.dll'
    if (($buildMode -eq 'no-build') -or ((Test-Path -LiteralPath $validatorDll -PathType Leaf) -and (Test-Path -LiteralPath $acrTestsDll -PathType Leaf))) {
        $skipReason = if ($buildMode -eq 'no-build') { 'BuildMode=no-build' } else { 'timeline-only, binaries present' }
        Write-Host ("{0,-32} skipped ($skipReason)" -f 'Build ACR')
        Append-Log "=== END Build ACR exit=0 seconds=0 (skipped, $skipReason) ==="
    } else {
        $acrBuildArgs = @('build', 'acr/AEAssist.ACR.sln', '-c', 'Release', '-p:Platform=x64', '-p:GenerateTimelineApiDocs=false')
        if ($buildMode -eq 'rebuild') { $acrBuildArgs += '-t:Rebuild' }
        Step 'Build ACR' { dotnet @acrBuildArgs }
    }
} elseif ($buildMode -eq 'no-build') {
    Write-Host ("{0,-32} skipped (BuildMode=no-build)" -f 'Build')
    Append-Log '=== END Build exit=0 seconds=0 (skipped, BuildMode=no-build) ==='
} else {
    if ($runHost) {
        $hostBuildArgs = @('build', 'AEAssist4.sln', '-c', 'Release', '-p:Platform=x64')
        if ($buildMode -eq 'rebuild') { $hostBuildArgs += '-t:Rebuild' }
        Step 'Build host' { dotnet @hostBuildArgs }
    }

    # 第 2 条：ACR 半边。
    # 若本轮已编过宿主且为 rebuild，这里不再传 -t:Rebuild，避免经 ProjectReference 把宿主工程重复 Rebuild 一遍；
    # 若为 `-Subset acr`（未编 AEAssist4.sln），则直接编 acr/AEAssist.ACR.sln（它会自动编所需的 13 个宿主工程并跳过 9 个宿主专属工程）。
    if ($runAcr) {
        $acrBuildArgs = @('build', 'acr/AEAssist.ACR.sln', '-c', 'Release', '-p:Platform=x64', '-p:GenerateTimelineApiDocs=false')
        if ((-not $runHost) -and ($buildMode -eq 'rebuild')) { $acrBuildArgs += '-t:Rebuild' }
        Step 'Build ACR' { dotnet @acrBuildArgs }
    }
}

if ($script:failed) {
    Write-Host ''
    Write-Host 'Build failed; skipping every downstream step (same fail-fast as CI).' -ForegroundColor Red
    $results | Format-Table -AutoSize | Out-String | Write-Host
    exit 1
}

# 第 2.2 条：内容包索引与分层校验（宿主 validate-pack + ACR validate --pack，两侧独立）。
if ($runPackValidate) {
    $packDutyDll = Join-Path $repoRoot 'Output\Tools\DutyDataGen\AEAssist4.DutyDataGen.dll'
    $packValidatorDll = Join-Path $repoRoot 'Output\Tools\Timeline.Validator\AEAssist4.Timeline.Validator.dll'
    $packToolsToBuild = @()
    if (-not (Test-Path -LiteralPath $packDutyDll -PathType Leaf)) { $packToolsToBuild += 'tools/AEAssist4.DutyDataGen/AEAssist4.DutyDataGen.csproj' }
    if (-not (Test-Path -LiteralPath $packValidatorDll -PathType Leaf)) { $packToolsToBuild += 'acr/tools/AEAssist4.Timeline.Validator/AEAssist4.Timeline.Validator.csproj' }
    if ($packToolsToBuild.Count -gt 0) {
        if ($buildMode -eq 'no-build') {
            Write-Host 'ERROR: content-pack validator binaries missing under -NoBuild.' -ForegroundColor Red
            exit 1
        }
        Step 'Build content-pack tools' {
            foreach ($toolProj in $packToolsToBuild) {
                dotnet build $toolProj -c Release -p:Platform=x64
                if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
            }
        }
        if ($script:failed) {
            Write-Host ''
            Write-Host 'content-pack tools build failed; skipping content-pack validation.' -ForegroundColor Red
            $results | Format-Table -AutoSize | Out-String | Write-Host
            exit 1
        }
    }
    Step 'ContentPack validate-pack' { dotnet $packDutyDll validate-pack --pack data/packs/_official }
    Step 'Duty data validate' { dotnet $packDutyDll validate --data data/packs/_official --strict-warnings }
    Step 'Timeline pack validate' { dotnet $packValidatorDll validate --level=all --pack data/packs/_official }
    if ($script:failed) {
        Write-Host ''
        Write-Host 'Content-pack validation failed; skipping downstream steps.' -ForegroundColor Red
        $results | Format-Table -AutoSize | Out-String | Write-Host
        exit 1
    }
}

# 第 2.5 条：批量导出 timeline-api.{json,md}（取代 23 个工程各自的 Build 后触发；4 个 AcrTests 断言其存在）。
# `-NoBuild` 模式下仅当目标文档缺失时才补跑一次。
if ($runAcr -and $Tier -ne 'perf') {
    $needExportApi = ($buildMode -ne 'no-build') -and ($narrowMode -ne 'timeline-only')
    if (-not $needExportApi) {
        foreach ($jobPkg in @('AstrologianAI', 'DancerAI', 'DragoonAI', 'ReaperAI')) {
            $pkgDir = Join-Path $repoRoot "Output\Release\ACR\$jobPkg"
            if (-not (Test-Path -LiteralPath (Join-Path $pkgDir 'timeline-api.json') -PathType Leaf) -or
                -not (Test-Path -LiteralPath (Join-Path $pkgDir 'timeline-api.md') -PathType Leaf)) {
                $needExportApi = $true
                break
            }
        }
    }
    if ($needExportApi) {
        Step 'Export timeline API docs' {
            dotnet exec Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll export-api --acr-dir Output/Release/ACR
        }
        if ($script:failed) {
            Write-Host ''
            Write-Host 'export-api failed; skipping downstream steps.' -ForegroundColor Red
            $results | Format-Table -AutoSize | Out-String | Write-Host
            exit 1
        }
    } else {
        Write-Host ("{0,-32} skipped (present, no-build)" -f 'Export timeline API docs')
        Append-Log '=== END Export timeline API docs exit=0 seconds=0 (skipped, present, no-build) ==='
    }
}

# 第 1.5 条：插件打包输出目录布局与卫生门禁（仅宿主侧检查，核对扁平 AEAssist4.dll、清单、deps.json、图标及 DutyDataGen.Lumina.dll）。
if ($runHost) {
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
        if (-not (Test-Path -LiteralPath (Join-Path $repoRoot 'artifacts\bin\DutyDataGen.Lumina\AEAssist4.DutyDataGen.Lumina.dll') -PathType Leaf)) {
            $layoutViolations.Add('artifacts/bin/DutyDataGen.Lumina: missing AEAssist4.DutyDataGen.Lumina.dll')
        }
        if ($layoutViolations.Count -gt 0) {
            throw ("Plugin output packaging layout hygiene violations:`n" + ($layoutViolations -join "`n"))
        }
        'Output/Release/AEAssist4 layout OK (AEAssist4.dll, AEAssist4.json, AEAssist4.deps.json, images/icon.png, DutyDataGen.Lumina.dll; no legacy Core/AEAssist4.dll, AEAssist4.Loader.*, or *.log).'
    }
}

New-Item -ItemType Directory -Force -Path $parallelDir | Out-Null

# ── 第一组：只依赖 Build 产物的并行判据（含 Verify ACR），彼此无共享可写状态 ─────────
$group = @()

if ($Tier -ne 'perf') {
    if ($runAcr) {
        $group += StartGateProcess 'Timeline schema verify' 'dotnet' @(
            'Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll', '--dir', 'test/AEAssist4.Simulation/Schedules')
        $group += StartGateProcess 'Timeline sync overrides' 'python' @(
            'acr/config/timelines/tools/apply-sync-overrides.py', '--check')
        $group += StartGateProcess 'Timeline sync override tests' 'python' @(
            'acr/config/timelines/tools/test_apply_sync_overrides.py')
        $group += StartGateProcess 'Timeline pos-plan audit' 'python' @(
            'acr/config/timelines/tools/audit_pos_matrix.py', '--slug', 'm10s')
        $group += StartGateProcess 'Timeline audit-legacy tests' 'python' @(
            'acr/config/timelines/tools/test_audit_legacy.py')

        # 分片跑：run-tests.ps1 用 xunit v3 进程内 runner 按类/方法切多进程。
        # 单进程 `-automated` 串行是旧路径，只在排查分片问题时用 -Shards 1。
        $acrTestArgs = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Join-Path $repoRoot '.agents/scripts/run-tests.ps1'),
            '-Dll', 'acr/test/AEAssist4.CombatRoutine.AcrTests/bin/x64/Release/AEAssist4.CombatRoutine.AcrTests.dll')
        # timeline-only 窄跑仅执行 *Baseline*,*Timeline* 类，跳过无关 23 职业 CombatRunTests 与 LevelSyncMatrixTests。
        if ($narrowMode -eq 'timeline-only') { $acrTestArgs += @('-Class', '*Baseline*,*Timeline*') }
        # quick 档跳 `suite=slow`（23 个策略基准类 + Timeline L4/Studio 重例，~25% 时长）；std/full 全跑。
        if ($Tier -eq 'quick') { $acrTestArgs += @('-TraitNot', 'suite=slow') }
        $acrTestLabel = if ($narrowMode -eq 'timeline-only') { 'Test ACR (timeline)' } else { 'Test ACR' }
        $group += StartGateProcess $acrTestLabel 'powershell' $acrTestArgs

        # Verify ACR 仅依赖构建产物，移入第一组与测试并行执行（quick 档与 timeline-only 窄跑跳过）。
        if ($Tier -in @('std', 'full') -and $narrowMode -ne 'timeline-only') {
            $group += StartGateProcess 'Verify ACR' 'dotnet' @(
                'Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll', 'verify-acr', '--acr=BardAI', '--duration-sec=10')
        }
    }

    if ($runHost) {
        # 标准与完整门禁下将全部 gate=perf 性能测试放到后续步骤串行执行，避免与分片测试互相干扰。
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

# ── Perf & GC gate：宿主零分配 / 复杂度 / ALC 门禁（非 quick 档串行跑，防并发 GC 干扰） ──
if ($Tier -in @('perf', 'std', 'full') -and $runHost) {
    Step 'Perf & GC gate' {
        dotnet test/AEAssist4.CombatRoutine.Tests/bin/x64/Release/AEAssist4.CombatRoutine.Tests.dll -trait gate=perf -automated -noColor
        if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
        dotnet test/AEAssist4.NativeLayout.Tests/bin/x64/Release/AEAssist4.NativeLayout.Tests.dll -trait gate=perf -automated -noColor
    }
} elseif ($runHost) {
    Write-Host ("{0,-32} skipped (Tier={1})" -f 'Perf & GC gate', $Tier)
    Append-Log "=== END Perf & GC gate exit=0 seconds=0 (skipped, Tier=$Tier) ==="
}

# ── Benchmark：perf/std/full 均跑权威全量档（10k/100k 帧），串行避免并发 GC 噪声；仅 quick 与 timeline-only 跳过 ──
if ($Tier -in @('perf', 'std', 'full') -and $runAcr -and $narrowMode -ne 'timeline-only') {
    Step 'Benchmark gate' { dotnet acr/test/AEAssist4.CombatRoutine.Benchmarks/bin/x64/Release/AEAssist4.CombatRoutine.Benchmarks.dll --output artifacts/CombatRoutineBenchmarks }
} else {
    $benchSkipReason = if ($narrowMode -eq 'timeline-only') { 'Narrow=timeline-only' } else { "Tier=$Tier" }
    Write-Host ("{0,-32} skipped ($benchSkipReason)" -f 'Benchmark gate')
    Append-Log "=== END Benchmark gate exit=0 seconds=0 (skipped, $benchSkipReason) ==="
}

Write-Host ''
$results | Format-Table -AutoSize | Out-String | Write-Host
Append-Log ($results | Format-Table -AutoSize | Out-String)

exit ($(if ($script:failed) { 1 } else { 0 }))
