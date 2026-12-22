# 检查 AGENTS.md 体积预算与行号引用（预算见 docs/conventions/documentation.md「同步与体积预算」）。
#   根 AGENTS.md 常驻上下文：≤ 14 KB
#   单份子目录 AGENTS.md：≤ 8.5 KB
#   单条目录链（根以下祖先 → 叶子，即 .agents/scripts/rules.ps1 一次输出）：≤ 25 KB
#   AGENTS.md 不写 `文件.cs:行号`（行号随代码漂移，改用符号引用）
# 用法：powershell -NoProfile -ExecutionPolicy Bypass -File docs/conventions/check-agents-chains.ps1 [-Limit 10]
param([int]$Limit = 10)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
Set-Location $root

$rootKB = [math]::Round((Get-Item 'AGENTS.md').Length / 1KB, 2)
$docs = git ls-files '*AGENTS.md' | Where-Object { $_ -ne 'AGENTS.md' -and (Test-Path -LiteralPath $_) } | ForEach-Object {
    [pscustomobject]@{
        dir = (Split-Path $_ -Parent).Replace('\', '/')
        rel = $_
        kb  = [math]::Round((Get-Item $_).Length / 1KB, 2)
    }
}

$rows = foreach ($d in $docs) {
    $chain = @($docs | Where-Object { $d.dir -eq $_.dir -or $d.dir.StartsWith($_.dir + '/') })
    [pscustomobject]@{ leaf = $d.rel; fileKB = $d.kb; chainKB = [math]::Round((($chain | Measure-Object kb -Sum).Sum), 1); parts = $chain.Count }
}

"files=$($docs.Count)  totalKB=$([math]::Round((($docs | Measure-Object kb -Sum).Sum), 1))  rootKB=$rootKB (budget 14)"
"--- top $Limit chains (budget 25 KB, root excluded) ---"
$rows | Sort-Object chainKB -Descending | Select-Object -First $Limit | Format-Table -AutoSize | Out-String -Width 160

$bad = 0
if ($rootKB -gt 14) { "OVER root AGENTS.md $rootKB KB > 14"; $bad++ }
$rows | Where-Object { $_.fileKB -gt 8.5 } | ForEach-Object { "OVER file  $($_.leaf) $($_.fileKB) KB > 8.5"; $bad++ }
$rows | Where-Object { $_.chainKB -gt 25 } | ForEach-Object { "OVER chain $($_.leaf) $($_.chainKB) KB > 25"; $bad++ }

$lineRefs = @(git grep -n -I -E '\.cs:[0-9]+' -- '*AGENTS.md')
if ($lineRefs.Count) {
    "--- line-number refs (use symbol refs instead): $($lineRefs.Count) ---"
    $lineRefs | Select-Object -First 20
    $bad++
}

if ($bad) { "FAIL ($bad issue groups)"; exit 1 }
'OK'
