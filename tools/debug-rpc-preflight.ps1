# 调试 RPC 预检：找一个正在运行的宿主（真机插件或模拟器），把四个端点与主要错误码打一遍。
#
# 只读。唯一的写端点是 POST /loglevel：脚本会把它改到 debug、再改回原来那个级别。
#
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools/debug-rpc-preflight.ps1
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools/debug-rpc-preflight.ps1 -BaseDir 'C:\...\plugin\AEAssist4'
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools/debug-rpc-preflight.ps1 -SelfTest   # 没有宿主时自己起一个模拟器
#
# 退出码：0 = 全部符合预期；1 = 有不符合的项；3 = 找不到发现文件（端点没在跑）。
[CmdletBinding()]
param(
    # 插件程序集目录（日志目录是它下面的 Log/）。不给就按 XIVLauncherCN 默认位置找，再不行找模拟器输出。
    [string] $BaseDir,
    # 没有宿主在跑时，自己起一个 `--combat-run` 模拟器当靶子；脚本结束时关掉它并还原配置。
    [switch] $SelfTest
)

$ErrorActionPreference = 'Continue'
$script:failures = 0

function Find-Discovery {
    param([string] $explicit)
    # 日志目录：真机是插件目录下的 Log/，模拟器是 Output/<配置>/Log/Simulator/（开发布局把日志集中了）。
    $candidates = @()
    if ($explicit) {
        $candidates += $(if (Test-Path (Join-Path $explicit 'Log')) { Join-Path $explicit 'Log' } else { $explicit })
    }
    foreach ($launcherName in @('XIVLauncherCN', 'XIVLauncher')) {
        $cfgFile = Join-Path $env:APPDATA "$launcherName\pluginConfigs\AEAssist4.json"
        if (Test-Path -LiteralPath $cfgFile) {
            try {
                $cfgObj = Get-Content -LiteralPath $cfgFile -Raw -Encoding UTF8 | ConvertFrom-Json
                $overrideProp = $cfgObj.PSObject.Properties['DataRootOverride']
                if ($null -ne $overrideProp -and -not [string]::IsNullOrWhiteSpace([string]$overrideProp.Value)) {
                    $overrideRoot = ([string]$overrideProp.Value).Trim()
                    if ([System.IO.Path]::IsPathRooted($overrideRoot)) {
                        $candidates += (Join-Path $overrideRoot 'Log')
                    }
                }
            } catch {
            }
        }
        $candidates += (Join-Path $env:APPDATA "$launcherName\pluginConfigs\AEAssist4\Log")
    }
    $candidates += (Join-Path $env:APPDATA 'XIVLauncherCN\installedPlugins\AEAssist4\Log')
    $candidates += (Join-Path $env:APPDATA 'XIVLauncherCN\plugin\AEAssist4\Log')
    $candidates += (Join-Path $PSScriptRoot '..\Output\Release\Log\Simulator')
    $candidates += (Join-Path $PSScriptRoot '..\Output\Debug\Log\Simulator')
    foreach ($dir in $candidates) {
        if (-not $dir) { continue }
        $file = Join-Path $dir 'debug-rpc.json'
        if (-not (Test-Path $file)) { continue }
        # 发现文件是宿主写的，正常退出会删掉它；残留的那份来自被强杀的进程（`Stop()` 没跑到），
        # 里面的 url/token 已经无效。按 pid 判死活，死了就当没有——否则脚本会对着一个不存在的端点
        # 报"全部失败"，把"端点没起"说成"端点坏了"。
        $stale = $false
        try {
            $probe = Get-Content $file -Raw | ConvertFrom-Json
            if ($probe.pid) { $stale = -not (Get-Process -Id $probe.pid -ErrorAction SilentlyContinue) }
        } catch { $stale = $false }
        if ($stale) {
            # 必须走 Write-Host：这个函数是返回值就是路径，Write-Output 会被塞进 $discovery。
            Write-Host "note      : 忽略残留的发现文件（pid 已不在）：$file"
            continue
        }
        return $file
    }
    return $null
}

$spawned = $null
$configPath = $null
$configBackup = $null
$configCreated = $false
$discovery = Find-Discovery -explicit $BaseDir

# 自测借用了本机现场（临时起的模拟器进程 + 它读的配置文件），每条退出路径都要还回去。
function Restore-SelfTest {
    if ($spawned -and -not $spawned.HasExited) {
        Stop-Process -Id $spawned.Id -Force -ErrorAction SilentlyContinue
    }
    if ($configPath -and $null -ne $configBackup) {
        Set-Content $configPath -Value $configBackup -Encoding UTF8
        Write-Output 'note: 已把 %TEMP%\AEAssist4Sim\config.json 恢复原样'
    } elseif ($configPath -and $configCreated) {
        Remove-Item $configPath -ErrorAction SilentlyContinue
        Write-Output 'note: 已删掉自测临时建的 %TEMP%\AEAssist4Sim\config.json'
    }
}

$exitCode = 0
$proceed = $true
try {
    if (-not $discovery -and $SelfTest) {
        # 自己起一个靶子：模拟器的配置在 %TEMP%\AEAssist4Sim\config.json，要把 DebugRpc.Enabled 打开。
        $simDir = Join-Path $PSScriptRoot '..\Output\Release\Simulator'
        $simDll = Join-Path $simDir 'AEAssist4.Simulator.dll'
        if (-not (Test-Path $simDll)) {
            Write-Output "SELFTEST: 找不到 $simDll，先 dotnet build AEAssist4.sln -c Release -p:Platform=x64"
            $exitCode = 3
            $proceed = $false
        } else {
            $configPath = Join-Path $env:TEMP 'AEAssist4Sim\config.json'
            New-Item -ItemType Directory -Force -Path (Split-Path $configPath) | Out-Null
            if (Test-Path $configPath) {
                $configBackup = Get-Content $configPath -Raw
                $raw = $configBackup | ConvertFrom-Json
            } else {
                $configCreated = $true
                $raw = [pscustomobject]@{ Version = 0; CombatRoutine = [pscustomobject]@{}; DebugRpc = [pscustomobject]@{ Enabled = $false; Port = 27183 }; Probe = [pscustomobject]@{ Enabled = $true } }
            }
            if (-not $raw.PSObject.Properties['DebugRpc']) { $raw | Add-Member -NotePropertyName DebugRpc -NotePropertyValue ([pscustomobject]@{ Enabled = $false; Port = 27183 }) }
            $raw.DebugRpc.Enabled = $true
            $raw | ConvertTo-Json -Depth 8 | Set-Content $configPath -Encoding UTF8
            $quotedSimDll = '"' + ($simDll -replace '"', '\"') + '"'
            $spawned = Start-Process -FilePath 'dotnet' -ArgumentList @($quotedSimDll, '--combat-run') -PassThru -WindowStyle Hidden
            for ($i = 0; $i -lt 120; $i++) {
                Start-Sleep -Milliseconds 250
                $candidate = Join-Path $simDir '..\Log\Simulator\debug-rpc.json'
                if (Test-Path $candidate) { $discovery = $candidate; break }
            }
        }
    }

    if ($proceed -and -not $discovery) {
        Write-Output 'NO DISCOVERY FILE'
        Write-Output '=> 端点没在跑。真机上先去设置窗口勾「调试接口」；模拟器要 %TEMP%\AEAssist4Sim\config.json 里 DebugRpc.Enabled = true。'
        Write-Output '=> 不要扫端口：扫到的可能是别人的端口。'
        $exitCode = 3
        $proceed = $false
    }

    if ($proceed) {
        # 发现文件是宿主写的，刚写出来时可能还读不全（半截 JSON 会让 token 变成前缀 -> 401）。
        Start-Sleep -Milliseconds 800
        $d = Get-Content $discovery -Raw | ConvertFrom-Json
        Write-Output "discovery : $discovery"
        Write-Output "url       : $($d.url)"
        Write-Output "pid       : $($d.pid)   startedAtMs=$($d.startedAtMs)"

        $auth = @{ Authorization = "Bearer $($d.token)" }

        # 发现文件先于监听就绪是可能的（写文件与起 accept 循环在同一段里，但另一台机器上端口可能还要几百毫秒），
        # 所以先探一次 /where，连不上就重试；连不上 5 秒才算真的不对。
        $ready = $false
        for ($i = 0; $i -lt 25; $i++) {
            try {
                $r = Invoke-WebRequest "$($d.url)/where" -Headers $auth -TimeoutSec 2 -UseBasicParsing
                if ([int] $r.StatusCode -eq 200) { $ready = $true; break }
            } catch { }
            Start-Sleep -Milliseconds 200
        }
        if (-not $ready) {
            Write-Output "UNREACHABLE: $($d.url) 5 秒内没有应答。"
            Write-Output '=> 发现文件在、端口不通：插件可能刚崩/正在退出，或那份文件是别的进程留下的。'
            $exitCode = 3
            $proceed = $false
        }
    }

    if ($proceed) {
        Write-Output ''

        function Invoke-Probe {
            param(
                [string] $Label,
                [string] $Url,
                [hashtable] $Headers = @{},
                [string] $Method = 'GET',
                [string] $Body = $null,
                [int] $Expect
            )
            $code = 0
            $payload = ''
            try {
                if ([string]::IsNullOrEmpty($Body)) {
                    $r = Invoke-WebRequest $Url -Headers $Headers -Method $Method -TimeoutSec 5 -UseBasicParsing
                } else {
                    $r = Invoke-WebRequest $Url -Headers $Headers -Method $Method -Body $Body -TimeoutSec 5 -UseBasicParsing
                }
                $code = [int] $r.StatusCode
                $payload = $r.Content
            } catch {
                $resp = $_.Exception.Response
                if ($resp) { $code = [int] $resp.StatusCode }
                $payload = $_.ErrorDetails.Message
                if (-not $payload) { $payload = $_.Exception.Message }
            }
            $verdict = if ($code -eq $Expect) { 'ok  ' } else { $script:failures++; 'FAIL' }
            if ($payload.Length -gt 400) { $payload = $payload.Substring(0, 400) + '…' }
            Write-Output ("[{0}] {1,-44} HTTP {2} (want {3})  {4}" -f $verdict, $Label, $code, $Expect, $payload)
        }

        Invoke-Probe 'where without token'        "$($d.url)/where" @{} 'GET' $null 401
        Invoke-Probe 'where with header'          "$($d.url)/where" $auth 'GET' $null 200
        Invoke-Probe 'where with ?token='         "$($d.url)/where?token=$($d.token)" @{} 'GET' $null 200
        Invoke-Probe 'POST /where (method wrong)' "$($d.url)/where" $auth 'POST' $null 405
        Invoke-Probe 'query identity'             "$($d.url)/query?path=identity" $auth 'GET' $null 200
        Invoke-Probe 'query identity.diagnosticsEnabled' "$($d.url)/query?path=identity.diagnosticsEnabled" $auth 'GET' $null 200
        Invoke-Probe 'query verdicts'             "$($d.url)/query?path=verdicts" $auth 'GET' $null 200
        Invoke-Probe 'query stats'                "$($d.url)/query?path=stats" $auth 'GET' $null 200
        Invoke-Probe 'query frame'                "$($d.url)/query?path=frame" $auth 'GET' $null 200
        Invoke-Probe 'query miss -> availableKeys' "$($d.url)/query?path=frame.noSuchField" $auth 'GET' $null 404
        Invoke-Probe 'snapshot'                   "$($d.url)/snapshot" $auth 'GET' $null 200

        # /loglevel 是唯一写端点：读出现在是什么，改到 debug，再改回去。
        $levelNow = $null
        try {
            $snap = Invoke-RestMethod "$($d.url)/query?path=runtime" -Headers $auth -TimeoutSec 5
            $levelNow = $snap.value.logLevel
        } catch { }
        Write-Output "log level before : $levelNow"
        Invoke-Probe 'POST /loglevel debug' "$($d.url)/loglevel?token=$($d.token)" @{} 'POST' 'debug' 200
        if ($levelNow -and $levelNow -notmatch '^(Debug|debug)$') {
            $restore = switch -Regex ($levelNow) { 'Warn' { 'warning' } 'Error' { 'error' } default { 'info' } }
            Invoke-Probe "POST /loglevel $restore (restore)" "$($d.url)/loglevel?token=$($d.token)" @{} 'POST' $restore 200
        }

        # 403 forbidden-host：Host 头不是回环（挡 DNS rebinding）。只有 curl 能这么构造。
        if (Get-Command curl.exe -ErrorAction SilentlyContinue) {
            $out = & curl.exe -s -w '|%{http_code}' -H 'Host: evil.example' "$($d.url)/where?token=$($d.token)" 2>&1
            $ok = $out -match '\|403$'
            if (-not $ok) { $script:failures++ }
            $verdict = 'FAIL'
            if ($ok) { $verdict = 'ok  ' }
            Write-Output ("[{0}] {1,-44} {2}" -f $verdict, 'Host: evil.example -> 403', $out)
        } else {
            Write-Output '[skip] 没有 curl.exe，略过 forbidden-host 检查（http.sys 之外的路径不受影响）'
        }

        Write-Output ''
        if ($script:failures -eq 0) {
            Write-Output 'ALL OK：发现文件、令牌、四个端点、错误码、级别切换都符合预期。'
        } else {
            Write-Output "$script:failures 项不符合预期（见上面的 FAIL 行）。"
        }

        $exitCode = [int]($script:failures -gt 0)
    }
} finally {
    Restore-SelfTest
}

exit $exitCode
