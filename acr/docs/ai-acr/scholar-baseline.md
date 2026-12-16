# 学者 PvE 基线

适用 1–100 级 PvE，按国服 7.58 客户端等级与技能表计算伤害、治疗与团辅收益。循环键 `AEAssist.ACR.ScholarAI::ai.sch`，策略包位于 `Output/<配置>/ACR/ScholarAI/`（`ScholarAI.dll`）。

## 模块分工

| 职责 | 实现 |
|---|---|
| 包入口与时间轴 | `ScholarPackageEntry` 实现 `ICombatRoutinePackageHost`，将宿主 `ICombatTimeline` 注入 `ScholarPolicy` 并在 `OnEnter` / `OnUpdate` 零分配刷新 `AcrTimelineView` 与 `MotionStateTracker`，注册 8 条带 `CommandSpec` 的标准减伤/职能命令 |
| 规则调度 | `ScholarPolicy` 维护 `HealerPartySnapshot` 并构建单帧栈上下文 `ScholarContext`，通过 `PriorityChain` 调度 `ScholarGcdRules` 与 `ScholarOgcdRules` |
| 职业事实与模拟 | 宿主 `AEAssist4.Jobs.Scholar`（`ScholarActionTable`、`ScholarGaugeModel`、`ScholarSimulationHooks`、`ScholarJobWorld`）提供 1–100 级动作规格、自定义量谱槽位（`aetherflow` 0..3 / `fairyGauge` 0..100 / `seraphTimerMs` 0..22000）、连环计全队 +10% 暴击（`RateModifiers`）、以太超流 +3 层 & +20% MP、能量吸收 -1 层 & +10 异想以太、蛊毒法与埋伏之毒 DoT |
| 输出与时机 | `ScholarDamage` 以 `PriorityChain` + `readonly ref struct` 零分配求值：连环计 120s 团辅对齐 + 埋伏之毒、以太超流零溢出倾泻与转化进爆发、蛊毒法双目标维护及时间轴黑名单/停手跳过、2+ 目标裂阵法、极炎法填充与移动毁坏；接入 `DungeonTrashQuery` 在 4 人本残血收尾波次保留连环计、转化与低余量 DoT |
| 治疗与减伤 | `ScholarHealing` 消费 `HealerPartySnapshot` 按血线、妖精与以太超流窗口分层选招：接入 `HealerStatusQuery` 避免单/群盾顶刷贤者均衡盾（保留应急/秘策穿透），优先急救 `WalkingDead` 并暂缓 `LivingDead` 核心单奶；`HasSacredSoil` 合并检查 `SacredSoilStatus`（299）/ `SacredSoilAuraStatus`（298）/ `SacredSoilCasterStatus`（1944），防止重复下阵或顶刷 HoT；4 人本小怪自动放置野战治疗阵受 `MotionStateTracker.IsSettled(frame, 1_000)` 停稳门控；`Mitigation` 响应团伤与连续分摊（多段分摊分支及总互斥检查均校验 `SeraphicIlluminationStatus`，避免在炽天使幻光或异想幻光覆盖下重复开启 `FeyIllumination`）并在残血小怪波次保留炽天召唤/炽天附体 |
| 驱散与召唤 | `ScholarCleanse` 以康复驱散可净化减益；`ScholarPolicy` 在非转化且非炽天使期间检测到妖精缺席时自动施放朝日召唤 |
| 玩家控制与调试 | `ScholarSettings` 通过 `AcrStandardUiBuilder` 声明 `heal` / `esuna` / `auto_fairy` / `potion`（双数分钟意念药，默认关）/ `dungeon-save-burst` 开关、减伤热键与 `preset.high_end` / `preset.dungeon`（`potion=false`）双预设，全部通过 `SettingQuery.ReadBoolOrDefault` 安全读取；`ScholarDebugPanel`（`sch.debug`）展示量谱条、连环计/埋伏之毒/炽天附体/MP 与决策轨迹 |

- **标准控制面命令（均附 `CommandSpec`）**：`mit.ally.excogitation`、`mit.ally.protraction`、`mit.party.expedient`、`mit.party.fey_illumination`、`mit.party.sacred_soil`、`mit.party.seraph`、`mit.party.seraphism`、`util.anti_kb`。
- **决策优先级（`ScholarPolicy` / `ScholarGcdRules` / `ScholarOgcdRules`）**：紧急空闲 oGCD（`AllowIdleOgcd`）→ 紧急治疗 GCD → 康复驱散 → 自动朝日召唤 → 常规治疗 GCD → 输出 GCD（`dot-primary` → `dot-secondary` → `art-of-war` → `filler` → `ruin2-movement` → `dot-movement`）→ 空闲 oGCD；oGCD lane 优先治疗能力技，空余插槽交以太超流 / `potion`（经 `BurstPotionGuard` 对齐连环计 2 分钟爆发窗）/ 连环计 / 埋伏之毒 / 能量吸收 / 转化。
- **时间轴字段**：`jobGauge` 公开 `aetherflow`（0..3）、`fairyGauge`（0..100）、`seraphTimerMs`（0..22000）。

## 无头基准快照（Debug 模拟器，seed=1）

| 场景 | rPPS | Support Share | Biolysis Uptime | Chain In Support | PartyBuffDamage | Failed Actions |
|---|---:|---:|---:|---:|---:|---:|
| `free` (390s) | `207.43` | `26.99%` | `100.00%` | `4/4 (100.0%)` | `5967` | `0` |
| `lindwurm` (390s) | `209.11` | `26.82%` | `99.92%` | `4/4 (100.0%)` | `5967` | `0` |
| `m1s` (515.9s) | `206.75` | `25.59%` | `98.91%` | `5/5 (100.0%)` | `7459` | `0` |
| `m2s` (573.3s) | `209.71` | `20.28%` | `99.90%` | `0/5` | `5911` | `0` |

## 验证

```powershell
dotnet build acr/src/AEAssist.ACR.ScholarAI/AEAssist.ACR.ScholarAI.csproj -c Debug -p:Platform=x64
dotnet acr/test/AEAssist4.CombatRoutine.AcrTests/bin/x64/Debug/AEAssist4.CombatRoutine.AcrTests.dll -automated -noColor -class AEAssist4.CombatRoutine.Tests.ScholarCombatRunTests -class AEAssist4.CombatRoutine.Tests.ScholarStrategyBenchmarkTests
```
