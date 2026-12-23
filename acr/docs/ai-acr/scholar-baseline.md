# 学者 PvE 基线

适用 1–100 级 PvE，按国服 7.58 客户端等级与技能表计算伤害、治疗与团辅收益。循环键 `AEAssist.ACR.ScholarAI::ai.sch`，策略包位于 `Output/<配置>/ACR/ScholarAI/`（`ScholarAI.dll`）。

## 模块分工

| 职责 | 实现 |
|---|---|
| 包入口与时间轴 | `ScholarPackageEntry` 实现 `ICombatRoutinePackageHost`，将宿主 `ICombatTimeline` 注入 `ScholarPolicy` 并在 `OnEnter` / `OnUpdate` 零分配刷新 `AcrTimelineView` 与 `MotionStateTracker`，注册 8 条带 `CommandSpec` 的标准减伤/职能命令 |
| 规则调度 | `ScholarPolicy` 维护 `HealerPartySnapshot` 并构建单帧栈上下文 `ScholarContext`，通过 `PriorityChain` 调度 `ScholarGcdRules` 与 `ScholarOgcdRules` |
| 职业事实与模拟 | 宿主 `AEAssist4.Jobs.Scholar`（`ScholarActionTable`、`ScholarGaugeModel`、`ScholarSimulationHooks`、`ScholarJobWorld`）提供 1–100 级动作规格、自定义量谱槽位（`aetherflow` 0..3 / `fairyGauge` 0..100 / `seraphTimerMs` 0..22000）、连环计全队 +10% 暴击（`RateModifiers`）、以太超流 +3 层 & +20% MP、能量吸收 -1 层 & +10 异想以太、蛊毒法与埋伏之毒 DoT |
| 输出与时机 | `ScholarDamage` 以 `PriorityChain` + `readonly ref struct` 零分配求值：连环计 120s 团辅对齐 + 埋伏之毒、高难满蓝起手先转化后以太超流（解除 2T/3T 禁用限制，低蓝仍先以太超流）、奇数分钟错峰转化与近爆发窗池化能量吸收、**`ScholarAetherflowReserve` 按独立设置「能量吸收保留以太」（`auto` / `one` / `off`）守住治疗储备：健康/无迫近高压威胁且以太超流进入刷新放行窗（按当前层数×当前 GCD + 1s 动态缩放，含起手转化后 CD=0）时优先放行泄豆，避免顶掉 2 层转化豆；非刷新期仍按团队掉血/坦克低血/单人低血/小仙女缺席或魔力 ≤40%/预警 High 团伤或死刑保留 2 颗、濒危保留 3 颗；终战/停手倾泻窗按层数×GCD 动态预留**、爆发药连环计前 9s 即可借瞬发蛊毒法/裂阵法无损织入（连环计内未喝药仍保留毁坏兜底）、蛊毒法主/副目标 `2400ms + GcdLeadMs` 续跳与 2T 15s / 单体停手 12s 回本线、移动且蛊毒法 <=5s 时优先补 DoT 再退回毁坏、2+ 目标裂阵法、极炎法填充；`ResolverLane.Pull` 脱战预召朝日小仙女；接入 `DungeonTrashQuery` 在 4 人本残血收尾波次保留连环计、转化与低余量 DoT |
| 治疗与减伤 | `ScholarHealing` 消费 `HealerPartySnapshot` 按血线、妖精与以太超流窗口分层选招：接入 `HealerStatusQuery` 避免单/群盾顶刷贤者均衡盾（保留应急/秘策穿透），优先急救 `WalkingDead` 并暂缓 `LivingDead` 核心单奶；小仙女连线以目标身上的 `FeyUnionTargetStatus`（`1223`，异想的融光）为准，按帧内实体 `OwnerObjectId` 辨认来源为自己的小仙女（施放侧 `FeyUnionCasterStatus` `1222` 可能在小仙女一侧，不要求学者自身持有），只在归属自己的连线目标恢复至 `≥ 95%` 血量（或阵亡）时自动释放融光解除 `DissolveUnion`（`7869`），并在自己的小仙女仍有连线状态时禁止重新起链；解除受 `heal` 开关、1.5s 防抖、`WalkingDead` 与 5s 内死刑保护约束，且不抢占已就绪的 GCD（空闲窗口通过 `AllowIdleOgcd` 释放）；`HasSacredSoil` 合并检查 `SacredSoilStatus`（299）/ `SacredSoilAuraStatus`（298）/ `SacredSoilCasterStatus`（1944），防止重复下阵或顶刷 HoT；4 人本小怪自动放置野战治疗阵受 `MotionStateTracker.IsSettled(frame, 1_000)` 停稳门控；`Mitigation` 响应团伤与连续分摊（多段分摊分支及总互斥检查均校验 `SeraphicIlluminationStatus`，避免在炽天使幻光或异想幻光覆盖下重复开启 `FeyIllumination`）并在残血小怪波次保留炽天召唤/炽天附体 |
| 驱散与召唤 | 自动康复已收归宿主「共通技能 → 自动康复」统一管理（默认开启，H1 从上到下、H2 从下到上）；`ScholarPolicy` 在非转化且非炽天使期间检测到妖精缺席时自动施放朝日召唤 |
| 玩家控制与调试 | `ScholarSettings` 通过 `AcrStandardUiBuilder` 声明 `heal` / `auto_fairy` / `aetherflow-reserve` 下拉 / `potion`（双数分钟意念药，默认关）/ `dungeon-save-burst` 开关、减伤热键与 `preset.high_end`（`heal=false`、`aetherflow-reserve=off`）/ `preset.dungeon`（`potion=false`、`aetherflow-reserve=auto`）双预设，全部通过 `SettingQuery.ReadBoolOrDefault` / `ReadOptionOrDefault` 安全读取；`ScholarDebugPanel`（`sch.debug`）展示量谱条、连环计/埋伏之毒/炽天附体/MP、当前治疗储备与触发原因、储备拦下倾泻次数、本场能量吸收/以太治疗决策次数及决策轨迹 |

- **标准控制面命令（均附 `CommandSpec`）**：`mit.ally.excogitation`、`mit.ally.protraction`、`mit.party.expedient`、`mit.party.fey_illumination`、`mit.party.sacred_soil`、`mit.party.seraph`、`mit.party.seraphism`、`util.anti_kb`。
- **决策优先级（`ScholarPolicy` / `ScholarGcdRules` / `ScholarOgcdRules`）**：紧急空闲 oGCD（`AllowIdleOgcd`）→ 紧急治疗 GCD → 自动朝日召唤 → 常规治疗 GCD → 输出 GCD（`dot-primary` → `dot-secondary` → `art-of-war` → `ruin2-potion-weave` → `filler` → `ruin2-movement` → `dot-movement`）→ 空闲 oGCD；自动康复由宿主「共通技能 → 自动康复」统一调度；oGCD lane 优先治疗能力技，空余插槽交以太超流（高难满蓝起手先转化再续以太超流） / `potion`（经 `BurstPotionGuard` 对齐连环计 2 分钟爆发窗）/ 连环计 / 埋伏之毒 / 能量吸收 / 转化。
- **时间轴字段**：`jobGauge` 公开 `aetherflow`（0..3）、`fairyGauge`（0..100）、`seraphTimerMs`（0..22000）。

## 无头基准快照（Release x64 `eval-acr`，seeds=1,2,3）

| 场景 | Mode | rPPS | Contrib | Supp% | GcdCpm | Failed |
|---|---|---:|---:|---:|---:|---:|
| `free-390` | reactive | `205.44` (base `204.67`) | `92339` (base `92016`) | `28.1%` (base `27.9%`) | `24.0` | `0` |
| `lindwurm` | timeline | `205.96` (base `205.24`) | `89982` (base `89687`) | `27.1%` (base `27.0%`) | `23.9` | `0` |
| `m1s` | timeline | `204.04` (base `203.46`) | `120933` (base `120610`) | `26.7%` (base `26.5%`) | `24.0` | `0` |
| `m2s` | timeline | `205.15` (base `205.51`) | `126687` (base `126900`) | `19.0%` (base `18.5%`) | `21.6` | `0` |
| `m3s` | timeline | `202.72` (base `202.72`) | `146165` (base `146165`) | `23.9%` (base `23.9%`) | `24.0` | `0` |
| `aoe-3target` | reactive | `341.33` (base `340.90`) | `45647` (base `45591`) | `23.6%` (base `22.9%`) | `24.0` | `0` |
| **Default Mean** | — | **`227.44`** (`+0.36` / `+0.16%`) | **`103625.5`** (`+130.7` / `+0.13%`) | **`24.74%`** (`+0.27pp`) | — | **`0`** |
| **Stress Mean (4 场景)** | reactive | **`200.52`** (`+1.49` / `+0.75%`) | **`63902.6`** (`+413.4` / `+0.65%`) | **`23.72%`** (`+0.11pp`) | — | **`0`** |

- **`audit-acr --scenario free-390 --horizon-sec 150 --potion true --grid`**：`rPPS 216.29`（base `214.10`，`+2.19`），`GRID 20/20 PASS`（`minUptime 99.1%`，`Failed = 0`）。

## 验证

```powershell
dotnet build acr/src/AEAssist.ACR.ScholarAI/AEAssist.ACR.ScholarAI.csproj -c Debug -p:Platform=x64
dotnet acr/test/AEAssist4.CombatRoutine.AcrTests/bin/x64/Debug/AEAssist4.CombatRoutine.AcrTests.dll -automated -noColor -class AEAssist4.CombatRoutine.Tests.ScholarCombatRunTests -class AEAssist4.CombatRoutine.Tests.ScholarStrategyBenchmarkTests
```
