---
name: aeassist-mechanics-triage
description: 排查和修复 AEAssist4 机制避险、副本脚本、求解器、实时护栏、离散位移与受击追踪等实战问题时使用——按「日志体检→三维取证与六层定责→共性评估与同源批修→跨副本通用修复→坐标复现验证与反哺沉淀」闭环执行。
---

# AEAssist4 机制避险实战排查与修复

面向全副本机制避险链路的通用排障骨架。本页只保留稳定的方法论、六层定责导航与扩充约定；具体故障模式与验证命令分别维护在 `references/` 下，便于随排障积累持续扩充。

## 参考索引

- 症状模式库与排查不变量：[references/symptom-catalog.md](references/symptom-catalog.md)
- 坐标复现测试与串行验证手册：[references/verification-playbook.md](references/verification-playbook.md)
- 战斗日志命令与字段定义：[aeassist-combat-log](../aeassist-combat-log/SKILL.md)
- 在线插件内存与 Debug RPC：[aeassist-diagnose](../aeassist-diagnose/SKILL.md)
- 架构与分层约定：[docs/mechanics-and-dutyflow.md](../../../docs/mechanics-and-dutyflow.md)、[src/AEAssist4.Mechanics/AGENTS.md](../../../src/AEAssist4.Mechanics/AGENTS.md)、[data/packs/AGENTS.md](../../../data/packs/AGENTS.md)

## 第 0 步：加载规则链与日志体检

```powershell
# 1. 先取相关子目录规则链（根 AGENTS.md 不会自动覆盖子目录）
powershell -NoProfile -ExecutionPolicy Bypass -File .agents/scripts/rules.ps1 src/AEAssist4.Mechanics src/AEAssist4/Modules/Mechanics data/packs

# 2. 列出战斗并逐场体检（--fight 1 为最新一场；同副本不同阶段/小怪场次都扫一遍，避免漏掉非致死抖动与误报）
$logDir = "Output/Release/Log/AEAssist4/combats"  # 或 "$env:APPDATA\XIVLauncherCN\pluginConfigs\AEAssist4\Log\combats"
node tools/combat-log-analyzer.mjs list $logDir
node tools/combat-log-analyzer.mjs summary $logDir --fight 1
node tools/combat-log-analyzer.mjs diagnose $logDir --fight 1 --focus trust
```

同时查看同小时主日志 `Log-YYYYMMDDHH.log`（剔除高频心跳后的警告/异常）。

## 第 1 步：异常窗口三维取证（先定责，再改代码）

拉取 `[T_anomaly - 10s, T_anomaly + 1s]` 窗口内的关键事件：

```powershell
node tools/combat-log-analyzer.mjs query $logDir --fight 1 --from <起始时间> --to <结束时间> --ev "enc.event,frame.*,trust.*,sched.submit.ok,sched.attempt,sched.cast.cancel" --limit 120
```

按三个维度交叉核对，先判定责任归属再动代码：

1. **坐标对照**：用 `frame.actors` 中队友/剧情辅助 NPC 的实时站位反推场上是否存在真实安全区，区分「真无解」与「求解器选错方向」。
2. **Lumina 几何核对**：将 `enc.event`（`CastStarted`）里的 `castX`/`castZ`/`castRot`/`castType`/`effectRange`/`xAxis`/`omenId`/`targetArea` 直接对照副本脚本组件，一锤定音区分「脚本几何/时序错」与「引擎/执行层错」。
3. **关键门限时间轴对账**：把并发威胁标在同一时间轴上，核对 `StartSec`、`StartSec - SnapshotCushionSec`、`nowSec + L0HorizonSafeSec`、`ImminentHazardHorizonSec` 等门限。任何突变、乒乓或护栏熔断的时间戳，都应能精确落到某条门限的越界上。

## 第 2 步：六层责任定位总表

| 责任层 | 核心代码位置 | 关键日志信号 | 定责核心问题 |
|---|---|---|---|
| **1. 脚本与感知层** | `data/packs/_official/duties/*/scripts/`、`AutoHazardSensor`、`EncounterPerceptionPipeline` | `enc.event`、`trust.context`、`trust.arena_mismatch`、`hazards` 计数 | 副本是否已加载脚本（`scriptState=None`）？场地边界/空洞、危险几何/原点/时机是否真实？是否漏 `RegisterOwnedIds` 或 `actionId:`？ |
| **2. 目标与能力构造层** | `CombatObjectiveBuilder` | 候选位移、安全队友、硬约束/价值场状态 | 是否正确构建了可用 `MobilityOptions`、安全队友、硬约束与战斗价值场？ |
| **3. 纯库几何与多波求解层** | `HybridAvoidanceSolver`、`CoarseSippPlanner`、`AnalyticRefiner`、`MultiWaveLookahead`、`MobilityEdgePlanner` | `trust.move.plan`（`kind`/`x`/`z`/`dist`/`urgency`） | 多波联合视界、未来梯度、等待运动学可达性、晚到/危险内等待拒绝与离散位移候选是否正确？ |
| **4. 轨迹封装与实时护栏层** | `TacticalPipelineKernel`、`SyncRealtimeGuard`、`MechanicsSolveDispatcher` | `trust.guard.fallback`、`takeover` 切换、计划过早消失 | 轨迹段生命周期是否足以支撑后续执行？护栏是否误熔断了仍在有效期的救援/逃生计划？ |
| **5. 运动仲裁与执行提示层** | `MovementArbiter`、`MobilityFsmSystem`、`SprintReservationSystem`、`WorldHintsAndEdgeLogSystem` | `trust.sprint.plan`、`sched.submit.ok`、`sched.cast.cancel`、`playerMoving` | 目标为何未转化为移动或技能提交？传送推荐/疾跑/预转向/断条门控是否合理？ |
| **6. 受击追踪与复盘层** | `MechanicsUnplannedHitTracker` | `trust.hit.unplanned`（`coverage`/`hitKind`/源实体/状态） | 记录的是否真是敌方漏避伤害或减益？两个 `ObserveFrame` 重载口径是否一致？ |

定位到责任层后，打开 [references/symptom-catalog.md](references/symptom-catalog.md) 核对对应层的故障模式与不变量。

## 第 3 步：共性评估与跨副本同源批修（强制）

定责后、动手前必须先评估问题是否具备跨副本共性，避免只修单本留下同源隐患：

1. **优先层位上收**：先判断根因能否在共享引擎、感知、组件、求解器或护栏层（如 `EncounterWorldTracker`、基类组件、`HybridAvoidanceSolver`、`SyncRealtimeGuard`）单点根治，一次修复惠及全部副本。
2. **全仓同模式扫描**：用 `git grep` 跨 `data/packs/_official/duties/*/scripts/` 与共享层检索同构缺陷，按以下常见维度核查：
   - 姐妹难度/同系列副本的同源逻辑与场地几何
   - 基类组件默认值与上限淘汰语义（如 `DangerWeight` 偏低被淘汰）
   - 跨阶段复用 `ActionId` 缺阶段门控
   - `OnEventIcon` 误读 `actor.PartySlot` / `actor.EntityId` 忽略 `targetEntityId`
   - `OnUntethered` 零宽限即删光束/射线/诱导危险区（注意与追踪波及时清理区分）
   - 多波有序掩体塞入单一无序 `LineOfSightShelterSpec`
   - 已定义但未注册的 `Icon*` / `Tether*` 常量（及只写不读的状态数组/掩码）
   - 非接管态（`controlMovement=false`）误报护栏回退与多余同步重解
3. **分级批修与暂缓纪律**：
   - 证据确凿且低风险的同源缺陷**同轮一并修复**。
   - 需要真机日志或 Lumina 二次核验的存量候选（如存量 `isRadial:false`、多组件共听同一 `ActionId`），只输出清单与暂缓原因，禁止盲改。
4. **双维度回归规划**：修复前明确两条测试线——既为触发副本补真实坐标复现测试，也为上收的引擎/通用缺陷补纯库或组件单元测试。

## 第 4 步：跨副本修复红线

1. **修共性不打补丁**：引擎/求解器/护栏/接线层的根因一律做通用修复，禁止按 `TerritoryId` 或具体 `ActionId` 写特判。
2. **顺手补齐脚本元数据**：确认是脚本漏填 `actionId:` 或漏 `RegisterOwnedIds` 时，一并补齐并跑 `AEAssist4.DutyDataGen validate --data data/packs/_official`。
3. **守住工程边界**：
   - `AEAssist4.Mechanics`：纯库（零 Dalamud / Roslyn / Core）、热路径零堆分配（仅 `stackalloc`）、`AEAS0001` 禁中文字符串字面量（注释用中文）。
   - `data/packs/_official/duties/*/scripts/`：纯 ASCII、0 `TODO`。
   - 改动求解器核心规则后，必回归既有契约测试（如多波、视界、等待与护栏回归类）。

## 第 5 步：验证与持续沉淀约定

按 [references/verification-playbook.md](references/verification-playbook.md) 将日志中的真实坐标与时序固化为最小行为回归测试，并串行执行分级验证命令。

### 技能持续扩充规范

- **保持本页精简通用**：不把某个副本或某次事故的流水账塞进 `SKILL.md`。
- **按固定模板追加案例**：每次定位出新的通用故障模式或验证坑点，按条目模板追加到 [references/symptom-catalog.md](references/symptom-catalog.md) 或 [references/verification-playbook.md](references/verification-playbook.md)。
- **按专题拆分**：当某类机制（如非平面岛屿、击退/凝视/静止、协同分散/分摊、近战身位等）的条目显著增多时，在 `references/` 下新建独立专题 `.md` 并登记到本页「参考索引」。
