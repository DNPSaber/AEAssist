<#
.SYNOPSIS
  一次输出某路径适用的全部目录规则（AGENTS.md 链，从根下一级到目标目录；根 AGENTS.md 已常驻，不重复输出）。

.EXAMPLE
  powershell -NoProfile -File .agents/scripts/rules.ps1 src/AEAssist4/Modules/CombatRoutine/Scheduling/CombatScheduler.cs
  powershell -NoProfile -File .agents/scripts/rules.ps1 acr/src/AEAssist.ACR.BardAI test/AEAssist4.Simulation   # 多路径去重
  powershell -NoProfile -File .agents/scripts/rules.ps1 -List                                                  # 列出所有目录规则
#>
param(
    [Parameter(Position = 0, ValueFromRemainingArguments = $true)]
    [string[]]$Path = @(),
    [switch]$List
)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
Set-Location $root
[Console]::OutputEncoding = [Text.Encoding]::UTF8

if ($List -or $Path.Count -eq 0) {
    git ls-files '*AGENTS.md' | Where-Object { $_ -ne 'AGENTS.md' } | ForEach-Object {
        $title = (Get-Content $_ -TotalCount 1 -Encoding UTF8) -replace '^#\s*', ''
        '{0,-62} {1,6}B  {2}' -f $_, (Get-Item $_).Length, $title
    }
    exit 0
}

$seen = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
$ordered = New-Object System.Collections.Generic.List[string]
$rootPrefix = $root.TrimEnd([IO.Path]::DirectorySeparatorChar, [IO.Path]::AltDirectorySeparatorChar) + [IO.Path]::DirectorySeparatorChar
foreach ($p in $Path) {
    $full = [IO.Path]::GetFullPath((Join-Path $root $p))
    if (-not ($full.Equals($root, [StringComparison]::OrdinalIgnoreCase) -or $full.StartsWith($rootPrefix, [StringComparison]::OrdinalIgnoreCase))) { throw "outside repo: $p" }
    $dir = if (Test-Path $full -PathType Leaf) { Split-Path $full -Parent } elseif (Test-Path $full) { $full } else { Split-Path $full -Parent }
    $chain = New-Object System.Collections.Generic.List[string]
    while ($dir.Length -gt $root.Length) {
        $f = Join-Path $dir 'AGENTS.md'
        if (Test-Path $f) { $chain.Insert(0, $f) }
        $dir = Split-Path $dir -Parent
    }
    foreach ($f in $chain) { if ($seen.Add($f)) { $ordered.Add($f) } }
}

if ($ordered.Count -eq 0) { Write-Output 'no directory AGENTS.md applies (root AGENTS.md only).'; exit 0 }
foreach ($f in $ordered) {
    $rel = $f.Substring($root.Length + 1).Replace('\', '/')
    Write-Output "===== $rel ====="
    Get-Content $f -Encoding UTF8
    Write-Output ''
}
