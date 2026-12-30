[CmdletBinding()]
param(
    [ValidateSet("auto", "claude", "antigravity", "codex", "cursor", "all")]
    [string]$Target = "auto",
    [string]$ProjectDir = "",
    # 用户可写 Packs 根目录（`<packsDir>/<packId>/duties/<dutyKey>/timeline/...`）；保留别名以兼容既有调用。
    [Alias("TimelinesDir")]
    [string]$PacksDir = "",
    [bool]$IncludeAcrAuthor = $true,
    [switch]$NoPause,
    [switch]$RequireDotNet
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

function Test-DotNet10Runtime {
    $dotnetCmd = Get-Command dotnet -ErrorAction SilentlyContinue
    if ($null -eq $dotnetCmd) {
        return $false
    }

    try {
        $runtimes = & dotnet --list-runtimes 2>$null
        if ($LASTEXITCODE -ne 0 -or $null -eq $runtimes) {
            return $false
        }
        foreach ($line in $runtimes) {
            if ($line -match "Microsoft\.NETCore\.App\s+10\.") {
                return $true
            }
        }
    } catch {
        return $false
    }

    return $false
}

function Get-UserConfigPath {
    $localAppData = [Environment]::GetFolderPath([Environment+SpecialFolder]::LocalApplicationData)
    if (-not [string]::IsNullOrWhiteSpace($localAppData)) {
        return (Join-Path $localAppData "AEAssist4\timeline-cli.json")
    }

    $homeDir = [Environment]::GetFolderPath([Environment+SpecialFolder]::UserProfile)
    if ([string]::IsNullOrWhiteSpace($homeDir)) {
        $homeDir = $HOME
    }
    return (Join-Path $homeDir ".config\aeassist4\timeline-cli.json")
}

function Get-DetectedPacksDir([string]$ScriptRoot) {
    $appData = [Environment]::GetFolderPath([Environment+SpecialFolder]::ApplicationData)
    if ([string]::IsNullOrWhiteSpace($appData)) {
        $appData = $env:APPDATA
    }

    $cnDir = Join-Path $appData "XIVLauncherCN\pluginConfigs\AEAssist4\Packs"
    $globalDir = Join-Path $appData "XIVLauncher\pluginConfigs\AEAssist4\Packs"

    # In production Dalamud installs (`installedPlugins/AEAssist4/<version>/TimelineSkills`),
    # user-authored content packs must go to persistent `pluginConfigs/AEAssist4/Packs` rather than
    # the versioned plugin folder (which Dalamud replaces on every update).
    if (-not [string]::IsNullOrWhiteSpace($ScriptRoot)) {
        $parentDir = Split-Path -Parent $ScriptRoot
        if (-not [string]::IsNullOrWhiteSpace($parentDir)) {
            $isInstalledPluginDir = $parentDir -match '[\\/]installedPlugins[\\/]AEAssist4([\\/]|$)'
            if (-not $isInstalledPluginDir) {
                $hasDevRoot = (Test-Path (Join-Path $parentDir "AEAssist4.dll")) -or
                              (Test-Path (Join-Path $parentDir "AEAssist4\AEAssist4.dll")) -or
                              (Test-Path (Join-Path $parentDir "Packs"))
                if ($hasDevRoot) {
                    return (Join-Path $parentDir "Packs")
                }
            }
        }
    }

    if (Test-Path $cnDir) {
        return $cnDir
    }
    if (Test-Path $globalDir) {
        return $globalDir
    }

    return $cnDir
}

function Write-Utf8NoBom([string]$Path, [string]$Content) {
    $parent = [System.IO.Path]::GetDirectoryName($Path)
    if (-not [string]::IsNullOrWhiteSpace($parent)) {
        New-Item -ItemType Directory -Force -Path $parent | Out-Null
    }
    $utf8NoBom = [System.Text.UTF8Encoding]::new($false)
    [System.IO.File]::WriteAllText($Path, $Content, $utf8NoBom)
}

function Resolve-RepoRootFromScript([string]$ScriptRoot) {
    $parent1 = Split-Path -Parent $ScriptRoot
    if (-not [string]::IsNullOrWhiteSpace($parent1)) {
        $parent2 = Split-Path -Parent $parent1
        if (-not [string]::IsNullOrWhiteSpace($parent2) -and (Test-Path (Join-Path $parent2 "AEAssist4.sln"))) {
            return $parent2
        }
    }
    return ""
}

# 1. Check .NET 10 runtime availability.
$hasDotNet10 = Test-DotNet10Runtime
if (-not $hasDotNet10) {
    Write-Warning ".NET 10 Runtime (Microsoft.NETCore.App 10.x) was not detected. Download it from: https://dotnet.microsoft.com/download/dotnet/10.0"
    if ($RequireDotNet) {
        throw ".NET 10 Runtime is required (-RequireDotNet specified). Install from https://dotnet.microsoft.com/download/dotnet/10.0"
    }
} else {
    Write-Host "OK   detected .NET 10 runtime"
}

# 2. Discover skill folders next to script.
$ScriptRoot = (Resolve-Path $PSScriptRoot).Path
$SkillDirs = @(Get-ChildItem -Path $ScriptRoot -Directory -Filter "aeassist4-*" | Sort-Object Name)
if (-not $IncludeAcrAuthor) {
    $SkillDirs = @($SkillDirs | Where-Object { $_.Name -ne "aeassist4-acr-author" })
}
if ($SkillDirs.Count -eq 0) {
    throw "No aeassist4-* skill directories found in: $ScriptRoot"
}

$RepoRoot = Resolve-RepoRootFromScript $ScriptRoot

# 3. Resolve CLI, job-profiles, capabilities, scripts, and packsDir.
$CliDllPath = ""
$BundledCli = Join-Path $ScriptRoot "cli\AEAssist4.Timeline.Validator.dll"
if (Test-Path $BundledCli) {
    $CliDllPath = (Resolve-Path $BundledCli).Path
} elseif (-not [string]::IsNullOrWhiteSpace($RepoRoot)) {
    $RepoCli = Join-Path $RepoRoot "Output\Tools\Timeline.Validator\AEAssist4.Timeline.Validator.dll"
    if (Test-Path $RepoCli) {
        $CliDllPath = (Resolve-Path $RepoCli).Path
    }
}

$JobProfilesDir = ""
$BundledProfiles = Join-Path $ScriptRoot "job-profiles"
if (Test-Path $BundledProfiles) {
    $JobProfilesDir = (Resolve-Path $BundledProfiles).Path
} elseif (-not [string]::IsNullOrWhiteSpace($RepoRoot)) {
    $RepoProfiles = Join-Path $RepoRoot "acr\config\job-profiles"
    if (Test-Path $RepoProfiles) {
        $JobProfilesDir = (Resolve-Path $RepoProfiles).Path
    }
}

$CapabilitiesDir = ""
$BundledCaps = Join-Path $ScriptRoot "capabilities"
if (Test-Path $BundledCaps) {
    $CapabilitiesDir = (Resolve-Path $BundledCaps).Path
} elseif (-not [string]::IsNullOrWhiteSpace($RepoRoot)) {
    foreach ($cfgName in @("Release", "Debug")) {
        $RepoCaps = Join-Path $RepoRoot "Output\$cfgName\TimelineSkills\capabilities"
        if (Test-Path $RepoCaps) {
            $CapabilitiesDir = (Resolve-Path $RepoCaps).Path
            break
        }
    }
}

$ScriptsDir = ""
$BundledScripts = Join-Path $ScriptRoot "scripts"
if (Test-Path $BundledScripts) {
    $ScriptsDir = (Resolve-Path $BundledScripts).Path
}

$UserConfigPath = Get-UserConfigPath
$ExistingConfig = [ordered]@{}
if (Test-Path $UserConfigPath) {
    try {
        $rawText = [System.IO.File]::ReadAllText($UserConfigPath)
        if (-not [string]::IsNullOrWhiteSpace($rawText)) {
            $parsed = $rawText | ConvertFrom-Json
            foreach ($prop in $parsed.PSObject.Properties) {
                $ExistingConfig[$prop.Name] = $prop.Value
            }
        }
    } catch {
        Write-Warning "Failed to parse existing config '$UserConfigPath'; creating a fresh config while avoiding overwrite errors."
    }
}

$EffectivePacksDir = ""
if (-not [string]::IsNullOrWhiteSpace($PacksDir)) {
    $EffectivePacksDir = [System.IO.Path]::GetFullPath($PacksDir)
} elseif ($ExistingConfig.Contains("packsDir") -and -not [string]::IsNullOrWhiteSpace([string]$ExistingConfig["packsDir"])) {
    $EffectivePacksDir = [string]$ExistingConfig["packsDir"]
} else {
    $EffectivePacksDir = Get-DetectedPacksDir -ScriptRoot $ScriptRoot
}

# 4. Determine target skill roots.
$HomeDir = [Environment]::GetFolderPath([Environment+SpecialFolder]::UserProfile)
if ([string]::IsNullOrWhiteSpace($HomeDir)) {
    $HomeDir = $HOME
}

$AgentRoots = [ordered]@{
    claude      = @{ Parent = (Join-Path $HomeDir ".claude"); Skills = (Join-Path $HomeDir ".claude\skills") }
    codex       = @{ Parent = (Join-Path $HomeDir ".agents"); Skills = (Join-Path $HomeDir ".agents\skills") }
    antigravity = @{ Parent = (Join-Path $HomeDir ".gemini\antigravity"); Skills = (Join-Path $HomeDir ".gemini\antigravity\skills") }
    cursor      = @{ Parent = (Join-Path $HomeDir ".cursor"); Skills = (Join-Path $HomeDir ".cursor\skills") }
}

$TargetSkillRoots = New-Object System.Collections.Generic.List[string]
if ($Target -eq "auto") {
    foreach ($entry in $AgentRoots.GetEnumerator()) {
        if (Test-Path $entry.Value.Parent) {
            $TargetSkillRoots.Add($entry.Value.Skills)
        }
    }
    if (-not [string]::IsNullOrWhiteSpace($ProjectDir)) {
        $TargetSkillRoots.Add((Join-Path ([System.IO.Path]::GetFullPath($ProjectDir)) ".agents\skills"))
    }
    if ($TargetSkillRoots.Count -eq 0) {
        $TargetSkillRoots.Add($AgentRoots["codex"].Skills)
    }
} elseif ($Target -eq "all") {
    foreach ($entry in $AgentRoots.GetEnumerator()) {
        $TargetSkillRoots.Add($entry.Value.Skills)
    }
    if (-not [string]::IsNullOrWhiteSpace($ProjectDir)) {
        $TargetSkillRoots.Add((Join-Path ([System.IO.Path]::GetFullPath($ProjectDir)) ".agents\skills"))
    }
} else {
    $TargetSkillRoots.Add($AgentRoots[$Target].Skills)
    if (-not [string]::IsNullOrWhiteSpace($ProjectDir)) {
        $TargetSkillRoots.Add((Join-Path ([System.IO.Path]::GetFullPath($ProjectDir)) ".agents\skills"))
    }
}

$UniqueRoots = $TargetSkillRoots | Select-Object -Unique

# 5. Copy skills & write aeassist4-skills.config.json in each target root.
foreach ($destRoot in $UniqueRoots) {
    $fullDestRoot = [System.IO.Path]::GetFullPath($destRoot)
    New-Item -ItemType Directory -Force -Path $fullDestRoot | Out-Null

    foreach ($skill in $SkillDirs) {
        $srcPath = [System.IO.Path]::GetFullPath($skill.FullName)
        $destSkill = [System.IO.Path]::GetFullPath((Join-Path $fullDestRoot $skill.Name))
        if ([string]::Equals($srcPath, $destSkill, [System.StringComparison]::OrdinalIgnoreCase)) {
            continue
        }
        if (Test-Path $destSkill) {
            Remove-Item -Recurse -Force $destSkill
        }
        Copy-Item -Path $srcPath -Destination $fullDestRoot -Recurse -Force
    }

    $installedScriptsDir = ""
    if (-not [string]::IsNullOrWhiteSpace($ScriptsDir)) {
        $fullScriptsSrc = [System.IO.Path]::GetFullPath($ScriptsDir)
        $fullScriptsDest = [System.IO.Path]::GetFullPath((Join-Path $fullDestRoot "scripts"))
        if (-not [string]::Equals($fullScriptsSrc, $fullScriptsDest, [System.StringComparison]::OrdinalIgnoreCase)) {
            if (Test-Path $fullScriptsDest) {
                Remove-Item -Recurse -Force $fullScriptsDest
            }
            Copy-Item -Path $fullScriptsSrc -Destination $fullDestRoot -Recurse -Force
        }
        $installedScriptsDir = $fullScriptsDest
    }

    $skillsConfigObj = [ordered]@{
        cliDllPath      = $CliDllPath
        jobProfilesDir  = $JobProfilesDir
        capabilitiesDir = $CapabilitiesDir
        packsDir        = $EffectivePacksDir
        scriptsDir      = $installedScriptsDir
        installedAtUtc  = [DateTime]::UtcNow.ToString("o")
    }
    $skillsConfigPath = Join-Path $fullDestRoot "aeassist4-skills.config.json"
    Write-Utf8NoBom -Path $skillsConfigPath -Content (($skillsConfigObj | ConvertTo-Json -Depth 4) + [Environment]::NewLine)
    Write-Host "OK   installed $($SkillDirs.Count) skills -> $fullDestRoot"
}

# 6. Update %LocalAppData%\AEAssist4\timeline-cli.json preserving FFLogs credentials & custom packsDir.
$MergedConfig = [ordered]@{}
foreach ($key in @("fflogsClientId", "fflogsClientSecret", "fflogsRealm")) {
    if ($ExistingConfig.Contains($key) -and -not [string]::IsNullOrWhiteSpace([string]$ExistingConfig[$key])) {
        $MergedConfig[$key] = $ExistingConfig[$key]
    }
}
$MergedConfig["packsDir"] = $EffectivePacksDir
if (-not [string]::IsNullOrWhiteSpace($CliDllPath)) {
    $MergedConfig["cliDllPath"] = $CliDllPath
} elseif ($ExistingConfig.Contains("cliDllPath") -and -not [string]::IsNullOrWhiteSpace([string]$ExistingConfig["cliDllPath"])) {
    $MergedConfig["cliDllPath"] = $ExistingConfig["cliDllPath"]
}
if (-not [string]::IsNullOrWhiteSpace($JobProfilesDir)) {
    $MergedConfig["jobProfilesDir"] = $JobProfilesDir
} elseif ($ExistingConfig.Contains("jobProfilesDir") -and -not [string]::IsNullOrWhiteSpace([string]$ExistingConfig["jobProfilesDir"])) {
    $MergedConfig["jobProfilesDir"] = $ExistingConfig["jobProfilesDir"]
}
if (-not [string]::IsNullOrWhiteSpace($CapabilitiesDir)) {
    $MergedConfig["capabilitiesDir"] = $CapabilitiesDir
} elseif ($ExistingConfig.Contains("capabilitiesDir") -and -not [string]::IsNullOrWhiteSpace([string]$ExistingConfig["capabilitiesDir"])) {
    $MergedConfig["capabilitiesDir"] = $ExistingConfig["capabilitiesDir"]
}

Write-Utf8NoBom -Path $UserConfigPath -Content (($MergedConfig | ConvertTo-Json -Depth 4) + [Environment]::NewLine)
Write-Host "OK   updated user config -> $UserConfigPath"
