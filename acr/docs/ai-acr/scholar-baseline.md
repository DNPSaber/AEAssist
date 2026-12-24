# 学者 PvE 基线

适用 1–100 级 PvE，按国服 7.58 客户端等级与技能表计算伤害、治疗与团辅收益。循环键 `AEAssist.ACR.ScholarAI::ai.sch`，策略包位于 `Output/<配置>/ACR/ScholarAI/`（`ScholarAI.dll`）。

## 模块分工

| 职责 | 实现 |
|---|---|
| 包入口与时间轴 | `ScholarPackageEntry` 实现 `ICombatRoutinePackageHost`，将宿主 `ICombatTimeline` 注入 `ScholarPolicy` 并在 `OnEnter` / `OnUpdate` 零分配刷新 `AcrTimelineView` 与 `MotionStateTracker`，注册 8 条带 `CommandSpec` 的标准减伤/职能命令 |
| 规则调度 | `ScholarPolicy` 维护 `HealerPartySnapshot` 并构建单帧栈上下文 `ScholarContext`，通过 `PriorityChain` 调度 `ScholarGcdRules` 与 `ScholarOgcdRules` |
| 职业事实与模拟 | 宿主 `AEAssist4.Jobs.Scholar`（`ScholarActionTable`、`ScholarGaugeModel`、`ScholarSimulationHooks`、`ScholarJobWorld`）提供 1–100 级动作规格、自定义量谱槽位（`aetherflow` 0..3 / `fairyGauge` 0..100 / `seraphTimerMs` 0..22000）、连环计全队 +10% 暴击（`RateModifiers`）、以太超流 +3 层 & +20% MP、能量吸收 -1 层 & +10 异想以太、蛊毒法与埋伏之毒 DoT |
| 输出与时机 | `ScholarDamage` 以 `PriorityChain` + `readonly ref struct` 零分配求值：连环计 120s 团辅对齐 + 埋伏之毒、高难满蓝起手先转化后以太超流（解除 2T/3T 禁用限制，低蓝仍先以太超流）、奇数分钟错峰转化、爆发药连环计前 9s 即可借瞬发蛊毒法/裂阵法无损织入（连环计内未喝药仍保留毁坏兜底）、蛊毒法主/副目标 `2400ms + GcdLeadMs` 续跳与 2T 15s / 单体停手 12s 回本线、移动且蛊毒法 <=5s 时优先补 DoT 再退回毁坏、2+ 目标裂阵法、极炎法填充；`ResolverLane.Pull` 脱战预召朝日小仙女；接入 `DungeonTrashQuery` 在 4 人本残血收尾波次保留连环计、转化与低余量 DoT |
| 治疗与减伤 | `ScholarHealing` 消费 `HealerPartySnapshot` 按血线、妖精与以太超流窗口分层选招：接入 `HealerStatusQuery` 避免单/群盾顶刷贤者均衡盾（保留应急/秘策穿透），优先急救 `WalkingDead` 并暂缓 `LivingDead` 核心单奶；小仙女连线以目标身上的 `FeyUnionTargetStatus`（`1223`，异想的融光）为准，按帧内实体 `OwnerObjectId` 辨认来源为自己的小仙女（施放侧 `FeyUnionCasterStatus` `1222` 可能在小仙女一侧，不要求学者自身持有），只在归属自己的连线目标恢复至 `≥ 95%` 血量（或阵亡）时自动释放融光解除 `DissolveUnion`（`7869`），并在自己的小仙女仍有连线状态时禁止重新起链；解除受 `heal` 开关、1.5s 防抖、`WalkingDead` 与 5s 内死刑保护约束，且不抢占已就绪的 GCD（空闲窗口通过 `AllowIdleOgcd` 释放）；`HasSacredSoil` 合并检查 `SacredSoilStatus`（299）/ `SacredSoilAuraStatus`（298）/ `SacredSoilCasterStatus`（1944），防止重复下阵或顶刷 HoT；4 人本小怪自动放置野战治疗阵受 `MotionStateTracker.IsSettled(frame, 1_000)` 停稳门控；`Mitigation` 响应团伤与连续分摊（多段分摊分支及总互斥检查均校验 `SeraphicIlluminationStatus`，避免在炽天使幻光或异想幻光覆盖下重复开启 `FeyIllumination`）并在残血小怪波次保留炽天召唤/炽天附体 |
| 驱散与召唤 | 自动康复已收归宿主「共通技能 → 自动康复」统一管理（默认开启，H1 从上到下、H2 从下到上）；`ScholarPolicy` 在非转化且非炽天使期间检测到妖精缺席时自动施放朝日召唤 |
| 玩家控制与调试 | `ScholarSettings` 通过 `AcrStandardUiBuilder` 声明 `heal`、`quick-energy-drain`、`aetherflow-reserve` 下拉、减伤热键与 `preset.high_end`（`heal=false`、`aetherflow-reserve=off`）/ `preset.dungeon`（`heal=true`、`aetherflow-reserve=auto`）双预设。应用任一预设时均关闭快速清豆。设置通过 `SettingQuery.ReadBoolOrDefault` / `ReadOptionOrDefault` 安全读取；`ScholarDebugPanel`（`sch.debug`）展示量谱条、连环计/埋伏之毒/炽天附体/MP、当前治疗储备与触发原因、储备拦下倾泻次数、本场能量吸收/以太治疗决策次数及决策轨迹 |

- **标准控制面命令（均附 `CommandSpec`）**：`mit.ally.excogitation`、`mit.ally.protraction`、`mit.party.expedient`、`mit.party.fey_illumination`、`mit.party.sacred_soil`、`mit.party.seraph`、`mit.party.seraphism`、`util.anti_kb`。
- **决策优先级（`ScholarPolicy` / `ScholarGcdRules` / `ScholarOgcdRules`）**：紧急空闲 oGCD（`AllowIdleOgcd`）→ 紧急治疗 GCD → 自动朝日召唤 → 常规治疗 GCD → 输出 GCD（`dot-primary` → `dot-secondary` → `art-of-war` → `ruin2-potion-weave` → `filler` → `ruin2-movement` → `dot-movement`）→ 空闲 oGCD；自动康复由宿主「共通技能 → 自动康复」统一调度；oGCD lane 优先治疗能力技，空余插槽交以太超流（高难满蓝起手先转化再续以太超流） / `potion`（经 `BurstPotionGuard` 对齐连环计 2 分钟爆发窗）/ 连环计 / 埋伏之毒 / 能量吸收 / 转化。
- **时间轴字段**：`jobGauge` 公开 `aetherflow`（0..3）、`fairyGauge`（0..100）、`seraphTimerMs`（0..22000）。

## 以太超流与能量吸收

日常预设（`preset.dungeon`）开启自动治疗，选择自动储备并关闭快速清豆。高难预设（`preset.high_end`）关闭自动治疗、储备和快速清豆。单独切换宿主的副本模式会保留玩家已选的设置。

- **自动（治疗优先）** 为默认模式。`ScholarAetherflowReserve` 平时保留全部豆子，连环计、团辅、停手和终战均不单独触发清豆。队伍安全时，以太超流剩余冷却进入 `max(5 秒, 可用层数 × 当前 GCD + 1 秒)` 才逐颗施放能量吸收。可用层数扣除已提交、尚未回写的消耗。以 2.5 秒 GCD 为例，3、2、1 颗对应 8.5、6、5 秒。起手转化后以太超流已就绪时仍按起手顺序先等连环计。
- **快速清豆** 是默认关闭的 QT。开启时临时覆盖储备下拉选项，在可用的能力技窗口持续施放能量吸收，补充新豆后也会继续。手动关闭后恢复原选项。
- **治疗保护** 同时适用于自动和快速清豆。自身或治疗范围内的队友处于复活保护（418）、暗骑需要急救、有人血量不高于 55%、坦克血量不高于 65%，或妖精治疗范围内至少 3 人血量不高于 82% 时，暂停能量吸收。治疗技能冷却期间也保留豆子。对 10 秒内的高危团伤和 5 秒内的死刑，以太超流需至少提前 1.5 秒转好才允许清豆。治疗优先于输出，有压力时允许直接续层。
- **保留 1 颗** 与 **关闭** 是独立的输出偏好。前者在刷新、停手和终战窗口以外保留 1 颗，后者按输出节奏使用全部层数。自动治疗开关独立生效。

## 无头基准快照（Release x64 `eval-acr`，seeds=1,2,3）

下表采用默认自动储备，能量吸收按每分钟次数统计。

| 场景 | Mode | rPPS | Contrib | Supp% | GcdCpm | 能量吸收/分钟 | Failed |
|---|---|---:|---:|---:|---:|---:|---:|
| `free-390` | reactive | 204.34 | 91876 | 27.1% | 24.0 | 3.23 | 0 |
| `lindwurm` | timeline | 204.79 | 89505 | 26.9% | 23.9 | 3.33 | 0 |
| `m1s` | timeline | 202.87 | 120281 | 25.7% | 24.0 | 3.14 | 0 |
| `m2s` | timeline | 204.37 | 126225 | 18.3% | 21.6 | 2.75 | 0 |
| `m3s` | timeline | 201.59 | 145401 | 22.7% | 24.0 | 2.87 | 0 |
| `aoe-3target` | reactive | 341.12 | 45619 | 23.3% | 24.0 | 3.00 | 0 |
| **默认场景均值** | — | 226.51 | 103151.1 | 23.99% | — | 3.05 | 0 |
| **压力场景均值（4 场景）** | — | 200.03 | 63738.5 | 22.93% | — | 3.06 | 0 |

- `audit-acr --scenario free-390 --horizon-sec 150 --potion true --grid` 的 rPPS 为 `208.98`，20/20 场景通过，最低 GCD 覆盖率为 `99.1%`，失败动作数为 `0`。

## 验证

```powershell
dotnet build acr/src/AEAssist.ACR.ScholarAI/AEAssist.ACR.ScholarAI.csproj -c Debug -p:Platform=x64
dotnet acr/test/AEAssist4.CombatRoutine.AcrTests/bin/x64/Debug/AEAssist4.CombatRoutine.AcrTests.dll -automated -noColor -class AEAssist4.CombatRoutine.Tests.ScholarCombatRunTests -class AEAssist4.CombatRoutine.Tests.ScholarStrategyBenchmarkTests
```
