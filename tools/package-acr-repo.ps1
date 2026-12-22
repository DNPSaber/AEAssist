[CmdletBinding()]
param(
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Release",
    [string]$AcrDir = "",
    [string]$OutDir = "",
    [string]$Version = "1.0.0",
    [string]$Tag = "",
    [string]$RepoName = "AEAssist4 ACR Repository",
    [string]$Author = "AEAssist4",
    [string]$Homepage = "",
    [string]$DownloadBaseUrl = "",
    [string[]]$Packages = @(),
    [switch]$IncludePdb
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
if ([string]::IsNullOrWhiteSpace($AcrDir)) {
    $AcrDir = Join-Path $RepoRoot "Output\$Configuration\ACR"
} else {
    $AcrDir = [System.IO.Path]::GetFullPath($AcrDir)
}

if ([string]::IsNullOrWhiteSpace($OutDir)) {
    $OutDir = Join-Path $RepoRoot "Output\$Configuration\AcrRepo"
} else {
    $OutDir = [System.IO.Path]::GetFullPath($OutDir)
}

if ([string]::IsNullOrWhiteSpace($Tag)) {
    $Tag = "v$Version"
}

if (-not (Test-Path $AcrDir)) {
    throw "ACR directory not found: $AcrDir. Build acr/AEAssist.ACR.sln ($Configuration|x64) first."
}

$ContractVersion = 2
$ContractVersionSource = Join-Path $RepoRoot "src\AEAssist4.CombatRoutine.Contracts\Identity\PackageIdentity.cs"
if (Test-Path $ContractVersionSource) {
    $contractText = Get-Content -Path $ContractVersionSource -Raw
    if ($contractText -match 'public\s+const\s+int\s+Current\s*=\s*(\d+)\s*;') {
        $ContractVersion = [int]$Matches[1]
    }
}

if (Test-Path $OutDir) {
    Remove-Item -Recurse -Force $OutDir
}
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

$AllowedExtensions = if ($IncludePdb) { @(".dll", ".pdb") } else { @(".dll") }
$ForbiddenFiles = @(
    "AEAssist4.CombatRoutine.Contracts.dll",
    "AEAssist4.Jobs.dll",
    "AEAssist4.dll",
    "AEAssist4.ImGuiEx.dll"
)

$FilterSet = @{}
foreach ($p in $Packages) {
    if (-not [string]::IsNullOrWhiteSpace($p)) {
        $FilterSet[$p.Trim()] = $true
    }
}

$Sha256 = [System.Security.Cryptography.SHA256]::Create()
$PackageEntries = New-Object System.Collections.Generic.List[object]

try {
    $Dirs = Get-ChildItem -Path $AcrDir -Directory | Sort-Object Name
    foreach ($dir in $Dirs) {
        $folderName = $dir.Name
        if ($FilterSet.Count -gt 0 -and -not $FilterSet.ContainsKey($folderName)) {
            continue
        }

        if ($folderName -notmatch '^[A-Za-z0-9._-]+$') {
            throw "ACR folder name must be ASCII [A-Za-z0-9._-]+: $folderName"
        }

        $entryDll = Join-Path $dir.FullName "$folderName.dll"
        if (-not (Test-Path $entryDll)) {
            continue
        }

        $pkgFull = (Resolve-Path $dir.FullName).Path
        $stagedFiles = Get-ChildItem -Path $pkgFull -Recurse -File | Where-Object {
            $AllowedExtensions -contains $_.Extension.ToLowerInvariant()
        } | Sort-Object FullName

        foreach ($f in $stagedFiles) {
            if ($ForbiddenFiles -contains $f.Name -or $f.Name -like "Dalamud.*" -or $f.Name -like "Lumina*" -or $f.Name -like "FFXIVClientStructs*") {
                throw "Forbidden host assembly found in ACR package '$folderName': $($f.Name)"
            }
            $rel = $f.FullName.Substring($pkgFull.Length).TrimStart('\', '/')
            if ($rel -match '[^\x00-\x7F]') {
                throw "Non-ASCII path found in ACR package '$folderName': $rel"
            }
        }

        $assetName = "$folderName-$Tag.zip"
        $zipPath = Join-Path $OutDir $assetName
        if (Test-Path $zipPath) {
            Remove-Item -Force $zipPath
        }

        $archive = [System.IO.Compression.ZipFile]::Open($zipPath, [System.IO.Compression.ZipArchiveMode]::Create)
        try {
            foreach ($f in $stagedFiles) {
                $relPosix = $f.FullName.Substring($pkgFull.Length).TrimStart('\', '/') -replace '\\', '/'
                $entryPath = "$folderName/$relPosix"
                [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $f.FullName, $entryPath, [System.IO.Compression.CompressionLevel]::Optimal) | Out-Null
            }
        } finally {
            $archive.Dispose()
        }

        $stream = [System.IO.File]::OpenRead($zipPath)
        try {
            $hashBytes = $Sha256.ComputeHash($stream)
        } finally {
            $stream.Dispose()
        }
        $hashHex = ([System.BitConverter]::ToString($hashBytes) -replace '-', '').ToLowerInvariant()

        $pkgObj = [ordered]@{
            folderName         = $folderName
            packageId          = $folderName
            displayName        = $folderName
            author             = $Author
            version            = $Version
            contractVersion    = $ContractVersion
            minContractVersion = 1
            release            = [ordered]@{
                tag   = $Tag
                asset = $assetName
            }
            sha256             = $hashHex
        }

        if (-not [string]::IsNullOrWhiteSpace($DownloadBaseUrl)) {
            $baseTrimmed = $DownloadBaseUrl.TrimEnd('/')
            $pkgObj["downloadUrl"] = "$baseTrimmed/$assetName"
        }

        $PackageEntries.Add($pkgObj)
    }
} finally {
    $Sha256.Dispose()
}

if ($PackageEntries.Count -eq 0) {
    throw "No valid ACR packages (<Name>/<Name>.dll) found under $AcrDir"
}

$RepoManifest = [ordered]@{
    schemaVersion = 1
    name          = $RepoName
    author        = $Author
    packages      = $PackageEntries
}

if (-not [string]::IsNullOrWhiteSpace($Homepage)) {
    $RepoManifest["homepage"] = $Homepage
}

$ManifestJson = ($RepoManifest | ConvertTo-Json -Depth 6) -replace "`r`n", "`n"
$ManifestPath = Join-Path $OutDir "acr-repo.json"
[System.IO.File]::WriteAllText($ManifestPath, $ManifestJson + "`n", (New-Object System.Text.UTF8Encoding($false)))

Write-Host ("OK   packaged AcrRepo -> {0} ({1} packages, tag={2})" -f $OutDir, $PackageEntries.Count, $Tag)
