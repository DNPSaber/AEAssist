param(
    [ValidateSet('all', 'host', 'combat', 'bard', 'tank')]
    [string]$Suite = 'all',
    [ValidateSet('zh-CN', 'en')]
    [string]$Lang = 'zh-CN',
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release',
    [string]$Out = '',
    [string]$Viewport = '1440x900',
    [switch]$Headed,
    [switch]$Annotate,
    [string]$Baseline = '',
    [switch]$UpdateBaselines,
    [switch]$NoBuild
)

$ErrorActionPreference = 'Stop'
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
Set-Location $repoRoot

if ([string]::IsNullOrWhiteSpace($Out)) {
    $Out = Join-Path 'artifacts\ui-tests' $Lang.ToLowerInvariant()
}

$env:TEMP = Join-Path $repoRoot '.tmp\ae4test'
$env:TMP = $env:TEMP
New-Item -ItemType Directory -Force -Path $env:TEMP | Out-Null

if (-not $NoBuild) {
    Write-Host "Building Simulator ($Configuration x64)..."
    dotnet build test/AEAssist4.Simulator -c $Configuration -p:Platform=x64
    if ($LASTEXITCODE -ne 0) {
        exit $LASTEXITCODE
    }
}

$simDll = Join-Path $repoRoot "Output\$Configuration\Simulator\AEAssist4.Simulator.dll"
if (-not (Test-Path $simDll)) {
    Write-Error "Simulator DLL not found at '$simDll'. Build first or omit -NoBuild."
    exit 1
}

$acrDir = Join-Path $repoRoot "Output\$Configuration\ACR"
$cliArgs = @(
    $simDll,
    '--ui-test',
    "--suite=$Suite",
    "--lang=$Lang",
    "--out=$Out",
    "--viewport=$Viewport"
)

if (Test-Path $acrDir) {
    $cliArgs += "--acr=$acrDir"
}
if ($Headed) {
    $cliArgs += '--headed'
}
if ($Annotate) {
    $cliArgs += '--annotate'
}
if (-not [string]::IsNullOrWhiteSpace($Baseline)) {
    $cliArgs += "--baseline=$Baseline"
}
if ($UpdateBaselines) {
    $cliArgs += '--update-baselines'
}

Write-Host "Running UI automation: Suite=$Suite Lang=$Lang Out=$Out"
& dotnet @cliArgs
$code = $LASTEXITCODE
if ($code -ne 0) {
    Write-Host "UI automation FAILED (exit=$code). Report: $(Join-Path $Out 'report.html')"
    exit $code
}

Write-Host "UI automation PASSED. Report: $(Join-Path $Out 'report.html')"
exit 0
