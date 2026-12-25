# 战士 PvE 循环

适用 1–100 级 PvE，按有效等级和游戏就绪状态选招。循环键 `AEAssist.ACR.WarriorAI::ai.war`，策略包位于 `Output/<配置>/ACR/WarriorAI/`（`WarriorAI.dll`）。兽魂在时间轴 `jobGauge` 中使用 `beast` 字段。

## 输出与爆发逻辑

- **单体与 AoE**：单体暴风斩积兽魂，按 GCD 时长在战场风暴临期（约 5 GCD 内）切暴风碎（解放就绪且余量足则由解放续 10s；终战前免续）。5 码内达 3 目标（小怪达 2 目标）切超压斧 / 秘银暴风；首领战同时覆盖首领与 2+ 目标时优先范围兽魂技，其余按命中数比较威力（群山隆起同此）。
- **兽魂与战嚎**：按下一段连击收益防兽魂溢出；解放前（含 `Beast == 50` 且下一段连击即将把兽魂推至 `> 50` 时）或战嚎满层且兽魂 > 50 时先泄兽魂，保证解放零漂移；开场可交满充能战嚎。
- **团辅与时间轴对齐（`PartyBurstWindow` + `AcrTimelineView`）**：
  - 优先读取 `RaidBuffQuery.ActiveRemainingMs`，其次对齐 `ICombatTimeline` 爆发窗（开窗前 5s 短暂停留），无时间轴时在自身双数分钟解放窗口（`9s–25s`）倾泻。
  - 原初混沌留进战场风暴与团辅：非解放期面临普通连击兽魂溢出且可安全携带进即将开启的团辅时，先用裂石/地毁人泄 50 兽魂以保留原初混沌进团辅；团辅收尾 `<= 2 * GcdMs` 且解放已收尾、战嚎未临期溢出时，优先兑现更高威力的蛮荒崩裂 / 原初尽毁再打狂魂。
  - 猛攻平时提前 2 GCD（`NearChargeCap(..., 2 * gcdMs)`）泄 1 层防溢出，团辅期默认全数倾泻。战嚎在团辅期与防溢出时释放。
  - 终战前（`<= 3 * gcdMs`）倾泻猛攻、战嚎、混沌与兽魂并跳过暴风碎续期；停手前（`<= 2 * gcdMs`，无时间轴时回落 `WorldHints.NextDowntimeInMs`）按实际 GCD 前瞻扣除 `GcdLeadMs` 抢救临期预备（崩裂/尽毁/怒震/混沌）与将溢出的猛攻。
  - 猛攻与蛮荒崩裂仅近战自动使用，远程以飞斧过渡。
  - `reserve-dash`（保留一层突进，默认关闭）。开启后，自动猛攻在爆发和终战时仍会保留最后一层充能，自动返场和常规避险也遵守此限制。手动施放、时间轴明确指定的动作和强制救命位移仍可消耗最后一层。

## 架构、防御与设置

- **规则链与调试面板**：`WarriorPackageEntry` 维护 `MotionStateTracker` 与 `AcrDebugMonitor<WarriorDebugMetrics>`；`WarriorPolicy` 构建 `WarriorGcdContext` / `WarriorOgcdContext` 并经 `PriorityChain` 调度 `WarriorGcdRules` / `WarriorOgcdRules`，配备独立调试面板 `WarriorDebugPanel`（`war.debug`）。
- **拉怪与小怪减伤（`TankDungeonEnmity` + `TankMitigationPlanner`）**：`auto-pull` 由 `TankDungeonEnmity` 驱动，在迷宫非 Boss/训练假人/禁打阶段用超压斧/秘银暴风拉近怪、飞斧拉远怪、挑衅补漏怪（倒计时暂停）。开启「自动减伤」后，4 人本非 Boss 战停稳（连续静止 `>= 1000ms`）且 5 码内 ≥ 4 只血量 ≥ 40% 小怪时，按「复仇/戮罪 → 铁壁 → 亲疏自行 → 战栗 → 雪仇」互斥轮转（含无敌与 1500ms 延迟锁）；附近小怪不足时半血仍保留铁壁；进 Boss 战退回 Boss 逻辑。
- **打断、残血留爆发与防误突进**：默认开启 `auto-interrupt`（`InterruptQuery`）在 oGCD 窗口自动「插言」并暴露 `util.interrupt`；默认开启 `dungeon-save-burst`（`DungeonTrashQuery.IsDyingPack()`）在 4 人本残血收尾保留「原初的解放 / 狂暴」及非临期溢出「战嚎」「猛攻」（Boss、训练假人与高难正常放行）；私有开关 `hold-onslaught-moving`（默认开启）在移动时暂缓自动「猛攻」与非临期「蛮荒崩裂」，并接入宿主 `frame.WorldHints` 位移安全门控（`IsDashSafe != false` 且 `ImminentSpecialMode != WorldSpecialMode.NoMovement`）。
- **自动减伤与守护**：**自动盾姿（守护）由宿主统一管理**。开启「自动减伤」后，`WarriorDefense` 接入 `TankMitigationQuery` / `TankMitigationPlanner`：常规自保覆盖死斗/泰然/血气·直觉/战栗/铁壁/复仇·戮罪，且对「亲疏自行」（`ArmsLengthStatus` 及 1500ms 内施放）保持互斥；普通本死刑默认在 `<= 2.4s` 窗单交血气/直觉（短减不可用时兜底长减），高难本、高危/多段死刑或血量 ≤ 75% 才提前开长减（`IsPreparation`，含 1500ms 落地防抖）并在 `<= 2.4s` 补血气/直觉，危急兜底死斗；常规兜底在 Boss 死刑读条期暂留血气与长减（HP ≤ 40% 仍救急）。AoE 优先雪仇再叠摆脱，存在生效自身减伤或 Boss 定向死刑即将来袭时跳过摆脱防误解除。≥ 76 级在队友死刑点名或自身安全后对 ≤ 50% 队友自动「原初的勇猛」。
- **强制 1 血保护（`auto-invuln` + `TankHpToOneTracker`）**：自身 HP 恰为 1 或已知强制 1 血技能（佐迪亚克「悲痛」等）命中后，暂缓 `Personal` 的自动无敌（死斗），其余个人自保仍可使用，血量回到 12% 以上解除；`auto-invuln` 默认开启，所有预设不强制关闭；死刑无减伤兜底仍可自动交无敌。
- **标准命令（附 `CommandSpec`）**：`ShirkOtherTank`、`mit.party.reprisal`、`mit.party.shake_it_off`、`mit.self.rampart`、`mit.self.vengeance`、`mit.self.bloodwhetting`、`mit.self.thrill`、`mit.self.holmgang`、`mit.ally.nascent_flash`、`util.anti_kb`、`util.interrupt`。
- **面板控件与预设（`WarriorSettings`）**：公开开关 `auto-pull`（关）、`countdown-pull`（关，倒计时 ≤ 500ms 对 Boss/训练假人飞斧）、`potion`（关，经 `BurstPotionGuard` 统一门控 `>= 800ms` 织入窗、`Medicated` 49 与 2s 防重交及 `> 15s` 终战/停手保护）、`auto-interrupt`（开）、`dungeon-save-burst`（开）；私有开关 `hold-onslaught-moving`（开）；双预设 `preset.high_end`（`auto-pull=false, dungeon-save-burst=false, auto-interrupt=true, hold-onslaught-moving=true`）与 `preset.dungeon`（`auto-pull=true, dungeon-save-burst=true, auto-interrupt=true, potion=false`）；热键 `shirk-other-tank`（默认 `Ctrl+Alt+T`）。

## 多轴基准快照（Release x64，`eval-acr --job war --seeds 1,2,3` + `stress` + `audit-acr --grid`）

- **7.58 安全加固与爆发能力技调度迭代**：
  - **P0 位移安全硬门控**：将 `IsRendDashUnsafe`（`WorldHints.IsDashSafe == false || ImminentSpecialMode == NoMovement`）从移动偏好拆出并下沉至 `RendReady`，彻底堵住临期与终战倾泻分支绕过危险位移门控的隐患。
  - **停手防空开与能力技排序**：为 `OgcdInnerRelease` 补齐 `!DowntimeSoon` 保护；开启 `AllowNullBossInHighEndDuty: true`；支持在 `Maim` 后或解放前 1 GCD 预喝爆发药；将 30s `Upheaval / Orogeny`（420p）置于 `OgcdOnslaughtCap`（150p）之前并补齐猛攻 `800ms` 动画锁织入余量检查；停手前对临近溢出的战嚎（`<= 20s`）提前释放防充能停转（`InfuriateOvercapMs` 由 `9,183.33ms` 降至 `2,400.00ms`，降幅 `-73.9%`）。

| 指标 | 优化前基线 | 当前实测（Release x64） | 变化 |
|---|---:|---:|---:|
| `eval-acr` 默认 6 场景均值 `rPPS` | `388.19` | `388.49` | `+0.30` (`+0.08%`) |
| `eval-acr` 默认 6 场景均值 `Contrib` | `172534.6` | `172752.7` | `+218.1` (`+0.13%`) |
| `InfuriateOvercapMs` / `OnslaughtInSuppPct` | `9183.33ms` / `65.51%` | `2400.00ms` / `71.85%` | `-6783.33ms` / `+6.34pp` |
| `RendWrathInSuppPct` / `SurgeUptimePct` | `49.90%` / `99.52%` | `50.73%` / `99.67%` | `+0.83pp` / `+0.15pp` |
| `eval-acr --suite stress` 4 场景均值 `rPPS` | `384.26` | `384.26` | `0.00` (`0.00%`) |
| `audit-acr` (`free-390`, 150s, potion) `rPPS` / Gap | `434.29` (`-5.42%`) | `434.45` (`-5.47%`) | `+0.16` |
| `audit-acr --grid` 20 格五维证伪 | `20/20 PASS` | `20/20 PASS` | `0 failed` |
| `WarriorCombatRunTests` + `WarriorStrategyBenchmarkTests` | — | `128 + 4 PASS` | `0 failed` |

## 验证

```powershell
dotnet build AEAssist4.sln -c Release -p:Platform=x64
dotnet build acr/AEAssist.ACR.sln -c Release -p:Platform=x64
dotnet acr/test/AEAssist4.CombatRoutine.AcrTests/bin/x64/Release/AEAssist4.CombatRoutine.AcrTests.dll -automated -noColor -class AEAssist4.CombatRoutine.Tests.WarriorCombatRunTests -class AEAssist4.CombatRoutine.Tests.WarriorStrategyBenchmarkTests
dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll eval-acr --job war --acr-dir Output/Release/ACR --schedules-dir test/AEAssist4.Simulation/Schedules --seeds 1,2,3
```

动作、威力与状态核对国服客户端与官方 [战士职业指南](https://na.finalfantasyxiv.com/jobguide/warrior/)；循环优先级参考 The Balance 战士攻略。
