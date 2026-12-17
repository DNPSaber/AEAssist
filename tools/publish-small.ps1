<#
.SYNOPSIS
  AEAssist4 小版本发布（只自增 z：1.1.0 -> 1.1.1）：Release 构建 → 上传 COS → 提交并推送 version.json。

.DESCRIPTION
  委托 tools\publish-release.ps1 执行完整发布流程，固定使用 -Bump patch（只增修订号 z），
  并将独立日志写入 artifacts\agent-logs\publish-small.*.log。

.EXAMPLE
  powershell -NoProfile -ExecutionPolicy Bypass -File tools\publish-small.ps1
  powershell -NoProfile -ExecutionPolicy Bypass -File tools\publish-small.ps1 -NoPrompt
#>
[CmdletBinding()]
param(
    [string]$ConfigFile = '',
    [string]$VersionFile = 'version.json',
    [switch]$NoPrompt,
    [switch]$SkipModules,
    [Parameter(ValueFromRemainingArguments = $true)]
    [string[]]$Ignored = @()
)

$ErrorActionPreference = 'Stop'
$publishScript = Join-Path $PSScriptRoot 'publish-release.ps1'

$invokeArgs = @{
    Bump        = 'patch'
    LogPrefix   = 'publish-small'
    VersionFile = $VersionFile
}
if (-not [string]::IsNullOrWhiteSpace($ConfigFile)) { $invokeArgs.ConfigFile = $ConfigFile }
if ($NoPrompt) { $invokeArgs.NoPrompt = $true }
if ($SkipModules) { $invokeArgs.SkipModules = $true }

& $publishScript @invokeArgs @Ignored
exit $LASTEXITCODE
