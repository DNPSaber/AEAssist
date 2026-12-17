# 黑魔法师 PvE ACR（7.58 国服口径）

`BlackMageAI` 的循环键为 `AEAssist.ACR.BlackMageAI::ai.blm`，按有效等级覆盖 1–100 级，策略包位于 `Output/<配置>/ACR/BlackMageAI/`（`BlackMageAI.dll`）。设置中的「倒计时预读爆炎」（`countdown-pull`）默认启用。

- 无倒计时且双方均未进战时，选中敌人不会主动开怪。目标已进战时由常规循环跟进。
- 倒计时开怪（`BlackMageOpener`）依据帧上实际咏唱时长在零秒前预读 `爆炎`（低等级回退 `火炎`/`冰结`），入战进入星极火 III 并生成 `云砧`。
- 满级单体遵循星极火 III / 灵极冰 III 永久状态循环：`炽炎` 积攒 6 层星极魂 → `耀星` → `悖论`（触发 `火苗`）→ 瞬发 `绝望` → `冰封` → `冰澈` → `悖论` → `火苗`/`爆炎`；通过 `魔泉`（84 级后 100 秒冷却）直接回满魔力并补齐 3 层灵极心、`悖论` 与 `云砧` 续打第二轮星极火爆发。
- `通晓` 随 30 秒天语计时与 `详述` 累积，满层前及时消耗 `异言`（2+ 目标改打 `秽浊`）并在队友高增伤团辅、终战与停手前满层（`endDumpWindowMs = Math.Max(overcapWindowMs, (long)gauge.PolyglotStacks * ctx.GcdMs + ctx.GcdMs)`，且不阻碍即将落地的 `耀星`）集中倾泻多枚 `通晓`；`黑魔纹`（2 层充能、15% 加速）与 `三连咏唱`（2 层充能）围绕开场、团辅窗、停手前止损及移动瞬发调度（高难/Boss 在充能可于下次爆发开窗 +`6.8s` 内回满且处于高蓝/灵极心充足的新火相时自动释放冗余层数，末轮爆发后 `NextBurstStartInMs == long.MaxValue` 显式守卫防加法溢出），`即刻咏唱` 补充移动、星极火双插与停手/终战短窗瞬发抢救（`NeedsWindowEndInstant` 在 `WindowRemainingMs > 200ms` 且无法读完 `耀星`/`炽炎` 时由 `即刻咏唱` 或 `三连咏唱` 瞬发收尾）。
- `云砧` 触发的 `高闪雷` / `高震雷` 遵守时间轴 `DotBlacklist` 与目标存活/停手剩余时间门禁（`HighThunder >= 21s`、2+ 目标 `>= 14s`、低等级 `>= 9s`），并在团辅尾窗（`<= 2 GCD`）为已就绪 `耀星` 让位 1 GCD，临近续期（`<= 2.8s`）或移动窗口（`<= 12s`）无损刷新。
- 群体循环在 2 目标顺劈启用 `核爆` + `耀星` + `秽浊` + `高震雷`；3+ 目标使用 `高冰冻` → `玄冰` → `高烈炎` → 双 `核爆` → `耀星`。启用宿主目标选择器（`BlackMageTargeting`）时，按 5 雅尔姆圆形预期总威力自动挑选最密集群落，并遵守排除标记。
- 开启宿主「自动减伤」后，`BlackMageMitigation` 通过 `CasterMitigationQuery.TrySelectAddle` 优先对可达施法源施放 `昏乱`（`Addle`，98 级后 15 秒），冷却或不可达时回退自身 `魔罩`（`Manaward`）。`BlackMageCommands` 注册标准化命令 `mit.party.addle`、`mit.self.manaward` 与 `util.anti_kb`（`沉稳咏唱`）及对应 `CommandSpec` 和热键（`Ctrl+Alt+1..3`）。
- 内置 `BlackMageJobDefinition` 提供 `polyglot`、`umbralIce`、`astralFire`、`umbralHearts`、`astralSoul` 与 `paradox` 时间轴字段及探针输出。

## 策略机制与时间轴感知

- **纯优先级规则链与调试面板**：`BlackMagePackageEntry` 注册 `ResolverLane.Pull`、`ResolverLane.Always`、`ResolverLane.Gcd` 与 `ResolverLane.Ogcd`；`BlackMagePolicy` 通过单帧只读上下文 `BlackMageContext` 聚合量谱、目标与读条约束，分别驱动 `BlackMageGcdRules` 与 `BlackMageOgcdRules`（二者均通过 `PriorityChain.EvaluatePhases` 求值）实现零堆分配（`0.00 B/frame`，GC `0/0/0`）分层路由。独立调试面板 `BlackMageDebugPanel`（`blm.debug`）基于 `AcrDebugMonitor<BlackMageDebugMetrics>` 展示通晓、星极魂、灵极心、火/冰层数、天语计时、触发状态、黑魔纹冷却及最近 24 条决策轨迹。
- **相对爆发时钟（`BurstCycleAnchor`）**：
  - `BlackMageTracker` 嵌入 `BurstAnchorTracker` 观测团辅与单人 `黑魔纹`/爆发药上升沿锚点；`BlackMageContext` 暴露 `BurstClock`、`InBurstOpenPhase`、`IsFreshBurstOpen` 与 `InPotionBurstWindow`（移除 `IsOpening`、`OpeningWindowMs`、`IsOpening(ICombatFrame)` 与 `PartyBurstWindow.Phase`），并经 `ShiftedTwoMinuteBurstAfterDowntimeFiresPotionLeyLinesAndTriplecast` 验证停手错峰后 2 分钟爆发对齐。
- **第 2 层栈上确定性微前瞻、18 维 `BlackMageTuning` 与结构精炼（`BlackMageMicroRollout` + `BlackMageTuning`）**：`BlackMageMiniState`（40 字节 `readonly struct`，`<= 64 B`，零堆分配）封装等级、魔力、灵极心、星极魂、触发、通晓、魔泉就绪、`GcdMs`、剩余时间窗与实际咏唱耗时；统一采用 AF3 真实元素折算威力刻度（`FireIV=540`、`Flare=432`、`FlareStar=900`、`Despair=630`、`Paradox=540`），并由 `BlackMageTuning.Default`（18 维栈上只读调参结构体，支持离线 `SetValues(double[])` 免重编译注入）固化 Route B 收敛参数：`CycleBaselinePotencyPerGcd=536.0`、`FirestarterTransitionBonus=260.0`、`WindowSafetyMarginMs=150.0`、`InstantFinisherWindowSlackMs=250.0`、`HoldPolyForImminentBurstGcds=0.0`、`PolyOvercapWindowGcds=2.8`、`AmpSoonWindowGcds=2.6`、`PolyDowntimeDumpMaxMs=15000.0`、`ThunderRefreshGcdMult=1.15`、`ThunderMinSurviveSingleMs=17400.0`、`DeferThunderForFlareStarGcds=2.45`、`MoveThunderMaxRemainingMs=12000.0`、`LeyLinesCapGuardMs=12600.0`、`LeyLinesMinUsefulFireGcds=4.0`、`LeyLinesSpareChargeSlackMs=6800.0`、`LeyLinesEndFightDumpMs=19000.0`、`TripleCapGuardGcds=3.0`、`PotionExpectedInMaxMs=2500.0`。在 `K <= 5` 步直线推演与规则中实现：（1）Lv100 星极火中段/半蓝无灵极心（3–5 星极魂且非残血小怪/终战留斩）比较 `炽炎` 与 `核爆 -> 耀星` 路线；（2）`ShouldPreferParadoxForBuffExpiry` 在团辅尾窗仅当无现成瞬发、扣除 `GcdRemainingMs` 后不足以读完 `炽炎` 且可完成 `耀星` 时优先瞬发 `悖论`（移除此前 `AstralSoulStacks >= 3 && remainingMp >= FlareMinMp` 导致的低蓝退化 `核爆` 分支）；（3）高难空 `IsBoss` 目标识别（`ResolveEffectiveRaidBurst` 与 `IsBossOrHighEndTarget`）：当 `ctx.Raid` 为空且 `Target.IsBoss is null && Encounter.IsHighEndDuty == true` 时启用 `AllowNullBossInHighEndDuty: true`，确保 `m2s` 等时间轴生成 Boss 正常触发爆发药与团辅对齐；（4）`LeyLinesRule` `long.MaxValue` 溢出守卫与 `NeedsWindowEndInstant`（`Swiftcast`/`Triplecast`）短窗瞬发抢救；（5）以 `GcdMs` 倍数替代裸毫秒常数裁剪停手/终战多枚 `通晓` 倾泻与闪雷让位窗口。
- **开场与爆发双插对齐（`BlackMageOgcdRules`）**：`Resolver` 序列为 `LeyLines` -> `Amplifier` -> `Triplecast` -> `BurstPotion` -> `Swiftcast`；爆发启手阶段尚未打出 `炽炎`（`IsFreshBurstOpen && AstralSoulStacks == 0` 且单体单目标）时，`黑魔纹` 让位于 `详述` + `三连咏唱` 在 `高闪雷` 后双插，随后借 3 发瞬发 `炽炎` 无损织入 `黑魔纹` 与爆发药，消除无 `三连咏唱` 导致的 34 秒长读条阻塞。
- **时间轴前瞻与防断读条（`WorldHints`）**：通过 `ICombatRoutinePackageHost` 接入 `ICombatTimeline` 与 `AcrTimelineView`，并同步接入 `RaidBuffQuery.ActiveRemainingMs(..., excludePlayerSource: true)`。`BlackMageContext` 读取 `WorldHints.MaxCastTimeMs`，并在时间轴停手与终战未知时回退读取 `WorldHints.NextDowntimeInMs`，经 `IsCastAllowed` 校验可用读条上限以主动避免硬读条中途被打断；当 `WorldMaxCastTimeMs` 阻塞下发读条法术且无可用瞬发时，`BlackMageOgcdRules` 中的 `TriplecastRule` / `SwiftcastRule` 会主动开启瞬发（`AllowIdleOgcd = true`），否则由 `MovementFallback` 消耗 `异言`/`秽浊`、`悖论`、AF3 `云砧`、`火苗`、`灵极魂` 或 `崩溃`。`NextDowntimeInMs <= 10s` 时保留 `黑魔纹`，无目标停机期间自动转冰并使用 `灵极魂` 补满灵极冰 III、灵极心与魔力。
- **星灵移位待生效护栏与 UI1/UI2 退出**：`BlackMagePolicy.IsTransposeEffectPending` 追踪从灵极冰提交 `Transpose` 后的生效宽限窗（800ms）与 `IceMpPending` 回蓝状态，使 `SingleIce`、`Aoe` 与瞬发规则链在属性切换尚未落定前暂缓常规 GCD 与 `Triplecast`/`Swiftcast` 消耗，而 `Forecast` 仍可前瞻切火后的 `核爆`/`爆炎`。处于灵极冰 I/II（`UmbralIceStacks < 3`）时，`SingleIce` / `Aoe` 优先以 `冰封`（群体为 `高冰冻`/`冰冻`）与 `冰澈`/`玄冰` 补齐 3 层灵极冰、灵极心与魔力后再转火；退出冰阶段时，AoE 与 2 目标顺劈通过 `ShouldAoETranspose` 直接切入星极火 I 打 `核爆` + `耀星`，单体在持有 `火苗` 且完成冰悖论与灵极心后通过 `TransposeFirestarter` 切火打瞬发 `爆炎`。
- **无属性移动起手、战复恢复与异常保护**：处于无属性状态（如移动起手或战复后恢复）时，`Unattributed` 在可站定读条且魔力 `>= 4000` 时以 `爆炎` 切入星极火 III（低蓝转 `冰封`，低等级与 AoE 按解锁降级）；若处于移动或读条受限且尚无瞬发，`unattributedAwaitingInstant` 先由 `TriplecastRule` / `SwiftcastRule` 开启瞬发以直接切入火/冰，仅在均冷却时才落入 `崩溃` 兜底。`BlackMagePolicy` 复用 `MotionStateTracker` 追踪连续静止停稳（四人本小怪 `黑魔纹` 需停稳 `>= 1500ms`）与战斗内失目标防抖（`>= 1500ms` 后才经 `TransposeTargetLost` 转冰）；设置读取与可达性校验统一使用 `SettingQuery.ReadBoolOrDefault`、`DungeonTrashQuery.IsDungeonTrash` 与 `TargetQuery.CanReach`；低蓝星极火（`< 800 MP` 且魔泉冷却）保护 `火苗` 不被低蓝消耗并回转 `冰封` 恢复魔力。
- **Idle oGCD 魔泉接管**：当星极火耗尽魔力（`< 800`）且 `魔泉` 就绪时，经 `ResolverLane.Always`（`AllowIdleOgcd`）与 `IsHoldingForOgcdTransition` 守卫确保不误切 `冰封` 丢失星极火。
- **双模式预设与可选开关（`BlackMageSettings`）**：通过 `AddMutation` + `AddPreset` 提供 `preset.high_end`（开启 `countdown-pull` 与 `auto-umbral-soul`，关闭 `dungeon-save-burst`）与 `preset.dungeon`（开启 `countdown-pull`、`auto-umbral-soul` 与 `dungeon-save-burst`，显式关闭 `potion`）；提供默认关闭的 `potion`（`"potion"`）开关（开启后在 `InPotionBurstWindow` 对齐 `InHighBuff || Raid.ExpectedInMs <= 2_500 || LeyLinesActive || InBurstOpenPhase` 经 `BurstPotionGuard.CanUse` 织入智力爆发药）。
- **7.58 模拟事实校准（`7c62a676`）**：脱战/战内星极火与灵极冰均遵守 `AllowPassiveMpRegen == false`，黑魔纹同步施加 `LeyLinesStatus (737)` 与 `CircleOfPowerStatus (738)`，`UmbralSoul` 接入咏唱速度缩放。

## 基准观测快照（`BlackMageStrategyBenchmarkTests`，Seed 1）

| Scenario | Mode | rPPS | Support Window Share | FlareStarCount | PolyglotOvercapMs | Failed |
|---|---|---:|---:|---:|---:|---:|
| free-390 | reactive | `371.09` | `22.20%` | `11` | `0` | `0` |
| lindwurm | timeline | `375.13` | `25.16%` | `10` | `0` | `0` |
| m1s | timeline | `374.58` | `21.70%` | `15` | `0` | `0` |
| m2s | timeline | `344.92` | `15.40%` | `15` | `1000` | `0` |
| m3s | timeline | `371.51` | `20.63%` | `18` | `0` | `0` |

> `eval-acr --job blm --seeds 1,2,3` 6 场景均值（含 Route B 18 维 `BlackMageTuning` 与结构精炼）：**`rPPS=415.56`**（较基线 `408.44` **`+7.12` / `+1.74%`**），**`contrib=181436.1`**（`+2330.1` / `+1.30%`），**`supp=23.09%`**（`+0.93pp`），**`failed=0`**；其中 `free-390=394.74`、`lindwurm=392.46`、`m1s=390.16`、`m2s=353.57`、`m3s=388.76`、`aoe-3target=573.66`。
>
> `audit-acr`（`potion=true`）：
> - `free-390`（150s / `beam=96`）：**`rPPS=409.59`**（Oracle `403.94`，`gap=-0.41%`，`contrib=66230.0`），FFLogs **`7/7 PASS`**（`OpenerEditDist=3`），第 3 层五维网格 **`19/19 PASS`**（`PrematureSingleTargetFlare=0`，`minRpps=156.66`、`minUptime=97.2%`、`failedActions=0`）。
> - `m2s`（180s / `beam=64`）：**`rPPS=399.47`**（`gap=-0.84%`，FFLogs **`7/7 PASS`**，较结构精炼前 `384.53` 提升 **`+14.94 rPPS`**）。
> - `Benchmarks` 实测 `black mage decisions` 为 **`0.00 B/frame`**（100,000 帧 GC `0/0/0`，`BlackMageMiniState` 40 B）。
>
> M9S（Enc 101 / `m1s` + `potion=true`）`JobSimDump` 对照：`rPPS=396.43`（基线 `390.71`），`contrib=220472.8`（基线 `217287.8`），`gcdCPM=25.00`（基线 `24.77`），`amplifier` 5/5（100% 团辅覆盖）、`ley-lines` 6/6、`high-thunder` 17/17、`Potion` W1 前移至 GCD 4 团辅内，`failed=0`。

## 验证

```powershell
dotnet build acr/src/AEAssist.ACR.BlackMageAI/AEAssist.ACR.BlackMageAI.csproj -c Debug -p:Platform=x64
dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll verify-acr --acr-dir Output/Debug/ACR --acr BlackMageAI --schedules-dir test/AEAssist4.Simulation/Schedules
```
