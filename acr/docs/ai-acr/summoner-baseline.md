# 召唤师 PvE ACR（国服 7.58）

`SummonerAI` 的循环键为 `AEAssist.ACR.SummonerAI::ai.smn`，按有效等级覆盖 1–100 级，策略包位于 `Output/<配置>/ACR/SummonerAI/`（`SummonerAI.dll`）。设置中的「倒计时预读毁荡」（`countdown-pull`）默认启用。

- 脱战或长倒计时期间优先补召宝石兽（受 `auto-carbuncle` 控制），无需选中敌人。无倒计时且双方均未进战时，默认只补召；开启宿主「主动攻击」后，可用「毁灭 / 毁坏 / 毁荡」主动开怪。目标已进战时可直接跟进，倒计时仍按实际咏唱时间预读对齐零秒，两者均不受该开关影响。
- 满级核心循环遵循国服 7.58 四段 60 秒亚灵神周期：**烈日龙神召唤 → 龙神召唤 → 烈日龙神召唤 → 不死鸟召唤**，并在显现期内固定打出 6 个脉冲/核爆 GCD，同步穿插「灼热之光」（120 秒全队 +5% 增伤）、「灼热之闪」（Lv96+）、「烈日龙神迸发 / 龙神迸发 / 不死鸟迸发」、「烈日核爆 / 死星核爆 / 苏生之炎」与「日光普照」（Lv100）。
- 三蛮神常规按 **泰坦 → 迦楼罗 → 伊弗利特** 顺序调度：泰坦阶段全瞬发穿插「山崩」；迦楼罗阶段默认配合「即刻咏唱」使「螺旋气流」瞬发后接 4 发 1.5 秒「绿宝石之仪」；伊弗利特阶段衔接「深红旋风」与「深红强袭」（显式校验 3 米近战射程），再完成「红宝石之仪」。「毁绝」用于移动垫步、团辅填充及能量吸收前防溢出。
- 启用宿主目标选择器（`SummonerTargeting`）后，AoE 阶段按预期总威力挑选最优目标集群（常规溅射按 5 米圆、亚灵神暗影核爆/炼狱之炎/灵极核爆按 8 米圆计算），并保留当前硬目标。关闭群攻（`AoeDisabled`）时停用带范围溅射的技能，保留单体亚灵神脉冲、坏死爆发/溃烂爆发与毁荡循环。
- 开启宿主「自动减伤」后，`SummonerMitigation` 通过 `CasterMitigationQuery.TrySelectAddle` 对 25 米内可达的团伤读条来源优先施放「昏乱」（`Addle`，Lv98+ 为 15 秒），已有昏乱覆盖时主动避让；超出昏乱射程或冷却/点名时回退至宝石兽「守护之光」（`RadiantAegis`，需宝石兽在场且未处于亚灵神显现期）。`SummonerCommands` 注册标准化命令 `mit.party.addle`、`mit.self.radiant_aegis` 与 `util.anti_kb`（均附 `CommandSpec` 与热键 `Ctrl+Alt+1..3`）。
- **设置项、突进安全门控与双预设（`SummonerSettings`）**：
  - 「AI 控制」浮岛包含「自动即刻」（`auto-swiftcast`，默认开）和「自动深红旋风突进」（`auto-crimson-cyclone`，默认开）。「循环设置」的「即刻咏唱」分组包含风神即刻、火神即刻和智能即刻（均依赖自动即刻开启）；「深红旋风限制」分组包含「深红旋风仅近战距离释放」（`crimson-cyclone-melee-only`，默认关）与「移动时暂停深红旋风突进」（`hold-crimson-cyclone-moving`，默认开），后者在火神余量充足时暂缓突进，临期仍会抢救。爆发药与副本道中保留爆发由宿主管理。
  - `SummonerGcdRules.CanUseCrimsonCyclone` 同步校验 `WorldHints.IsDashSafe != false` 与 `WorldHints.ImminentSpecialMode != WorldSpecialMode.NoMovement`，在禁位移或突进危险机制期间阻断「深红旋风」；
  - 未打完的蛮神奥义与属性以太不延后亚灵神召唤。前瞻按复唱时间判断深红强袭、深红旋风、螺旋气流、毁绝与三蛮神召唤时，还要检查各自的前置状态或量谱就绪位，避免误用或漏用即刻咏唱。
  - 灼热之光前留豆对齐二段窗并防止「能量吸收」溢出，全链路可达性与设置读取分别走 `TargetQuery.CanReach` 与 `SettingQuery.ReadBoolOrDefault`；
  - 提供高难（`preset.high_end`）与四人本（`preset.dungeon`，显式关闭 `potion`）双预设。
- 内置 `SummonerJobDefinition` 提供 `attunement`、`attunementType`、`aetherflow`、`summonRemainingMs` 与 `readyMask` 五项量谱与时间轴字段。

机制、等级、咏唱/复唱与威力均以国服 7.58 Lumina EXD 为准。

## 即刻咏唱

「AI 控制」浮岛提供「自动即刻」总开关，方便战斗中一键留即刻救人；「循环设置 → 即刻咏唱」保留以下三个细项开关（均依赖总开关开启）。三条规则独立生效，共用即刻咏唱的冷却时间。切换高难或四人本预设会保留玩家的选择。

| 开关 | 位置 / 默认 | 触发条件 |
| --- | --- | --- |
| 自动即刻（`auto-swiftcast`） | 浮岛 / 开 | 总开关。关闭后输出循环不再消耗即刻咏唱。 |
| 风神即刻（`garuda-swiftcast`） | 设置 / 开 | 站定且下一招为需要读条的螺旋气流，剩余输出时间足够。 |
| 火神即刻（`ifrit-swiftcast`） | 设置 / 关 | 站定且下一招为需要读条的红宝石系单体或范围魔法，含等级同步后的低阶版本；跳过濒死小怪与极残血首领。深红旋风和深红强袭不会触发。 |
| 智能即刻（`smart-swiftcast`） | 设置 / 开 | 移动时没有可用的无损瞬发技能，或站定时需要赶在停手、战斗结束或增益消失前完成读条。 |

只关闭火神即刻时，智能即刻仍可能在停手前用于红宝石之仪。只想给螺旋气流用时，单开风神即刻。需要为自动或手动复活保留即刻咏唱时，关闭浮岛的「自动即刻」即可。关闭开关不会取消已生效的即刻咏唱。

## 策略机制与时间轴感知

- **纯优先级规则链与调试面板**：`SummonerPackageEntry` 注册 `ResolverLane.Pull`、`ResolverLane.Always`、`ResolverLane.Gcd` 与 `ResolverLane.Ogcd`；`SummonerPolicy` 通过只读栈上下文 `SummonerContext` 驱动 `SummonerGcdRules`（`PrecombatRules` + `Rules`）与 `SummonerOgcdRules`（`Rules`）经 `PriorityChain` 零堆分配求值。独立调试面板 `SummonerDebugPanel`（`smn.debug`）基于 `AcrDebugMonitor<SummonerDebugMetrics>` 展示以太超流、属性以太、亚灵神冷却/剩余时间、灼热之光、三蛮神就绪状态、宝石兽状态及最近 24 条决策轨迹。
- **时间轴前瞻与团辅感知**：通过 `ICombatRoutinePackageHost` 接入 `ICombatTimeline` 与 `AcrTimelineView` 零分配刷新。遵守副本 `BurstWindows`（`DemiSummon` 基于 `EffectiveNowMs = NowMs + GcdRemainingMs` 对齐 GCD 预输入窗，防止临近开窗前多打一发 `RuinIII` 产生 +2.5s 飘移；临近允许爆发窗时顺延「灼热之光」与亚灵神）；高难/有团辅队友时先开亚灵神、起手对齐 5s 团队支援窗后再在首插位施放「灼热之光」（确保后续「烈日龙神迸发 / 烈日核爆 / 灼热之闪 / 能量吸收」吃满团辅与 5% 增伤）；临近停手（`NextDowntimeInMs <= 10s`）不开启「灼热之光」，`NextDowntimeInMs <= 8.5s` 不浪费亚灵神；适配国服 7.58 真实 60 秒「毁绝预备」（`FurtherRuinDurationMs = 60_000`），`UrgentRuinIV` 结合 `SummonerPolicy.NoTargetBeforeProcExpires`（同时覆盖全局 `Segments` 与多目标 `Targets[].Targetable` 区间，如 M2S 53s 双 Boss 离场窗）在无法再出手前提前倾泻即将过期的「毁绝预备」，保证 `ExpiredProcs == 0`。同步接入 `RaidBuffQuery.ActiveRemainingMs(..., excludePlayerSource: true)` 与 `PartyBurstWindow`，在非小怪道中场景下将 1 分钟「能量吸收」产出的以太超流保留至 2 分钟「灼热之光」/团辅窗集中打出 4 发「坏死爆发」，并按「能量吸收」冷却近上限（`<= 2.5s`）防溢出。
- **双召唤灼热之光错峰**：检查小队其他召唤师施加在自身或队友身上的「灼热之光（2703）」剩余时间，避免互相覆盖 20 秒 +5% 团辅。
- **精确 AoE 阈值**：3+ 目标启用「灵极核爆 / 星极核爆 / 炼狱之炎」、「能量抽取」、「痛苦核爆（Lv92+，Lv40–91 为 2+）」及蛮神灾祸/灾变；基础填充「三重灾祸（120p）」在 4+ 目标下优于「毁荡（400p）」。

## 无头基准快照（`eval-acr --job smn --seeds 1,2,3`，Release x64）

- **Phase 3 栈上微前瞻与 14 维 Route B（`SummonerMicroRollout` / `SummonerMiniState` 52 B ≤ 64 B + `SummonerTuning`）**：
  - 修复 `SummonerMicroRollout.TryPickEndgameAction` 在 `Attunement > 0` 时提前返回导致的死代码缺陷，打通终战最后 1–2 GCD 允许 800p 蛮神覆写 280p 绿宝石之仪的分支，并补充风神 12s 内螺旋气流折算与 `BuffRemainingMs`（含 `Medicated`）搜索加权；
  - 团辅/爆发药/双目标且站定突进近战安全时在 `SummonerContext.PreferIfritFirst` 中启用火神优先调度（其余常规与走位高压保持泰坦优先）；
  - 站定窗口末尾与团辅/药水尾段启用 `Swiftcast` 抢救/锁快照（含火神残窗 `windowRem <= RubyCastMs + 150` 瞬发 620p 红宝石之仪抢救），并将 `BuffDriftWaitMaxMs` 接入 `SearingLightRule`、`Medicated` 残窗接入 `AetherflowSpend` / `RuinIVRule` / `ShouldPrioritizeRuinIVInBuff`（`<= 3.0s`）。
  - `eval-acr --suite default --seeds 1,2,3`：**`401.10 rPPS`**（较基线 `400.02` **`+1.08` / `+0.27%`**，`contrib=179255.0` [`+549.0` / `+0.31%`]，`supp=32.98%`，`failed=0`）；
  - `eval-acr --suite stress --seeds 1,2,3`：**`368.62 rPPS`**（较基线 `368.49` **`+0.13` / `+0.04%`**，`contrib=113602.6` [`+33.4`]，`failed=0`）；
  - `audit-acr --scenario free-390 --horizon-sec 150 --beam-width 96 --potion true --grid`：**`406.45 rPPS`**（Oracle `397.53`，`gap=-2.44%`），**`20/20 PASS`**（`minUptime=100.0%`，`failed=0`）；`AcrTests` `45+4 PASS`、`verify-acr` 0 警告。

| Scenario | Mode | rPPS | Contrib | Support Window Share | GcdCpm | Failed |
|---|---|---:|---:|---:|---:|---:|
| free-390 | reactive | `374.65` | `162549` | `37.2%` | `24.8` | `0` |
| lindwurm | timeline | `382.12` | `160912` | `37.2%` | `24.7` | `0` |
| m1s | timeline | `371.81` | `212938` | `35.5%` | `25.0` | `0` |
| m2s | timeline | `344.86` | `207985` | `22.2%` | `22.6` | `0` |
| m3s | timeline | `369.30` | `256943` | `33.2%` | `24.8` | `0` |
| aoe-3target | reactive | `563.87` | `74203` | `32.7%` | `25.0` | `0` |

## 验证

```powershell
dotnet build acr/src/AEAssist.ACR.SummonerAI/AEAssist.ACR.SummonerAI.csproj -c Release -p:Platform=x64
dotnet acr/test/AEAssist4.CombatRoutine.AcrTests/bin/x64/Release/AEAssist4.CombatRoutine.AcrTests.dll -automated -noColor -class AEAssist4.CombatRoutine.Tests.SummonerCombatRunTests -class AEAssist4.CombatRoutine.Tests.SummonerStrategyBenchmarkTests
```
