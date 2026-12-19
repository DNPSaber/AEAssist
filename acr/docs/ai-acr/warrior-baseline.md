# 战士 PvE 循环

适用 1–100 级 PvE，按有效等级和游戏就绪状态选招。循环键 `AEAssist.ACR.WarriorAI::ai.war`，策略包位于 `Output/<配置>/ACR/WarriorAI/`（`WarriorAI.dll`）。兽魂在时间轴 `jobGauge` 中使用 `beast` 字段。

## 输出与爆发逻辑

- **单体与 AoE**：单体暴风斩积兽魂，按 GCD 时长在战场风暴临期（约 5 GCD 内）切暴风碎（解放就绪且余量足则由解放续 10s；终战前免续）。5 码内达 3 目标（小怪达 2 目标）切超压斧 / 秘银暴风；首领战同时覆盖首领与 2+ 目标时优先范围兽魂技，其余按命中数比较威力（群山隆起同此）。
- **兽魂与战嚎**：按下一段连击收益防兽魂溢出；解放前（含 `Beast == 50` 且下一段连击即将把兽魂推至 `> 50` 时）或战嚎满层且兽魂 > 50 时先泄兽魂，保证解放零漂移；开场可交满充能战嚎。
- **团辅与时间轴对齐（`PartyBurstWindow` + `AcrTimelineView`）**：
  - 优先读取 `RaidBuffQuery.ActiveRemainingMs`，其次对齐 `ICombatTimeline` 爆发窗（开窗前 5s 短暂停留），无时间轴时在自身双数分钟解放窗口（`9s–25s`）倾泻。
  - 原初混沌留进战场风暴与团辅：非解放期面临普通连击兽魂溢出且可安全携带进即将开启的团辅时，先用裂石/地毁人泄 50 兽魂以保留原初混沌进团辅；团辅收尾 `<= 2 * GcdMs` 且解放已收尾、战嚎未临期溢出时，优先兑现更高威力的蛮荒崩裂 / 原初尽毁再打狂魂。
  - 猛攻平时提前 2 GCD（`NearChargeCap(..., 2 * gcdMs)`）泄 1 层防溢出，团辅期全数倾泻；战嚎在团辅期与防溢出时释放。
  - 终战前（`<= 3 * gcdMs`）倾泻猛攻、战嚎、混沌与兽魂并跳过暴风碎续期；停手前（`<= 2 * gcdMs`，无时间轴时回落 `WorldHints.NextDowntimeInMs`）按实际 GCD 前瞻扣除 `GcdLeadMs` 抢救临期预备（崩裂/尽毁/怒震/混沌）与将溢出的猛攻。
  - 猛攻与蛮荒崩裂仅近战自动使用，远程以飞斧过渡。

## 架构、防御与设置

- **规则链与调试面板**：`WarriorPackageEntry` 维护 `MotionStateTracker` 与 `AcrDebugMonitor<WarriorDebugMetrics>`；`WarriorPolicy` 构建 `WarriorGcdContext` / `WarriorOgcdContext` 并经 `PriorityChain` 调度 `WarriorGcdRules` / `WarriorOgcdRules`，配备独立调试面板 `WarriorDebugPanel`（`war.debug`）。
- **拉怪与小怪减伤（`TankDungeonEnmity` + `TankMitigationPlanner`）**：`auto-pull` 由 `TankDungeonEnmity` 驱动，在迷宫非 Boss/训练假人/禁打阶段用超压斧/秘银暴风拉近怪、飞斧拉远怪、挑衅补漏怪（倒计时暂停）。开启「自动减伤」后，4 人本非 Boss 战停稳（连续静止 `>= 1000ms`）且 5 码内 ≥ 4 只血量 ≥ 40% 小怪时，按「复仇/戮罪 → 铁壁 → 亲疏自行 → 战栗 → 雪仇」互斥轮转（含无敌与 1500ms 延迟锁）；附近小怪不足时半血仍保留铁壁；进 Boss 战退回 Boss 逻辑。
- **打断、残血留爆发与防误突进**：默认开启 `auto-interrupt`（`InterruptQuery`）在 oGCD 窗口自动「插言」并暴露 `util.interrupt`；默认开启 `dungeon-save-burst`（`DungeonTrashQuery.IsDyingPack()`）在 4 人本残血收尾保留「原初的解放 / 狂暴」及非临期溢出「战嚎」「猛攻」（Boss、训练假人与高难正常放行）；私有开关 `hold-onslaught-moving`（默认开启）在移动时暂缓自动「猛攻」与非临期「蛮荒崩裂」，并接入宿主 `frame.WorldHints` 位移安全门控（`IsDashSafe != false` 且 `ImminentSpecialMode != WorldSpecialMode.NoMovement`）。
- **自动减伤与守护**：**自动盾姿（守护）由宿主统一管理**。开启「自动减伤」后，`WarriorDefense` 接入 `TankMitigationQuery` / `TankMitigationPlanner`：常规自保覆盖死斗/泰然/血气·直觉/战栗/铁壁/复仇·戮罪，且对「亲疏自行」（`ArmsLengthStatus` 及 1500ms 内施放）保持互斥；普通本死刑默认在 `<= 2.4s` 窗单交血气/直觉（短减不可用时兜底长减），高难本、高危/多段死刑或血量 ≤ 75% 才提前开长减（`IsPreparation`，含 1500ms 落地防抖）并在 `<= 2.4s` 补血气/直觉，危急兜底死斗；常规兜底在 Boss 死刑读条期暂留血气与长减（HP ≤ 40% 仍救急）。AoE 优先雪仇再叠摆脱，存在生效自身减伤或 Boss 定向死刑即将来袭时跳过摆脱防误解除。≥ 76 级在队友死刑点名或自身安全后对 ≤ 50% 队友自动「原初的勇猛」。
- **强制 1 血保护（`auto-invuln` + `TankHpToOneTracker`）**：自身 HP 恰为 1 或已知强制 1 血技能（佐迪亚克「悲痛」等）命中后，暂缓 `Personal` 的自动无敌（死斗），其余个人自保仍可使用，血量回到 12% 以上解除；`auto-invuln` 默认开启，所有预设不强制关闭；死刑无减伤兜底仍可自动交无敌。
- **标准命令（附 `CommandSpec`）**：`ShirkOtherTank`、`mit.party.reprisal`、`mit.party.shake_it_off`、`mit.self.rampart`、`mit.self.vengeance`、`mit.self.bloodwhetting`、`mit.self.thrill`、`mit.self.holmgang`、`mit.ally.nascent_flash`、`util.anti_kb`、`util.interrupt`。
- **面板控件与预设（`WarriorSettings`）**：公开开关 `auto-pull`（关）、`countdown-pull`（关，倒计时 ≤ 500ms 对 Boss/训练假人飞斧）、`potion`（关，经 `BurstPotionGuard` 统一门控 `>= 800ms` 织入窗、`Medicated` 49 与 2s 防重交及 `> 15s` 终战/停手保护）、`auto-interrupt`（开）、`dungeon-save-burst`（开）；私有开关 `hold-onslaught-moving`（开）；双预设 `preset.high_end`（`auto-pull=false, dungeon-save-burst=false, auto-interrupt=true, hold-onslaught-moving=true`）与 `preset.dungeon`（`auto-pull=true, dungeon-save-burst=true, auto-interrupt=true, potion=false`）；热键 `shirk-other-tank`（默认 `Ctrl+Alt+T`）。

## 多轴基准快照（`eval-acr --job war --seeds 1,2,3`）

| 指标 | 当前基线 |
|---|---:|
| Mean rPPS | `372.74` |
| Mean Contribution | `165629.3` |
| Support Window Share | `27.24%` |
| `IcInSuppPct` | `60.83%` |
| `OnslaughtInSuppPct` | `65.37%` |
| `RendWrathInSuppPct` | `49.44%` |
| `SurgeUptimePct` | `99.61%` |
| Failed Actions | `0` |

- **Phase 4 栈上微前瞻与 Route A 接缝（`WarriorMiniState` 60 B + `WarriorMicroRollout` + `WarriorResidualOverride` 34/34 特征）**：新增战姿/远距命中边界区分以改善双目标近战范围覆写与猛攻防溢出，优先在团辅内对齐蛮荒崩裂与尽毁并打断战嚎满层死锁，新增 `<= 6*GcdMs` 终战倾泻与飞斧拉远兜底（完整保留坦克减伤/死斗/仇恨防线，`0.00 B/frame`）。`eval-acr` 6 场景均值 **`372.74 -> 373.23 rPPS`**（`OnslaughtOvercapMs` `53,883.33ms -> 24,383.33ms`）、`--suite stress` **`369.07 -> 369.46 rPPS`**（`RendWrathInSuppPct` `46.43% -> 51.78%`）、`audit-acr --grid --grid-suite all` **`23/23 PASS`**。

## 验证

```powershell
dotnet build AEAssist4.sln -c Release -p:Platform=x64
dotnet build acr/AEAssist.ACR.sln -c Release -p:Platform=x64
dotnet acr/test/AEAssist4.CombatRoutine.AcrTests/bin/x64/Release/AEAssist4.CombatRoutine.AcrTests.dll -automated -noColor -class AEAssist4.CombatRoutine.Tests.WarriorCombatRunTests -class AEAssist4.CombatRoutine.Tests.WarriorStrategyBenchmarkTests
dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll eval-acr --job war --acr-dir Output/Release/ACR --schedules-dir test/AEAssist4.Simulation/Schedules --seeds 1,2,3
```

动作、威力与状态核对国服客户端与官方 [战士职业指南](https://na.finalfantasyxiv.com/jobguide/warrior/)；循环优先级参考 The Balance 战士攻略。
