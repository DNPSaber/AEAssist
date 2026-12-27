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
- **时间轴前瞻与防断读条（`WorldHints`）**：通过 `ICombatRoutinePackageHost` 接入 `ICombatTimeline` 与 `AcrTimelineView`，并同步接入 `RaidBuffQuery.ActiveRemainingMs(..., excludePlayerSource: true)`。`BlackMageContext` 读取 `WorldHints.MaxCastTimeMs`，并在时间轴停手与终战未知时回退读取 `WorldHints.NextDowntimeInMs`，经 `IsCastAllowed` 校验可用读条上限以主动避免硬读条中途被打断；当 `WorldMaxCastTimeMs` 阻塞下发读条法术且无可用瞬发时，`BlackMageOgcdRules` 中的 `TriplecastRule` / `SwiftcastRule` 会主动开启瞬发（`AllowIdleOgcd = true`），否则由 `MovementFallback` 消耗 `异言`/`秽浊`、`悖论`、AF3 `云砧`、`火苗`、`灵极魂` 或 `崩溃`。`NextDowntimeInMs <= 10s` 时保留 `黑魔纹`，无目标停机期间自动转冰并使用 `灵极魂` 补满灵极冰 III、灵极心与魔力。
- **双向星灵移位待生效护栏与 UI1/UI2 退出**：`BlackMageTrackerSnapshot.IsTransposeEffectPending` 双向追踪 `UI -> AF` 与 `AF -> UI` 提交 `Transpose` 后的生效宽限窗（`1200ms`）与 `IceMpPending` 回蓝状态，确保切火不误回冰且切冰不误发 `AF3 冰封`；`StarSpiritEntryUntilMs` 为星灵进冰提供 4 秒流程宽限。处于灵极冰 I/II（`UmbralIceStacks < 3`）且非迷你冰时，`SingleIce` 优先 `冰封`（升满 UI3）再打 `冰澈`；`CanEnterIceViaTranspose` 额外守卫剩余战斗/停手窗口 `> (EndgameSearchMaxGcds + 2) * GcdMs`，避免终战边界将 UI1 交给 `EndgameRollout`。100 级由 `PrecastInstantBeforeDespair` 在悖论后双插窗口提前开即刻/三连；90–99 级由 `StarSpiritTriplecastSetup` 在悖论窗口开三连使绝望瞬发；66–89 级通过 GCD 排队窗等待 + `AllowIdleOgcd` 在 GCD 就绪时完成星灵移位与三连双插；35–57 级由 `SwiftcastIceBlizzardIII` 用即时 `冰封 III` 替换 `冰结 I`。`TransposeInstantFireIII` 在冰相 III 有瞬发且无火苗时切一档火并瞬发 `爆炎`（1.4 倍）。缺少瞬发时回退为星极火 III 硬读 `冰封 III`，不主动交星灵移位。其余处于灵极冰 I/II（`UmbralIceStacks < 3`）时，`SingleIce` / `Aoe` 优先以 `冰封`（群体为 `高冰冻`/`冰冻`）与 `冰澈`/`玄冰` 补齐 3 层灵极冰、灵极心与魔力后再转火；退出冰阶段时，AoE 与 2 目标顺劈通过 `ShouldAoETranspose` 直接切入星极火 I 打 `核爆` + `耀星`，单体在持有 `火苗` 且完成冰悖论与灵极心后通过 `TransposeFirestarter` 切火打瞬发 `爆炎`。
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
> - `AcrTests` 黑魔全量 **`95/95 PASS`**；`verify-acr --duration-sec=30` **PASS**；`Benchmarks` 实测 `black mage decisions` 为 **`0.00 B/frame`**（100,000 帧 GC `0/0/0`，mean `5.29 µs`，`BlackMageMiniState` 56 B）。

## 验证

```powershell
dotnet build acr/src/AEAssist.ACR.BlackMageAI/AEAssist.ACR.BlackMageAI.csproj -c Debug -p:Platform=x64
dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll verify-acr --acr-dir Output/Debug/ACR --acr BlackMageAI --schedules-dir test/AEAssist4.Simulation/Schedules
```
