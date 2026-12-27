#requires -Version 5.1
<#
.SYNOPSIS
    从指定 Contracts DLL 反射生成规范化的公开表面基线文本。

.DESCRIPTION
    基线生成方法（见同目录 README.md）：
      1. 对旧 v2 冻结 DLL 生成旧表面（只读参考，用于旧表面 ⊆ 新表面断言）：
         powershell -NoProfile -ExecutionPolicy Bypass -File test/AEAssist4.CombatRoutine.Tests/Assets/contracts-surface/generate-surface.ps1 `
           -AssemblyPath artifacts/collaboration/packages/v2-release/host/AEAssist4.CombatRoutine.Contracts.dll `
           -OutputPath test/AEAssist4.CombatRoutine.Tests/Assets/contracts-surface/LegacyContractsV2Surface.txt
      2. API 变更后显式刷新当前表面基线（必须先审阅 diff，确认只有预期的新增/允许的版本常量变化）：
         powershell -NoProfile -ExecutionPolicy Bypass -File test/AEAssist4.CombatRoutine.Tests/Assets/contracts-surface/generate-surface.ps1 `
           -AssemblyPath <当前 Release Contracts DLL> `
           -OutputPath test/AEAssist4.CombatRoutine.Tests/Assets/contracts-surface/CurrentContractsSurface.txt

    工具直接编译测试辅助 source（test/AEAssist4.CombatRoutine.Tests/Contracts/ContractsPublicSurface.cs）与测试共用同一份格式化实现；
    脚本把源码复制到临时目录再 `dotnet run`，不会把工具源码留在测试工程目录内（避免被测试工程默认 Compile glob 收走）。
#>
param(
    [Parameter(Mandatory = $true)][string]$AssemblyPath,
    [Parameter(Mandatory = $true)][string]$OutputPath
)

$ErrorActionPreference = 'Stop'
$repoRoot = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..\..\..'))
$resolvedAssembly = if ([System.IO.Path]::IsPathRooted($AssemblyPath)) { $AssemblyPath } else { Join-Path $repoRoot $AssemblyPath }
if (!(Test-Path -LiteralPath $resolvedAssembly)) { throw "Contracts DLL not found: $resolvedAssembly" }
$resolvedOutput = if ([System.IO.Path]::IsPathRooted($OutputPath)) { $OutputPath } else { Join-Path $repoRoot $OutputPath }
$helperSource = Join-Path $PSScriptRoot '..\..\Contracts\ContractsPublicSurface.cs'
if (!(Test-Path -LiteralPath $helperSource)) { throw "surface helper not found: $helperSource" }

$tempRoot = Join-Path ([System.IO.Path]::GetTempPath()) ('aeassist4-contracts-surface-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force -Path $tempRoot | Out-Null
try {
    Copy-Item -LiteralPath $helperSource -Destination (Join-Path $tempRoot 'ContractsPublicSurface.cs')
    $program = @'
using System.Reflection;
using System.Runtime.Loader;
using System.Text;
using AEAssist4.CombatRoutine.Tests;

if (args.Length != 2)
{
    Console.Error.WriteLine("usage: <assembly-path> <output-path>");
    return 2;
}

var assemblyPath = Path.GetFullPath(args[0]);
var outputPath = Path.GetFullPath(args[1]);
var probeDir = Path.GetDirectoryName(assemblyPath)!;
var context = new AssemblyLoadContext("contracts-surface-" + Guid.NewGuid().ToString("N"), isCollectible: true);
context.Resolving += (alc, name) =>
{
    var candidate = Path.Combine(probeDir, name.Name + ".dll");
    return File.Exists(candidate) ? alc.LoadFromAssemblyPath(candidate) : null;
};
try
{
    var assembly = context.LoadFromAssemblyPath(assemblyPath);
    var lines = ContractsPublicSurface.Format(assembly);
    Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);
    File.WriteAllText(outputPath, ContractsPublicSurface.Serialize(lines), new UTF8Encoding(false));
    Console.WriteLine($"surface: {assembly.GetName().Name} -> {lines.Length} lines -> {outputPath}");
    return 0;
}
finally
{
    context.Unload();
}
'@
    Set-Content -LiteralPath (Join-Path $tempRoot 'Program.cs') -Value $program -Encoding UTF8
    $project = @'
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
  </PropertyGroup>
</Project>
'@
    Set-Content -LiteralPath (Join-Path $tempRoot 'ContractsSurface.csproj') -Value $project -Encoding UTF8
    & dotnet run --project (Join-Path $tempRoot 'ContractsSurface.csproj') -c Release -- $resolvedAssembly $resolvedOutput
    if ($LASTEXITCODE -ne 0) { throw "surface generation failed: exit=$LASTEXITCODE" }
}
finally {
    if (Test-Path -LiteralPath $tempRoot) { Remove-Item -LiteralPath $tempRoot -Recurse -Force -ErrorAction SilentlyContinue }
}
