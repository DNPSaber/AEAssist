@echo off
setlocal EnableExtensions
set "AE_SELF_PATH=%~f0"
set "AE_SCRIPT_DIR=%~dp0"

set /a AE_ARGC=0
:parse_args
if "%~1"=="" goto run_ps
set "AE_ARG_%AE_ARGC%=%~1"
set /a AE_ARGC+=1
shift
goto parse_args

:run_ps
set "PS_EXE=powershell.exe"
where pwsh.exe >nul 2>nul
if not errorlevel 1 set "PS_EXE=pwsh.exe"

"%PS_EXE%" -NoProfile -ExecutionPolicy Bypass -Command "$raw = [System.IO.File]::ReadAllText($env:AE_SELF_PATH, [System.Text.Encoding]::UTF8); $marker = '___POWERSHELL_' + 'SCRIPT___'; $idx = $raw.LastIndexOf($marker, [System.StringComparison]::Ordinal); if ($idx -lt 0) { throw 'Embedded script marker not found.' }; $code = $raw.Substring($idx + $marker.Length); & ([scriptblock]::Create($code))"
exit /b %ERRORLEVEL%

___POWERSHELL_SCRIPT___
Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$scriptDir = $env:AE_SCRIPT_DIR
$argList = [System.Collections.Generic.List[string]]::new()
$argc = 0
if (-not [string]::IsNullOrWhiteSpace($env:AE_ARGC)) {
    [void][int]::TryParse($env:AE_ARGC, [ref]$argc)
}
for ($i = 0; $i -lt $argc; $i++) {
    $argList.Add([Environment]::GetEnvironmentVariable("AE_ARG_$i"))
}

$logDirArg = $null
$count = 10
$logCountArg = $null
$outArg = $null
$select = $false
$noPause = $false

function Exit-WithPause([int]$code) {
    if ($code -ne 0 -and -not $noPause) {
        try { cmd /c pause } catch { }
    }
    exit $code
}

function Fail([string]$message) {
    [Console]::Error.WriteLine("[ERR] $message")
    Exit-WithPause 1
}

for ($i = 0; $i -lt $argList.Count; $i++) {
    $arg = $argList[$i]
    switch ($arg.ToLowerInvariant()) {
        "--log-dir" {
            if ($i + 1 -ge $argList.Count) { Fail "Missing value for --log-dir." }
            $i++
            $logDirArg = $argList[$i]
        }
        "--count" {
            if ($i + 1 -ge $argList.Count) { Fail "Missing value for --count." }
            $i++
            $parsed = 0
            if (-not [int]::TryParse($argList[$i], [ref]$parsed) -or $parsed -lt 1) {
                Fail "Invalid --count value '$($argList[$i])'. Expected a positive integer."
            }
            $count = $parsed
        }
        "--log-count" {
            if ($i + 1 -ge $argList.Count) { Fail "Missing value for --log-count." }
            $i++
            $parsedLogCount = 0
            if (-not [int]::TryParse($argList[$i], [ref]$parsedLogCount) -or $parsedLogCount -lt 0) {
                Fail "Invalid --log-count value '$($argList[$i])'. Expected a non-negative integer."
            }
            $logCountArg = $parsedLogCount
        }
        "--out" {
            if ($i + 1 -ge $argList.Count) { Fail "Missing value for --out." }
            $i++
            $outArg = $argList[$i]
        }
        "--select" {
            $select = $true
        }
        "--no-pause" {
            $noPause = $true
        }
        "--help" {
            Write-Host "Usage: pack-combat-logs.bat [--log-dir <dir>] [--count <N>] [--log-count <M>] [--out <zipPath>] [--select] [--no-pause]"
            exit 0
        }
        "-h" {
            Write-Host "Usage: pack-combat-logs.bat [--log-dir <dir>] [--count <N>] [--log-count <M>] [--out <zipPath>] [--select] [--no-pause]"
            exit 0
        }
        "/?" {
            Write-Host "Usage: pack-combat-logs.bat [--log-dir <dir>] [--count <N>] [--log-count <M>] [--out <zipPath>] [--select] [--no-pause]"
            exit 0
        }
        default {
            Fail "Unknown argument: $arg"
        }
    }
}

$generalLogCount = if ($null -ne $logCountArg) { $logCountArg } else { $count }

function Test-IsGeneralLogFile([System.IO.FileInfo]$fileInfo) {
    if ($null -eq $fileInfo) { return $false }
    if (-not $fileInfo.Name.StartsWith("Log-", [System.StringComparison]::OrdinalIgnoreCase)) { return $false }
    if ($fileInfo.Name.IndexOf(".tmp-", [System.StringComparison]::OrdinalIgnoreCase) -ge 0) { return $false }
    $ext = $fileInfo.Extension.ToLowerInvariant()
    if ($ext -eq ".zip" -or $ext -eq ".7z") { return $false }
    return $true
}

try {
    $logDir = $null
    if (-not [string]::IsNullOrWhiteSpace($logDirArg)) {
        $logDir = [System.IO.Path]::GetFullPath($logDirArg)
    } else {
        $rawCandidates = [System.Collections.Generic.List[string]]::new()
        if (-not [string]::IsNullOrWhiteSpace($env:APPDATA)) {
            foreach ($launcherName in @("XIVLauncherCN", "XIVLauncher")) {
                $cfgFile = Join-Path $env:APPDATA "$launcherName\pluginConfigs\AEAssist4.json"
                if ([System.IO.File]::Exists($cfgFile)) {
                    try {
                        $cfgObj = Get-Content -LiteralPath $cfgFile -Raw -Encoding UTF8 | ConvertFrom-Json
                        $overrideProp = $cfgObj.PSObject.Properties["DataRootOverride"]
                        if ($null -ne $overrideProp -and -not [string]::IsNullOrWhiteSpace([string]$overrideProp.Value)) {
                            $overrideRoot = ([string]$overrideProp.Value).Trim()
                            if ([System.IO.Path]::IsPathRooted($overrideRoot)) {
                                $rawCandidates.Add([System.IO.Path]::GetFullPath((Join-Path $overrideRoot "Log")))
                            }
                        }
                    } catch {
                    }
                }
                $rawCandidates.Add([System.IO.Path]::GetFullPath((Join-Path $env:APPDATA "$launcherName\pluginConfigs\AEAssist4\Log")))
            }
        }
        foreach ($rel in @("..\Log", "Log", "..\..\Log\AEAssist4")) {
            $rawCandidates.Add([System.IO.Path]::GetFullPath((Join-Path $scriptDir $rel)))
        }
        if (-not [string]::IsNullOrWhiteSpace($env:APPDATA)) {
            $rawCandidates.Add([System.IO.Path]::GetFullPath((Join-Path $env:APPDATA "XIVLauncherCN\installedPlugins\AEAssist4\Log")))
        }

        $candidates = [System.Collections.Generic.List[string]]::new()
        $seen = [System.Collections.Generic.HashSet[string]]::new([System.StringComparer]::OrdinalIgnoreCase)
        foreach ($cand in $rawCandidates) {
            if ($seen.Add($cand)) {
                $candidates.Add($cand)
            }
        }

        foreach ($cand in $candidates) {
            $combatsCand = Join-Path $cand "combats"
            $hasCombat = $false
            if ([System.IO.Directory]::Exists($combatsCand)) {
                $anyJsonl = [System.IO.Directory]::EnumerateFiles($combatsCand, "*.jsonl", [System.IO.SearchOption]::TopDirectoryOnly) | Select-Object -First 1
                $hasCombat = ($null -ne $anyJsonl)
            }
            $hasGeneral = $false
            if (-not $hasCombat -and [System.IO.Directory]::Exists($cand)) {
                $topFiles = [System.IO.DirectoryInfo]::new($cand).GetFiles("Log-*", [System.IO.SearchOption]::TopDirectoryOnly)
                foreach ($tf in $topFiles) {
                    if (Test-IsGeneralLogFile $tf) {
                        $hasGeneral = $true
                        break
                    }
                }
            }
            if ($hasCombat -or $hasGeneral) {
                $logDir = $cand
                break
            }
        }

        if ($null -eq $logDir) {
            foreach ($cand in $candidates) {
                if ([System.IO.Directory]::Exists($cand)) {
                    $logDir = $cand
                    break
                }
            }
        }

        if ($null -eq $logDir) {
            Fail ("Could not auto-discover AEAssist4 Log directory. Checked: " + ($candidates -join "; "))
        }
    }

    $combatsDir = Join-Path $logDir "combats"
    $selectedFiles = @()
    if ([System.IO.Directory]::Exists($combatsDir)) {
        $allFiles = [System.IO.DirectoryInfo]::new($combatsDir).GetFiles("*.jsonl", [System.IO.SearchOption]::TopDirectoryOnly)
        if ($allFiles.Length -gt 0) {
            $selectedFiles = @(
                $allFiles |
                Sort-Object -Property @{ Expression = { $_.LastWriteTimeUtc }; Descending = $true }, @{ Expression = { $_.Name }; Descending = $true } |
                Select-Object -First $count
            )
        }
    }

    $selectedGeneralFiles = @()
    if ($generalLogCount -gt 0 -and [System.IO.Directory]::Exists($logDir)) {
        $allGeneralFiles = @(
            [System.IO.DirectoryInfo]::new($logDir).GetFiles("Log-*", [System.IO.SearchOption]::TopDirectoryOnly) |
            Where-Object { Test-IsGeneralLogFile $_ }
        )
        if ($allGeneralFiles.Count -gt 0) {
            $selectedGeneralFiles = @(
                $allGeneralFiles |
                Sort-Object -Property @{ Expression = { $_.LastWriteTimeUtc }; Descending = $true }, @{ Expression = { $_.Name }; Descending = $true } |
                Select-Object -First $generalLogCount
            )
        }
    }

    if ($selectedFiles.Count -eq 0 -and $selectedGeneralFiles.Count -eq 0) {
        Fail "No combat logs (*.jsonl) or general logs (Log-*) found in: $logDir"
    }

    $zipPath = if (-not [string]::IsNullOrWhiteSpace($outArg)) {
        [System.IO.Path]::GetFullPath($outArg)
    } else {
        $stamp = [DateTime]::Now.ToString("yyyyMMdd_HHmmss")
        [System.IO.Path]::GetFullPath((Join-Path $logDir "combat-logs-$stamp.zip"))
    }

    $zipParent = [System.IO.Path]::GetDirectoryName($zipPath)
    if (-not [string]::IsNullOrWhiteSpace($zipParent) -and -not [System.IO.Directory]::Exists($zipParent)) {
        [void][System.IO.Directory]::CreateDirectory($zipParent)
    }

    Add-Type -AssemblyName System.IO.Compression
    $compressionLevel = [System.IO.Compression.CompressionLevel]::Optimal
    if ([System.Enum]::GetNames([System.IO.Compression.CompressionLevel]) -contains "SmallestSize") {
        $compressionLevel = [System.Enum]::Parse([System.IO.Compression.CompressionLevel], "SmallestSize")
    }

    $tmpZipPath = "$zipPath.tmp-$PID"
    $manifestFiles = [System.Collections.Generic.List[object]]::new()
    $manifestGeneralFiles = [System.Collections.Generic.List[object]]::new()
    $buffer = New-Object byte[] 65536

    try {
        $zipStream = [System.IO.FileStream]::new(
            $tmpZipPath,
            [System.IO.FileMode]::Create,
            [System.IO.FileAccess]::ReadWrite,
            [System.IO.FileShare]::None)
        try {
            $archive = [System.IO.Compression.ZipArchive]::new(
                $zipStream,
                [System.IO.Compression.ZipArchiveMode]::Create,
                $false)
            try {
                foreach ($file in $selectedFiles) {
                    $srcStream = [System.IO.FileStream]::new(
                        $file.FullName,
                        [System.IO.FileMode]::Open,
                        [System.IO.FileAccess]::Read,
                        [System.IO.FileShare]::ReadWrite)
                    try {
                        $entry = $archive.CreateEntry("combats/$($file.Name)", $compressionLevel)
                        if ($file.LastWriteTimeUtc.Year -ge 1980 -and $file.LastWriteTimeUtc.Year -le 2107) {
                            $entry.LastWriteTime = [DateTimeOffset]$file.LastWriteTimeUtc
                        }
                        $entryStream = $entry.Open()
                        try {
                            $bytesCopied = [long]0
                            while (($read = $srcStream.Read($buffer, 0, $buffer.Length)) -gt 0) {
                                $entryStream.Write($buffer, 0, $read)
                                $bytesCopied += $read
                            }
                        } finally {
                            $entryStream.Dispose()
                        }

                        $manifestFiles.Add([ordered]@{
                            name = $file.Name
                            size = $bytesCopied
                            lastWriteTimeUtc = $file.LastWriteTimeUtc.ToString("o")
                        })
                    } finally {
                        $srcStream.Dispose()
                    }
                }

                foreach ($file in $selectedGeneralFiles) {
                    $srcStream = [System.IO.FileStream]::new(
                        $file.FullName,
                        [System.IO.FileMode]::Open,
                        [System.IO.FileAccess]::Read,
                        [System.IO.FileShare]::ReadWrite)
                    try {
                        $entry = $archive.CreateEntry("logs/$($file.Name)", $compressionLevel)
                        if ($file.LastWriteTimeUtc.Year -ge 1980 -and $file.LastWriteTimeUtc.Year -le 2107) {
                            $entry.LastWriteTime = [DateTimeOffset]$file.LastWriteTimeUtc
                        }
                        $entryStream = $entry.Open()
                        try {
                            $bytesCopied = [long]0
                            while (($read = $srcStream.Read($buffer, 0, $buffer.Length)) -gt 0) {
                                $entryStream.Write($buffer, 0, $read)
                                $bytesCopied += $read
                            }
                        } finally {
                            $entryStream.Dispose()
                        }

                        $manifestGeneralFiles.Add([ordered]@{
                            name = $file.Name
                            size = $bytesCopied
                            lastWriteTimeUtc = $file.LastWriteTimeUtc.ToString("o")
                        })
                    } finally {
                        $srcStream.Dispose()
                    }
                }

                $manifest = [ordered]@{
                    packedAtUtc = [DateTime]::UtcNow.ToString("o")
                    count = $manifestFiles.Count
                    generalLogCount = $manifestGeneralFiles.Count
                    compressionLevel = $compressionLevel.ToString()
                    files = $manifestFiles.ToArray()
                    generalLogs = $manifestGeneralFiles.ToArray()
                }
                $manifestJson = ($manifest | ConvertTo-Json -Depth 4) + "`n"
                $utf8NoBom = New-Object System.Text.UTF8Encoding($false)
                $manifestBytes = $utf8NoBom.GetBytes($manifestJson)
                $manifestEntry = $archive.CreateEntry("bundle-manifest.json", $compressionLevel)
                $manifestStream = $manifestEntry.Open()
                try {
                    $manifestStream.Write($manifestBytes, 0, $manifestBytes.Length)
                } finally {
                    $manifestStream.Dispose()
                }
            } finally {
                $archive.Dispose()
            }
        } finally {
            $zipStream.Dispose()
        }

        if ([System.IO.File]::Exists($zipPath)) {
            [System.IO.File]::Delete($zipPath)
        }
        [System.IO.File]::Move($tmpZipPath, $zipPath)
    } finally {
        if ([System.IO.File]::Exists($tmpZipPath)) {
            try { [System.IO.File]::Delete($tmpZipPath) } catch { }
        }
    }

    Write-Host ("OK   Packed {0} combat log(s) and {1} general log(s) ({2}) -> {3}" -f $manifestFiles.Count, $manifestGeneralFiles.Count, $compressionLevel, $zipPath)

    if ($select -or (-not $noPause -and [string]::IsNullOrWhiteSpace($outArg))) {
        Start-Process -FilePath "explorer.exe" -ArgumentList ('/select,"' + $zipPath + '"') | Out-Null
    }
} catch {
    Fail $_.Exception.Message
}
