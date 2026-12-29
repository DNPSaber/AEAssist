<#
.SYNOPSIS
  Agent 用的"改完就验"入口：按改动推断最小构建/测试集合，输出精简摘要，完整日志落盘。

.DESCRIPTION
  默认（-Scope auto）：取 `git diff HEAD` + 未跟踪文件 → 归属到最近的 *.csproj →
    · 选出覆盖这些工程的测试工程（宿主 Tests / AcrTests / Fidelity，按 ProjectReference 传递闭包判断）；
    · 测试工程闭包覆盖不到的工程（工具、Simulator、Benchmarks…）单独构建；
    · 构建（-v:q，只回显错误）→ 运行 xunit v3 进程内 runner（本机 VSTest testhost 会因权限失败，不用 dotnet test）。
  改到 Directory.Build.props / .editorconfig / Analyzers 等全局输入时，自动升级为 all。
  屏幕输出控制在 ~40 行；完整构建/测试日志写到 artifacts/agent-logs/。

.EXAMPLE
  powershell -NoProfile -File .agents/scripts/verify.ps1                       # 按改动自动推断
  powershell -NoProfile -File .agents/scripts/verify.ps1 -Scope host -Class AEAssist4.CombatRoutine.Tests.AttemptLedgerTests
  powershell -NoProfile -File .agents/scripts/verify.ps1 -Project acr/tools/AEAssist4.Timeline.Validator -NoTest
  powershell -NoProfile -File .agents/scripts/verify.ps1 -Full                 # 收尾门禁 = tools/gate/gate-run.ps1 -Tier quick
#>
[CmdletBinding()]
param(
    [ValidateSet('auto', 'host', 'acr', 'all')]
    [string]$Scope = 'auto',
    [string[]]$Project = @(),
    [string]$Class = '',
    [string]$Method = '',
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Debug',
    [switch]$NoTest,
    [switch]$Full,
    # 跳 `suite=slow`（23 个策略基准类 + Timeline L4/Studio 重例）：内循环再快 ~25%。
    [switch]$Fast,
    # 关掉「只改某个职业定义/职业策略包就只跑该职业测试」的收窄，跑 ACR 全量。
    [switch]$AllTests,
    # 透传给 run-tests.ps1 的分片数（0 = 自动）。
    [int]$Shards = 0,
    [int]$MaxLines = 25,
    # 仅用于路由验证/复现：用逗号或换行分隔的变更文件列表覆盖 git diff 探测（不写盘、不改工作区）。
    # 显式 -Scope 时仍追加这些路径用于数据/内容包检查路由。参数别名 -ChangedFiles 兼容外部调用。
    # 注意：不能直接叫 $ChangedFiles——PowerShell 变量大小写不敏感，会与局部 $changedFiles 冲突并被强制转成 string[]。
    [Alias('ChangedFiles')]
    [string[]]$ChangedFileProbe = @()
)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
Set-Location $root
$logDir = Join-Path $root 'artifacts\agent-logs'
New-Item -ItemType Directory -Force -Path $logDir | Out-Null
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$swAll = [Diagnostics.Stopwatch]::StartNew()

if ($Full) {
    $tier = if ($Configuration -eq 'Release') { 'std' } else { 'quick' }
    Write-Host "full gate -> tools/gate/gate-run.ps1 -Tier $tier -Subset all (Release)"
    & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root 'tools\gate\gate-run.ps1') -Tier $tier -Subset all 2>&1 |
        Select-Object -Last 30
    exit $LASTEXITCODE
}

function Rel([string]$p) { $p.Substring($root.Length + 1).Replace('\', '/') }

# ── 工程图：ProjectReference 传递闭包 ───────────────────────────────────────
$allProj = @(git ls-files '*.csproj' 2>$null) + @(git ls-files --others --exclude-standard -- '*.csproj' 2>$null) |
    Where-Object { $_ -and (Test-Path $_) } | Sort-Object -Unique | ForEach-Object { (Resolve-Path $_).Path }
$refs = @{}
foreach ($p in $allProj) {
    $dir = Split-Path $p -Parent
    [xml]$x = Get-Content $p -Raw
    $refs[$p] = @($x.SelectNodes('//ProjectReference') | ForEach-Object {
            [IO.Path]::GetFullPath((Join-Path $dir $_.Include))
        })
}
function Closure([string]$p) {
    $seen = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
    $stack = New-Object System.Collections.Stack
    $stack.Push($p)
    while ($stack.Count -gt 0) {
        $c = $stack.Pop()
        if ($seen.Add($c) -and $refs.ContainsKey($c)) { foreach ($r in $refs[$c]) { $stack.Push($r) } }
    }
    return $seen
}

$tests = [ordered]@{
    host        = Join-Path $root 'test\AEAssist4.CombatRoutine.Tests\AEAssist4.CombatRoutine.Tests.csproj'
    native      = Join-Path $root 'test\AEAssist4.NativeLayout.Tests\AEAssist4.NativeLayout.Tests.csproj'
    acr         = Join-Path $root 'acr\test\AEAssist4.CombatRoutine.AcrTests\AEAssist4.CombatRoutine.AcrTests.csproj'
    mechanics   = Join-Path $root 'test\AEAssist4.Mechanics.Tests\AEAssist4.Mechanics.Tests.csproj'
    dutyflow    = Join-Path $root 'test\AEAssist4.DutyFlow.Tests\AEAssist4.DutyFlow.Tests.csproj'
    dutydatagen = Join-Path $root 'test\AEAssist4.DutyDataGen.Tests\AEAssist4.DutyDataGen.Tests.csproj'
}
$closure = @{}
foreach ($k in $tests.Keys) { $closure[$k] = Closure $tests[$k] }

# ── 改动 → 工程 ────────────────────────────────────────────────────────────
function OwningProject([string]$file) {
    $dir = Split-Path (Join-Path $root $file) -Parent
    while ($dir -and $dir.Length -ge $root.Length) {
        $c = Get-ChildItem -Path $dir -Filter *.csproj -File -ErrorAction SilentlyContinue | Select-Object -First 1
        if ($c) { return $c.FullName }
        if ($dir -eq $root) { break }
        $dir = Split-Path $dir -Parent
    }
    return $null
}

$changedProj = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
$changedFiles = New-Object 'System.Collections.Generic.List[string]'
$global = $false
$probeFiles = @()
foreach ($entry in $ChangedFileProbe) {
    $probeFiles += @($entry -split '[,\r\n]+' | ForEach-Object { $_.Trim() } | Where-Object { $_ })
}
$probeFiles = @($probeFiles | Sort-Object -Unique)
if ($Project.Count -gt 0) {
    foreach ($p in $Project) {
        # 注意：PowerShell 变量名不区分大小写，不能叫 $full（会撞 [switch]$Full）。
        $projPath = (Resolve-Path $p).Path
        if (Test-Path $projPath -PathType Container) { $projPath = (Get-ChildItem $projPath -Filter *.csproj | Select-Object -First 1).FullName }
        [void]$changedProj.Add($projPath)
    }
} elseif ($Scope -eq 'auto') {
    if ($probeFiles.Count -gt 0) {
        $files = $probeFiles
    } else {
        # git 的 CRLF 告警走 stderr；PS 5.1 在 EAP=Stop 下会把原生 stderr 当成终止错误，这里临时放宽。
        $ErrorActionPreference = 'Continue'
        $files = @(git diff --name-only HEAD 2>$null) + @(git ls-files --others --exclude-standard 2>$null)
        $ErrorActionPreference = 'Stop'
        $files = $files | Where-Object { $_ } | Sort-Object -Unique
    }
    foreach ($f in $files) { [void]$changedFiles.Add($f) }
    foreach ($f in $files) {
        if ($f -match '(^|/)(Directory\.Build\.(props|targets)|Directory\.Packages\.props|\.editorconfig|global\.json|NuGet\.config)$' -or
            $f -like 'src/AEAssist4.Analyzers/*') { $global = $true; continue }
        if ($f -notmatch '\.(cs|csproj|props|targets|json|resx|xaml)$') { continue }
        $p = OwningProject $f
        if ($p) { [void]$changedProj.Add($p) }
    }
}
if ($probeFiles.Count -gt 0 -and -not ($Project.Count -eq 0 -and $Scope -eq 'auto')) {
    foreach ($f in $probeFiles) { if (-not $changedFiles.Contains($f)) { [void]$changedFiles.Add($f) } }
}

$runTests = New-Object System.Collections.Generic.List[string]
if ($global -or $Scope -eq 'all') { $runTests.AddRange([string[]]@('host', 'native', 'acr', 'mechanics', 'dutyflow', 'dutydatagen')) }
elseif ($Scope -eq 'host') {
    $runTests.Add('host')
    if (-not $Class -and -not $Method) { $runTests.Add('native') }
}
elseif ($Scope -eq 'acr') { $runTests.Add('acr') }
else {
    foreach ($k in $tests.Keys) {
        foreach ($p in $changedProj) {
            if ($closure[$k].Contains($p)) { if (-not $runTests.Contains($k)) { $runTests.Add($k) }; break }
        }
    }
}

# ── 非 csproj 内容/数据改动探测（Pack v2：data/packs/** + 作者规划源 acr/config/timelines/{tools,plans}）──
# 旧运行时根（独立 duties 目录与 timelines 基线目录）已退役，不再作为路由/必需路径。
$changedPackFiles = @($changedFiles | Where-Object { $_ -like 'data/packs/*' -and $_ -notmatch '\.md$' })
$changedForecastFiles = @($changedFiles | Where-Object { $_ -match '(^|/)forecast\.json$' -or $_ -match '(^|/)[^/]+\.forecast\.json$' })
$changedScheduleFiles = @($changedFiles | Where-Object { $_ -like 'test/AEAssist4.Simulation/Schedules/*' })
$changedAxisFiles = @($changedPackFiles | Where-Object {
        $_ -match '^data/packs/_official/duties/[^/]+/timeline/'
    })
$changedPlanningFiles = @($changedFiles | Where-Object {
        ($_ -notmatch '\.md$') -and (
            $_ -like 'acr/config/timelines/tools/*' -or
            $_ -like 'acr/config/timelines/plans/*' -or
            ($_ -like 'acr/config/timelines/*' -and $_ -match 'pos[-_]?plan|pos[-_]?evidence|evidence')
        )
    })
# 校时点覆盖表校验：工具/覆盖表自身变更，或基准副本轴（data/packs/_official/duties/*/timeline/encounter.json）变更时都要跑。
$timelineSyncTouched = @($changedFiles | Where-Object {
        $_ -like 'acr/config/timelines/tools/*' -or $_ -match 'sync-overrides' -or $_ -match '^data/packs/_official/duties/[^/]+/timeline/(?:encounter|forecast)\.json$'
    }).Count -gt 0
$timelineToolsTouched = @($changedFiles | Where-Object { $_ -like 'acr/config/timelines/tools/*' -or ($_ -like 'acr/config/timelines/*' -and $_ -match 'sync-overrides') }).Count -gt 0
$timelinePlanTouched = @($changedPlanningFiles | Where-Object {
        $_ -like 'acr/config/timelines/plans/*' -or $_ -match 'pos[-_]?plan|pos[-_]?evidence|evidence'
    }).Count -gt 0

# ── 内容包索引 / 预报 / 时间轴 / 规划源：增量分类与校验路由 ───────────────────
# `data/packs/**`：校验索引完整性（DutyDataGen validate-pack）与 Timeline 分层校验（--pack）。
# `forecast.json`：校验伴生 L1（validate --level=L1 --encounter 同目录 encounter.json）与 --pack 索引绑定。
# `data/packs/_official/duties/<dutyKey>/timeline/**`：逐文件 L1/L2 校验（索引面由 --pack 核对，排除出 DutyDataGen validate）。
# 作者规划源 `acr/config/timelines/tools/**`、`plans/**`（含 pos-plan/evidence）：校时点覆盖、工具单测、位置矩阵审计。
$packValidateDirs = New-Object System.Collections.Generic.List[string]
$packDutyFilters = @{}
foreach ($pf in $changedPackFiles) {
    if ($pf -match '^data/packs/([^/]+)/(.+)$') {
        $packDir = "data/packs/$($Matches[1])"
        $packRel = $Matches[2]
        if ((Test-Path -LiteralPath (Join-Path $packDir 'pack.json')) -and -not $packValidateDirs.Contains($packDir)) { $packValidateDirs.Add($packDir) }
        if ($packRel -match '^global/duties/') {
            if (-not $packDutyFilters.ContainsKey($packDir)) {
                $packDutyFilters[$packDir] = @{
                    Keys = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
                    ValidateAll = $false
                }
            }
            $packDutyFilters[$packDir].ValidateAll = $true
        } elseif ($packRel -match '^duties/([^/]+)/(.+)$') {
            $dutyKey = $Matches[1]
            $dutySub = $Matches[2]
            if ($dutySub -notmatch '^timeline/') {
                if (-not $packDutyFilters.ContainsKey($packDir)) {
                    $packDutyFilters[$packDir] = @{
                        Keys = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
                        ValidateAll = $false
                    }
                }
                [void]$packDutyFilters[$packDir].Keys.Add($dutyKey)
            }
        }
    }
}
$forecastParents = New-Object System.Collections.Generic.List[string]
foreach ($ff in $changedForecastFiles) {
    $parentEncounter = if ($ff -match '(^|/)forecast\.json$') {
        $ff -replace 'forecast\.json$', 'encounter.json'
    } else {
        $ff -replace '\.forecast\.json$', '.encounter.json'
    }
    if ((Test-Path -LiteralPath $parentEncounter) -and -not $forecastParents.Contains($parentEncounter)) { $forecastParents.Add($parentEncounter) }
}
$changedEncounterAxes = @($changedAxisFiles | Where-Object {
        $_ -match '^data/packs/_official/duties/[^/]+/timeline/encounter\.json$' -and (Test-Path -LiteralPath $_)
    })
$changedJobAxes = @($changedAxisFiles | Where-Object {
        $_ -match '^data/packs/_official/duties/[^/]+/timeline/jobs/[^/]+/[^/]+\.job\.json$' -and (Test-Path -LiteralPath $_)
    })
$runScheduleCheck = $changedScheduleFiles.Count -gt 0 -or $changedPlanningFiles.Count -gt 0
$hasDataChecks = $changedPackFiles.Count -gt 0 -or $changedForecastFiles.Count -gt 0 -or $changedPlanningFiles.Count -gt 0 -or $changedScheduleFiles.Count -gt 0 -or $timelineSyncTouched

# ── 窄范围自动收窄（Mechanics / DutyFlow / DutyDataGen；-AllTests 或显式 -Scope 关闭） ─
$mechanicsOnly = $false
$dutyFlowOnly = $false
$dutyDataGenOnly = $false
if (-not $AllTests -and -not $Class -and -not $global -and $Scope -eq 'auto' -and $changedProj.Count -gt 0) {
    $allMech = $true
    $allFlow = $true
    $allDataGen = $true
    foreach ($p in $changedProj) {
        $rel = Rel $p
        if ($rel -notin @('src/AEAssist4.Mechanics/AEAssist4.Mechanics.csproj', 'test/AEAssist4.Mechanics.Tests/AEAssist4.Mechanics.Tests.csproj')) { $allMech = $false }
        if ($rel -notin @('src/AEAssist4.DutyFlow/AEAssist4.DutyFlow.csproj', 'test/AEAssist4.DutyFlow.Tests/AEAssist4.DutyFlow.Tests.csproj')) { $allFlow = $false }
        if ($rel -notin @('tools/AEAssist4.DutyDataGen/AEAssist4.DutyDataGen.csproj', 'test/AEAssist4.DutyDataGen.Tests/AEAssist4.DutyDataGen.Tests.csproj')) { $allDataGen = $false }
    }
    $mechanicsOnly = $allMech
    $dutyFlowOnly = $allFlow
    $dutyDataGenOnly = $allDataGen
    if ($mechanicsOnly -and -not $runTests.Contains('mechanics')) { $runTests.Add('mechanics') }
    if ($dutyFlowOnly -and -not $runTests.Contains('dutyflow')) { $runTests.Add('dutyflow') }
    if ($dutyDataGenOnly -and -not $runTests.Contains('dutydatagen')) { $runTests.Add('dutydatagen') }
}

$knownJobs = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
foreach ($p in $allProj) {
    $rel = Rel $p
    if ($rel -match '^acr/src/AEAssist\.ACR\.([A-Za-z]+)AI/') { [void]$knownJobs.Add($Matches[1]) }
}

# 只改一个职业定义、对应职业策略包或对应职业测试时收窄套件：ACR 内循环从全量降到该职业的几十例；
# 若宿主侧仅改动了 `src/AEAssist4.Jobs/<Job>/`，同步将宿主测试收窄到职业事实相关测试类。
$jobHint = $null
$hostOnlyJobs = $false
if (-not $AllTests -and -not $Class -and -not $global -and $changedProj.Count -gt 0) {
    $jobs = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
    $scoped = $true
    $jobsProj = $false
    $acrTestsProj = $false
    $otherHostProj = $false
    foreach ($p in $changedProj) {
        $rel = Rel $p
        if ($rel -match '^acr/src/AEAssist\.ACR\.([A-Za-z]+)AI[/.]') { [void]$jobs.Add($Matches[1]) }
        elseif ($rel -match '^src/AEAssist4\.Jobs/AEAssist4\.Jobs\.csproj$') { $jobsProj = $true }
        elseif ($rel -match '^acr/test/AEAssist4\.CombatRoutine\.AcrTests/AEAssist4\.CombatRoutine\.AcrTests\.csproj$') { $acrTestsProj = $true }
        else {
            $scoped = $false
            if ($closure['host'].Contains($p)) { $otherHostProj = $true }
            break
        }
    }
    if ($scoped -and $jobsProj) {
        $jobsFiles = @($changedFiles | Where-Object { $_ -like 'src/AEAssist4.Jobs/*' -and $_ -match '\.(cs|csproj|props|targets|json|resx|xaml)$' })
        if ($jobsFiles.Count -eq 0) { $scoped = $false }
        foreach ($f in $jobsFiles) {
            if ($f -match '^src/AEAssist4\.Jobs/([A-Za-z]+)/' -and $knownJobs.Contains($Matches[1])) { [void]$jobs.Add($Matches[1]) }
            else { $scoped = $false; break }
        }
    }
    if ($scoped -and $acrTestsProj) {
        $acrTestFiles = @($changedFiles | Where-Object { $_ -like 'acr/test/AEAssist4.CombatRoutine.AcrTests/*' -and $_ -match '\.(cs|csproj|props|targets|json|resx|xaml)$' })
        if ($acrTestFiles.Count -eq 0) { $scoped = $false }
        foreach ($f in $acrTestFiles) {
            if ($f -match '^acr/test/AEAssist4\.CombatRoutine\.AcrTests/(?:([A-Za-z]+)/)?([A-Za-z]+)(?:CombatRun|StrategyBenchmark|PriorityRule|ControlAndDefensive|TimelineIntegration)[^/]*Tests(?:\.[^/]+)?\.cs$' -and $knownJobs.Contains($Matches[2])) {
                [void]$jobs.Add($Matches[2])
            } elseif ($f -match '^acr/test/AEAssist4\.CombatRoutine\.AcrTests/(?:.+/)?([^/]*Tests(?:\.[^/]+)?\.cs)$') {
                $fname = $Matches[1]
                $matched = @($knownJobs | Where-Object { $fname -match "(?i)$_" })
                if ($matched.Count -eq 1) { [void]$jobs.Add($matched[0]) }
                else { $scoped = $false; break }
            } else {
                $scoped = $false; break
            }
        }
    }
    if ($scoped -and $jobs.Count -eq 1) {
        $jobHint = @($jobs)[0]
        $hostOnlyJobs = $jobsProj -and -not $otherHostProj
    }
}

$buildList = New-Object System.Collections.Generic.List[string]
if ($NoTest) {
    $runTests.Clear()
    foreach ($p in $changedProj) {
        if (-not $buildList.Contains($p)) { $buildList.Add($p) }
    }
    if ($buildList.Count -eq 0) {
        if ($global -or $Scope -eq 'host' -or $Scope -eq 'all') {
            $hostProj = Join-Path $root 'src\AEAssist4\AEAssist4.csproj'
            if (Test-Path $hostProj) { $buildList.Add($hostProj) }
        }
        if ($global -or $Scope -eq 'acr' -or $Scope -eq 'all') {
            foreach ($p in $allProj) {
                if ((Rel $p) -match '^acr/src/AEAssist\.ACR\.[^/]+/[^/]+\.csproj$' -and -not $buildList.Contains($p)) {
                    $buildList.Add($p)
                }
            }
        }
    }
} else {
    foreach ($k in $runTests) { $buildList.Add($tests[$k]) }
    foreach ($p in $changedProj) {
        $covered = $false
        foreach ($k in $runTests) { if ($closure[$k].Contains($p)) { $covered = $true; break } }
        if (-not $covered -and -not $buildList.Contains($p)) { $buildList.Add($p) }
    }
}

# ── UI 文案校验（改到任一 loc JSON 或校验器，或 -Scope all 时立即检查） ──────
$runUiCopy = ($Scope -eq 'all') -or @($changedFiles | Where-Object {
        $_ -match '^(src/AEAssist4/Config/loc/.*\.json|acr/src/[^/]+/loc/.*\.json|templates/.*/loc/.*\.json|tools/check-ui-copy(\.test)?\.mjs)$'
    }).Count -gt 0
if ($runUiCopy) {
    $uiCopyOut = & node (Join-Path $root 'tools\check-ui-copy.mjs') 2>&1
    if ($LASTEXITCODE -ne 0) {
        $uiCopyOut | Select-Object -First $MaxLines | ForEach-Object { Write-Host $_ }
        exit $LASTEXITCODE
    }
    Write-Host ($uiCopyOut | Select-Object -Last 1)
}

if ($buildList.Count -eq 0 -and -not $hasDataChecks) {
    Write-Host 'verify: no C# project affected by current changes (docs/config only). Nothing to build.'
    Write-Host 'hint : -Scope host|acr|all or -Project <dir> to force.'
    exit 0
}

Write-Host ("verify: config={0} build=[{1}] test=[{2}]" -f $Configuration,
    $(if ($buildList.Count -gt 0) { ($buildList | ForEach-Object { [IO.Path]::GetFileNameWithoutExtension($_) }) -join ', ' } else { 'none' }),
    $(if ($NoTest) { 'skipped' } else { ($runTests -join ', ') }))
if ($hasDataChecks) {
    $routeParts = @()
    if ($packValidateDirs.Count -gt 0) { $routeParts += "pack=$($packValidateDirs -join ',')" }
    if ($changedForecastFiles.Count -gt 0) { $routeParts += "forecast=$($changedForecastFiles.Count)" }
    if ($changedAxisFiles.Count -gt 0) { $routeParts += "axis=$($changedAxisFiles.Count)" }
    if ($changedPlanningFiles.Count -gt 0) { $routeParts += "planning=$($changedPlanningFiles.Count)" }
    if ($changedScheduleFiles.Count -gt 0) { $routeParts += "schedules=$($changedScheduleFiles.Count)" }
    if ($routeParts.Count -gt 0) { Write-Host ("verify: route " + ($routeParts -join ' ')) }
}

function Invoke-CheckedProcess {
    param([string]$Name, [string]$File, [string[]]$Arguments, [string]$Suffix = '')
    $sw = [Diagnostics.Stopwatch]::StartNew()
    $ErrorActionPreference = 'Continue'
    $out = @(& $File @Arguments 2>&1 | ForEach-Object { [string]$_ })
    $code = $LASTEXITCODE
    $ErrorActionPreference = 'Stop'
    $suffixText = if ($Suffix) { "  $Suffix" } else { '' }
    Write-Host ("check {0,-48} {1} {2,4}s{3}" -f $Name, $(if ($code -eq 0) { 'ok  ' } else { 'FAIL' }), [int]$sw.Elapsed.TotalSeconds, $suffixText)
    if ($code -ne 0) { $out | Select-Object -Last $MaxLines | ForEach-Object { Write-Host "  $_" } }
    return $code
}

function Invoke-CheckedGroup {
    param([string]$Name, [string]$File, [object[]]$ArgumentLists, [string]$Suffix = '')
    $sw = [Diagnostics.Stopwatch]::StartNew()
    $groupFailed = $false
    $lastOut = @()
    foreach ($arguments in $ArgumentLists) {
        $ErrorActionPreference = 'Continue'
        $out = @(& $File @($arguments) 2>&1 | ForEach-Object { [string]$_ })
        $code = $LASTEXITCODE
        $ErrorActionPreference = 'Stop'
        if ($code -ne 0) { $groupFailed = $true; $lastOut = $out; break }
    }
    $suffixText = if ($Suffix) { "  $Suffix" } else { '' }
    Write-Host ("check {0,-48} {1} {2,4}s{3}" -f $Name, $(if ($groupFailed) { 'FAIL' } else { 'ok  ' }), [int]$sw.Elapsed.TotalSeconds, $suffixText)
    if ($groupFailed) { $lastOut | Select-Object -Last $MaxLines | ForEach-Object { Write-Host "  $_" } }
    return $groupFailed
}

function Test-CheckToolDll {
    param([string]$Name, [string]$DllPath, [string]$ProjectHint)
    if (Test-Path -LiteralPath $DllPath) { return $true }
    Write-Host ("check {0,-48} {1} {2,4}s  {3}" -f $Name, 'FAIL', 0, "missing $(Split-Path -Leaf $DllPath); build $ProjectHint")
    return $false
}

function Invoke-DataChecks {
    $checkFailed = $false
    $valDll = Join-Path $root 'Output\Tools\Timeline.Validator\AEAssist4.Timeline.Validator.dll'
    $dutyDll = Join-Path $root 'Output\Tools\DutyDataGen\AEAssist4.DutyDataGen.dll'

    if ($NoTest) {
        if ($packValidateDirs.Count -gt 0) { Write-Host 'note : data/packs changed; skipped pack validation (-NoTest).' }
        if ($changedForecastFiles.Count -gt 0) { Write-Host 'note : forecast files changed; skipped forecast companion validation (-NoTest).' }
        if ($changedAxisFiles.Count -gt 0) { Write-Host 'note : pack timeline axes changed; skipped axis validation (-NoTest).' }
        if ($changedPlanningFiles.Count -gt 0 -or $runScheduleCheck) { Write-Host 'note : timeline planning/schedule sources changed; skipped checks (-NoTest).' }
        return $false
    }

    # ── 夹具时间轴（test/AEAssist4.Simulation/Schedules/**）与作者规划源：共享 schema 校验（保留旧轻量检查）──
    if ($runScheduleCheck) {
        if (Test-Path -LiteralPath $valDll) {
            $swT = [Diagnostics.Stopwatch]::StartNew()
            $ErrorActionPreference = 'Continue'
            $tOut = @(& dotnet $valDll --dir 'test/AEAssist4.Simulation/Schedules' 2>&1 | ForEach-Object { [string]$_ })
            $tCode = $LASTEXITCODE
            $ErrorActionPreference = 'Stop'
            Write-Host ("check {0,-48} {1} {2,4}s" -f 'Timeline.Validator --dir Schedules', $(if ($tCode -eq 0) { 'ok  ' } else { 'FAIL' }), [int]$swT.Elapsed.TotalSeconds)
            if ($tCode -ne 0) {
                $checkFailed = $true
                $tOut | Select-Object -Last $MaxLines | ForEach-Object { Write-Host "  $_" }
            }
        } else {
            Write-Host 'note : Timeline.Validator.dll not built; build acr/tools/AEAssist4.Timeline.Validator to run schema check.'
        }
    }

    # ── 校时点覆盖表：工具/覆盖表自身变更，或基准副本轴（data/packs/_official/duties/*/timeline/encounter.json）变更时都要跑 ──
    if ($timelineSyncTouched) {
        $pyCmd = if (Get-Command python -ErrorAction SilentlyContinue) { 'python' } elseif (Get-Command python3 -ErrorAction SilentlyContinue) { 'python3' } else { $null }
        if ($pyCmd) {
            if ((Invoke-CheckedProcess 'apply-sync-overrides.py --check' $pyCmd @('acr/config/timelines/tools/apply-sync-overrides.py', '--check')) -ne 0) { $checkFailed = $true }
        } else {
            Write-Host 'note : python not found; skipped apply-sync-overrides.py --check.'
        }
    }

    # ── 内容包索引 data/packs/**：DutyDataGen 索引完整性 + 副本脚本 Roslyn 编译/安全扫描 + Timeline --pack 分层校验 ──
    if ($packValidateDirs.Count -gt 0) {
        foreach ($pd in $packValidateDirs) {
            if (Test-CheckToolDll 'ContentPack validate-pack' $dutyDll 'tools/AEAssist4.DutyDataGen') {
                if ((Invoke-CheckedProcess 'ContentPack validate-pack' 'dotnet' @($dutyDll, 'validate-pack', '--pack', $pd) "--pack $pd") -ne 0) { $checkFailed = $true }
            } else { $checkFailed = $true }
            if ($packDutyFilters.ContainsKey($pd)) {
                $dutyFilter = $packDutyFilters[$pd]
                if (Test-CheckToolDll 'DutyDataGen validate (cached)' $dutyDll 'tools/AEAssist4.DutyDataGen') {
                    $valArgs = @($dutyDll, 'validate', '--data', $pd, '--strict-warnings')
                    $suffix = "--data $pd"
                    if (-not $dutyFilter.ValidateAll -and $dutyFilter.Keys.Count -gt 0) {
                        $dutyArg = (@($dutyFilter.Keys) | Sort-Object) -join ','
                        $valArgs += @('--duty', $dutyArg)
                        $suffix += " --duty $dutyArg"
                    }
                    if ((Invoke-CheckedProcess 'DutyDataGen validate (cached)' 'dotnet' $valArgs $suffix) -ne 0) { $checkFailed = $true }
                } else { $checkFailed = $true }
            }
            if (Test-CheckToolDll 'Timeline pack validate --level=all' $valDll 'acr/tools/AEAssist4.Timeline.Validator') {
                if ((Invoke-CheckedProcess 'Timeline pack validate --level=all' 'dotnet' @($valDll, 'validate', '--level=all', '--pack', $pd) "--pack $pd") -ne 0) { $checkFailed = $true }
            } else { $checkFailed = $true }
        }
    }

    # ── 预报 forecast.json：伴生 L1 校验（同目录 encounter.json）；索引绑定由 --pack 覆盖 ──
    if ($changedForecastFiles.Count -gt 0) {
        if ($forecastParents.Count -eq 0) {
            Write-Host 'note : forecast changed but no sibling encounter.json found; rely on Timeline pack validate for index binding.'
        } elseif (Test-CheckToolDll 'Timeline forecast companion L1' $valDll 'acr/tools/AEAssist4.Timeline.Validator') {
            $cmds = New-Object System.Collections.Generic.List[object]
            foreach ($ep in $forecastParents) { $cmds.Add([string[]]@($valDll, 'validate', '--level=L1', '--encounter', $ep)) }
            if (Invoke-CheckedGroup 'Timeline forecast companion L1' 'dotnet' $cmds "(files=$($forecastParents.Count))") { $checkFailed = $true }
        } else { $checkFailed = $true }
    }

    # ── 时间轴校验对象 data/packs/_official/duties/<dutyKey>/timeline/**：逐文件直接校验（索引面由 --pack 核对） ──
    if ($changedEncounterAxes.Count -gt 0) {
        if (Test-CheckToolDll 'Timeline encounter axis L1,L2' $valDll 'acr/tools/AEAssist4.Timeline.Validator') {
            $cmds = New-Object System.Collections.Generic.List[object]
            foreach ($ep in $changedEncounterAxes) { $cmds.Add([string[]]@($valDll, 'validate', '--level=L1,L2', '--encounter', $ep)) }
            if (Invoke-CheckedGroup 'Timeline encounter axis L1,L2' 'dotnet' $cmds "(files=$($changedEncounterAxes.Count))") { $checkFailed = $true }
        } else { $checkFailed = $true }
    }
    if ($changedJobAxes.Count -gt 0) {
        if (Test-CheckToolDll 'Timeline job axis L1' $valDll 'acr/tools/AEAssist4.Timeline.Validator') {
            $cmds = New-Object System.Collections.Generic.List[object]
            foreach ($jp in $changedJobAxes) { $cmds.Add([string[]]@($valDll, 'validate', '--level=L1', '--job', $jp)) }
            if (Invoke-CheckedGroup 'Timeline job axis L1' 'dotnet' $cmds "(files=$($changedJobAxes.Count))") { $checkFailed = $true }
        } else { $checkFailed = $true }
    }

    # ── 作者规划源 acr/config/timelines/{tools,plans}（含 pos-plan/evidence）：工具单测 + 位置矩阵审计 ──
    if ($changedPlanningFiles.Count -gt 0) {
        $pyCmd = if (Get-Command python -ErrorAction SilentlyContinue) { 'python' } elseif (Get-Command python3 -ErrorAction SilentlyContinue) { 'python3' } else { $null }
        if (-not $pyCmd) {
            Write-Host ("check {0,-48} {1}" -f 'Timeline planning checks', 'FAIL  (python not found)')
            $checkFailed = $true
        } else {
            if ($timelineToolsTouched) {
                $cmds = New-Object System.Collections.Generic.List[object]
                $testSync = 'acr/config/timelines/tools/test_apply_sync_overrides.py'
                $testAudit = 'acr/config/timelines/tools/test_audit_legacy.py'
                if (Test-Path -LiteralPath $testSync) { $cmds.Add([string[]]@($testSync)) }
                if (Test-Path -LiteralPath $testAudit) { $cmds.Add([string[]]@($testAudit)) }
                if ($cmds.Count -gt 0) {
                    if (Invoke-CheckedGroup 'Timeline tools unit tests' $pyCmd $cmds "(tests=$($cmds.Count))") { $checkFailed = $true }
                }
            }
            if ($timelinePlanTouched -or $timelineToolsTouched) {
                $posScript = 'acr/config/timelines/tools/audit_pos_matrix.py'
                if (Test-Path -LiteralPath $posScript) {
                    if ((Invoke-CheckedProcess 'Timeline pos-plan audit (m10s)' $pyCmd @($posScript, '--slug', 'm10s')) -ne 0) { $checkFailed = $true }
                } else {
                    Write-Host 'note : audit_pos_matrix.py not found; skipped pos-plan audit.'
                }
            }
        }
    }
    if ($packValidateDirs.Count -gt 0 -or $changedAxisFiles.Count -gt 0 -or $changedPlanningFiles.Count -gt 0) {
        Write-Host 'hint : single-pair L5 simulation -> dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll validate --fast --level=all --encounter <enc> --job <job>'
    }
    return $checkFailed
}

if ($buildList.Count -eq 0) {
    $dataFailed = Invoke-DataChecks
    Write-Host ("verify: {0} in {1}s" -f $(if ($dataFailed) { 'FAILED' } else { 'all green' }), [int]$swAll.Elapsed.TotalSeconds)
    exit $(if ($dataFailed) { 1 } else { 0 })
}

# ── 构建（按工程判定 restore；多工程走单一并行 traversal 图） ───────────────
function Test-ProjectNeedsRestore([string]$projPath) {
    if ($global) { return $true }
    $assetsPath = Join-Path (Split-Path $projPath -Parent) 'obj\project.assets.json'
    if (-not (Test-Path -LiteralPath $assetsPath)) { return $true }
    $assetsTime = (Get-Item -LiteralPath $assetsPath).LastWriteTimeUtc
    foreach ($dep in (Closure $projPath)) {
        if (-not (Test-Path -LiteralPath $dep)) { return $true }
        if ((Get-Item -LiteralPath $dep).LastWriteTimeUtc -gt $assetsTime) { return $true }
        $depAssets = Join-Path (Split-Path $dep -Parent) 'obj\project.assets.json'
        if (-not (Test-Path -LiteralPath $depAssets)) { return $true }
        if ((Get-Item -LiteralPath $depAssets).LastWriteTimeUtc -lt (Get-Item -LiteralPath $dep).LastWriteTimeUtc) { return $true }
    }
    return $false
}

function Escape-XmlAttr([string]$value) {
    return $value.Replace('&', '&amp;').Replace('<', '&lt;').Replace('>', '&gt;').Replace('"', '&quot;')
}

$failed = $false
$staleProjects = New-Object System.Collections.Generic.List[string]
foreach ($p in $buildList) {
    if (Test-ProjectNeedsRestore $p) { $staleProjects.Add($p) }
}

if ($buildList.Count -eq 1) {
    $p = $buildList[0]
    $name = [IO.Path]::GetFileNameWithoutExtension($p)
    $log = Join-Path $logDir "$stamp-build-$name.log"
    $sw = [Diagnostics.Stopwatch]::StartNew()
    $buildArgs = @('build', $p, '-c', $Configuration, '-p:Platform=x64', '-p:GenerateTimelineApiDocs=false', '-nologo', '-v:q', '-clp:NoSummary', "-flp:logfile=$log;verbosity=normal")
    $useNoRestore = ($staleProjects.Count -eq 0)
    if ($useNoRestore) { $buildArgs += '--no-restore' }
    $out = & dotnet @buildArgs 2>&1
    $code = $LASTEXITCODE
    if ($code -ne 0 -and $useNoRestore -and (($out -join "`n") -match 'NETSDK1004')) {
        Write-Host "note : $name assets missing/stale (NETSDK1004), retrying with restore"
        $buildArgs = @($buildArgs | Where-Object { $_ -ne '--no-restore' })
        $out = & dotnet @buildArgs 2>&1
        $code = $LASTEXITCODE
    }
    $errs = @($out | Where-Object { $_ -match ': error ' } | ForEach-Object { ($_ -replace '\s+\[[^\]]+\.csproj[^\]]*\]$', '').Trim() } | Sort-Object -Unique)
    Write-Host ("build {0,-48} {1} {2,4}s{3}" -f $name, $(if ($code -eq 0) { 'ok  ' } else { 'FAIL' }), [int]$sw.Elapsed.TotalSeconds,
        $(if ($errs.Count) { "  errors=$($errs.Count)" } else { '' }))
    if ($code -ne 0) {
        $failed = $true
        $errs | Select-Object -First $MaxLines | ForEach-Object { Write-Host "  $(($_ -replace [regex]::Escape($root + '\'), ''))" }
        if ($errs.Count -gt $MaxLines) { Write-Host "  ... $($errs.Count - $MaxLines) more" }
        if (-not $errs.Count) { $out | Select-Object -Last 10 | ForEach-Object { Write-Host "  $_" } }
        Write-Host "  log: $(Rel $log)"
    }
} else {
    $sw = [Diagnostics.Stopwatch]::StartNew()
    $log = Join-Path $logDir "$stamp-build-graph.log"
    $tempProj = Join-Path $logDir "$stamp-verify-traversal.proj"
    $itemsXml = ($buildList | ForEach-Object { "    <VerifyProject Include=""$(Escape-XmlAttr $_)"" />" }) -join "`r`n"
    $projXml = @"
<Project DefaultTargets="Build">
  <ItemGroup>
$itemsXml
  </ItemGroup>
  <Target Name="Restore">
    <MSBuild Projects="@(VerifyProject)" Targets="Restore" BuildInParallel="true" Properties="Configuration=$Configuration;Platform=x64;GenerateTimelineApiDocs=false" />
  </Target>
  <Target Name="Build">
    <MSBuild Projects="@(VerifyProject)" Targets="Build" BuildInParallel="true" Properties="Configuration=$Configuration;Platform=x64;GenerateTimelineApiDocs=false" />
  </Target>
</Project>
"@
    $utf8NoBom = New-Object System.Text.UTF8Encoding($false)
    [IO.File]::WriteAllText($tempProj, $projXml, $utf8NoBom)
    try {
        foreach ($sp in $staleProjects) {
            $spName = [IO.Path]::GetFileNameWithoutExtension($sp)
            $rOut = & dotnet restore $sp -p:Platform=x64 -nologo -v:q 2>&1
            if ($LASTEXITCODE -ne 0) {
                $failed = $true
                Write-Host ("restore {0,-46} FAIL" -f $spName)
                $rOut | Select-Object -Last 10 | ForEach-Object { Write-Host "  $_" }
                break
            }
        }
        if (-not $failed) {
            $msbuildArgs = @('msbuild', $tempProj, '-t:Build', '-m', '-nologo', '-v:q', '-clp:NoSummary', "-flp:logfile=$log;verbosity=normal")
            $out = & dotnet @msbuildArgs 2>&1
            $code = $LASTEXITCODE
            if ($code -ne 0 -and $staleProjects.Count -eq 0 -and (($out -join "`n") -match 'NETSDK1004')) {
                Write-Host 'note : assets missing/stale (NETSDK1004), restoring traversal graph and retrying'
                & dotnet msbuild $tempProj -t:Restore -m -nologo -v:q | Out-Null
                $out = & dotnet @msbuildArgs 2>&1
                $code = $LASTEXITCODE
            }
            $errs = @($out | Where-Object { $_ -match ': error ' } | ForEach-Object { ($_ -replace '\s+\[[^\]]+\.csproj[^\]]*\]$', '').Trim() } | Sort-Object -Unique)
            $label = "graph($($buildList.Count) projects)"
            Write-Host ("build {0,-48} {1} {2,4}s{3}" -f $label, $(if ($code -eq 0) { 'ok  ' } else { 'FAIL' }), [int]$sw.Elapsed.TotalSeconds,
                $(if ($errs.Count) { "  errors=$($errs.Count)" } else { '' }))
            if ($code -ne 0) {
                $failed = $true
                $errs | Select-Object -First $MaxLines | ForEach-Object { Write-Host "  $(($_ -replace [regex]::Escape($root + '\'), ''))" }
                if ($errs.Count -gt $MaxLines) { Write-Host "  ... $($errs.Count - $MaxLines) more" }
                if (-not $errs.Count) { $out | Select-Object -Last 10 | ForEach-Object { Write-Host "  $_" } }
                Write-Host "  log: $(Rel $log)"
            }
        }
    } finally {
        if (Test-Path -LiteralPath $tempProj) { Remove-Item -LiteralPath $tempProj -Force -ErrorAction SilentlyContinue }
    }
}
if ($failed -or $NoTest) {
    if (-not $failed -and $hasDataChecks) {
        [void](Invoke-DataChecks)
    }
    Write-Host ("verify: {0} in {1}s" -f $(if ($failed) { 'BUILD FAILED' } else { 'build ok' }), [int]$swAll.Elapsed.TotalSeconds)
    exit $(if ($failed) { 1 } else { 0 })
}
if ($hasDataChecks) {
    if (Invoke-DataChecks) { $failed = $true }
}
if ($runTests.Count -eq 0) {
    Write-Host ("verify: {0} in {1}s" -f $(if ($failed) { 'FAILED' } else { 'all green' }), [int]$swAll.Elapsed.TotalSeconds)
    exit $(if ($failed) { 1 } else { 0 })
}

# ── 测试（分片 xunit v3 进程内 runner，见 run-tests.ps1） ─────────────────
try {
    $probe = Join-Path $env:TEMP ("ae4probe-" + [guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $probe -ErrorAction Stop | Out-Null
    Remove-Item $probe -Force
} catch {
    $env:TEMP = Join-Path $root '.tmp\ae4test'; $env:TMP = $env:TEMP
    New-Item -ItemType Directory -Force -Path $env:TEMP | Out-Null
    Write-Host "note : %TEMP% not writable, using .tmp/ae4test"
}

foreach ($k in $runTests) {
    if ($k -eq 'acr') {
        $acrOutDir = Join-Path $root "Output\$Configuration\ACR"
        $validatorDll = Join-Path $root 'Output\Tools\Timeline.Validator\AEAssist4.Timeline.Validator.dll'
        if ((Test-Path -LiteralPath $acrOutDir) -and (Test-Path -LiteralPath $validatorDll)) {
            $acrDirs = if ($jobHint) {
                @(Get-Item -LiteralPath (Join-Path $acrOutDir "${jobHint}AI") -ErrorAction SilentlyContinue)
            } else {
                @(Get-ChildItem -LiteralPath $acrOutDir -Directory -Filter '*AI' -ErrorAction SilentlyContinue |
                    Where-Object { $_.Name -ne 'BaseClassAI' })
            }
            $missingApiDocs = @($acrDirs | Where-Object {
                $dllPath = Join-Path $_.FullName "$($_.Name).dll"
                (Test-Path -LiteralPath $dllPath) -and (
                    -not (Test-Path -LiteralPath (Join-Path $_.FullName 'timeline-api.json')) -or
                    -not (Test-Path -LiteralPath (Join-Path $_.FullName 'timeline-api.md'))
                )
            })
            if ($missingApiDocs.Count -gt 0) {
                $exportArgs = @('exec', $validatorDll, 'export-api', '--acr-dir', $acrOutDir)
                if ($jobHint -and $missingApiDocs.Count -eq 1) {
                    $exportArgs += @('--acr', $missingApiDocs[0].Name)
                }
                & dotnet @exportArgs | Out-Null
                if ($LASTEXITCODE -eq 0) {
                    Write-Host ("note : generated missing timeline-api docs ({0} ACR dir(s)) via single export-api pass" -f $missingApiDocs.Count)
                } else {
                    Write-Host "note : export-api exited $LASTEXITCODE (continuing to tests)"
                }
            }
        }
    }
    $proj = $tests[$k]
    $name = [IO.Path]::GetFileNameWithoutExtension($proj)
    # 用 `dotnet <dll>` 而不是 apphost exe：agent 沙箱里直接启 exe 会报 0xC0000142（DLL 初始化失败）。
    $dll = Join-Path (Split-Path $proj -Parent) "bin\x64\$Configuration\$name.dll"
    $log = Join-Path $logDir "$stamp-test-$name.log"
    $runner = Join-Path $PSScriptRoot 'run-tests.ps1'
    $runnerArgs = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', $runner, '-Dll', $dll)
    if ($Shards -gt 0) { $runnerArgs += @('-Shards', "$Shards") }
    if ($Configuration -eq 'Release') { $runnerArgs += '-NoTimingUpdate' }
    if ($Class) { $runnerArgs += @('-Class', $Class) }
    if ($Method) { $runnerArgs += @('-Method', $Method) }
    if ($k -eq 'host' -and $hostOnlyJobs -and $jobHint -and -not $Class) {
        $hostJobClasses = '*JobCatalogTests,*JobFactsBoundaryTests,*JobGaugeMappingTests,*JobSimulationHooksTests,*GameFactsSnapshotTests'
        $runnerArgs += @('-Class', $hostJobClasses)
        Write-Host ("note : narrowed host suite to {0} (only src/AEAssist4.Jobs/{1}/ changed; -AllTests to override)" -f $hostJobClasses, $jobHint)
    } elseif ($k -eq 'host' -and $mechanicsOnly -and $Fast -and -not $Class) {
        $runnerArgs += @('-Class', '*Mechanics*')
        Write-Host 'note : narrowed host suite to *Mechanics* (only AEAssist4.Mechanics changed with -Fast; drop -Fast or pass -AllTests for full host suite)'
    } elseif ($k -eq 'host' -and $dutyFlowOnly -and $Fast -and -not $Class) {
        $runnerArgs += @('-Class', '*DutyFlow*')
        Write-Host 'note : narrowed host suite to *DutyFlow* (only AEAssist4.DutyFlow changed with -Fast; drop -Fast or pass -AllTests for full host suite)'
    }
    if ($k -eq 'dutydatagen' -and $dutyDataGenOnly) {
        Write-Host 'note : DutyDataGen-only change -> running dutydatagen suite'
    }
    if ($k -eq 'acr' -and $jobHint -and -not $Class) {
        $runnerArgs += @('-Class', "*$jobHint*Tests")
        Write-Host ("note : narrowed ACR suite to *{0}*Tests (only that job changed; -AllTests to override)" -f $jobHint)
    }
    if ($Fast) { $runnerArgs += @('-TraitNot', 'suite=slow') }
    $ErrorActionPreference = 'Continue'
    $out = @(& powershell @runnerArgs 2>&1 | ForEach-Object { [string]$_ })
    $code = $LASTEXITCODE
    $ErrorActionPreference = 'Stop'
    $out | Set-Content -LiteralPath $log -Encoding UTF8
    $out | Where-Object { $_ -match '^(test |  )' } | ForEach-Object { Write-Host $_ }
    if ($code -ne 0) {
        $failed = $true
        Write-Host "  log: $(Rel $log)"
    }
}

Write-Host ("verify: {0} in {1}s" -f $(if ($failed) { 'FAILED' } else { 'all green' }), [int]$swAll.Elapsed.TotalSeconds)
exit $(if ($failed) { 1 } else { 0 })
