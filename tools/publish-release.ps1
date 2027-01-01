<#
.SYNOPSIS
  AEAssist4 一键发布：更新日志预检 → Release 构建与打包 → 提交 version.json 并打 Tag → 创建 GitHub Release。

.DESCRIPTION
  通过 GitHub CLI (`gh`) 将 AEAssist4 发布为标准 Dalamud 自定义插件仓库资产：
    0. 预检 git / dotnet / gh 登录状态、工作区干净性及待发布提交日志，导出 Output\Release\ReleaseNotes-<ver>.md
    1. build-release.bat release                  宿主 + 24 ACR + Timeline.Validator + Studio + TimelineSkills + Packs/_official 内容包 + 扁平 AEAssist4.zip + AEAssist4-Tools.zip + pluginmaster.json（默认跳过测试/基准/Simulator；加 -FullBuild 走 full）
    2. 写入 version.json，提交并创建 tag v<ver>，推送到 origin
    3. gh release create v<ver> 上传 Output\Release\AEAssist4.zip 与 Output\Release\pluginmaster.json
  默认使用 -Bump minor（常规发布：y+1，z 归 0）；小改动发布见 publish-small.bat（-Bump patch：仅 z+1）。
  加 -DryRun 仅完成构建、打包与校验并预览目标版本与发布命令，不改动 version.json、git 或 GitHub。

.EXAMPLE
  powershell -NoProfile -ExecutionPolicy Bypass -File tools\publish-release.ps1
  powershell -NoProfile -ExecutionPolicy Bypass -File tools\publish-release.ps1 -Bump patch   # 小版本：仅 z+1
  powershell -NoProfile -ExecutionPolicy Bypass -File tools\publish-release.ps1 -DryRun -NoPrompt
#>
[CmdletBinding()]
param(
    # 版本文件；默认仓库根的 version.json。
    [string]$VersionFile = 'version.json',
    # 版本自增模式：minor（常规版本 y+1 z=0，默认）、patch（小版本 z+1）或 major（大版本 x+1 y=0 z=0）。
    [ValidateSet('major', 'minor', 'patch')]
    [string]$Bump = 'minor',
    # 可选显式目标版本号（x.y.z）；留空时按 version.json 与 -Bump 推导。
    [string]$Version = '',
    # GitHub 仓库标识（owner/repo），用于生成 pluginmaster.json 下载链接。
    [string]$RepoSlug = 'AEAssistDev/AEAssist',
    # 日志文件名前缀，区分常规发布与小版本发布日志。
    [string]$LogPrefix = 'publish-release',
    # 仅完成更新日志预检、写回 version.json、提交并推送 v<ver> Tag，由 GitHub Actions 云端编译打包与创建 Release。
    [Alias('TagOnly')]
    [switch]$Cloud,
    # 强制在本地执行构建、打包与 gh release create（覆盖 .bat 默认的云端推 Tag 模式）。
    [switch]$Local,
    # 仅构建打包并预览发布信息，不修改 version.json、git 或 GitHub。
    [switch]$DryRun,
    # 允许工作区存在未提交改动时继续发布（默认拒绝脏工作区）。
    [switch]$AllowDirty,
    # 强制使用 build-release.bat full 构建完整解决方案（含测试/基准/Simulator）；默认使用 release 模式。
    [switch]$FullBuild,
    # 不弹结束提示框（CI / agent 调用）；也可用环境变量 AEASSIST4_RELEASE_NOPROMPT=1。
    [switch]$NoPrompt,
    # 兼容旧的 `publish-release.bat pause` 之类的多余参数：忽略。
    [Parameter(ValueFromRemainingArguments = $true)]
    [string[]]$Ignored = @()
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
Set-Location $repo

$logDir = Join-Path $repo 'artifacts\agent-logs'
New-Item -ItemType Directory -Force -Path $logDir | Out-Null
$notesLog = Join-Path $logDir "$LogPrefix.notes.log"
$buildLog = Join-Path $logDir "$LogPrefix.build.log"
$packageLog = Join-Path $logDir "$LogPrefix.package.log"
$gitLog = Join-Path $logDir "$LogPrefix.git.log"
$releaseLog = Join-Path $logDir "$LogPrefix.release.log"
foreach ($log in @($notesLog, $buildLog, $packageLog, $gitLog, $releaseLog)) {
    Remove-Item -LiteralPath $log -Force -ErrorAction SilentlyContinue
}

$versionPath = if ([System.IO.Path]::IsPathRooted($VersionFile)) { $VersionFile } else { Join-Path $repo $VersionFile }
$effectiveRepoSlug = $RepoSlug.Trim().Trim('/')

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
        [Parameter(Mandatory)][string]$BumpMode,
        [string]$ExplicitVersion = ''
    )
    if (-not [string]::IsNullOrWhiteSpace($ExplicitVersion)) {
        $trimmed = $ExplicitVersion.Trim()
        if ($trimmed -notmatch '^(0|[1-9][0-9]{0,8})\.(0|[1-9][0-9]{0,8})\.(0|[1-9][0-9]{0,8})$') {
            throw "显式版本号格式无效（需为 x.y.z）：$ExplicitVersion"
        }
        return $trimmed
    }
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

function Write-VersionFileDoc {
    param(
        [Parameter(Mandatory)][string]$Path,
        [Parameter(Mandatory)][string]$PublishedVersion
    )
    $doc = [ordered]@{
        schemaVersion = 2
        version       = $PublishedVersion
    }
    $text = (($doc | ConvertTo-Json -Depth 2) -replace "`r`n", "`n") + "`n"
    [System.IO.File]::WriteAllText($Path, $text, [Text.UTF8Encoding]::new($false))
}

function Invoke-Logged {
    param(
        [Parameter(Mandatory)][string]$Title,
        [Parameter(Mandatory)][string]$LogPath,
        [Parameter(Mandatory)][scriptblock]$Action
    )
    Write-Host ''
    Write-Host "=== $Title ===" -ForegroundColor Cyan
    $global:LASTEXITCODE = 0
    $previousPreference = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        & $Action 2>&1 | ForEach-Object {
            if ($_ -is [System.Management.Automation.ErrorRecord]) { $_.ToString() } else { $_ }
        } | Tee-Object -FilePath $LogPath | Out-Host
        return $LASTEXITCODE
    } finally {
        $ErrorActionPreference = $previousPreference
    }
}

$script:gitLines = New-Object System.Collections.Generic.List[string]

function Invoke-GitLogged {
    param([Parameter(Mandatory)][string[]]$GitArgs)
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
    $logLines = @(Get-Content -LiteralPath $Path -ErrorAction SilentlyContinue | Where-Object { $_.Trim().Length -gt 0 })
    if ($logLines.Count -eq 0) {
        return '（该阶段没有捕获到输出，详见控制台）'
    }
    return (($logLines | Select-Object -Last $Lines | ForEach-Object {
                if ($_.Length -gt 180) { $_.Substring(0, 180) + '…' } else { $_ }
            }) -join [Environment]::NewLine)
}

function Invoke-PushReleaseTag {
    param(
        [Parameter(Mandatory)][string]$TargetVersionFilePath,
        [Parameter(Mandatory)][string]$TargetVersionArg,
        [Parameter(Mandatory)][string]$PublishedVersion,
        [Parameter(Mandatory)][string]$ReleaseTagName,
        [Parameter(Mandatory)][string]$GitLogPath
    )
    Write-VersionFileDoc -Path $TargetVersionFilePath -PublishedVersion $PublishedVersion
    try {
        if ((Invoke-GitLogged -GitArgs @('add', '--', $TargetVersionArg)) -ne 0) {
            throw 'git add version.json 失败。'
        }

        & git diff --cached --quiet -- $TargetVersionArg
        if ($LASTEXITCODE -ne 0) {
            if ((Invoke-GitLogged -GitArgs @('commit', '-m', "chore(release): 更新发布版本号为 $PublishedVersion", '--', $TargetVersionArg)) -ne 0) {
                throw 'git commit 失败。'
            }
        } else {
            $script:gitLines.Add('(version.json 没有变化，跳过 commit)')
        }

        if ((Invoke-GitLogged -GitArgs @('tag', $ReleaseTagName)) -ne 0) {
            throw "git tag $ReleaseTagName 失败。"
        }
        if ((Invoke-GitLogged -GitArgs @('push')) -ne 0) {
            throw 'git push 分支失败。'
        }
        if ((Invoke-GitLogged -GitArgs @('push', 'origin', $ReleaseTagName)) -ne 0) {
            throw "git push origin $ReleaseTagName 失败。"
        }
    } finally {
        Set-Content -LiteralPath $GitLogPath -Value ($script:gitLines -join [Environment]::NewLine) -Encoding UTF8
    }
}

function Show-ResultDialog {
    param(
        [Parameter(Mandatory)][ValidateSet('success', 'warning', 'failure')][string]$Outcome,
        [Parameter(Mandatory)][string]$Message
    )
    $title = switch ($Outcome) {
        'success' { if ($DryRun) { 'AEAssist4 预演完成 (DryRun)' } else { 'AEAssist4 发布成功' } }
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

$utf8NoBom = [Text.UTF8Encoding]::new($false)
$previousConsoleEncoding = [Console]::OutputEncoding
$previousOutputEncoding = $OutputEncoding
[Console]::OutputEncoding = $utf8NoBom
$OutputEncoding = $utf8NoBom

try {
    $stage = '预检'
    $activeLog = $null
    $outcome = 'failure'
    $targetVersion = ''
    $releaseNotesFile = ''
    $zipPath = Join-Path $repo 'Output\Release\AEAssist4.zip'
    $toolsZipPath = Join-Path $repo 'Output\Release\AEAssist4-Tools.zip'
    $stagedMasterPath = Join-Path $repo 'Output\Release\pluginmaster.json'
    $summaryMessage = ''

    try {
        if ($Cloud -and $Local) {
            throw '参数 -Cloud 与 -Local 不能同时使用。'
        }
        $useCloud = ($Cloud -or ($env:AEASSIST4_RELEASE_DEFAULT_CLOUD -eq '1')) -and -not $Local

        if (-not (Get-Command git.exe -ErrorAction SilentlyContinue)) {
            $desktopGit = Get-ChildItem -Path "$env:LOCALAPPDATA\GitHubDesktop\app-*\resources\app\git\cmd\git.exe" -File -ErrorAction SilentlyContinue |
                Sort-Object LastWriteTimeUtc -Descending | Select-Object -First 1
            if (-not $desktopGit) {
                throw '找不到 Git，请安装 Git for Windows 并将 git.exe 所在目录加入 PATH。'
            }
            $env:Path = "$($desktopGit.DirectoryName);$env:Path"
        }
        if (-not $useCloud -and -not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
            throw '找不到 dotnet，请安装 .NET 10 SDK 并加入 PATH。'
        }
        if (-not (Test-Path -LiteralPath $versionPath)) {
            throw "版本文件不存在：$versionPath（需要形如 { `"schemaVersion`": 2, `"version`": `"1.3.1`" } 的内容）。"
        }

        $versionDoc = Read-ReleaseVersionDoc $versionPath
        $targetVersion = Resolve-TargetVersion -VersionDoc $versionDoc -BumpMode $Bump -ExplicitVersion $Version
        $tagName = "v$targetVersion"
        $releaseNotesFile = Join-Path $repo "Output\Release\ReleaseNotes-$targetVersion.md"
        $bumpDesc = if (-not [string]::IsNullOrWhiteSpace($Version)) {
            "explicit: $targetVersion"
        } else {
            switch ($Bump) {
                'minor' { 'regular: y+1, z=0' }
                'patch' { 'small: z+1' }
                default { 'major: x+1, y=0, z=0' }
            }
        }

        if (-not $DryRun) {
            if (-not $useCloud) {
                if (-not (Get-Command gh -ErrorAction SilentlyContinue)) {
                    throw '找不到 GitHub CLI (gh)。请安装 https://cli.github.com/ 并执行 gh auth login 后重试（或使用 -DryRun / -Cloud）。'
                }
                $prevPref = $ErrorActionPreference
                $ErrorActionPreference = 'Continue'
                try {
                    $authOut = & gh auth status 2>&1 | Out-String
                    $authCode = $LASTEXITCODE
                } finally {
                    $ErrorActionPreference = $prevPref
                }
                if ($authCode -ne 0) {
                    throw "GitHub CLI (gh) 未登录或凭据失效，请先运行 gh auth login。`n$($authOut.Trim())"
                }
            }

            if (-not $AllowDirty) {
                $prevPref = $ErrorActionPreference
                $ErrorActionPreference = 'Continue'
                try {
                    $statusLines = @(& git status --porcelain 2>&1)
                    $statusCode = $LASTEXITCODE
                } finally {
                    $ErrorActionPreference = $prevPref
                }
                if ($statusCode -ne 0) {
                    throw 'git status 执行失败，请确认当前目录为有效的 Git 仓库。'
                }
                $nonEmptyStatus = @($statusLines | Where-Object { -not [string]::IsNullOrWhiteSpace([string]$_) })
                if ($nonEmptyStatus.Count -gt 0) {
                    $preview = ($nonEmptyStatus | Select-Object -First 10) -join "`n"
                    throw "工作区存在未提交改动，请先提交或清理后再发布（如需忽略请传 -AllowDirty）：`n$preview"
                }
            }

            $prevPref = $ErrorActionPreference
            $ErrorActionPreference = 'Continue'
            try {
                & git rev-parse -q --verify "refs/tags/$tagName" 2>&1 | Out-Null
                $tagExists = ($LASTEXITCODE -eq 0)
            } finally {
                $ErrorActionPreference = $prevPref
            }
            if ($tagExists) {
                throw "本地已存在 Tag '$tagName'，请确认版本号后重试。"
            }

            if ($useCloud) {
                $prevPref = $ErrorActionPreference
                $ErrorActionPreference = 'Continue'
                try {
                    $remoteTagOut = (& git ls-remote --tags origin "refs/tags/$tagName" 2>&1 | Out-String).Trim()
                    $remoteTagCode = $LASTEXITCODE
                } finally {
                    $ErrorActionPreference = $prevPref
                }
                if ($remoteTagCode -ne 0) {
                    throw "检查远端 Tag '$tagName' 失败（退出码 $remoteTagCode）：`n$remoteTagOut"
                }
                if (-not [string]::IsNullOrWhiteSpace($remoteTagOut)) {
                    throw "远端 origin 已存在 Tag '$tagName'，请确认版本号后重试。"
                }
            }
        }

        $actionsUrl = "https://github.com/$effectiveRepoSlug/actions/workflows/release.yml"
        $customRepoUrl = "https://github.com/$effectiveRepoSlug/releases/latest/download/pluginmaster.json"
        $releaseUrl = "https://github.com/$effectiveRepoSlug/releases/tag/$tagName"

        Write-Host ''
        Write-Host '============================================================' -ForegroundColor Cyan
        Write-Host $(if ($useCloud) { ' AEAssist4 GitHub Actions Release (cloud tag push)' } else { ' AEAssist4 GitHub Release publish' })
        Write-Host "   repo    : $effectiveRepoSlug ($repo)"
        Write-Host "   mode    : $Bump ($bumpDesc)"
        Write-Host "   version : $targetVersion  (tag=$tagName, base=$($versionDoc.Version), from $versionPath)"
        if ($useCloud) { Write-Host '   cloud   : true (push tag only; GitHub Actions builds & releases)' -ForegroundColor Cyan }
        if ($DryRun) { Write-Host '   dry-run : true (no git / GitHub changes)' -ForegroundColor Yellow }
        Write-Host '============================================================' -ForegroundColor Cyan

        $stage = '检查提交与更新日志'
        $activeLog = $notesLog
        $code = Invoke-Logged -Title $stage -LogPath $notesLog -Action {
            & .\tools\run-node.cmd tools/generate-release-notes.mjs $versionPath --check --version $targetVersion --markdown $releaseNotesFile
        }
        if ($code -ne 0) { throw '提交信息或发布历史校验失败，请查看更新日志预检报告。' }

        if ($useCloud) {
            $cloudPreviewLines = @(
                "TargetVersion : $targetVersion ($tagName)",
                "Mode          : cloud (push tag to trigger GitHub Actions)",
                "VersionFile   : $versionPath",
                "ReleaseNotes  : $releaseNotesFile",
                "ActionsUrl    : $actionsUrl",
                "ReleaseUrl    : $releaseUrl",
                "CustomRepoUrl : $customRepoUrl",
                "GitCommands   :",
                "  git add -- $VersionFile",
                "  git commit -m `"chore(release): 更新发布版本号为 $targetVersion`" -- $VersionFile",
                "  git tag $tagName",
                "  git push",
                "  git push origin $tagName"
            )
            if ($DryRun) {
                Set-Content -LiteralPath $gitLog -Value ($cloudPreviewLines -join [Environment]::NewLine) -Encoding UTF8
                Write-Host ''
                Write-Host '=== Cloud DryRun 预览（未修改 version.json、git 或 GitHub） ===' -ForegroundColor Yellow
                Write-Host ($cloudPreviewLines -join [Environment]::NewLine)
                $outcome = 'success'
                $summaryMessage = "云端发布 DryRun 完成：目标版本 $targetVersion（$tagName）。`n`n更新日志：$releaseNotesFile`n云端构建入口：$actionsUrl`n自定义插件库：$customRepoUrl`n`n未改动 version.json、git 或 GitHub。"
            } else {
                $stage = '更新 version.json 并推送 Tag 触发云端发布'
                $activeLog = $gitLog
                Invoke-PushReleaseTag -TargetVersionFilePath $versionPath -TargetVersionArg $VersionFile -PublishedVersion $targetVersion -ReleaseTagName $tagName -GitLogPath $gitLog
                $outcome = 'success'
                $summaryMessage = "已提交 version.json 并推送 Tag $tagName，GitHub Actions 云端编译与发版已触发。`n`n构建进度：$actionsUrl`n发布页面（完成后）：$releaseUrl`n自定义插件库：$customRepoUrl"
            }
        } else {
            $stage = '构建与打包 Dalamud 发布资产'
            $activeLog = $buildLog
            $previousNotesMode = $env:AEAssistNotesMode
            $previousVersionFile = $env:AEAssistVersionFile
            $previousReleaseVersion = $env:AEAssistReleaseVersion
            $previousReleaseBump = $env:AEAssistReleaseBump
            $previousRepoSlug = $env:AEAssistRepoSlug
            try {
                $env:AEAssistNotesMode = 'strict'
                $env:AEAssistVersionFile = $versionPath
                $env:AEAssistReleaseVersion = $targetVersion
                $env:AEAssistReleaseBump = $Bump
                $env:AEAssistRepoSlug = $effectiveRepoSlug
                $buildMode = if ($FullBuild) { 'full' } else { 'release' }
                $code = Invoke-Logged -Title "构建与打包 (build-release.bat $buildMode)" -LogPath $buildLog -Action { cmd.exe /c build-release.bat $buildMode }
            } finally {
                $env:AEAssistNotesMode = $previousNotesMode
                $env:AEAssistVersionFile = $previousVersionFile
                $env:AEAssistReleaseVersion = $previousReleaseVersion
                $env:AEAssistReleaseBump = $previousReleaseBump
                $env:AEAssistRepoSlug = $previousRepoSlug
            }
            if ($code -ne 0) { throw "构建或打包失败（退出码 $code）。" }

            $stage = '核对打包产物'
            $activeLog = $packageLog
            if (-not (Test-Path -LiteralPath $zipPath)) {
                throw "缺少打包产物：$zipPath"
            }
            if (-not (Test-Path -LiteralPath $toolsZipPath)) {
                throw "缺少打包产物：$toolsZipPath"
            }
            if (-not (Test-Path -LiteralPath $stagedMasterPath)) {
                throw "缺少打包产物：$stagedMasterPath"
            }
            $zipInfo = Get-Item -LiteralPath $zipPath
            $toolsZipInfo = Get-Item -LiteralPath $toolsZipPath
            $masterContent = Get-Content -LiteralPath $stagedMasterPath -Raw -Encoding UTF8
            $ghCommandPreview = "gh release create `"$tagName`" `"$zipPath`" `"$toolsZipPath`" `"$stagedMasterPath`" --repo `"$effectiveRepoSlug`" --title `"AEAssist4 $tagName`" --notes-file `"$releaseNotesFile`""

            $pkgSummaryLines = @(
                "TargetVersion : $targetVersion ($tagName)",
                ("ZipArtifact   : {0} ({1:N2} MB)" -f $zipInfo.FullName, ($zipInfo.Length / 1MB)),
                ("ToolsArtifact : {0} ({1:N2} MB)" -f $toolsZipInfo.FullName, ($toolsZipInfo.Length / 1MB)),
                "PluginMaster  : $stagedMasterPath",
                "CustomRepoUrl : $customRepoUrl",
                "ReleaseNotes  : $releaseNotesFile",
                "GhCommand     : $ghCommandPreview",
                "",
                "--- pluginmaster.json ---",
                $masterContent.TrimEnd()
            )
            Set-Content -LiteralPath $packageLog -Value ($pkgSummaryLines -join [Environment]::NewLine) -Encoding UTF8

            if ($DryRun) {
                Write-Host ''
                Write-Host '=== DryRun 预览（未修改 version.json、git 或 GitHub） ===' -ForegroundColor Yellow
                Write-Host ($pkgSummaryLines -join [Environment]::NewLine)
                $outcome = 'success'
                $summaryMessage = "DryRun 完成：目标版本 $targetVersion（$tagName）。`n`n产物：`n- $zipPath ({0:N2} MB)`n- $toolsZipPath ({1:N2} MB)`n- $stagedMasterPath`n- $releaseNotesFile`n`n自定义插件库：$customRepoUrl`n`n未改动 version.json、git 或 GitHub。" -f ($zipInfo.Length / 1MB), ($toolsZipInfo.Length / 1MB)
            } else {
                $stage = '更新 version.json 并推送 Tag'
                $activeLog = $gitLog
                Invoke-PushReleaseTag -TargetVersionFilePath $versionPath -TargetVersionArg $VersionFile -PublishedVersion $targetVersion -ReleaseTagName $tagName -GitLogPath $gitLog

                $stage = '创建 GitHub Release'
                $activeLog = $releaseLog
                $code = Invoke-Logged -Title "创建 GitHub Release ($tagName)" -LogPath $releaseLog -Action {
                    & gh release create $tagName $zipPath $toolsZipPath $stagedMasterPath --repo $effectiveRepoSlug --title "AEAssist4 $tagName" --notes-file $releaseNotesFile
                }
                if ($code -ne 0) {
                    throw "gh release create 失败（退出码 $code）。Tag $tagName 已推送，排查日志后可手动补发 Release：$ghCommandPreview"
                }

                $outcome = 'success'
                $summaryMessage = "版本 $targetVersion（$tagName）已发布至 GitHub Releases，version.json 与 Tag 已同步推送。`n`nGitHub Release：$releaseUrl`n自定义插件库：$customRepoUrl"
            }
        }
    } catch {
        $failureText = $_.Exception.Message
        if ($activeLog -and -not (Test-Path -LiteralPath $activeLog)) { $activeLog = $null }
        $message = "阶段：$stage`n原因：$failureText`n`n—— 该阶段日志最后几行 ——`n$(Get-LogTail -Path $activeLog)`n`n完整日志：$(if ($activeLog) { $activeLog } else { $logDir })"
        Show-ResultDialog -Outcome 'failure' -Message $message
        exit 1
    }

    $copiedToClipboard = $false
    if (-not $DryRun -and (Test-Path -LiteralPath $releaseNotesFile) -and -not $NoPrompt -and $env:AEASSIST4_RELEASE_NOPROMPT -ne '1') {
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
    if (-not $DryRun -and (Test-Path -LiteralPath $releaseNotesFile)) {
        if ($copiedToClipboard) {
            $notesSummary = "`n`n更新日志（Discord Markdown）已导出并复制到剪贴板：`n$releaseNotesFile"
        } else {
            $notesSummary = "`n`n更新日志（Discord Markdown）已导出：`n$releaseNotesFile"
        }
    }

    Show-ResultDialog -Outcome $outcome -Message ($summaryMessage + $notesSummary)
    exit 0
} finally {
    [Console]::OutputEncoding = $previousConsoleEncoding
    $OutputEncoding = $previousOutputEncoding
}
