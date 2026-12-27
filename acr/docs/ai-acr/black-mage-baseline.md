# 黑魔法师 PvE ACR（7.58 国服口径）

`BlackMageAI` 的循环键为 `AEAssist.ACR.BlackMageAI::ai.blm`，按有效等级覆盖 1–100 级，策略包位于 `Output/<配置>/ACR/BlackMageAI/`（`BlackMageAI.dll`）。设置中的「倒计时预读爆炎」（`countdown-pull`）默认启用。

- 无倒计时且双方均未进战时，选中敌人不会主动开怪。目标已进战时由常规循环跟进。
- 常规 GCD 在同一目标上连续被本地拒绝时，按宿主的 `IsGcdRetryDeferred` 提示短暂让位，继续选择可用技能。排队窗内的失败不延迟 GCD 转好后的首次尝试，也不改动通晓层数与云砧状态。
- 异言和秽浊通过 `RequiresExactActionId` 要求实际技能 ID 与原技能一致。若 ID 已变化，当前选招与前瞻都会跳过这一招，继续选择其他可用技能。常规循环提交时还会复核一次，错配不触发热键反馈，也不登记等待确认的技能。映射恢复后重新按就绪条件判断。
- 倒计时开怪（`BlackMageOpener`）依据帧上实际咏唱时长在零秒前预读 `爆炎`（低等级回退 `火炎`/`冰结`），入战进入星极火 III 并生成 `云砧`。
- 满级单体遵循 7.58 星极火 III / 灵极冰 III 永久状态循环：`炽炎` 积攒 6 层星极魂 → `耀星` → `悖论`（触发 `火苗`）→ 在星极火悖论后的双插窗口提前开启 `即刻咏唱`/`三连咏唱`（`PrecastInstantBeforeDespair`；悖论与瞬发 `绝望` 不消耗瞬发 buff）→ 瞬发 `绝望`；进冰优先经 `即刻咏唱`（次选 `三连咏唱`）+ `星灵移位` 切灵极冰 I 打瞬发 `UI1 冰封`（绝望后只需一个织入槽位，另一个让给黑魔纹/详述/爆发药；`+87p` 消除火相 0.7× 惩罚，无瞬发时绝不硬读 3.5s 冰封）→ `冰澈` → `冰悖论` → `星灵移位` 切星极火 I：持 `火苗` 直打瞬发 `AF1 爆炎`，无 `火苗`（90 级满 3 灵极心）打 `AF1 悖论`（540p，赠 `火苗`）→ 瞬发 `AF1 爆炎`（零硬读火三）。火末 `魔泉`（84 级后 100 秒冷却）余 `1.5–4.5 GCD` 时走 `Before-Manafont` 迷你冰（`星灵移位(UI1)` → `冰悖论` + 瞬发填充 → `星灵移位(AF1)` → `魔泉`，跳过 `冰封`+`冰澈` 消除 2m 魔泉漂移）；火末 `魔泉` 就绪但无织入槽时先打无损瞬发（`火苗爆炎`/`异言`/到期 `高闪雷`）零卡顿衔接。
- 低等级与等级同步单体：35–57 级冰相回蓝若 `即刻咏唱` 就绪，用瞬发 `冰封` 替换 `冰结 I`；66–89 级火相尾用一次 `三连咏唱` 覆盖一档 `冰封 III`、`冰澈` 与一档 `爆炎`（`TransposeInstantFireIII` 覆盖冰相 III 瞬发爆炎出口）；90–99 级把 `悖论` 留到火相尾，并在其双插窗口开启 `三连咏唱`，让 `绝望` 与 `冰封 III`/`冰澈` 变为瞬发后接星灵进冰；无瞬发或三连不可用时保持原有星极火 III 硬读回退。
- `通晓` 随 30 秒天语计时与 `详述` 累积，满层前及时消耗 `异言`（2+ 目标改打 `秽浊`），临近 2m 团辅且不溢层时微持 `详述`/`通晓` 进爆发，团辅期内先完成 `IceReadyToLeave`/`AF1` 出冰进火与即将落地的 `耀星`（`900p > 890p`）再集中倾泻，并在药水（`Medicated <= 1.5 GCD`）、团辅尾窗、终战与停手前满层倾泻；`黑魔纹`（2 层充能、15% 加速）允许在 UI3 爆发窗提前铺纹打破 2m 冰相锁死（且让位于即时 `TransposeFirestarter` 以同 GCD 双插），高难/Boss 在充能可于下次爆发开窗 +`6.8s` 内回满且处于新火相时自动释放冗余层数；`三连咏唱` 与 `即刻咏唱` 按 7.58 读条物理优先分配给 `UI1 冰封`、移动、防充能溢出、高优能力技插槽（含无填充 `魔泉` 防卡 GCD）、团辅尾窗快照（`耀星`/爆发药 `炽炎`）、`3.0s` 群体读条与停手/终战短窗抢救（不再对站桩 2.0s `炽炎` 空烧 `即刻`）；移动且满 6 层星极魂无火悖论时支持 `绝望 -> 耀星` 无损换位。
- `云砧` 触发的 `高闪雷` / `高震雷` 遵守时间轴 `DotBlacklist` 与 `min(TargetAliveMs, NextDowntimeInMs)` 存活/停手门禁（`HighThunder >= 17.4s`、2+ 目标 `>= 14s`、低等级 `>= 9s`），团辅期内收紧非断档提前续期（`<= 500ms`）并在团辅尾窗为已就绪 `耀星` 让位；2 目标顺劈下若副目标仍持高残余单体 `高闪雷`（`> 9s`），改对主目标施放单体 `高闪雷` 避免 `60/tick` 被 `40/tick` 覆盖。
- 群体循环在 2 目标顺劈启用 `核爆` + `耀星` + `秽浊` + `高震雷`/`高闪雷`，硬读 `冰澈` 后无织入槽时以 `秽浊`/到期雷/`冰悖论` 开零卡顿 `星灵移位` 插槽（消除 600ms `IdleOgcd` 卡 GCD）并支持 `三连咏唱` C4 超循环（瞬发 `耀星` → `星灵移位` → 瞬发 `UI1 冰封` → 瞬发 `冰澈` → `星灵移位`），且 `EndgameRollout` 显式让位于 2T/AoE；3+ 目标使用 `高冰冻` → `玄冰` → `星灵移位` → 双 `核爆` → `耀星`（并由 `三连咏唱` 消除 `玄冰` 后 `星灵移位` 卡 GCD）。启用宿主目标选择器（`BlackMageTargeting`）时，按 5 雅尔姆圆形预期总威力自动挑选最密集群落，并遵守排除标记。
- 开启宿主「自动减伤」后，`BlackMageMitigation` 通过 `CasterMitigationQuery.TrySelectAddle` 优先对可达施法源施放 `昏乱`（`Addle`，98 级后 15 秒），冷却或不可达时回退自身 `魔罩`（`Manaward`）。`BlackMageCommands` 注册标准化命令 `mit.party.addle`、`mit.self.manaward` 与 `util.anti_kb`（`沉稳咏唱`）及对应 `CommandSpec` 和热键（`Ctrl+Alt+1..3`）。
- 内置 `BlackMageJobDefinition` 提供 `polyglot`、`umbralIce`、`astralFire`、`umbralHearts`、`astralSoul` 与 `paradox` 时间轴字段及探针输出。

## 策略机制与时间轴感知

- **纯优先级规则链与调试面板**：`BlackMagePackageEntry` 注册 `ResolverLane.Pull`、`ResolverLane.Always`、`ResolverLane.Gcd` 与 `ResolverLane.Ogcd`；`BlackMagePolicy` 通过单帧只读上下文 `BlackMageContext` 聚合量谱、目标与读条约束，分别驱动 `BlackMageGcdRules` 与 `BlackMageOgcdRules`（二者均通过 `PriorityChain.EvaluatePhases` 求值）实现零堆分配（`0.00 B/frame`，GC `0/0/0`）分层路由。独立调试面板 `BlackMageDebugPanel`（`blm.debug`）基于 `AcrDebugMonitor<BlackMageDebugMetrics>` 展示通晓、星极魂、灵极心、火/冰层数、天语计时、触发状态、黑魔纹冷却及最近 24 条决策轨迹。
- **相对爆发时钟（`BurstCycleAnchor`）**：
  - `BlackMageTracker` 嵌入 `BurstAnchorTracker` 观测团辅与单人 `黑魔纹`/爆发药上升沿锚点；`BlackMageContext` 暴露 `BurstClock`、`InBurstOpenPhase`、`IsFreshBurstOpen` 与 `InPotionBurstWindow`（移除 `IsOpening`、`OpeningWindowMs`、`IsOpening(ICombatFrame)` 与 `PartyBurstWindow.Phase`），并经 `ShiftedTwoMinuteBurstAfterDowntimeFiresPotionLeyLinesAndTriplecast` 验证停手错峰后 2 分钟爆发对齐。
- **第 2 层栈上确定性微前瞻、21 维 `BlackMageTuning` 与 Layer 2++ 收尾/非标分支（`BlackMageMicroRollout` + `BlackMageTuning`）**：`BlackMageMiniState`（56 字节 `readonly struct`，`<= 64 B`，零堆分配）封装等级、魔力、灵极心、星极魂、触发、通晓、魔泉就绪、`TriplecastStacks`、`GcdMs`、剩余时间窗与实际咏唱耗时；统一采用 AF3 真实元素折算威力刻度（`FireIV=540`、`Flare=432`、`FlareStar=900`、`Despair=630`、`Paradox=540`），并由 `BlackMageTuning.Default`（21 维，暴露 `ParameterNames`/`DefaultValues`）固化收敛参数。Layer 2++ 在 `WindowRemainingMs <= 6 * GcdMs` 时启用栈上 `<= 6` 步终战精确微搜索（`TryPickEndgameGcd` / `ShouldWeaveEndgameInstant` / `ShouldWeaveEndgameTranspose`），支持终战 0 MP `AF3 火苗爆炎 (522p)`、0 MP 持 `AF3 悖论` 星灵移位转免费 `UI1 悖论 (540p)`、低蓝 `UI -> Transpose -> AF1 火苗爆炎`、真终战 `魔泉 (> 1s)` 与同技能团辅尾窗瞬发快照；核爆余蓝按起始魔力 34% 向下取整（持灵极心，`mp * 34 / 100`）或清空（无灵极心），与模拟器及国服 100 级木人实测口径一致；`SimulateIceExitRoute` 准确建模 `afParadox = uh >= 3`、`AF1 悖论 -> 火苗爆炎` 与下轮 `火苗` 收益，`WeightPotency` 移除失效的 `Mp > 3_200` 门禁。火相内当 `黑魔纹`/爆发药/`详述` 急需插槽且不损失 6 炽炎与耀星窗口时支持提前打出 `AF 悖论` 开双插（并修复 `potionImminent` 无瞬发死锁与 `LL #1` 未结束前提前耗悖论问题）。
- **开场与爆发双插对齐（`BlackMageOgcdRules`）**：`Resolver` 序列为 `TransposeTargetLost` -> `Manafont` -> `TransposeEndgame` -> `TransposeAoe` -> `TransposeBeforeManafont` -> `TransposeIceEntry` -> `PrecastInstantBeforeDespair` -> `StarSpiritTriplecastSetup` -> `TransposeStarSpirit` -> `StarSpiritInstant` -> `TransposeInstantFireIII` -> `SwiftcastIceBlizzardIII` -> `TransposeFirestarter` -> `LeyLines` -> `Amplifier` -> `Triplecast` -> `BurstPotion` -> `Swiftcast` -> `TransposeLowLevel`；爆发启手阶段尚未打出 `炽炎`（`IsFreshBurstOpen && AstralSoulStacks == 0` 且单体单目标）时，`黑魔纹` 让位于 `详述` + `三连咏唱` 在 `高闪雷` 后双插，随后借 3 发瞬发 `炽炎` 无损织入 `黑魔纹` 与爆发药。
- **时间轴前瞻与防断读条（`WorldHints`）**：通过 `ICombatRoutinePackageHost` 接入 `ICombatTimeline` 与 `AcrTimelineView`，并同步接入 `RaidBuffQuery.ActiveRemainingMs(..., excludePlayerSource: true)`。`BlackMageContext` 读取 `WorldHints.MaxCastTimeMs`，停手/读条预算统一由 B11 的 `BlackMageDowntimeBudget` 解析（时间轴与 `WorldHints` 取较早、未知 `long.MaxValue`、阶段/目标/撤回过滤，见下「B11 确定性修正」），经 `IsCastAllowed` 校验可用读条上限以主动避免硬读条中途被打断；当 `WorldMaxCastTimeMs` 阻塞下发读条法术且无可用瞬发时，`BlackMageOgcdRules` 中的 `TriplecastRule` / `SwiftcastRule` 会主动开启瞬发（`AllowIdleOgcd = true`），否则由 `MovementFallback` 消耗 `异言`/`秽浊`、`悖论`、AF3 `云砧`、`火苗`、`灵极魂` 或 `崩溃`。`NextDowntimeInMs <= 10s` 时保留 `黑魔纹`，无目标停机期间自动转冰并使用 `灵极魂` 补满灵极冰 III、灵极心与魔力。
- **双向星灵移位待生效护栏与 UI1/UI2 退出**：`BlackMageTrackerSnapshot.IsTransposeEffectPending` 双向追踪 `UI -> AF` 与 `AF -> UI` 的生效宽限窗（`1200ms`）与 `IceMpPending` 回蓝状态，确保切火不误回冰且切冰不误发 `AF3 冰封`；B11 起宽限不再由 resolver 的 `Execute` 提前写入，仅由受理后观测到的 `Transpose` 冷却启动/量谱证据建立，未受理/拒绝不压制下一帧、宽限到期未确认则回滚（见下）；`StarSpiritEntryUntilMs` 为星灵进冰提供 4 秒流程宽限，同样仅在观测到受理证据后建立。处于灵极冰 I/II（`UmbralIceStacks < 3`）且非迷你冰时，`SingleIce` 优先 `冰封`（升满 UI3）再打 `冰澈`；`CanEnterIceViaTranspose` 额外守卫剩余战斗/停手窗口 `> (EndgameSearchMaxGcds + 2) * GcdMs`，避免终战边界将 UI1 交给 `EndgameRollout`。100 级由 `PrecastInstantBeforeDespair` 在悖论后双插窗口提前开即刻/三连；90–99 级由 `StarSpiritTriplecastSetup` 在悖论窗口开三连使绝望瞬发；66–89 级通过 GCD 排队窗等待 + `AllowIdleOgcd` 在 GCD 就绪时完成星灵移位与三连双插；35–57 级由 `SwiftcastIceBlizzardIII` 用即时 `冰封 III` 替换 `冰结 I`。`TransposeInstantFireIII` 在冰相 III 有瞬发且无火苗时切一档火并瞬发 `爆炎`（1.4 倍）。缺少瞬发时回退为星极火 III 硬读 `冰封 III`，不主动交星灵移位。其余处于灵极冰 I/II（`UmbralIceStacks < 3`）时，`SingleIce` / `Aoe` 优先以 `冰封`（群体为 `高冰冻`/`冰冻`）与 `冰澈`/`玄冰` 补齐 3 层灵极冰、灵极心与魔力后再转火；退出冰阶段时，AoE 与 2 目标顺劈通过 `ShouldAoETranspose` 直接切入星极火 I 打 `核爆` + `耀星`，单体在持有 `火苗` 且完成冰悖论与灵极心后通过 `TransposeFirestarter` 切火打瞬发 `爆炎`。
- **无属性移动起手、战复恢复与异常保护**：处于无属性状态（如移动起手或战复后恢复）时，`Unattributed` 在可站定读条且魔力 `>= 4000` 时以 `爆炎` 切入星极火 III（低蓝转 `冰封`，低等级与 AoE 按解锁降级）；若处于移动或读条受限且尚无瞬发，`unattributedAwaitingInstant` 先由 `TriplecastRule` / `SwiftcastRule` 开启瞬发以直接切入火/冰，仅在均冷却时才落入 `崩溃` 兜底。`BlackMagePolicy` 复用 `MotionStateTracker` 追踪连续静止停稳（四人本小怪 `黑魔纹` 需停稳 `>= 1500ms`）与战斗内失目标防抖（`>= 1500ms` 后才经 `TransposeTargetLost` 转冰）；设置读取与可达性校验统一使用 `SettingQuery.ReadBoolOrDefault`、`DungeonTrashQuery.IsDungeonTrash` 与 `TargetQuery.CanReach`；低蓝星极火（`< 800 MP` 且魔泉冷却）保护 `火苗` 不被低蓝消耗并回转 `冰封` 恢复魔力。
- **Idle oGCD 魔泉接管**：当星极火耗尽魔力（`< 800`）且 `魔泉` 就绪时，经 `ResolverLane.Always`（`AllowIdleOgcd`）与 `IsHoldingForOgcdTransition` 守卫确保不误切 `冰封` 丢失星极火。
- **双模式预设与可选开关（`BlackMageSettings`）**：通过 `AddMutation` + `AddPreset` 提供 `preset.high_end`（开启 `countdown-pull` 与 `auto-umbral-soul`，关闭 `dungeon-save-burst`）与 `preset.dungeon`（开启 `countdown-pull`、`auto-umbral-soul` 与 `dungeon-save-burst`，显式关闭 `potion`）；提供默认关闭的 `potion`（`"potion"`）开关（开启后在 `InPotionBurstWindow` 对齐 `InHighBuff || Raid.ExpectedInMs <= 2_500 || LeyLinesActive || InBurstOpenPhase` 经 `BurstPotionGuard.CanUse` 织入智力爆发药）。
- **7.58 模拟事实校准（`7c62a676`）**：脱战/战内星极火与灵极冰均遵守 `AllowPassiveMpRegen == false`，黑魔纹同步施加 `LeyLinesStatus (737)` 与 `CircleOfPowerStatus (738)`，`UmbralSoul` 接入咏唱速度缩放。

## 基准观测快照（`eval-acr` Release x64，Seeds 1,2,3）

| Scenario | Mode | rPPS | Support Window Share | Failed |
|---|---|---:|---:|---:|
| `free-390` | reactive | `397.42` | `26.2%` | `0` |
| `lindwurm` | timeline | `397.76` | `25.5%` | `0` |
| `m1s` | timeline | `392.60` | `25.9%` | `0` |
| `m2s` | timeline (2T) | `360.74` | `18.8%` | `0` |
| `m3s` | timeline | `393.03` | `25.2%` | `0` |
| `aoe-3target` | reactive (3T) | `589.06` | `21.1%` | `0` |

> `eval-acr --job blm --seeds 1,2,3` 6 场景均值：**`rPPS=421.77`**（较 Phase 1 基线 `414.62` **`+7.15` / `+1.72%`**，较历史峰值 `416.43` **`+5.34`**，6/6 场景全线提升），**`contrib=183,727.7`**（`+2,428.7`），**`supp=23.77%`**（`+0.63pp`），**`failed=0`**；`--suite stress` 4 场景均值 **`389.76 rPPS`**（`+5.88` / `+1.53%`，4/4 全线提升：`long-move 378.03`、`buff-drift 392.93`、`add-execute 399.11`、`melee-disengage 388.95`）。
>
> `audit-acr`（`potion=true`）：
> - `free-390`（150s / `beam=96`）：**`rPPS=416.44`**（`gap=-5.77%`，较 Phase 1 `409.95` **`+6.49`**），FFLogs **`7/7 PASS`**（修复 `OpenerFlareStarCount42s`），第 3 层网格 **`24/24 PASS`**（`minRpps=156.66`、`minUptime=97.2%`、`failedActions=0`）。
> - `m1s` / `m2s` / `m3s`（180s / `beam=64`）：全部 FFLogs **`7/7 PASS`**，`failed=0`（`m1s` `78,431.1` / `26.49%` Supp、`m2s` `30.58%` Supp、`m3s` `78,657.4` / `28.5%` Supp）。
> - `AcrTests` 黑魔全量 B11 后 **`185/185 PASS`**（7 类，明细见「B11 验收证据」）；`Benchmarks` 实测 `black mage decisions` 为 **`0.00 B/frame`**（100,000 帧 GC `0/0/0`，mean `5.29 µs`，`BlackMageMiniState` 56 B；B11 未重跑基准，热路径无新增分配由既有测试间接覆盖）。

## B11 确定性修正与验收证据（黑魔）

B11 以 `BlackMageForecastBudget.cs`（`BlackMageDowntimeBudget` / `BlackMageForecastDemand`）为主线，把停手/读条预算与瞬发需求从多套散落逻辑收敛为同源解析；**不启用 v3 候选/前瞻（D4）**，D3 仅对部分 post-decision 状态完成受理证据化。

### D1 停手/读条预算单一来源

- `BlackMageDowntimeBudget.Resolve(frame, timeline, timelineNowMs, hasAttackTarget)` 每帧解析一次，同时产出 `NextDowntimeInMs`、`NextDowntimeDurationMs`、`UsingWorldDowntime`、`AutoRelaxEligible`；`BlackMageContext`（`NextDowntimeInMs`、`GcdDowntimeImminent`、`OgcdDowntimeImminent`、`UsingWorldDowntime`、`CastLimitMs`）、`BlackMageTracker`（储备/倾泻/移动计划/`EvaluateMovementPlan`）、`BlackMageMicroRollout` 与 `effectiveSurviveMs` 全部消费同一值，不再各自读取 `WorldHints`。
- **先排除，再取较早**：`WorldHints` 要求 `IsAvailable && NextDowntimeInMs >= 0`，`NextDowntimeEndInMs <= NextDowntimeInMs` 视为已撤回/不完整并丢弃；时间轴/世界提示仍有可攻击目标时，`0ms` 停手属于另一目标（单目标退场）不当作全局停手；时间轴当前不可选中且无行动锁定时跳到下一段真正停手窗口（`AcrTimelineView.IsUntargetableAt` / `IsActionLockedAt` 区分；行动锁/自身死亡仍视为全局停手，不被跳过）；`MovementPlan` 目标可选中性与当前可攻击目标互证（`CurrentlyUntargetable` 生效时世界停手为 0；仍有可选中目标时世界 0ms 停手丢弃）；`MovementPlan.NextUntargetableInMs` 作为同一世界来源参与取较早，但仅它单独存在时不解除自动储备保守（`AutoRelaxEligible = false`）。
- **阶段/目标/撤回过滤**：`AcrTimelineView` 增加阶段校验：宿主停手预测 `TargetPhaseId` 等于当前阶段（已进入）或当前阶段不可到达该目标阶段时，视为不同阶段/已撤回提示而排除；`Refresh`/撤回后回退到显式窗口或世界提示；不同目标/不可选中/行动锁定的停手语义按上述规则区分。
- **未知与终战**：时间轴与世界提示皆未知返回 `long.MaxValue` 哨兵（`BlackMageDowntimeBudget.UnknownMs`，不解释为 `0ms` 立即停手或永不停手；`IsKnown`/`IsImmediate`/`IsImminent` 显式区分）；已知 `Timeline.FightEndMs` 不再导致 `WorldHints.NextDowntimeInMs` 被丢弃（`OnlyFightEndKnownAndWorldHintsDowntime_Resolves3000AndDumpsAndCapsCast`）。旧死分支 `NextDowntimeInMs < 0` 改为 `!Downtime.IsKnown`；秒/瞬时停手不再把未知当立即停手。
- 消费效果：`BlackMageContext` 的 `CastLimitMs` 同时受 `WorldHints.MaxCastTimeMs` 与同源停手预算约束（取较早）；读条上限、停手倾泻、移动计划与储备使用同一来源；`WorldMaxCastTimeMs` 阻塞时仍由 `TriplecastRule`/`SwiftcastRule` 主动开瞬发，否则走 `MovementFallback` 既有兜底。`BlackMageTrackerSnapshot.TurretLease` 仅追加只读观测字段 `ReserveConservative`/`ReserveCoverageKnown`/`ResolvedNextDowntimeInMs`/`ResolvedUsingWorldDowntime`，既有字段语义不变。

### D2 瞬发需求合并与保守门控

- `BlackMageForecastDemand.ComputeStochasticDemand`：`ceil(alpha * CVaR + (1 - alpha) * mean)` 与 P95 强制位移距离换算需求（`P95 / PlayerMoveSpeedYps / max(1500, gcdMs)`）在重叠窗口取 `max`（不相加），并夹在 `StochasticMaxReserveInstants` 内；先验不可用/无随机先验返回 0，由调用方按未知保守处理（不当作“无需保留”放宽）。
- `BlackMageForecastDemand.MergeInstantDemand`：计划需求覆盖 `MovementPlanIntent.HorizonMs`，随机先验覆盖 `CasterMobilityHints.StochasticWindowHorizonMs`；重叠取 `max` 不相加；`coverageKnown` 仅在随机先验视界已由来源填充（`> 0`）且计划覆盖（若存在）时成立；`StochasticWindowHorizonMs == 0` 按未知（B12 已接求解器分支交集/外部先验来源，见下节；未知/无参与者仍为 0），不当作零覆盖或无限覆盖；`planAllDowntime` 视为已知零需求；短计划尾段/随机尾段未知时继续保守。
- **脚本下限与逃生阀**：`rInst = max(scriptReserveMin, min(rMax, mergedDemand))`；脚本 `ReserveMinInstants` 始终作为下限并保留 `AllowPolyOvercap`/prefer 语义；保留 `WillCap(Triplecast, max(7.5s, capGuard))` 逃生阀；`TransposeIceEntry`/`StarSpiritTriplecastSetup` 在保守态仍不借防溢出交三连；FRU 脚本命令、储备/保留、团队偏好与换目标流程保留（`FruScriptCommands_ReserveHoldTeamPreferencesAndRetarget_Preserved`）。
- **恢复不提前抵扣**：移除随机分支的 `downtimePassiveRegen` 抵扣（旧逻辑会把未来停手回复直接减掉当前总需求）；仅在 `EvaluateMovementPlan` 中按计划段 `StartEarliestMs >= 停手结束` 扣一次 recoveries，早期（如第 8 秒）需求不被第 30 秒后停手回复抵扣，同一恢复不重复抵扣。
- **保守门控**：`relaxable = autoReserveRelaxed || (hasStoch && coverageKnown)`；`conservative = liveMechanicsConservative && !relaxable`。仅移动计划（即使完整覆盖）不单独解除 Conservative；终战/停手迫近只放宽自动储备，且 `ReserveMinInstants > 0` 时不走贪心放行捷径；删除 `BlackMageOgcdRules.IsLiveMechanicsConservative` 三套谓词的独立分支，`ReserveBlocksGreedySwift/Triple` 由统一评估结果驱动。无计划且无先验、随机先验缺失/无效、随机视界未填充或尾段未知时保持保守阻断；`BlackMageLiveAuditRegressionTests` 原断言保留未改。

### D3 部分：Transpose/星灵进冰/一次性请求按受理证据

- **Transpose 切态**：`TrackPostDecision` 不再在 resolver 返回 `Execute` 时提前写通用 `_transposePendingUntilMs`/`_transposeDirection`；`IsTransposeEffectPending` 保留“最近 `Transpose` 冷却已启动”的受理证据分支；未受理/拒绝/超时无该证据时不压制下一帧 GCD；冷却超过 `1200ms` 宽限仍未见量谱翻转则释放（超时回滚）。
- **星灵进冰**：`TrackPostDecision` 仅登记待观测意图 `_starSpiritEntryArmedUntilMs`；下一帧 `ObserveArmedStarSpiritEntry` 观测到 `Transpose` 冷却启动（受理证据）才建立 `_starSpiritEntryUntilMs`（4 秒）与元素切换宽限；`IsTransposeEffectPending` 在 `StarSpiritEntryActive` 期间返回 false，保留星灵进冰后织入瞬发增益的原流程。
- **一次性请求**：`LeyLines`/`Retrace`/`BetweenTheLines` 请求不再在 resolver 内提前清除；仅在请求窗口过期或观测到实际使用（`RecentlyUsedAction` / 活跃执行记录）后释放；未受理/拒绝/超时/取消不释放，可重试（`UnacceptedOneShotLeyLinesRequest_PersistsUntilObservedUse`）。
- **D3 未完成部分**：其余 post-decision 待生效状态（`UmbralSoul`、`BlizzardIV`/`Freeze`、`Blizzard`/`HighBlizzardII`、`BlizzardIII`/`FireIII` 元素切换等）仍在 resolver 的 `TrackPostDecision` 中写入；未迁移 Gcd/Ogcd 到 v3 候选/受理回调；B03 测试由旧 characterization 改为目标行为（未受理→下一帧正常 `Blizzard III`；受理冷却证据→待确认宽限压制；`1200ms` 超时回滚），`Level70StarSpiritSetupPrefersTriplecastOverSwiftcast` 仅补齐模拟受理证据输入、断言不变；**不得把未受理不压制解读为完整候选事务迁移**。

### D4 未启用与边界

- B11 时 BLM 未声明 `WithCandidates`/`WithOutlook`（D4 未启用）；B12 起仅受限窗口 `Gcd:blackmage-gcd-window` 声明候选+纯前瞻（见下节「B12」），完整 Gcd/Ogcd 与旧 key 未迁移；非受限帧候选探针（`SupportsCandidates` 查询 + 0 项返回）性能未量化；Outlook 在真实 Movement/P11/StopFlush 完整链路未验证。
- B11 时 `StochasticWindowHorizonMs` 生产侧无人赋值；B12 已接通求解器分支交集/外部先验来源（见下节），未知/无参与者仍为 0，按未知保守处理、不伪造覆盖。

### B11 验收证据

- **Eval**：`eval-acr --job blm --acr-dir Output/Release/ACR --suite all --seeds 1,2,3 --json artifacts/collaboration/blm-correction.json --compare artifacts/collaboration/blm-base.json --fail-below-baseline` → exit 0；`scenarios=10, seeds=1,2,3`，`failed=0`，`rPPS=409.26`（基线 `409.24`，`+0.02 / 0.00%`），`contrib=157035.8`（`+13.5 / +0.01%`），`supp=23.01%`（`+0.02pp`）；逐场 `m2s` `+0.23`，其余 9 场 `0`，所有场景 `failedActionCount=0`，无场景退化。`blm-base.json` 只读未改（SHA256 `914C3C86…A5E6B`）。**该读数只说明内置 10 场景×3 seeds 未退化，不是收益证明**；固定 2.5s GCD / `StepMs=100ms` 口径限制下不能替代 FRU/M10S 逐场对照或实战收益。上表 6 场景快照（`421.77` 等）与本次 `--suite all` 10 场景不是同一口径，不可直接比较。
- **FRU Axis**：`validate --level=all --encounter data/packs/_official/timeline/encounters/ultimate/fru.encounter.json --job data/packs/_official/timeline/jobs/ultimate/ai.blm/fru.job.json --acr-dir Output/Release/ACR` → PASS（L1–L5，`errors=0`、`warnings=1`）；唯一 warning 为既有 L3 `[L3/L3-EFFECTIVE-AGAINST-MISMATCH]`：`Mitigation 'util.anti_kb' … p4_40229_1 (scripts/fru/P04_P4.cs:166)`，与 B01 基线一致；FRU 旧轴脚本与团队减伤未漏。
- **定向测试**（Release，0 failed / 0 skipped）：BLM 7 类合计 **185/185**：`BlackMageCombatRunTests` 131、`BlackMageIntentCollabP1BTests` 6、`BlackMageForecastBudgetTests` 20、`BlackMageLiveAuditRegressionTests` 11、`BlackMageMobilityP1ATests` 8、`BlackMageTurretAndTimelineP2Tests` 5、`BlackMageStrategyBenchmarkTests` 4；协作/公共回归 **134/134**：`CollaborationComparisonTests` 10、`CollaborationCoverageTests` 9、`AcrTimelineRetireForecastTests` 11、`AcrCommonTests` 104。Release ACR 构建 0 warning / 0 error（Lead 复核）。
- **B02a 门控回归（9/9 保持）**：`CollaborationCoverageTests` 9/9 通过；初版 D2 曾把“仅移动计划、无随机先验”视为覆盖充分而放宽 Conservative，导致 keep 场景 `ReserveBlocksGreedyTriple` 失败；已修正实现为 `relaxable = autoReserveRelaxed || (hasStoch && coverageKnown)`（仅随机先验存在且来源覆盖充分才放宽），**未删除或放宽 B02a/CollaborationCoverageTests 任何断言**；“完整覆盖才放宽、部分先验保持、撤回后重新保守”三条断言保留并通过。
- **未验证范围**：只跑了定向 BLM 类 + 协作/公共相关类，未跑全量 23 职业 ACR 套件；未做真实副本回放/真机（Dalamud、原生请求拒绝/超时回包）；`Axis fru blm` 为离线 L1–L5；B11 时 B12 受限窗口接管、B13 SAM、B14 性能/回滚、B15a/B15b 实验等后续任务未开始（后续见下节与 `acr/docs/combat-routine-release-baseline.md`）；B11 的 `eval-acr` 不证明实战收益。

## B12 受限窗口接管与分支视界（黑魔）

B12 在不迁移完整 Gcd/Ogcd 的前提下，为黑魔接入 v3 候选与纯前瞻（Outlook），并把随机需求视界 `StochasticWindowHorizonMs` 从求解器透传到 ACR；**仅覆盖受限窗口，且 Eval 无收益证据**。

### 分支视界来源（`StochasticWindowHorizonMs`）

- 语义：**参与本次随机需求计算的分支**（活跃、`IsValid`、未被已解析分支过滤）各自有效区间 `[0, ResolveInSec]` 取交集；任一参与者 `ResolveInSec` 未声明/≤0/非有限即整体未知 → 0；无参与者/概率和≤0 → 0。毫秒按 `Floor(sec*1000)` 保守向下取整并钳 `int.MaxValue`；不使用 `long.MaxValue` 伪造无限覆盖，不改 `BranchSafeRegion` ABI/分支字段。
- 透传链（同值、零分配）：`HybridAvoidanceSolver.ComputeStochasticSummary`（`StochasticSummary.HorizonMs`）→ `SolverResult.StochasticWindowHorizonMs` → `CommittedTrajectoryPlan.StochasticWindowHorizonMs`（`Clear`/`CopyFrom` 同步）→ `TacticalPipelineKernel` → `MechanicsSolveDispatcher.Snapshot`（同步/异步两处 `SolverResult` 重建）→ `MechanicsSolverHintsAdapter.Convert` → `CasterMobilityHints.StochasticWindowHorizonMs`（既有字段，ABI 不变）。
- 适配器合并：`MechanicsSolverHintsContext.StochasticWindowHorizonMs`（默认 0=未知）；仅求解器有值透传、仅外部先验有值透传、两者同存取 `both>0 ? min : 0`；任一未知不取另一方值；仅存在随机先验（求解器结果或外部先验）时写入，无先验保持 0。黑魔 `BlackMageTracker.UpdateCvarReserveScalars` 读该字段交给 `BlackMageForecastDemand.MergeInstantDemand`；0/未知仍保守阻断，仅真实视界>0 且覆盖成立才放宽，撤回后重新保守。

### 受限窗口候选与纯前瞻

- 新 resolver 键 `Gcd:blackmage-gcd-window`（`BlackMagePolicy.WindowGcdResolverName = "blackmage-gcd-window"`，声明在旧 `Gcd:blackmage-gcd` 之前，旧 handler 返回 `NoDecision`）；`.WithCandidates(ResolverLane.Gcd, name, BuildWindowGcdCandidates, OnWindowGcdCandidateAccepted)` + `.WithOutlook(BuildOutlook)`。**未迁移 key**：`Gcd:blackmage-gcd`、`Ogcd:blackmage-ogcd`、`Always:blackmage-idle-ogcd`、`Pull:blackmage-pull` 的声明、顺序与实现不变。
- 候选仅在普通战斗（`InCombat`、非 `ProactiveAttack`、`CanSubmitGcd`）且 `CastConstrained`（移动/`HoldCasts`/非 Turret/Slidecast 档/`MaxCastTimeMs`/停手迫近读条上限）时产出，覆盖受限窗口内所有 GCD 决策（不只 movement-*）；非受限帧返回 0 项 → B09 继续扫旧 `blackmage-gcd`。候选构建纯求值：与 `Gcd` 同一 `AoeTargetingHelper`+`PickGcd`/规则链，设置经 `DecisionView.SettingsRead`；不写 tracker/承诺/一次性请求；至多 1 项（`LocalId=1`，`Intent` 即结果，`Target=CurrentTarget/Self`），附单步 `PlannedGcdPlan`（本帧瞬发 `CastTimeMs=0`；已知读条按 AF3/UI3 半读条换算毫秒；未知不伪造 0、不附计划）。
- `BuildOutlook`：仅普通战斗、`GcdRemainingMs∈[0,500]`（含排队窗关闭时以只读副本翻转 `CanSubmitGcd` 求下一发）、下一发为当前目标可信硬读条时输出 `HorizonMs=500`、1 步 `PlannedGcdStep`（`StartOffsetMs=clamp(GcdRemaining,0,500)`、`EffectOffsetMs=Start+Cast`、真实读条）；瞬发/无决策/读条未知/Self/非当前目标/>500 → 空；受限移动窗口规则自然落瞬发 → 空计划。不写状态/承诺。
- 受理与效果分离：`OnWindowGcdCandidateAccepted` 只记录受理事实（`AttemptId`/`LocalId`/`ActualId`/`SubmittedAtMs` 等）；`ReconcileAcceptedCandidate` 在 `Observe` 按 `ExecutionHistory`（`AttemptId`/实际动作）建立 pending，`Submitted` 一次性建立，`Rejected`/`TimedOut`/`Cancelled` 清除，`Confirmed` 清除记录；1500ms 无历史清理、6000ms `Submitted` 回滚；替换实际动作/目标按 `ActualId` 处理。`AcceptedCandidate.Plan` 仅随受理传入，ACR 不依赖宿主持久保存。

### B12 验收证据与边界

- 测试：`BlackMageForecastBudgetTests` 29（+9，覆盖纯候选/Outlook、真实调度受理一次、拒绝重试、受理后 pending、替换 `ActualId`/目标、显式储备/FRU 命令优先、视界覆盖/未知保守、撤回后重保守、旧 v2 保持）；`BlackMageHorizonSourceTests` 4（分支交集/未知/适配器取 min）；回归 `BlackMageLiveAuditRegressionTests` 11、`BlackMageMobilityP1ATests` 8、`BlackMageTurretAndTimelineP2Tests` 5、`BlackMageStrategyBenchmarkTests` 4、`BlackMageIntentCollabP1BTests` 6、`BlackMageCombatRunTests` 131。**BLM 8 类合计 198/198**；BLM+协作/公共 **217/217**（+`CollaborationComparisonTests` 10、`CollaborationCoverageTests` 9）；B02a 9/9 保持；Release 构建 0 warning/0 error；全宿主既有唯一失败 BlueMage 11389 已由 lead 补 snapshot 修复。
- Eval：`eval-acr --job blm --acr-dir Output/Release/ACR --suite all --seeds 1,2,3 --json artifacts/collaboration/blm-candidate.json --compare artifacts/collaboration/blm-correction.json --fail-below-baseline` → `rPPS=409.26`（与基线 `409.26` 的差值 `+0.00/0.00%`）、`contrib=157035.8`（`+0.0`）、`supp=23.01%`（`+0.00pp`）、`failed=0`，所有场景 delta 0。**仅无收益/不退化，不是收益证明**。FRU Axis：`validate --level=all ...` → PASS（L1–L5，既有 1 warning 同 B11）。
- 边界：完整 Gcd/Ogcd 迁移未做（仅 `Gcd:blackmage-gcd-window` 受限窗口）；非受限帧候选探针（`SupportsCandidates` 查询 + 0 项返回）每帧调用未按原 100ms 帧口径量化；Outlook 在真实 Movement/P11/StopFlush 完整链路未验证；真机/真实轨迹/RTT/拒绝超时回包未验证；FRU Axis 离线；Eval 不证明收益；`BlackMageTrackerSnapshot` 仍保留旧只读字段+新增受理记录；`GlobalDowntimeInMs` 仅停手消费，未用于 Eval 特征。

## B15a 离线首步与后续价值实验（黑魔）

B15a 只新增离线模块（`BlackMageContinuationTypes.cs` / `BlackMageContinuationPolicy.cs` / `BlackMageContinuationEngine.cs`）与测试（`BlackMageContinuationTests.cs`、`BlackMageContinuationTestSupport.cs`），**未改任何线上 resolver、触发范围或 `BlackMageMicroRollout` 终战/停手条件，不接线上广义 DFS**。

### 离线续演语义

- **固定输入**：真实初始状态（MP、星极火/灵极冰层数、灵极心、星极魂、通晓、三连充能、瞬发层、即刻/火苗/云砧、天语/DoT、溢出计数）；完整旧轴/事件带（`ForcedMovement`/`Downtime`/`BuffWindow`，绝对毫秒、左闭右开）；`FightEndMs`（真终战实际终点）、`ActionDelayMs`（固定）、`TrustedUntilMs`、`AxisCoverageEndMs`；各路径从同一初始状态独立 `Clone()`。
- **首步与续演**：基准 = 原策略首步；可行候选先做资源/下限/过期否决，最多两个可行候选（总路径 ≤3），池 >2 时按 `ActionKey` 规范排序 + LCG 确定性洗牌保留两个可行首步（候选输入顺序不影响选择）。深度 0 仅传 `ForcedFirstStep`，深度 >0 不传强制首步/候选身份，所有路径用同一 `IBlackMageContinuationPolicy.Step` 按旧优先级续演；`TakesHit`/`ViolatesConstraint`/`Expired`/`ResourceFloorUnmet`/`InsufficientResource` 或首步生效晚于到期即整条路径否决。
- **T/T2 与计分**：`T = StartMs + FirstWindowGcds * BaseGcdMs`（默认 6 个基准 GCD，真终战更早取 `min`）；只按**生效时刻**划入 `[StartMs,T)`（首窗）、`[T,T2)`（续演）、`[T,EvaluationEndMs)`（延长对照），跨界步只计一次。T2 迭代到稳定（≤512 轮）：覆盖 6 个可选基准 GCD 槽位（停手槽跳过顺延）、移动段结束后首个合法 GCD 完整覆盖、相交团辅窗结束；真终战截断不延长。非终战截断时 `EvaluationEndMs = min(T2+BaseGcdMs, FightEndMs)`，在 T2 与延长终点复算，反转/平局/易主即保留基准。`T2`/延长终点超过可信视界或旧轴覆盖 → `Unverified/UntrustedHorizon` 或 `TruncatedAxis`，直接回退基准。
- **比较与回退**：先否决非法路径，再比较同一 T2 总输出（首窗+续演）；输出相同比 `ReturnDelayMs`（各步最大值，越小越好）；都相同为平局保留基准。保留 `WindowEndState`/`ContinuationEndState` 对照；若候选窗口末状态在某 `KnownMechanic.RequiredResources` 维度与基准不同且该机制 `SampleAtMs` 不在 `[T,T2)` 或超出终战/可信/旧轴覆盖 → `StateDifferenceNeedsSample` 保留基准。**128 节点硬上限**（基准+可行候选共享，首步也计入，按深度轮转）；任一可行候选缺完整轨迹或超预算 → **整次** `Unverified` 回退基准，不取先完成者。决策：`SelectAlternative`（严格更优且两终点稳定、机制样本齐全）/`KeepBaseline`/`Unverified`（回退基准）；递归求值由线程静态守卫拦截为 `Unverified/RecursiveEvaluation`。

### 反例、验收与边界

- **必须复现的反例**（`Counterexample_ShortWindowLeaderLosesToContinuationValue_SelectsB`）：`StartMs=0`、`BaseGcdMs=2400`、`ActionDelayMs=500`、`T=14400`、`T2=28800`、`EvaluationEndMs=31200`、`ForcedMovement=[16800,18800)`；基准 `fire` 首窗 1980 / 续演 1500 / T2 3480 / 延长 3780；A `despair` 2130 / 1500 / 3630 / 3930；B `blizzard-iii` 1980 / 1800 / 3780 / 4080。A 在 T 领先 150，续演少 300，T2 时 B 领先 A 150、延长后 B 仍领先；断言 `SelectAlternative`、`SelectedActionKey=blizzard-iii`、`ExpandedNodes=39`、`StabilityChecked=true`。只看到 T 会选 A，完整对照选 B。
- **测试**：`BlackMageContinuationTests` **35/35**（Release 正式验收，0 failed/0 skipped/exit 0；Debug 先行 35/35；含真实反例、逆序/同深度轮转、池>2/种子、截断/可信/跨界/终战/停手/移动/团辅延 T2、资源/受击/违约/过期/预算/缺对照/不稳定/平局/延误/机制样本/递归/无候选等）。Debug/Release 构建 0 warning / 0 error。
- **验收**：`audit-acr --job blm --acr-dir Output/Release/ACR --grid --grid-suite all` → exit 0，`GRID 24/24 passed minRpps=158.17 minUptime=97.2% failedActions=0`，`FFLOGS samples=10 openerEditDist=6 invariants=7/7`，`AUDIT-ACR [blm:free-390] acr_rpps=408.53 oracle_rpps=401.39 gap=-1.76% acr_contrib=66779.3 failed=0`。`eval-acr --job blm --acr-dir Output/Release/ACR --suite all --seeds 1,2,3 --tag continuation --json artifacts/collaboration/blm-continuation.json --compare artifacts/collaboration/blm-candidate.json --fail-below-baseline` → exit 0；`rPPS=409.26`、`contrib=157035.8`、`supp=23.01%`、`failed=0`；`DIFF vs base: rPPS=0.00 (0.00%) contrib=0.0 (0.00%) supp=0.00pp`。`blm-continuation.json` 14396 bytes，SHA256 `1F1E2B51…18D985`；`blm-base.json`/`blm-candidate.json` 只读未改（SHA256 仍 `914C3C86…A5E6B` / `DBAA2B1D…47C6BD`）。**网格与 Eval 均只防回归（无退化、无提升），不证明续演被线上执行，也不是收益证据。**
- **边界**：不接线上（未改 resolver/触发范围/`BlackMageMicroRollout`，未开启线上广义 DFS）；真实初始状态/完整旧轴/事件带到该模块的离线驱动（从真实 `BlackMageTracker`/`CombatTimeline`/回放采样并实现 `IBlackMageContinuationPolicy`）未接 Eval/CLI；`ActionDelayMs`/`ReturnDelayMs`/`T2` 由固定输入与事件带提供，非实测 RTT；递归守卫为线程静态（仅离线单线程）；真机角度/RTT/安全边距未验证；无 FRU/M10S 真实回放或收益证据。

## B15b 独立职业实验（黑魔双点）

- **开关与默认**：私有设置 `experiment-double-ley-lines`（默认 `false`），不进入 `ui.Controls`/浮层；`ui.Settings` 因此新增唯一一项默认关闭的实验设置（`ui.Controls.Count==7`、`ui.Presets` 为空不变；`BlackMageCombatRunTests.DualPresetsAndChangelogConfigureHighEndAndDungeonModes` 的 `ui.Settings` 断言由 Lead 更新为允许该唯一实验项，其余断言保留）。事实：`blm.experiment.double_ley_lines_strategy`（`double-anchor-second-ley-lines`/`off`）、`blm.experiment.double_ley_lines_triggers`、`..._hasted_gcds`、`..._saved_ms`。
- **行为**：只改 `LeyLinesRule` 的 `llOpen`；仅当基线 `llOpen == false`、实验开启、非道中且 `TryProveSecondAnchor` 完整证明时才允许在第二锚点开启第二层黑魔纹；首个魔纹、默认行为、手动/脚本 `LeyLinesRequested`/`hold_leylines` 不变；任何证据缺失即回退原规则、不提前消耗第二层充能。
- **证据（缺一即回退）**：① 30 秒双点窗口（第一锚点状态 737 观测起，第二锚点同窗且 `LeyLines` 不活跃）；② 两锚点有效区间：第一锚点 `ExpectedSafeDwellAtCurrentMs ≥ 6000` 且 `UpcomingMoveDeadlineMs` 为 -1 或 ≥6000；第二锚点 `ExpectedSafeDwellAtCurrentMs ≥ 6000`、`UpcomingMoveDeadlineMs`/`TimeUntilMandatoryMoveMs` 为 -1 或 ≥6000；随机先验存在时 `StochasticStationDwellProb ≥ 0.65`；③ 转移/落点证据：`CasterMobility.IsAvailable`、`StationDisplacedDurationMs ≥ 1500`、相对第一锚点实际位移 ≥ 1y、`!Moving`、`!HoldCasts`、`!IsPositionUnsafe`、`IsSettled(frame, 1500)`；④ 每段收益：`validMs = min(dwell, deadlines) - 350ms`，`hastedGcdMs = round(GcdMs * 0.85)`，要求加速 GCD ≥4，`EstimatedSavedMs = usefulGcds*(gcdMs-hastedGcdMs)`，提前退出/过期或不足 4 个加速 GCD 不开启。同帧去重计数、策略/计数事实在同帧 `OnUpdate` 发布，完整证明保存在 `LastProof`。
- **测试**：`CollaborationExperimentTests`（BLM 3 例）覆盖关闭时基线不触发/策略 off/计数 0、开启时完整证据触发 1 次且同帧不重计、9 个负例（第一/第二锚点驻留不足、无实际位移、未停稳防抖、超 30s、机动提示不可用、第二锚点截止过短、随机驻留概率不足、开关关闭）。`BlackMageCombatRunTests` 131/131、B15b 全部回归类保持绿；`b15b-experiments.json` 记录 A-off 0 / B-on 1。
- **边界**：仅离线/合成帧证据，未在 FRU/M10S 真实回放证明收益、无 Eval；默认关闭、**未启用为生产默认、也不宣称实战收益**；真机角度/RTT/安全边距未验证。

## 验证

```powershell
dotnet build acr/src/AEAssist.ACR.BlackMageAI/AEAssist.ACR.BlackMageAI.csproj -c Debug -p:Platform=x64
dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll verify-acr --acr-dir Output/Debug/ACR --acr BlackMageAI --schedules-dir test/AEAssist4.Simulation/Schedules
```
