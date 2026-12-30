---
name: aeassist-diagnose
description: Use when troubleshooting the AEAssist4 Dalamud plugin (skills not firing, rotation stuck, plan not advancing, wrong decision) and you need to observe the running plugin yourself — covers the read-only debug RPC endpoint, its discovery file, and the log files it complements.
---

# AEAssist4 现场排障

本仓是 Dalamud FFXIV 插件，内置**只读调试 RPC**（回环 HTTP 端点，按需投影插件内存状态）。遇到“技能不放”“rotation 卡住”等问题时直接通过 RPC 观测，不必让用户在游戏内盲试。真机部署检查与 `WORLD` 探针流程见 [`docs/field-testing.md`](../../../docs/field-testing.md)。

## 信息源分工

| 需求 | 来源 | 说明 |
|---|---|---|
| 当前状态与最近一次裁决 | 调试 RPC 端点 | 框架线程投影内存快照；主日志异步满时仍保留最新寄存器 |
| 单场战斗全流程结构化复盘 | `Log/combats/*.jsonl` | `combat-log-v1` 每场独立 JSONL；用 `tools/combat-log-analyzer.mjs` 离线检索（见 [aeassist-combat-log](../aeassist-combat-log/SKILL.md)） |
| 近几秒时序过程与历史动作 | `Log/Log-*.log` | `WriteTo.Async` 默认 `blockWhenFull: false`，缓冲区满会静默丢行 |

## 第 0 步：预检与发现文件

优先运行预检脚本（自动定位真机或模拟器发现文件、按 `pid` 过滤残留进程文件并校验端点）：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools/debug-rpc-preflight.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File tools/debug-rpc-preflight.ps1 -BaseDir "$env:APPDATA\XIVLauncherCN\installedPlugins\AEAssist4"
powershell -NoProfile -ExecutionPolicy Bypass -File tools/debug-rpc-preflight.ps1 -SelfTest
```

- 发现文件路径：`{logDir}/debug-rpc.json`（`DebugRpcPaths.LogDirectory` / `RuntimePathLayout.ResolveLogDirectory`；开发布局为 `Output/<Cfg>/Log/<Role>`，真机常见为 `{runtimeRoot}/Log`）。内容含 `url` / `token` / `pid` / `startedAtMs`（`DebugRpcDiscoveryFile.Write`）。
- **文件不存在 = 端点未开启**（`Configuration.DebugRpc.Enabled` 默认 `false`，在设置窗口「调试接口」勾选，见 `ConfigWindow.DrawDebugRpcSection`）。提示用户开启后停止，**不要扫端口**（默认端口 `27183`，`DebugRpcSettings.Port`）。

## 端点与鉴权

服务器仅监听 `IPAddress.Loopback`（`DebugRpcServer.Start`）。令牌经 `Authorization: Bearer <token>` 或 `?token=` 传入（`DebugRpcRouter.ExtractToken` / `HasValidToken`）。

| 请求 | 语义 | 出处 |
|---|---|---|
| `GET /where` | 返回可用 section 列表与 RPC 状态（`enabled`/`bound`/`url`/`failureReason`），**不读状态** | `DebugRpcRouter.Where` |
| `GET /snapshot` | 一次取回全部 section，另带 `failures`（`NotPublished` / `ProviderFault`）与 `truncatedSections` | `DebugRpcRouter.Snapshot` |
| `GET /query?path=a.b.c` | 按点查询单个字段；未命中回 404 并附 `availableKeys` | `DebugRpcRouter.Query` / `DebugProjector.Query` |
| `POST /loglevel` | 唯一写端点，body 为 `debug`/`info`/`warning`/`error`，同时镜像 `CombatRoutine.VerboseLog` 并落盘 | `DebugRpcRouter.SetLogLevel` / `DebugLogLevelController.Set` |

常见状态码：`401 unauthorized`（令牌错误/缺失）、`403 forbidden-host`（非回环 `Host`）、`400 bad-request`（含 POST 缺 `Content-Length` 或未知日志级别）、`405`（路径对但方法错）、`429 busy`（并发上限 `MaxConcurrentRequests=4`，第 5 个直接拒）、`503 framework-thread-timeout`（2 秒 `RequestTimeout` 内未排到框架线程）或 `stopped`、`500 routing-failed`。

## 全部 13 个 section（按 6 个 `IDebugStateProvider` 分组）

枚举一律输出名称而非数字（如 `"jobId": "Bard"`）。

1. **`CombatRoutineDebugStateProvider`（8 个 section）**：
   - `identity`：`epoch`、`rotationKey`、`jobId`、`isEnabled`、`isPaused`、`isStopped`、`noCastingStatusId`、`diagnosticsEnabled`（`ProjectIdentity`）
   - `frame`：`sampledAtMs`、`territoryId`、`runtimeSessionId`、`player`、`currentTargetObjectId`、`encounter`、`party`/`partyCount`、`entities`/`entityCount`、`statuses`/`statusCount`（集合按 `limits.MaxCollectionItems` 截断，`ProjectFrame`）
   - `state`：`nowMs`、`actorId`、`gcdRemainingMs`、`gcdDurationMs`、`animationLockMs`、`isCasting`、`gcdCycle`、`maxWeaves`、`allowTripleWeave`、`latencyMs`、`safetyMarginMs`、`weaveLockBudgetMs`、`actionsSuppressed`、`desiredPositional`、`worldHints`（`holdCasts`、`forceCancelCast`、`suppressActions`、`externalNoCasting`、`maxCastTimeMs`、`raidwideAtMs`、`tankBusterAtMs`、`knockbackAtMs`）（`ProjectState`）
   - `window`：`gcdCycle`、`gcdDurationMs`、`gcdRemainingMs`、`gcdQueueOpenMs`、`animationLockRemainingMs`、`weavesThatFit`、`allowedWeaves`、`confirmedWeaveCount`、`submittedWeaveReservations`、`remainingWeaveCapacity`、`canSubmitGcd`、`ogcdQueueOpen`、`canSubmitOgcd`、`secondHalfOpen`、`closedForCycle`（`ProjectWindow`）
   - `scheduler`：`planState`、`lastResult`、`attemptCount`、`diagnosticCount`、`diagnostics` 环形缓冲（最新在尾部，超限附 `diagnosticsTruncated`）（`ProjectScheduler`）
   - `verdicts`：裁决寄存器（诊断关闭时返回 `NotPublished`；详见下节）（`ProjectVerdicts`）
   - `targetSelection`：目标准入历史拒因（`rejected` 与 `byCode`：`missing`/`dead`/`notTargetable`/`blocked`/`notCurrentTarget`/`notHostile`/`notListed`）、`enemyListUnavailableFrames` 及当前帧 `enemyListAvailable` / `enemyListCount` / `blockedTargets`（`ProjectTargetSelection`）
   - `config`：`selectedRotationKey`、`verboseLog`、`allowTripleWeave`、`castSettleHoldMs`（`EffectiveCastSettleHoldMs`）、`cancelCastOnDeadTarget`（`ProjectConfig`）
2. **`ActionPotencyDebugStateProvider`**：
   - `actions`：动作表内技能名称、tooltip、正则威力 `potencies` / `macro`、`resolvedId`、`charges`/`maxCharges`、`cooldownRemainingMs`/`cooldownDurationMs`、`isUsable`
3. **`PlayerStatsDebugStateProvider`**：
   - `stats`：`skillSpeed`/`spellSpeed`/`criticalHit`/`directHit`/`determination`、由 `JobCatalog.ForGauge` 注入的 `IJobClient.StatsDebugFields`、`gcdDurationMs`/`gcdRemainingMs`/`gcdBaseMs`/`gcdReductionMs`
4. **`FrameworkDebugStateProvider`**：
   - `runtime`：`baseDir`、`logDir`、`coreVersion`、`logLevel`、`rpc` 状态（`enabled`/`bound`/`url`/`failureReason`）
5. **`MechanicsDebugStateProvider`**：
   - `mechanics`：`config`（开关、移动接管、冲突拦截、有效激活态）、`engine`（`territoryId`/`dutyKey`/`scriptState`/`activeStageId`/脚本错误与负缓存）、`arenaGate`、`dynamicFloor`、活跃危险/槽位/受击追踪与移动仲裁摘要
6. **`DutyFlowDebugStateProvider`**：
   - `duty-flow`：`enabled`、`isPaused`、`inDuty`、`isRecording`、`cycle`（进退本状态机、轮次计数、错误详情）、当前节点进度、目录哈希、看门狗、导航与追踪环形缓冲

## `verdicts`：裁决寄存器

`verdicts` 记录**每种裁决的最近一次**（`DebugVerdictSnapshot` / `ProjectVerdicts`）：
`sequence`、`atMs`、`diagnosticsEnabled`、`frameSequence`、`lastFrameAtMs`、`counts`（`submitOk`/`submitFailure`/`planAbort`）、`lastCastBlock`、`lastCastCancel`（`reason`/`actionId`/`targetObjectId`/`atMs`）、`lastMitigation`、`lastSubmitOk`、`lastSubmitFailure`、`lastPlanTransition`、`lastPlanWait`、`lastPlanWindowBlock`、`lastNoDecision`、`lastRequestRejected`、`lastFault`。

寄存器写在日志门控之前（`DebugVerdictRegisters` 先写入，`SchedulerDiagnostics` 后限流），因此即使日志被限流或异步丢行仍可在此读到终态。读法要点：
1. **`sequence` 仅在裁决写入时 +1**，帧空跑不递增（`NoteFrame` 只递增 `frameSequence`）；两次轮询比对即可判断是否有新裁决。
2. **帧循环是否卡住看 `frameSequence` / `lastFrameAtMs`**。
3. **诊断关闭时返回 `NotPublished`**（出现在 `/snapshot` 的 `failures` 中），而非空对象；以 `identity.diagnosticsEnabled` 核对。

## 命令速查（Windows PowerShell）

```powershell
$d = Get-Content (Join-Path "$env:APPDATA\XIVLauncherCN\installedPlugins\AEAssist4" "Log/debug-rpc.json") | ConvertFrom-Json
$h = @{ Authorization = "Bearer $($d.token)" }
Invoke-RestMethod "$($d.url)/where" -Headers $h | ConvertTo-Json -Depth 6
Invoke-RestMethod "$($d.url)/query?path=verdicts" -Headers $h | ConvertTo-Json -Depth 6
Invoke-RestMethod "$($d.url)/loglevel?token=$($d.token)" -Method Post -Body "debug"

# 仅读日志兜底（Get-Content -Path 不接受通配符）：
$latest = Get-ChildItem "$env:APPDATA\XIVLauncherCN\installedPlugins\AEAssist4\Log" -Filter "Log-*.log" | Sort-Object LastWriteTime | Select-Object -Last 1
Get-Content $latest.FullName -Tail 200
```

## 日志文件与常见误判

- **双 sink（`CoreLogger.Initialize`）**：`Log/Log-*.log` 为异步（小时滚动、10 MB、留 30 份，满时丢行；Release 默认最低级别 `Information`）；`Log/Error-*.log` 为同步 Error+。完整采集与 `probe-report.ps1` 用法见 [`docs/field-testing.md`](../../../docs/field-testing.md)。
- **结构化战斗日志（`CombatLogSession` / `CombatLogWriter`）**：每场战斗在 `Log/combats/` 下写入一份 `combat-log-v1` JSONL（保留最近 50 份）；若用户提供 `.jsonl`、目录或 `pack-combat-logs.bat` 打包的 `.zip`，直接按 [aeassist-combat-log](../aeassist-combat-log/SKILL.md) 运行 `node tools/combat-log-analyzer.mjs diagnose <target>` 复盘，格式见 [`docs/combat-log-schema-v1.md`](../../../docs/combat-log-schema-v1.md)。
- **503 `framework-thread-timeout`**：游戏帧循环阻塞超 2 秒，查 `verdicts.frameSequence`。
- **读数为上一帧结束状态**：投影在 `UpdatePriorities.SyncContextDrain`（`0`）排空，早于 `UpdatePriorities.CombatRoutine`（`5`）。
- **最小 HTTP 实现**：仅支持 `GET`/`POST`、`Content-Length` 与 `Connection: close`（`DebugHttpProtocol`），不支持 keep-alive 或 chunked。
- **429 与 503 区分**：429 是并发超 4 个直接拒；多实例冲突时端口绑定失败原因见设置窗口 `ConfigWindow.DrawDebugRpcSection`（`DebugRpcState.Status.FailureReason`），发现文件以 `pid` 区分实例。
