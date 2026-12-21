# 学者 PvE 基线

适用 1–100 级 PvE，按国服 7.58 客户端等级与技能表计算伤害、治疗与团辅收益。循环键 `AEAssist.ACR.ScholarAI::ai.sch`，策略包位于 `Output/<配置>/ACR/ScholarAI/`（`ScholarAI.dll`）。

## 模块分工

| 职责 | 实现 |
|---|---|
| 包入口与时间轴 | `ScholarPackageEntry` 实现 `ICombatRoutinePackageHost`，将宿主 `ICombatTimeline` 注入 `ScholarPolicy` 并在 `OnEnter` / `OnUpdate` 零分配刷新 `AcrTimelineView` 与 `MotionStateTracker`，注册 8 条带 `CommandSpec` 的标准减伤/职能命令 |
| 规则调度 | `ScholarPolicy` 维护 `HealerPartySnapshot` 并构建单帧栈上下文 `ScholarContext`，通过 `PriorityChain` 调度 `ScholarGcdRules` 与 `ScholarOgcdRules` |
| 职业事实与模拟 | 宿主 `AEAssist4.Jobs.Scholar`（`ScholarActionTable`、`ScholarGaugeModel`、`ScholarSimulationHooks`、`ScholarJobWorld`）提供 1–100 级动作规格、自定义量谱槽位（`aetherflow` 0..3 / `fairyGauge` 0..100 / `seraphTimerMs` 0..22000）、连环计全队 +10% 暴击（`RateModifiers`）、以太超流 +3 层 & +20% MP、能量吸收 -1 层 & +10 异想以太、蛊毒法与埋伏之毒 DoT |
| 输出与时机 | `ScholarDamage` 以 `PriorityChain` + `readonly ref struct` 零分配求值：连环计 120s 团辅对齐 + 埋伏之毒、高难满蓝起手先转化后以太超流（对齐奇数分钟以太超流进偶数分钟团辅窗，低蓝仍先以太超流）、奇数分钟错峰转化与近爆发窗池化能量吸收、**`ScholarAetherflowReserve` 按独立设置「能量吸收保留以太」（`auto` / `one` / `off`）守住治疗储备：自动模式健康 1 颗，团队掉血/坦克低血/单人低血/小仙女缺席或魔力 ≤40%/预警 High 团伤或死刑（且以太超流赶不上命中）2 颗，濒危 3 颗；压力储备满时可提前重开以太超流续到 3 层，终战/转场/刷新前 5 秒放行；高难预设关、日常预设自动；`ScholarRuntimeCounters` 统计能量吸收/以太治疗决策与被储备拦下的倾泻片段**、爆发药就绪且连环计覆盖时借毁坏开出 2.5s 喝药窗口、蛊毒法双目标维护及时间轴黑名单/停手跳过、2+ 目标裂阵法、极炎法填充与移动毁坏；接入 `DungeonTrashQuery` 在 4 人本残血收尾波次保留连环计、转化与低余量 DoT |
| 治疗与减伤 | `ScholarHealing` 消费 `HealerPartySnapshot` 按血线、妖精与以太超流窗口分层选招：接入 `HealerStatusQuery` 避免单/群盾顶刷贤者均衡盾（保留应急/秘策穿透），优先急救 `WalkingDead` 并暂缓 `LivingDead` 核心单奶；小仙女连线目标恢复至 `≥ 95%` 血量（或阵亡）时自动释放融光解除 `DissolveUnion`（`7869`），受 `heal` 开关、1.5s 防抖、`WalkingDead` 与 5s 内死刑保护约束，且不抢占已就绪的 GCD（空闲窗口通过 `AllowIdleOgcd` 释放）；`HasSacredSoil` 合并检查 `SacredSoilStatus`（299）/ `SacredSoilAuraStatus`（298）/ `SacredSoilCasterStatus`（1944），防止重复下阵或顶刷 HoT；4 人本小怪自动放置野战治疗阵受 `MotionStateTracker.IsSettled(frame, 1_000)` 停稳门控；`Mitigation` 响应团伤与连续分摊（多段分摊分支及总互斥检查均校验 `SeraphicIlluminationStatus`，避免在炽天使幻光或异想幻光覆盖下重复开启 `FeyIllumination`）并在残血小怪波次保留炽天召唤/炽天附体 |
| 驱散与召唤 | 自动康复已收归宿主「共通技能 → 自动康复」统一管理（默认开启，H1 从上到下、H2 从下到上）；`ScholarPolicy` 在非转化且非炽天使期间检测到妖精缺席时自动施放朝日召唤 |
| 玩家控制与调试 | `ScholarSettings` 通过 `AcrStandardUiBuilder` 声明 `heal` / `auto_fairy` / `aetherflow-reserve` 下拉 / `potion`（双数分钟意念药，默认关）/ `dungeon-save-burst` 开关、减伤热键与 `preset.high_end`（`heal=false`、`aetherflow-reserve=off`）/ `preset.dungeon`（`potion=false`、`aetherflow-reserve=auto`）双预设，全部通过 `SettingQuery.ReadBoolOrDefault` / `ReadOptionOrDefault` 安全读取；`ScholarDebugPanel`（`sch.debug`）展示量谱条、连环计/埋伏之毒/炽天附体/MP、当前治疗储备与触发原因、储备拦下倾泻次数、本场能量吸收/以太治疗决策次数及决策轨迹 |

- **标准控制面命令（均附 `CommandSpec`）**：`mit.ally.excogitation`、`mit.ally.protraction`、`mit.party.expedient`、`mit.party.fey_illumination`、`mit.party.sacred_soil`、`mit.party.seraph`、`mit.party.seraphism`、`util.anti_kb`。
- **决策优先级（`ScholarPolicy` / `ScholarGcdRules` / `ScholarOgcdRules`）**：紧急空闲 oGCD（`AllowIdleOgcd`）→ 紧急治疗 GCD → 自动朝日召唤 → 常规治疗 GCD → 输出 GCD（`dot-primary` → `dot-secondary` → `art-of-war` → `ruin2-potion-weave` → `filler` → `ruin2-movement` → `dot-movement`）→ 空闲 oGCD；自动康复由宿主「共通技能 → 自动康复」统一调度；oGCD lane 优先治疗能力技，空余插槽交以太超流（高难满蓝起手先转化再续以太超流） / `potion`（经 `BurstPotionGuard` 对齐连环计 2 分钟爆发窗）/ 连环计 / 埋伏之毒 / 能量吸收 / 转化。
- **时间轴字段**：`jobGauge` 公开 `aetherflow`（0..3）、`fairyGauge`（0..100）、`seraphTimerMs`（0..22000）。

## 无头基准快照（Release `eval-acr`，seeds=1,2,3；`v9` vs `baseline`）

| 场景 | Mode | rPPS | Contrib | Supp% | GcdCpm | Failed |
|---|---|---:|---:|---:|---:|---:|
| `free-390` | reactive | `206.84` (base `206.54`) | `92928` (base `92803`) | `28.1%` (base `27.5%`) | `24.0` | `0` |
| `lindwurm` | timeline | `207.13` (base `207.06`) | `90459` (base `90432`) | `27.3%` (base `27.3%`) | `23.9` | `0` |
| `m1s` | timeline | `205.59` (base `205.36`) | `121796` (base `121670`) | `26.7%` (base `26.2%`) | `24.0` | `0` |
| `m2s` | timeline | `207.77` (base `207.77`) | `128178` (base `128178`) | `19.6%` (base `19.6%`) | `21.6` | `0` |
| `m3s` | timeline | `204.96` (base `204.96`) | `147684` (base `147684`) | `25.1%` (base `25.1%`) | `24.0` | `0` |
| `aoe-3target` | reactive | `344.86` (base `344.86`) | `46103` (base `46103`) | `24.0%` (base `24.0%`) | `24.0` | `0` |
| **Aggregate Mean** | — | **`229.52`** (`+0.09`) | **`104524.8`** (`+46.5`) | **`25.14%`** (`+0.19pp`) | — | **`0`** |

- **`m1s`（`preset.high_end` + 爆发药模拟，`JobSimDump`）**：rPPS `208.30`（基线 `206.91`，`+1.39`），TotalContrib `123301.4`（基线 `122532.9`，`+768.5`），SuppShare `26.56%`（基线 `26.16%`，`+0.40pp`），爆发药 `2/2`（基线 `1/2`），`energy-drain` 爆发窗占比 `69.4%`（FFLogs Top-10 `70.3%`），`aetherflow` 爆发窗占比 `55.6%`（FFLogs Top-10 `55.1%`），`Failed = 0`。

## 验证

```powershell
dotnet build acr/src/AEAssist.ACR.ScholarAI/AEAssist.ACR.ScholarAI.csproj -c Debug -p:Platform=x64
dotnet acr/test/AEAssist4.CombatRoutine.AcrTests/bin/x64/Debug/AEAssist4.CombatRoutine.AcrTests.dll -automated -noColor -class AEAssist4.CombatRoutine.Tests.ScholarCombatRunTests -class AEAssist4.CombatRoutine.Tests.ScholarStrategyBenchmarkTests
```
