#requires -Version 5.1
<#
.SYNOPSIS
    用 B01 冻结的旧 Contracts DLL 预编译最小旧 v1 / 旧 v2 ACR 包夹具（只运行一次，产物嵌入测试资源）。

.DESCRIPTION
    - v1 夹具：引用 v1-bard-20251120 的旧 Contracts（339456 B，2025-11-20），程序集声明无 ContractVersion 命名参数。
    - v2 夹具：引用 v2-release/host 的旧 Contracts（339456 B，2026-12-27 冻结前），程序集显式 ContractVersion = 2。
    - 绝不使用当前仓库 Contracts 重新编译旧夹具；测试运行期只从嵌入资源复制到临时目录。
    - 脚本不依赖测试工程构建，直接用 SDK 自带 Roslyn csc 编译，并写出 fixture-manifest.json（来源与 SHA256）。
#>
param(
    [string]$V1ContractsPath = 'artifacts/collaboration/packages/v1-bard-20251120/AEAssist4.CombatRoutine.Contracts.dll',
    [string]$V2ContractsPath = 'artifacts/collaboration/packages/v2-release/host/AEAssist4.CombatRoutine.Contracts.dll',
    [string]$OutputDirectory = ''
)

$ErrorActionPreference = 'Stop'
$repoRoot = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..\..\..'))
function Resolve-RepoPath([string]$path) {
    if ([System.IO.Path]::IsPathRooted($path)) { return $path }
    return Join-Path $repoRoot $path
}
$v1Contracts = Resolve-RepoPath $V1ContractsPath
$v2Contracts = Resolve-RepoPath $V2ContractsPath
foreach ($item in @($v1Contracts, $v2Contracts)) {
    if (!(Test-Path -LiteralPath $item)) { throw "old Contracts DLL not found: $item" }
}
$outRoot = if ($OutputDirectory) { Resolve-RepoPath $OutputDirectory } else { $PSScriptRoot }

# 定位 SDK csc 与 net10.0 引用程序集包（按版本取最新）。
$dotnetRoot = Split-Path (Get-Command dotnet).Source
$sdk = Get-ChildItem (Join-Path $dotnetRoot 'sdk') -Directory | Sort-Object { [version]$_.Name } -Descending | Select-Object -First 1
$csc = Join-Path $sdk.FullName 'Roslyn\bincore\csc.dll'
if (!(Test-Path -LiteralPath $csc)) { throw "csc.dll not found: $csc" }
$refPack = Get-ChildItem (Join-Path $dotnetRoot 'packs\Microsoft.NETCore.App.Ref') -Directory | Sort-Object { [version]$_.Name } -Descending | Select-Object -First 1
$refDir = Join-Path $refPack.FullName 'ref\net10.0'
if (!(Test-Path -LiteralPath $refDir)) { throw "net10.0 reference pack not found: $refDir" }
$refs = @(Get-ChildItem $refDir -Filter *.dll | ForEach-Object { '-r:' + $_.FullName })
$probeSource = Join-Path $PSScriptRoot 'src\Probe.cs.txt'

function Build-Fixture([string]$name, [string]$contractsPath, [string]$sourceFile) {
    $srcDir = Join-Path $outRoot 'src'
    $outDir = Join-Path $outRoot $name
    New-Item -ItemType Directory -Force -Path $outDir | Out-Null
    $tempDir = Join-Path ([System.IO.Path]::GetTempPath()) ('aeassist4-b04-fixture-' + [Guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Force -Path $tempDir | Out-Null
    try {
        $sourceText = Get-Content -LiteralPath (Join-Path $srcDir $sourceFile) -Raw
        $probeText = Get-Content -LiteralPath $probeSource -Raw
        $mainCs = Join-Path $tempDir 'Package.cs'
        $probeCs = Join-Path $tempDir 'Probe.cs'
        [System.IO.File]::WriteAllText($mainCs, $sourceText, (New-Object System.Text.UTF8Encoding($false)))
        [System.IO.File]::WriteAllText($probeCs, $probeText, (New-Object System.Text.UTF8Encoding($false)))
        $outDll = Join-Path $outDir ($name + '.dll')
        $contractsRef = '-r:' + $contractsPath
        $arguments = @($csc, '-nologo', '-target:library', '-langversion:latest', '-nullable:disable', '-debug-', '-deterministic', '-optimize+', '-warn:4', "-out:$outDll") + $refs + @($contractsRef, $mainCs, $probeCs)
        & dotnet @arguments
        if ($LASTEXITCODE -ne 0) { throw "fixture build failed for $name (exit=$LASTEXITCODE)" }
        return $outDll
    }
    finally {
        if (Test-Path -LiteralPath $tempDir) { Remove-Item -LiteralPath $tempDir -Recurse -Force -ErrorAction SilentlyContinue }
    }
}

$v1Dll = Build-Fixture 'LegacyV1Package' $v1Contracts 'LegacyV1Package.cs.txt'
$v2Dll = Build-Fixture 'LegacyV2Package' $v2Contracts 'LegacyV2Package.cs.txt'

function Get-Hash([string]$path) { (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant() }
$manifest = [ordered]@{
    schemaVersion = 1
    note = 'B04 legacy binary fixtures: precompiled once against B01-frozen old Contracts DLLs; never rebuild against current Contracts.'
    builtFromCommit = (git -C $repoRoot rev-parse HEAD)
    v1 = [ordered]@{
        contractsSource = $V1ContractsPath
        contractsSha256 = Get-Hash $v1Contracts
        contractsBytes = (Get-Item -LiteralPath $v1Contracts).Length
        packageAssembly = 'LegacyV1Package/LegacyV1Package.dll'
        packageSha256 = Get-Hash $v1Dll
        packageBytes = (Get-Item -LiteralPath $v1Dll).Length
        declaration = '[assembly: CombatRoutinePackage("test.legacy.v1")] (no ContractVersion named argument)'
    }
    v2 = [ordered]@{
        contractsSource = $V2ContractsPath
        contractsSha256 = Get-Hash $v2Contracts
        contractsBytes = (Get-Item -LiteralPath $v2Contracts).Length
        packageAssembly = 'LegacyV2Package/LegacyV2Package.dll'
        packageSha256 = Get-Hash $v2Dll
        packageBytes = (Get-Item -LiteralPath $v2Dll).Length
        declaration = '[assembly: CombatRoutinePackage("test.legacy.v2", ContractVersion = 2)]'
    }
}
$manifestPath = Join-Path $outRoot 'fixture-manifest.json'
$manifest | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $manifestPath -Encoding UTF8
Write-Host "v1: $v1Dll sha256=$(Get-Hash $v1Dll)"
Write-Host "v2: $v2Dll sha256=$(Get-Hash $v2Dll)"
Write-Host "manifest: $manifestPath"
