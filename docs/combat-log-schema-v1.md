# 结构化战斗日志格式（`combat-log-v1`）

每场战斗（或倒计时触发的开怪会话）在 `{LogDirectory}/combats/` 下独立写入一份无 BOM UTF-8 JSONL 文件，供离线分析器（`tools/combat-log-analyzer.mjs`）与现场排障使用。

## 文件命名与生命周期

- **路径模板**：`{LogDirectory}/combats/{yyyyMMdd_HHmmss}_T{territoryId}_{jobCode}_{seq:D4}.jsonl`（`CombatLogSession.BeginFight`；`LogDirectory` 由 `RuntimePathLayout.ResolveLogDirectory` 解析）。
- **滚动保留**：默认保留最近 `50` 份 `.jsonl`（`CombatLogSession.DefaultMaxRetainedFiles`），新建时清理最旧文件；文件以 `FileShare.ReadWrite | FileShare.Delete` 打开，支持战斗进行中读取或打包。
- **创建失败**时，战斗调度继续运行。若日志目录或文件暂时不可写，战斗期间每隔至少 `5s` 重试一次，恢复后开始记录。
- **异步写入与丢弃计数**采用容量 `16384` 的有界 `Channel`，批刷新上限 `256` 条或 `250ms`。战斗事件通过 `TryWrite` 非阻塞入队，队列满时丢弃并计数，在序号缺口或收尾时补写 `log.dropped`。仅显式刷盘请求会异步等待空位。
- **打包入口**：`CombatLogToolsLauncher.PackRecentLogs` / `LaunchPackRecentLogs` 以纯托管 `ZipArchive` 将近期战斗日志（`combats/*.jsonl`）与 `Log-*` 常规日志（`logs/`）及 `bundle-manifest.json` 打成 `.zip` 并在 Windows 上调用 `explorer.exe /select,` 定位压缩包；可通过界面按钮（默认各 10 份）或聊天命令 `/ae log [3-100] [0-100]`（默认均为 `10`）触发。仓库另保留 `tools/pack-combat-logs.bat` 供离线手动打包使用。

## 记录信封（Envelope）

每行为单条 JSON 对象：

| 字段 | 类型 | 必填 | 说明 |
|---|---|---|---|
| `seq` | `int` | 是 | 从 `1` 开始递增的事件序号 |
| `t` | `long` | 是 | 战斗相对毫秒；倒计时阶段 `< 0`，战斗中 `>= 0` |
| `m` | `long` | 是 | 单调时钟毫秒（`sampledAtMs` / `StartedAtMonoMs`） |
| `f` | `long` | 否 | 帧序号；为 `0` 时省略 |
| `lvl` | `string` | 是 | `"dbg"` \| `"inf"` \| `"wrn"` \| `"err"`（`CombatLogLevel`） |
| `cat` | `string` | 是 | `"combat"` \| `"sched"` \| `"plan"` \| `"req"` \| `"target"` \| `"frame"` \| `"enc"` \| `"job"` \| `"acr"` \| `"trust"`（`CombatLogCategory`） |
| `ev` | `string` | 是 | 点分隔事件 ID（见下节事件分类表） |
| `phase` | `string` | 否 | 当前副本阶段 ID（非空时同时输出 `pt`） |
| `pt` | `long` | 否 | 当前阶段已过毫秒（`phaseElapsedMs`） |
| `src` | `string` | 否 | 事件来源类型或 ACR 目录名 |
| `msg` | `string` | 否 | 人类可读说明文本 |
| `d` | `object` | 否 | 结构化载荷字段（`CombatLogField`；空时不输出） |

## 生命周期事件

- **首行 `combat.start`**（`cat: "combat"`, `lvl: "inf"`）：`d` 含 `schemaVersion`（`1`）、`fightId`、`startedAtUtc`、`coreVersion`、`territoryId`、`contentId`、`dutyName`、`jobId`、`jobCode`、`rotationKey`、`rotationName`、`runtimeSessionId`、`trigger`（`"in_combat"` \| `"countdown"` \| `"pull_window"`）、`encounterTimeline`、`jobTimeline`、`verboseLog`，以及可选宿主开关与模式快照（`aoeEnabled`、`burstEnabled`、`autoMitigation`、`autoInterrupt`、`proactiveAttack`、`dutyMode`、`partyPosition`、`weatherId`〔初始天气 ID，`> 0` 时输出〕）。
- **末行 `combat.end`**（`cat: "combat"`, `lvl: "inf"`）：`d` 含 `endedAtUtc`、`endReason`（`"combat_ended"` \| `"wipe"` \| `"countdown_cancelled"` \| `"scope_changed"` \| `"rotation_unloaded"` \| `"shutdown"`）、`hadCombat`、`durationMs`、`totalEvents`、`droppedEvents`、`countsByLevel`（`dbg`/`inf`/`wrn`/`err`）、`countsByCategory`、`finalPhaseId`、`finalPhaseElapsedMs`、`encounterTimeline`、`jobTimeline`。Channel 满时由 `CombatLogWriter._fallbackEndItem` 保底写出。
- **心跳 `combat.heartbeat`**（`cat: "combat"`, `lvl: "inf"`）：每 3 秒输出帧发布/跳过/提交统计、`enabled`/`paused`/`stopped`/`aoeEnabled`/`burstEnabled`/`autoMitigation`/`dutyMode`、`suppressed`、`inCombat`、`rotation`、`epoch`、`planState`/`planKey`/`stepKey`、`gcdCycle`/`gcdRemainMs`/`pullRemainMs`/`timeline`。
- **丢行标记 `log.dropped`**（`cat: "combat"`, `lvl: "wrn"`）：`d` 为 `{ "dropped": <long> }`。

## 事件分类表（`ev`）

| 分类 `cat` | 事件 ID（`ev`） |
|---|---|
| `combat` | `combat.start`, `combat.end`, `log.dropped`, `combat.heartbeat`, `combat.scope`, `combat.rotation`, `combat.toggle`, `combat.countdown`, `combat.boundary_fallback` |
| `sched` | `sched.submit.ok`, `sched.submit.fail`, `sched.attempt`, `sched.cast.cancel`, `sched.cast.block`, `sched.no_decision`, `sched.opener`, `sched.exec.gate`, `sched.exec.not_usable`, `sched.exec.resolve_miss`, `sched.exec.native_action`, `sched.burst.suppress`, `sched.fault`, `sched.diag` |
| `plan` | `plan.transition`, `plan.wait`, `plan.window_blocked` |
| `req` | `req.manual.enqueue`, `req.manual.drop`, `req.accept`, `req.reject`, `req.expire`, `req.cmd.fault`, `req.mit.trigger`, `req.mit.skip`, `req.kb.trigger` |
| `target` | `target.reject`, `target.resolve_fail`, `target.override`, `target.enemy_list_unavailable`, `target.switch` |
| `frame` | `frame.skip`, `frame.event_loss`, `frame.gauge.drop`, `frame.gauge.anomaly`, `frame.actors`（战中低频 `2 Hz` / `500ms` 节流的实体轨迹快照，`dbg` 级别；`actors` 数组上限 `32` 项，涵盖本地玩家、小队成员与活跃敌对/Boss/`EventObj` 且具合法有限坐标的实体，每项含 `id`、`x`、`z`、`f`、`tgt`、`hp`〔有值时〕、`kind`〔`"player"` \| `"boss"` \| `"helper"` \| `"eventobj"`〕与 `dataId`〔`> 0` 时〕） |
| `enc` | `enc.load`, `enc.phase.enter`, `enc.phase.transition`, `enc.phase.sync`, `enc.phase.count`, `enc.phase.reset`, `enc.bb.write`, `enc.bb.reset`, `enc.sensor.var`, `enc.sensor.watch`, `enc.sensor.log`, `enc.sensor.error`, `enc.sensor.trip`, `enc.event`（含施法者 `actorDataId`/`actorBnpcNameId`/`actorX`/`actorY`/`actorZ`/`actorRot`/`actorHitbox`/`actorTargetable`、技能/状态名 `actionName`、读条 `castX`/`castY`/`castZ`/`castRot`/`castTotalMs`/`castRemMs`、`CastStarted` 的 Lumina 几何 `castType`/`effectRange`/`xAxis`/`omenId`/`targetArea`、效果坐标 `effectX`/`effectY`/`effectZ`、目标坐标 `targetX`/`targetY`/`targetZ`/`targetRot`、`hitsPlayer`、`StatusApplied` 状态详情 `extraParam`〔`> 0` 或原地变更时〕/`stacks`/`durationMs`〔`> 0` 时〕，以及已跟踪状态发生原地 `ExtraParam` 变更且同帧无新 `StatusApplied` 事件时补发的 `inPlaceParamChange: true`，并覆盖 `EventVfx`/`LegacyMapEffect`）, `enc.weather`（战中天气切换边沿 `{ prev, next }`，无条件记录）, `enc.target_seen`（单场敌对目标首次可选中记录 `{ dataId, bnpcNameId, name, objectId, x, y, z, hitbox, isBoss, maxHp }`，每 `dataId` 一次；以及单场本地玩家与小队成员首次入战记录 `{ entityKind: "player", actorId, objectId, name, jobId, partyPos, maxHp, x, y, z, facing, isTargetable }`，每 `objectId` 一次） |
| `job` | `job.load`, `job.compile`, `job.run_reset`, `job.action.dispatch`, `job.action.drop`, `job.action.rejected`, `job.watch.fire`, `job.watch.expire`, `job.confirm`, `job.hold_burst`, `job.hold_interrupt`, `job.script.log`, `job.script.error`, `job.script.trip` |
| `acr` | `acr.log`（汇总 ACR 的 `Log.Debug/Info/Warning/Error`，`src` 为 `<acrFolder>`） |
| `trust` | `trust.context`（`MechanicsCoordinator` 边沿运行上下文：`dutyKey`/`scriptState`/`activeModule`/`stageId`/`controlMovement`/`bossEngaged`/`arenaGateAllows`/`arena`）、`trust.load`（`EncounterHost` 声明式目录加载/重载与耗时，`kind`: `catalog`/`catalog_reload`）、`trust.compile`（`EncounterHost` 主线程刷出单副本按需 Roslyn 编译结果、耗时与诊断数）、`trust.flow.node`（`DutyFlowPortAdapters` 纯 JSON 副本流程节点推进）、`trust.phase`（`MechanicsCoordinator` 阶段切换边沿 `{ prev, next, trigger: "stage_change" }`）、`trust.slot.assign`（`MechanicsCoordinator` 组合槽位分配 `{ ruleId, slotIndex, partyPos, allowedMask, reason }`）、`trust.slot.rebind`（`MechanicsCoordinator` 槽位重绑定 `{ ruleId, standardSlot, actualSlot, reason, partyPos }`）、`trust.move.plan`（`MechanicsCoordinator` 走位计划边沿变更，含目标坐标、距离、紧急度、控制模式 `reason`，以及可选 `px`/`pz`/`hazards`/`topHazardActionId`/`takeover`/`owner`/`stillness`）、`trust.sprint.plan`（`MechanicsCoordinator` 冲刺请求/清除边沿，含距离、余量秒数与 `hasSprintReady`）、`trust.positional.plan`（`WorldHintsAndEdgeLogSystem` 近战身位与全局真北协同规划边沿决策）、`trust.guard.fallback`（`MechanicsSolveDispatcher` 异步管线首帧/主线程护栏熔断回退同步保底，`fallbackLevel`: `sync_bootstrap`）、`trust.hit.unplanned`（`MechanicsUnplannedHitTracker` 受击法医抓拍：`actionId`/`actionName`/`sourceEntityId`/`sourceDataId`/`damage`/`mechanicHint`/`playerX`/`playerZ`，以及可选 `hitKind`/`coverage`/`solverState`/`dutyKey`/`activeModule`/`scriptState`/`stageId`/`playerY`/`playerRot`/`playerHp`/`playerMaxHp`/`playerMoving`/`playerCasting`/`playerDead`/`playerStatuses`/`sourceBnpcNameId`/`sourceName`/`srcX`/`srcY`/`srcZ`/`srcRot`/`srcHitbox`/`effectX`/`effectY`/`effectZ`/`cast`/`solver`/`arena`/`activeHazardCount`/`matchingHazardCount`/`hazards`）、`trust.terrain.diff`（动态地形网格变化与连通性差分：`dutyKey`/`stageId`/`mapEffects`/`disappearedCells`/`disappearedAabb`/`restoredCells`/`restoredAabb`/`reachableCells`/`disconnectedCells`）、`trust.arena_mismatch`（脚本声明场地边界与实时地形/玩家落点不一致告警：`dutyKey`/`stageId`/`kind`/`durationSec`/`playerX`/`playerZ`/`signedDistanceInside`/`insideBlockedCells`/`arenaKind`） |

`combat.boundary_fallback` 记录原生调用、文件和通信边界的异常类型、代码位置与累计次数。同一位置每 60 秒最多记录一次样本，常规取消不计入。Debug RPC 的 `runtime.boundaryFailures` 默认返回最近 32 个位置的累计次数及距上次发生的毫秒数。`totalSites` 统计已记录的位置数，列表被截断时标记 `sitesTruncated`，`overflow` 统计超过 512 个位置后未收录的异常次数，不记录异常消息、用户路径或请求正文。

### 本地动作请求诊断

本地请求失败或技能 ID 出现变化时，`sched.exec.native_action` 记录动作键 `action`、预期的 `frozenId`、热键反馈使用的 `hotbarId`、实际传入原生动作接口的 `nativeId`、目标 `targetId`、本地受理结果 `accepted` 和失败类型 `failure`。缺失的读数为 `null`。普通成功请求不单独记录。

常规循环提交声明了 `RequiresExactActionId` 的技能时，若实际 ID 与目录的规范 ID 不符，`failure=ActionIdChanged`，`observedId` 为观测到的 ID（包括 0）。此时 `accepted=false`，`nativeId` 和 `hotbarId` 均为 `null`。这次拦截未调用游戏执行接口。旧日志可能没有 `observedId`。选招或前瞻阶段已跳过的技能不会产生这条提交事件。

同一会话中相同动作、ID、目标和结果在两秒内限流。切换会话后重新计时。此事件与 `sched.submit.fail` 可能描述同一次请求，不能相加统计。`accepted` 仅表示本地请求受理，效果确认查看 `sched.attempt`。

## 离线分析工具

`tools/combat-log-analyzer.mjs`（Node ≥ 20 ESM，零第三方依赖）直接读取单份 `.jsonl`、日志目录（`*.jsonl` 或 `<dir>/combats/*.jsonl`）及打包 `.zip`（支持 Stored 与 Deflate / Data Descriptor）：

```powershell
node tools/combat-log-analyzer.mjs list <target> [--json]
node tools/combat-log-analyzer.mjs summary <target> [--fight N] [--json]
node tools/combat-log-analyzer.mjs query <target> [--fight N] [--cat csv] [--ev csv-or-glob] [--lvl dbg|inf|wrn|err] [--phase id] [--from t] [--to t] [--pt-from t] [--pt-to t] [--action id-or-name] [--src pat] [--text regex] [--context N] [--limit N] [--offset N] [--format compact|table|json|jsonl]
node tools/combat-log-analyzer.mjs timeline <target> [--fight N] [--phase id] [--json]
node tools/combat-log-analyzer.mjs diagnose <target> [--fight N] [--focus all|acr|encounter|job|trust] [--json]
node tools/combat-log-analyzer.mjs html <target> [--fight N] [--out report.html]
```

使用 `--focus trust` 可专聚焦 `cat="trust"` 全部 14 类事件（含 `trust.context`、`trust.load`、`trust.compile`、`trust.phase`、`trust.slot.assign`、`trust.slot.rebind`、`trust.move.plan`、`trust.sprint.plan`、`trust.positional.plan`、`trust.guard.fallback`、`trust.flow.node`、`trust.hit.unplanned`、`trust.terrain.diff` 与 `trust.arena_mismatch`），汇总运行上下文（`dutyKey`/`scriptState`/`activeModule`/`arena`）、加载/编译耗时、流程推进、槽位重绑定、护栏熔断、动态地形差分、场地边界不匹配告警与按 `actionId` 和 `coverage` 归类的受击复盘建议；`html` 报告同步内嵌对应诊断面板。时间轴单局黑板写入统一走 `enc.bb.write` / `enc.bb.reset`。时间参数支持毫秒（`1500`、`-3000`）、秒（`12.5s`）与分秒记法（`1:23.4`、`-0:05.0`）。

`trust.hit.unplanned` 的 `coverage` 自动归类取值：
- `script_active_hit_inside`：脚本/声明式危险原语活跃且受击点在原语内（`sdf <= 0`），常见于走位未及时完成、`Unavoidable` 或移动接管受阻；
- `script_active_hit_outside`：脚本/声明式危险原语活跃但受击点在原语外（`sdf > 0`），常见于几何/原点/朝向/余量不匹配；
- `auto_active_hit_inside` / `auto_active_hit_outside`：仅由自动感知原语覆盖且命中点在原语内/外；
- `script_owned_not_active`：`actionId` 已在脚本 `EngineOwnedActionIds` 中声明，但命中时无活跃匹配原语（常见于过早过期、门控条件或触发漏判）；
- `untracked_has_cast`：未被脚本或自动感知覆盖，但观察到对应咏唱预告（可直接按 `sourceDataId` 与 `cast` 中的 Lumina 几何参数补录）；
- `untracked_no_cast`：无咏唱预告的事件/状态驱动命中，需结合同秒 `enc.event`（Headmarker/Tether/MapEffect/Status）定位。
