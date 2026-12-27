[CmdletBinding()]
param(
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Release",
    [string]$OutDir = "",
    [string]$AcrDir = "",
    [switch]$Zip,
    [switch]$SkipCapabilityExport,
    [switch]$SkipSmoke,
    [switch]$Force
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
if ([string]::IsNullOrWhiteSpace($OutDir)) {
    $OutDir = Join-Path $RepoRoot "Output\$Configuration\TimelineSkills"
} else {
    $OutDir = [System.IO.Path]::GetFullPath($OutDir)
}

if ([string]::IsNullOrWhiteSpace($AcrDir)) {
    $AcrDir = Join-Path $RepoRoot "Output\$Configuration\ACR"
} else {
    $AcrDir = [System.IO.Path]::GetFullPath($AcrDir)
}

# 技能源统一在 .agents/skills/（与开发用技能同目录）；打包全部 5 个面向用户的 aeassist4-* 技能（4 个时间轴技能 + aeassist4-acr-author）。
$SkillsSrc = Join-Path $RepoRoot ".agents\skills"
$ValidatorOut = Join-Path $RepoRoot "Output\Tools\Timeline.Validator"
$ProfilesSrc = Join-Path $RepoRoot "acr\config\job-profiles"

if (-not (Test-Path $SkillsSrc)) {
    throw "Skills directory not found: $SkillsSrc"
}
if (-not (Test-Path (Join-Path $ValidatorOut "AEAssist4.Timeline.Validator.dll"))) {
    throw "Timeline.Validator output not found: $ValidatorOut. Build acr/AEAssist.ACR.sln first."
}

if ($Force -and (Test-Path -LiteralPath $OutDir)) {
    Remove-Item -Recurse -Force $OutDir
}
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

$OutDirFull = (Resolve-Path -LiteralPath $OutDir).Path.TrimEnd('\', '/')
$ExpectedRelPaths = New-Object 'System.Collections.Generic.HashSet[string]' ([System.StringComparer]::OrdinalIgnoreCase)

function Copy-FileIfChanged {
    param(
        [Parameter(Mandatory)][System.IO.FileInfo]$Source,
        [Parameter(Mandatory)][string]$DestinationPath
    )
    if (Test-Path -LiteralPath $DestinationPath) {
        $dstInfo = [System.IO.FileInfo]::new($DestinationPath)
        if ($dstInfo.Length -eq $Source.Length -and $dstInfo.LastWriteTimeUtc -eq $Source.LastWriteTimeUtc) {
            return
        }
    } else {
        $targetDir = Split-Path -Parent $DestinationPath
        if (-not (Test-Path -LiteralPath $targetDir)) {
            [void][System.IO.Directory]::CreateDirectory($targetDir)
        }
    }
    [System.IO.File]::Copy($Source.FullName, $DestinationPath, $true)
}

function Copy-DirIfChanged {
    param(
        [Parameter(Mandatory)][string]$SourceDir,
        [Parameter(Mandatory)][string]$DestDir
    )
    $srcFull = (Resolve-Path -LiteralPath $SourceDir).Path.TrimEnd('\', '/')
    Get-ChildItem -LiteralPath $srcFull -Recurse -File | ForEach-Object {
        $rel = $_.FullName.Substring($srcFull.Length).TrimStart('\', '/')
        $targetPath = Join-Path $DestDir $rel
        $outRel = $targetPath.Substring($OutDirFull.Length).TrimStart('\', '/') -replace '\\', '/'
        [void]$ExpectedRelPaths.Add($outRel)
        Copy-FileIfChanged -Source $_ -DestinationPath $targetPath
    }
}

# 1. Copy user-facing skills, installer scripts, & Python visualization scripts.
Get-ChildItem -Path $SkillsSrc -Directory -Filter "aeassist4-*" | ForEach-Object {
    Copy-DirIfChanged -SourceDir $_.FullName -DestDir (Join-Path $OutDir $_.Name)
}
Copy-DirIfChanged -SourceDir (Join-Path $SkillsSrc "scripts") -DestDir (Join-Path $OutDir "scripts")
foreach ($docMap in @(
    @{ Src = "timeline-bundle.README.md"; Dst = "README.md" },
    @{ Src = "install-skills.ps1"; Dst = "install-skills.ps1" },
    @{ Src = "install-skills.bat"; Dst = "install-skills.bat" },
    @{ Src = "open-studio.bat"; Dst = "open-studio.bat" }
)) {
    $srcFile = Get-Item -LiteralPath (Join-Path $SkillsSrc $docMap.Src)
    [void]$ExpectedRelPaths.Add($docMap.Dst)
    Copy-FileIfChanged -Source $srcFile -DestinationPath (Join-Path $OutDir $docMap.Dst)
}

# 2. Copy runtime Timeline.Validator CLI into cli/ (runtime files + whitelisted data dirs only).
#    下面这些程序集在宿主 csproj 里是 Private=false 的「游戏内由 Dalamud 共享加载」引用，
#    被 CopyLocalLockFileAssemblies 顺带拷进了 CLI 输出，而 CLI 的任何入口（validate L1-L5 /
#    studio / export-api / export-capabilities / verify-acr / generate-*）都不会触达：
#    TerraFX 是 D3D11/COM 互操作（27 MB），Harmony/Iced/BCnEncoder/Reloaded/HexaGen 是游戏内
#    注入、x86 反汇编与纹理路径，MCP/AI/Reactive 是宿主插件侧的运行时；ImPlot/ImGuizmo 是宿主
#    Studio 面板的图表绑定，CLI 自带的 web Studio 用不到；Roslyn 与宿主完全同版本，打包后
#    由 SharedAssemblyResolver 从插件根目录解析，不重复入包。剔除后 cli/ 从约 78 MB
#    降到约 28 MB。要动这份名单先看第 6 步的打包冒烟：它用打包后的 cli/ 真跑 L1-L5 + verify-acr
#    + Studio，漏拷任何真正需要的程序集都会当场失败。
#    注意 FFXIVClientStructs.dll 与 InteropGenerator.Runtime.dll 不在名单里：L5 激活 ACR 时
#    Dalamud 类型链会隐式拉起它们，删掉会让 L5 报 L5-INTERPRETER-REJECTED。
$CliDroppedAssemblies = @(
    "TerraFX.Interop.Windows.dll",
    "0Harmony.dll",
    "Iced.dll",
    "BCnEncoder.dll",
    "Reloaded.Hooks.Definitions.dll",
    "Reloaded.Memory.dll",
    "HexaGen.Runtime.dll",
    "ModelContextProtocol.Core.dll",
    "Microsoft.Extensions.AI.Abstractions.dll",
    "System.Reactive.dll",
    "Microsoft.Extensions.ObjectPool.dll",
    "Dalamud.Bindings.ImPlot.dll",
    "Dalamud.Bindings.ImGuizmo.dll",
    "Microsoft.CodeAnalysis.dll",
    "Microsoft.CodeAnalysis.CSharp.dll"
)
$CliDest = Join-Path $OutDir "cli"
New-Item -ItemType Directory -Force -Path $CliDest | Out-Null
Get-ChildItem -Path $ValidatorOut -File |
    Where-Object { $_.Extension -notin @(".pdb", ".xml") -and $_.Name -notin $CliDroppedAssemblies } |
    ForEach-Object {
        $targetPath = Join-Path $CliDest $_.Name
        $outRel = $targetPath.Substring($OutDirFull.Length).TrimStart('\', '/') -replace '\\', '/'
        [void]$ExpectedRelPaths.Add($outRel)
        Copy-FileIfChanged -Source $_ -DestinationPath $targetPath
    }
# 只带走运行期真正读取的数据目录：job-profiles 由 generate-job 从 cli/ 或 bundle 根读取；
# zh-Hans/（Roslyn 卫星资源，Roslyn 已共享）不复制。
foreach ($cliDataDir in @("job-profiles")) {
    $src = Join-Path $ValidatorOut $cliDataDir
    if (Test-Path $src) {
        Copy-DirIfChanged -SourceDir $src -DestDir (Join-Path $CliDest $cliDataDir)
    }
}

# 3. Copy job-profiles into job-profiles/.
$ProfilesDest = Join-Path $OutDir "job-profiles"
New-Item -ItemType Directory -Force -Path $ProfilesDest | Out-Null
if (Test-Path $ProfilesSrc) {
    Get-ChildItem -Path $ProfilesSrc -File -Filter "*.json" | ForEach-Object {
        $targetPath = Join-Path $ProfilesDest $_.Name
        $outRel = $targetPath.Substring($OutDirFull.Length).TrimStart('\', '/') -replace '\\', '/'
        [void]$ExpectedRelPaths.Add($outRel)
        Copy-FileIfChanged -Source $_ -DestinationPath $targetPath
    }
}

# Prune stale files outside capabilities/ when running incrementally.
if (-not $Force) {
    Get-ChildItem -LiteralPath $OutDirFull -Recurse -File -ErrorAction SilentlyContinue | ForEach-Object {
        $outRel = $_.FullName.Substring($OutDirFull.Length).TrimStart('\', '/') -replace '\\', '/'
        if ($outRel.StartsWith("capabilities/", [System.StringComparison]::OrdinalIgnoreCase)) { return }
        if (-not $ExpectedRelPaths.Contains($outRel)) {
            Remove-Item -LiteralPath $_.FullName -Force
        }
    }
}

# 4. Export ACR capability manifests into capabilities/ (skip when inputs match cached stamp).
$CapsDest = Join-Path $OutDir "capabilities"
New-Item -ItemType Directory -Force -Path $CapsDest | Out-Null
if (-not $SkipCapabilityExport -and (Test-Path $AcrDir)) {
    $CliDll = Join-Path $CliDest "AEAssist4.Timeline.Validator.dll"
    $CapsStampPath = Join-Path $CapsDest ".stamp"
    $Sha256 = [System.Security.Cryptography.SHA256]::Create()
    try {
        $sb = New-Object System.Text.StringBuilder
        Get-ChildItem -LiteralPath $CliDest -File -Filter "*.dll" | Sort-Object Name | ForEach-Object {
            [void]$sb.AppendLine("cli/$($_.Name)|$($_.Length)|$($_.LastWriteTimeUtc.Ticks)")
        }
        Get-ChildItem -LiteralPath $AcrDir -Directory | Sort-Object Name | ForEach-Object {
            $acrDll = Join-Path $_.FullName "$($_.Name).dll"
            if (Test-Path -LiteralPath $acrDll) {
                $acrInfo = Get-Item -LiteralPath $acrDll
                [void]$sb.AppendLine("$($_.Name)|$($acrInfo.Length)|$($acrInfo.LastWriteTimeUtc.Ticks)")
            }
        }
        $capsHash = ([System.BitConverter]::ToString($Sha256.ComputeHash([System.Text.Encoding]::UTF8.GetBytes($sb.ToString()))) -replace '-', '').ToLowerInvariant()
    } finally {
        $Sha256.Dispose()
    }
    $existingCapsStamp = if (Test-Path -LiteralPath $CapsStampPath) { (Get-Content -LiteralPath $CapsStampPath -Raw -Encoding UTF8).Trim() } else { "" }
    $existingCapsCount = @(Get-ChildItem -LiteralPath $CapsDest -File -Filter "*.json" -ErrorAction SilentlyContinue).Count
    if (-not $Force -and $existingCapsStamp -eq $capsHash -and $existingCapsCount -gt 0) {
        Write-Host "OK   capabilities unchanged (skipped export-capabilities)"
    } else {
        & dotnet $CliDll export-capabilities --acr-dir $AcrDir --out-dir $CapsDest
        if ($LASTEXITCODE -ne 0) {
            throw "export-capabilities failed with exit code $LASTEXITCODE"
        }
        [System.IO.File]::WriteAllText($CapsStampPath, $capsHash + "`n", [System.Text.UTF8Encoding]::new($false))
    }
}

# 5. Runtime logs are re-created by both the capability export above and the smoke below; the final
#    sweep at the end of this script drops them so the shipped cli/ stays clean.

# 6. Smoke the packaged CLI with the real user-facing entry points: a missing runtime assembly
#    must fail the packaging here instead of on the user's machine.
function Invoke-CliBundleSmoke {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$CliDir,
        [Parameter(Mandatory)][string]$CapabilitiesDir,
        [Parameter(Mandatory)][string]$AcrDir
    )

    $CliDll = Join-Path $CliDir "AEAssist4.Timeline.Validator.dll"
    $UwuEnc = Join-Path $RepoRoot "data\packs\_official\timeline\encounters\ultimate\uwu.encounter.json"
    $UwuJob = Join-Path $RepoRoot "data\packs\_official\timeline\jobs\ultimate\ai.bard\uwu.job.json"
    $M10sEnc = Join-Path $RepoRoot "data\packs\_official\timeline\encounters\savage\m10s.encounter.json"
    $M10sJob = Join-Path $RepoRoot "data\packs\_official\timeline\jobs\savage\ai.mch\m10s.job.json"

    $Encounter = $null
    $Job = $null
    $TempSmokeDir = $null

    if ((Test-Path $UwuEnc) -and (Test-Path $UwuJob)) {
        $Encounter = $UwuEnc
        $Job = $UwuJob
    } elseif ((Test-Path $M10sEnc) -and (Test-Path $M10sJob)) {
        $Encounter = $M10sEnc
        $Job = $M10sJob
    } elseif (Test-Path $M10sEnc) {
        $TempSmokeDir = Join-Path ([System.IO.Path]::GetTempPath()) ("ae4-skills-smoke-" + [System.Guid]::NewGuid().ToString("N"))
        New-Item -ItemType Directory -Force -Path $TempSmokeDir | Out-Null
        $Encounter = $M10sEnc
        $Job = Join-Path $TempSmokeDir "m10s.job.json"
        & dotnet $CliDll generate-job --encounter-file $Encounter --profile bard --out $Job
        if ($LASTEXITCODE -ne 0) {
            throw "CLI smoke failed: generate-job exited with $LASTEXITCODE"
        }
    }

    try {
        # 基准文件缺失必须硬失败：旧 v4 作者产物（encounter/job 轴）是打包 smoke 的回读样本，
        # 缺失时不能仅告警跳过而让打包误判通过。
        if ($null -eq $Encounter -or $null -eq $Job) {
            throw "CLI smoke failed: baseline encounter/job not found under data\packs\_official\timeline (expected uwu or m10s encounter/job axis). Packaging smoke cannot pass unverified."
        }
        & dotnet $CliDll parse-job --encounter $Encounter --job $Job --capabilities $CapabilitiesDir --acr-dir $AcrDir | Out-Null
        if ($LASTEXITCODE -ne 0) {
            throw "CLI smoke failed: parse-job exited with $LASTEXITCODE"
        }

        # L1-L5 with --acr-dir: only this path activates the ACR and the L5 simulation, which is what
        # implicitly pulls Dalamud/FFXIVClientStructs. Without --acr-dir L5 silently skips and a broken
        # bundle would still pass.
        & dotnet $CliDll validate --level=all --encounter $Encounter --job $Job --capabilities $CapabilitiesDir --acr-dir $AcrDir
        if ($LASTEXITCODE -ne 0) {
            throw "CLI smoke failed: validate L1-L5 exited with $LASTEXITCODE"
        }

        # 内容包索引 smoke（只读）：校验 pack.json 的 bundle 索引/预报/轴分层绑定；索引缺失必须硬失败。
        $PackDir = Join-Path $RepoRoot "data\packs\_official"
        if (-not (Test-Path -LiteralPath (Join-Path $PackDir "pack.json"))) {
            throw "CLI smoke failed: content pack index not found at '$PackDir\pack.json'. Index/forecast/old-axis binding smoke cannot be skipped."
        }
        & dotnet $CliDll validate --level=all --pack $PackDir
        if ($LASTEXITCODE -ne 0) {
            throw "CLI smoke failed: validate --level=all --pack exited with $LASTEXITCODE"
        }

        $AcrPackage = Get-ChildItem -Path $AcrDir -Directory |
            Where-Object { Test-Path (Join-Path $_.FullName ($_.Name + ".dll")) } |
            Select-Object -First 1
        if ($null -ne $AcrPackage) {
            & dotnet $CliDll verify-acr --acr-dir $AcrDir --acr $AcrPackage.Name --duration-sec 5
            if ($LASTEXITCODE -ne 0) {
                throw "CLI smoke failed: verify-acr $($AcrPackage.Name) exited with $LASTEXITCODE"
            }
        }

        # Studio is the GUI entry users launch from the plugin; if its dependencies are missing the
        # HTTP listener never comes up. Full migration: Timeline Studio discovers/saves packs via
        # --packs-dir (user writable Packs root) + --bundled-packs-dir (bundled/read-only Packs root).
        $Port = Get-Random -Minimum 53100 -Maximum 53900
        $SmokePacksRoot = Join-Path ([System.IO.Path]::GetTempPath()) ("ae4-skills-packs-" + [System.Guid]::NewGuid().ToString("N"))
        New-Item -ItemType Directory -Force -Path $SmokePacksRoot | Out-Null
        $BundledPacksRoot = Join-Path $RepoRoot "data\packs"
        $StudioProcess = Start-Process -FilePath "dotnet" `
            -ArgumentList @("`"$CliDll`"", "studio", "--no-open", "--port", "$Port", "--packs-dir", "`"$SmokePacksRoot`"", "--bundled-packs-dir", "`"$BundledPacksRoot`"") `
            -PassThru -WindowStyle Hidden
        try {
            $Ready = $false
            for ($attempt = 0; $attempt -lt 30; $attempt++) {
                Start-Sleep -Milliseconds 500
                try {
                    $Response = Invoke-WebRequest -UseBasicParsing -Uri "http://127.0.0.1:$Port/" -TimeoutSec 2
                    if ($Response.StatusCode -eq 200) {
                        $Ready = $true
                        break
                    }
                } catch {
                    # The listener is still starting; keep polling until the attempt budget is spent.
                }
            }
            if (-not $Ready) {
                throw "CLI smoke failed: studio server did not answer on http://127.0.0.1:$Port/"
            }
        } finally {
            if (-not $StudioProcess.HasExited) {
                Stop-Process -Id $StudioProcess.Id -Force -ErrorAction SilentlyContinue
            }
            if (Test-Path -LiteralPath $SmokePacksRoot) {
                Remove-Item -LiteralPath $SmokePacksRoot -Recurse -Force -ErrorAction SilentlyContinue
            }
        }

        Write-Host "OK   CLI smoke: parse-job + L1-L5 (pack timeline baseline) + validate --pack (bundle index/forecast/axes) + verify-acr + studio"
    } finally {
        if ($null -ne $TempSmokeDir -and (Test-Path $TempSmokeDir)) {
            Remove-Item -Recurse -Force $TempSmokeDir -ErrorAction SilentlyContinue
        }
    }
}

if (-not $SkipSmoke) {
    Invoke-CliBundleSmoke -CliDir $CliDest -CapabilitiesDir $CapsDest -AcrDir $AcrDir
}

# 7. Drop runtime logs left by the capability export and the smoke run.
# `cli/Log` is created by whichever command runs with the CLI directory as cwd, so clear every
# "Log" directory under the bundle, not just the top-level one.
Get-ChildItem -Path $CliDest -Recurse -Directory -Filter "Log" -ErrorAction SilentlyContinue |
    Remove-Item -Recurse -Force -ErrorAction SilentlyContinue
Get-ChildItem -Path $CliDest -Recurse -File -Filter "*.log" -ErrorAction SilentlyContinue |
    Remove-Item -Force -ErrorAction SilentlyContinue

Write-Host "OK   packaged TimelineSkills -> $OutDir"

if ($Zip) {    $ZipPath = "$OutDir.zip"
    if (Test-Path $ZipPath) {
        Remove-Item -Force $ZipPath
    }
    Compress-Archive -Path (Join-Path $OutDir "*") -DestinationPath $ZipPath -Force
    Write-Host "OK   archived -> $ZipPath"
}
