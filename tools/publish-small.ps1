<#
.SYNOPSIS
  AEAssist4 小版本发布（只自增 z：1.3.0 -> 1.3.1）：Release 构建打包 → 提交 version.json 并打 Tag → 创建 GitHub Release。

.DESCRIPTION
  委托 tools\publish-release.ps1 执行完整发布流程，固定使用 -Bump patch（只增修订号 z），
  并将独立日志写入 artifacts\agent-logs\publish-small.*.log。

.EXAMPLE
  powershell -NoProfile -ExecutionPolicy Bypass -File tools\publish-small.ps1
  powershell -NoProfile -ExecutionPolicy Bypass -File tools\publish-small.ps1 -DryRun -NoPrompt
#>
[CmdletBinding()]
param(
    [string]$VersionFile = 'version.json',
    [string]$RepoSlug = 'AEAssistDev/AEAssist',
    [Alias('TagOnly')]
    [switch]$Cloud,
    [switch]$Local,
    [switch]$DryRun,
    [switch]$AllowDirty,
    [switch]$NoPrompt,
    [Parameter(ValueFromRemainingArguments = $true)]
    [string[]]$Ignored = @()
)

$ErrorActionPreference = 'Stop'
$publishScript = Join-Path $PSScriptRoot 'publish-release.ps1'

$invokeArgs = @{
    Bump        = 'patch'
    LogPrefix   = 'publish-small'
    VersionFile = $VersionFile
    RepoSlug    = $RepoSlug
}
if ($Cloud) { $invokeArgs.Cloud = $true }
if ($Local) { $invokeArgs.Local = $true }
if ($DryRun) { $invokeArgs.DryRun = $true }
if ($AllowDirty) { $invokeArgs.AllowDirty = $true }
if ($NoPrompt) { $invokeArgs.NoPrompt = $true }

& $publishScript @invokeArgs @Ignored
exit $LASTEXITCODE
