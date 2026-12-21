<#
.SYNOPSIS
  AEAssist4 一键发布：Release 构建 → 上传 COS → 提交并推送 version.json → 弹窗汇报成功/失败。

.DESCRIPTION
  打包逻辑仍由既有脚本负责，本脚本只按顺序调用并把每一步的完整输出写进 artifacts\agent-logs\：
    0. 检查待发布的提交信息，预览面向用户的更新日志，并导出 Discord Markdown 到 Output\Release\ReleaseNotes-<version>.md（交互模式成功结束时自动复制到剪贴板）
    1. build-release.bat                          宿主 + ACR + TimelineSkills + OssRelease + 本地分发 zip
    2. dotnet build tools\AEAssist4.ReleaseTool   发布工具（CLI）
    3. AEAssist4.ReleaseTool --publish            按模式计算版本号；成功后写回 version.json
    4. git add / commit / push version.json
  默认使用 -Bump minor（常规发布：y+1，z 归 0）；小改动发布见 publish-small.bat（-Bump patch：仅 z+1）。
  任一步失败立即停止，并把该阶段日志尾部（默认 25 行）放进结束弹窗；完整日志见日志目录。

.EXAMPLE
  powershell -NoProfile -ExecutionPolicy Bypass -File tools\publish-release.ps1
  powershell -NoProfile -ExecutionPolicy Bypass -File tools\publish-release.ps1 -Bump patch   # 小版本：仅 z+1
  powershell -NoProfile -ExecutionPolicy Bypass -File tools\publish-release.ps1 -NoPrompt     # CI / 脚本调用：不弹窗
#>
[CmdletBinding()]
param(
    # 发布配置；默认 config\local\release.json（也可用 AEASSIST4_RELEASE_CONFIG）。
    [string]$ConfigFile = '',
    # 版本文件；默认仓库根的 version.json。
    [string]$VersionFile = 'version.json',
    # 版本自增模式：minor（常规版本 y+1 z=0，默认）、patch（小版本 z+1）或 major（大版本 x+1 y=0 z=0）。
    [ValidateSet('major', 'minor', 'patch')]
    [string]$Bump = 'minor',
    # 日志文件名前缀，区分常规发布与小版本发布日志。
    [string]$LogPrefix = 'publish-release',
    # 不弹结束提示框（CI / agent 调用）；也可用环境变量 AEASSIST4_RELEASE_NOPROMPT=1。
    [switch]$NoPrompt,
    # 仅发布主程序与 ACR，不同步可选内容包到 modules/<id>/。
    [switch]$SkipModules,
    # 兼容旧的 `publish-release.bat pause` 之类的多余参数：忽略。
    [Parameter(ValueFromRemainingArguments = $true)]
    [string[]]$Ignored = @()
)

$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
Set-Location $repo

$logDir = Join-Path $repo 'artifacts\agent-logs'
New-Item -ItemType Directory -Force -Path $logDir | Out-Null
$notesLog = Join-Path $logDir "$LogPrefix.notes.log"
$buildLog = Join-Path $logDir "$LogPrefix.build.log"
$toolLog = Join-Path $logDir "$LogPrefix.tool.log"
$publishLog = Join-Path $logDir "$LogPrefix.publish.log"
$gitLog = Join-Path $logDir "$LogPrefix.git.log"
foreach ($log in @($notesLog, $buildLog, $toolLog, $publishLog, $gitLog)) {
    Remove-Item -LiteralPath $log -Force -ErrorAction SilentlyContinue
}

$versionPath = if ([System.IO.Path]::IsPathRooted($VersionFile)) { $VersionFile } else { Join-Path $repo $VersionFile }

$configPath = $ConfigFile
if ([string]::IsNullOrWhiteSpace($configPath)) { $configPath = $env:AEASSIST4_RELEASE_CONFIG }
if ([string]::IsNullOrWhiteSpace($configPath)) { $configPath = 'config\local\release.json' }
if (-not [System.IO.Path]::IsPathRooted($configPath)) { $configPath = Join-Path $repo $configPath }

function Read-ReleaseVersionDoc {
    param([Parameter(Mandatory)][string]$Path)
    $json = Get-Content -LiteralPath $Path -Raw -Encoding UTF8 | ConvertFrom-Json
    if ([string]::IsNullOrWhiteSpace($json.version)) {
        throw "版本文件缺少 version 字段：$Path"
    }
    $schemaProp = $json.PSObject.Properties['schemaVersion']
    $schema = if ($schemaProp) { [int]$schemaProp.Value } else { 1 }
    if ($schema -notin @(1, 2)) {
        throw "版本文件 schemaVersion 不受支持（$schema）：$Path"
    }
    return [pscustomobject]@{
        SchemaVersion = $schema
        Version       = ([string]$json.version).Trim()
    }
}

function Resolve-TargetVersion {
    param(
        [Parameter(Mandatory)]$VersionDoc,
        [Parameter(Mandatory)][string]$BumpMode
    )
    if ($VersionDoc.Version -notmatch '^(0|[1-9][0-9]{0,8})\.(0|[1-9][0-9]{0,8})\.(0|[1-9][0-9]{0,8})$') {
        throw "版本号格式无效（需为 x.y.z）：$($VersionDoc.Version)"
    }
    if ($VersionDoc.SchemaVersion -eq 1) {
        return $VersionDoc.Version
    }

    $major = [int]$Matches[1]
    $minor = [int]$Matches[2]
    $patch = [int]$Matches[3]
    switch ($BumpMode.ToLowerInvariant()) {
        'major' { return "{0}.0.0" -f ($major + 1) }
        'minor' { return "{0}.{1}.0" -f $major, ($minor + 1) }
        'patch' { return "{0}.{1}.{2}" -f $major, $minor, ($patch + 1) }
        default { throw "无效的 Bump 模式：$BumpMode" }
    }
}

# 跑一步并把 stdout/stderr 同时送到控制台与独立日志；返回该步退出码。
function Invoke-Logged {
    param(
        [Parameter(Mandatory)][string]$Title,
        [Parameter(Mandatory)][string]$LogPath,
        [Parameter(Mandatory)][scriptblock]$Action
    )
    Write-Host ''
    Write-Host "=== $Title ===" -ForegroundColor Cyan
    $global:LASTEXITCODE = 0
    # 子进程（cmd/dotnet/git）的 stderr 在 $ErrorActionPreference = 'Stop' 下会被抬成 NativeCommandError，
    # 这里临时降级为 Continue，让 stderr 只作为日志文本、成败一律看退出码。
    $previousPreference = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        # 原生命令的 stderr 经 2>&1 会变成 ErrorRecord，先摊平成纯文本，日志与失败摘要才可读。
        & $Action 2>&1 | ForEach-Object {
            if ($_ -is [System.Management.Automation.ErrorRecord]) { $_.ToString() } else { $_ }
        } | Tee-Object -FilePath $LogPath | Out-Host
        return $LASTEXITCODE
    } finally {
        $ErrorActionPreference = $previousPreference
    }
}

$script:gitLines = New-Object System.Collections.Generic.List[string]

# 跑一条 git 命令，记录「命令行 + 输出」，返回退出码。
function Invoke-GitLogged {
    param([Parameter(Mandatory)][string[]]$GitArgs)
    # git 的进度/远端提示都走 stderr；Stop 下它会变成 NativeCommandError，必须只看退出码。
    $previousPreference = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        $out = & git @GitArgs 2>&1 | Out-String
        $exitCode = $LASTEXITCODE
    } finally {
        $ErrorActionPreference = $previousPreference
    }
    $script:gitLines.Add('$ git ' + ($GitArgs -join ' '))
    $script:gitLines.Add($out.TrimEnd())
    return $exitCode
}

function Get-LogTail {
    param([string]$Path, [int]$Lines = 25)
    if ([string]::IsNullOrWhiteSpace($Path) -or -not (Test-Path -LiteralPath $Path)) {
        return '（该阶段没有捕获到输出，详见控制台）'
    }
    # 注意：局部变量名不能叫 $lines —— PowerShell 变量名大小写不敏感，
    # 它会被当成 [int]$Lines 参数，赋一个字符串数组就会抛「Cannot convert System.Object[] to System.Int32」。
    $logLines = @(Get-Content -LiteralPath $Path -ErrorAction SilentlyContinue | Where-Object { $_.Trim().Length -gt 0 })
    if ($logLines.Count -eq 0) {
        return '（该阶段没有捕获到输出，详见控制台）'
    }
    return (($logLines | Select-Object -Last $Lines | ForEach-Object {
                if ($_.Length -gt 180) { $_.Substring(0, 180) + '…' } else { $_ }
            }) -join [Environment]::NewLine)
}

function Show-ResultDialog {
    param(
        [Parameter(Mandatory)][ValidateSet('success', 'warning', 'failure')][string]$Outcome,
        [Parameter(Mandatory)][string]$Message
    )
    $title = switch ($Outcome) {
        'success' { 'AEAssist4 发布成功' }
        'warning' { 'AEAssist4 发布完成（有警告）' }
        default { 'AEAssist4 发布失败' }
    }

    Write-Host ''
    Write-Host ('=' * 64)
    Write-Host $title -ForegroundColor $(if ($Outcome -eq 'failure') { 'Red' } elseif ($Outcome -eq 'warning') { 'Yellow' } else { 'Green' })
    Write-Host $Message
    Write-Host ('=' * 64)

    if ($NoPrompt -or $env:AEASSIST4_RELEASE_NOPROMPT -eq '1') { return }

    Add-Type -AssemblyName System.Windows.Forms
    $icon = switch ($Outcome) {
        'success' { [System.Windows.Forms.MessageBoxIcon]::Information }
        'warning' { [System.Windows.Forms.MessageBoxIcon]::Warning }
        default { [System.Windows.Forms.MessageBoxIcon]::Error }
    }
    if ($Message.Length -gt 3500) { $Message = '…' + $Message.Substring($Message.Length - 3400) }
    [void][System.Windows.Forms.MessageBox]::Show($Message, $title, [System.Windows.Forms.MessageBoxButtons]::OK, $icon)
}

# 子进程（node / dotnet / ReleaseTool / git）按 UTF-8 输出，Windows PowerShell 5.1 默认按控制台代码页（如 CP936）解码管道输出；
# 整段发布流程统一切到 UTF-8（并让共享控制台的 cmd / 子 PowerShell 一并按 UTF-8 输出），退出前恢复原编码。
$utf8NoBom = [Text.UTF8Encoding]::new($false)
$previousConsoleEncoding = [Console]::OutputEncoding
$previousOutputEncoding = $OutputEncoding
[Console]::OutputEncoding = $utf8NoBom
$OutputEncoding = $utf8NoBom

try {
    $stage = '预检'
    $activeLog = $null
    $outcome = 'failure'
    $version = ''
    $nextVersion = ''
    $gitNote = ''
    $failureText = ''

    try {
        # 双击发布时可能只有 GitHub Desktop 自带的 Git；run-node.cmd 也依赖它读取 aeassist.nodePath。
        if (-not (Get-Command git.exe -ErrorAction SilentlyContinue)) {
            $desktopGit = Get-ChildItem -Path "$env:LOCALAPPDATA\GitHubDesktop\app-*\resources\app\git\cmd\git.exe" -File -ErrorAction SilentlyContinue |
                Sort-Object LastWriteTimeUtc -Descending | Select-Object -First 1
            if (-not $desktopGit) {
                throw '找不到 Git，请安装 Git for Windows 并将 git.exe 所在目录加入 PATH。'
            }
            $env:Path = "$($desktopGit.DirectoryName);$env:Path"
        }
        if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
            throw '找不到 dotnet，请安装 .NET 10 SDK 并加入 PATH。'
        }
        if (-not (Test-Path -LiteralPath $configPath)) {
            throw "发布配置不存在：$configPath`n请从 tools\AEAssist4.ReleaseTool\release.config.example.json 复制到 config\local\release.json 并填写 bucket / region / secretId / secretKey。"
        }
        if (-not (Test-Path -LiteralPath $versionPath)) {
            throw "版本文件不存在：$versionPath（需要形如 { `"schemaVersion`": 2, `"version`": `"1.0.8`" } 的内容）。"
        }
        $versionDoc = Read-ReleaseVersionDoc $versionPath
        $version = Resolve-TargetVersion -VersionDoc $versionDoc -BumpMode $Bump
        $releaseNotesFile = Join-Path $repo "Output\Release\ReleaseNotes-$version.md"
        $bumpDesc = switch ($Bump) {
            'minor' { 'regular: y+1, z=0' }
            'patch' { 'small: z+1' }
            default { 'major: x+1, y=0, z=0' }
        }

        Write-Host ''
        Write-Host '============================================================' -ForegroundColor Cyan
        Write-Host ' AEAssist4 publish'
        Write-Host "   repo    : $repo"
        Write-Host "   config  : $configPath"
        Write-Host "   mode    : $Bump ($bumpDesc)"
        Write-Host "   version : $version  (base=$($versionDoc.Version), schema=$($versionDoc.SchemaVersion), from $versionPath)"
        Write-Host '============================================================' -ForegroundColor Cyan

        $stage = '检查提交与更新日志'
        $activeLog = $notesLog
        $code = Invoke-Logged -Title $stage -LogPath $notesLog -Action {
            & .\tools\run-node.cmd tools/generate-release-notes.mjs $versionPath --check --version $version --markdown $releaseNotesFile
        }
        if ($code -ne 0) { throw '提交信息或发布历史校验失败，请查看更新日志预检报告。' }

        $stage = '构建 Release 产物'
        $activeLog = $buildLog
        # 自定义 -VersionFile / -Bump 也要传给 Core 构建和本地分发包，发布成功写回前锁定同一份目标版本。
        $previousNotesMode = $env:AEAssistNotesMode
        $previousVersionFile = $env:AEAssistVersionFile
        $previousReleaseVersion = $env:AEAssistReleaseVersion
        $previousReleaseBump = $env:AEAssistReleaseBump
        try {
            $env:AEAssistNotesMode = 'strict'
            $env:AEAssistVersionFile = $versionPath
            $env:AEAssistReleaseVersion = $version
            $env:AEAssistReleaseBump = $Bump
            $code = Invoke-Logged -Title '构建 Release 产物 (build-release.bat)' -LogPath $buildLog -Action { cmd.exe /c build-release.bat }
        } finally {
            $env:AEAssistNotesMode = $previousNotesMode
            $env:AEAssistVersionFile = $previousVersionFile
            $env:AEAssistReleaseVersion = $previousReleaseVersion
            $env:AEAssistReleaseBump = $previousReleaseBump
        }
        if ($code -ne 0) { throw "构建失败（退出码 $code）。" }

        $stage = '构建发布工具'
        $activeLog = $toolLog
        $code = Invoke-Logged -Title '构建发布工具 (tools\AEAssist4.ReleaseTool)' -LogPath $toolLog -Action {
            dotnet build tools\AEAssist4.ReleaseTool -c Release -p:Platform=x64 -nologo -v:m
        }
        if ($code -ne 0) { throw "发布工具构建失败（退出码 $code）。" }
        if (-not (Test-Path -LiteralPath 'Output\Tools\ReleaseTool\AEAssist4.ReleaseTool.dll')) {
            throw '发布工具产物不存在：Output\Tools\ReleaseTool\AEAssist4.ReleaseTool.dll'
        }

        $stage = '发布到 COS'
        $activeLog = $publishLog
        $code = Invoke-Logged -Title '发布到 COS (--publish)' -LogPath $publishLog -Action {
            $publishArgs = @('Output\Tools\ReleaseTool\AEAssist4.ReleaseTool.dll', '--publish', '--config', $configPath, '--version-file', $VersionFile, '--bump', $Bump, '--version', $version)
            if ($SkipModules) { $publishArgs += '--skip-modules' }
            & dotnet @publishArgs
        }
        if ($code -ne 0) { throw "发布失败（退出码 $code）。version.json 未改动，可直接重试。" }

        $nextVersion = (Read-ReleaseVersionDoc $versionPath).Version
        $outcome = 'success'
        $activeLog = $gitLog

        $stage = '提交 version.json'
        if (-not (Test-Path -LiteralPath (Join-Path $repo '.git'))) {
            $gitNote = "未检测到 git 仓库，version.json（$nextVersion）未提交。"
        } else {
            if ((Invoke-GitLogged -GitArgs @('add', '--', $VersionFile)) -ne 0) { throw 'git add version.json 失败。' }

            & git diff --cached --quiet -- $VersionFile
            if ($LASTEXITCODE -ne 0) {
                if ((Invoke-GitLogged -GitArgs @('commit', '-m', "chore(release): 更新发布版本号为 $nextVersion", '--', $VersionFile)) -ne 0) {
                    throw 'git commit 失败。'
                }
            } else {
                $script:gitLines.Add('(version.json 没有变化，跳过 commit)')
            }

            if ((Invoke-GitLogged -GitArgs @('push')) -ne 0) {
                $gitNote = "发布已成功，但 git push 失败：version.json（$nextVersion）只提交到了本地。"
                $outcome = 'warning'
            }
            Set-Content -LiteralPath $gitLog -Value ($script:gitLines -join [Environment]::NewLine) -Encoding UTF8
        }
    } catch {
        $failureText = $_.Exception.Message
        if ($activeLog -and -not (Test-Path -LiteralPath $activeLog)) { $activeLog = $null }
        $message = "阶段：$stage`n原因：$failureText`n`n—— 该阶段日志最后几行 ——`n$(Get-LogTail -Path $activeLog)`n`n完整日志：$(if ($activeLog) { $activeLog } else { $logDir })"
        Show-ResultDialog -Outcome 'failure' -Message $message
        exit 1
    }

    $copiedToClipboard = $false
    if ((Test-Path -LiteralPath $releaseNotesFile) -and -not $NoPrompt -and $env:AEASSIST4_RELEASE_NOPROMPT -ne '1') {
        try {
            $notesMarkdown = Get-Content -LiteralPath $releaseNotesFile -Raw -Encoding UTF8
            if (-not [string]::IsNullOrWhiteSpace($notesMarkdown)) {
                Set-Clipboard -Value $notesMarkdown.TrimEnd()
                $copiedToClipboard = $true
            }
        } catch {
            $copiedToClipboard = $false
        }
    }

    $notesSummary = ''
    if (Test-Path -LiteralPath $releaseNotesFile) {
        if ($copiedToClipboard) {
            $notesSummary = "`n`n更新日志（Discord Markdown）已导出并复制到剪贴板：`n$releaseNotesFile"
        } else {
            $notesSummary = "`n`n更新日志（Discord Markdown）已导出：`n$releaseNotesFile"
        }
    }

    $message = "版本 $version 已发布到 COS，版本索引已更新。`n`nversion.json → $nextVersion（已提交并推送 origin）。$notesSummary"
    if ($outcome -eq 'warning' -or $gitNote) {
        $message = "版本 $version 已发布到 COS，版本索引已更新。`n`n$gitNote$notesSummary"
        if ($outcome -ne 'warning') { $outcome = 'warning' }
    }

    Show-ResultDialog -Outcome $outcome -Message $message

    if ($outcome -eq 'warning') { exit 1 }
    exit 0
} finally {
    [Console]::OutputEncoding = $previousConsoleEncoding
    $OutputEncoding = $previousOutputEncoding
}
