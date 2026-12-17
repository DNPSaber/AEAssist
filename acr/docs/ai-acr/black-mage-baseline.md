# 黑魔法师 PvE ACR（7.58 国服口径）

`BlackMageAI` 的循环键为 `AEAssist.ACR.BlackMageAI::ai.blm`，按有效等级覆盖 1–100 级，策略包位于 `Output/<配置>/ACR/BlackMageAI/`（`BlackMageAI.dll`）。设置中的「倒计时预读爆炎」（`countdown-pull`）默认启用。

- 无倒计时且双方均未进战时，选中敌人不会主动开怪。目标已进战时由常规循环跟进。
- 倒计时开怪（`BlackMageOpener`）依据帧上实际咏唱时长在零秒前预读 `爆炎`（低等级回退 `火炎`/`冰结`），入战进入星极火 III 并生成 `云砧`。
- 满级单体遵循星极火 III / 灵极冰 III 永久状态循环：`炽炎` 积攒 6 层星极魂 → `耀星` → `悖论`（触发 `火苗`）→ 瞬发 `绝望` → `冰封` → `冰澈` → `悖论` → `火苗`/`爆炎`；通过 `魔泉`（84 级后 100 秒冷却）直接回满魔力并补齐 3 层灵极心、`悖论` 与 `云砧` 续打第二轮星极火爆发。
- `通晓` 随 30 秒天语计时与 `详述` 累积，满层前及时消耗 `异言`（2+ 目标改打 `秽浊`）并在队友高增伤团辅、终战与停手前满层（`EnochianRemainingMs <= NextDowntimeInMs + 5s`）集中倾泻；`黑魔纹`（2 层充能、15% 加速）与 `三连咏唱`（2 层充能）围绕开场、团辅窗、停手前止损及移动瞬发调度（高难/Boss 在充能可于下次爆发开窗 +5s 内回满且处于高蓝/灵极心充足的新火相时自动释放冗余层数，防 `LeyLines` 滞留溢层），`即刻咏唱` 补充移动与星极火双插窗口。
- `云砧` 触发的 `高闪雷` / `高震雷` 遵守时间轴 `DotBlacklist` 与目标存活/停手剩余时间门禁，临近续期（`<= 2.8s`）或移动窗口（`<= 12s`）无损刷新。
- 群体循环在 2 目标顺劈启用 `核爆` + `耀星` + `秽浊` + `高震雷`；3+ 目标使用 `高冰冻` → `玄冰` → `高烈炎` → 双 `核爆` → `耀星`。启用宿主目标选择器（`BlackMageTargeting`）时，按 5 雅尔姆圆形预期总威力自动挑选最密集群落，并遵守排除标记。
- 开启宿主「自动减伤」后，`BlackMageMitigation` 通过 `CasterMitigationQuery.TrySelectAddle` 优先对可达施法源施放 `昏乱`（`Addle`，98 级后 15 秒），冷却或不可达时回退自身 `魔罩`（`Manaward`）。`BlackMageCommands` 注册标准化命令 `mit.party.addle`、`mit.self.manaward` 与 `util.anti_kb`（`沉稳咏唱`）及对应 `CommandSpec` 和热键（`Ctrl+Alt+1..3`）。
- 内置 `BlackMageJobDefinition` 提供 `polyglot`、`umbralIce`、`astralFire`、`umbralHearts`、`astralSoul` 与 `paradox` 时间轴字段及探针输出。

## 策略机制与时间轴感知

- **纯优先级规则链与调试面板**：`BlackMagePackageEntry` 注册 `ResolverLane.Pull`、`ResolverLane.Always`、`ResolverLane.Gcd` 与 `ResolverLane.Ogcd`；`BlackMagePolicy` 通过单帧只读上下文 `BlackMageContext` 聚合量谱、目标与读条约束，分别驱动 `BlackMageGcdRules` 与 `BlackMageOgcdRules` 经 `PriorityChain` 零堆分配求值。独立调试面板 `BlackMageDebugPanel`（`blm.debug`）基于 `AcrDebugMonitor<BlackMageDebugMetrics>` 展示通晓、星极魂、灵极心、火/冰层数、天语计时、触发状态、黑魔纹冷却及最近 24 条决策轨迹。
- **时间轴前瞻与防断读条（`WorldHints`）**：通过 `ICombatRoutinePackageHost` 接入 `ICombatTimeline` 与 `AcrTimelineView`，并同步接入 `RaidBuffQuery.ActiveRemainingMs(..., excludePlayerSource: true)`。`BlackMageContext` 读取 `WorldHints.MaxCastTimeMs`，并在时间轴停手与终战未知时回退读取 `WorldHints.NextDowntimeInMs`，经 `IsCastAllowed` 校验可用读条上限以主动避免硬读条中途被打断；当 `WorldMaxCastTimeMs` 阻塞下发读条法术且无可用瞬发时，`BlackMageOgcdRules` 中的 `TriplecastRule` / `SwiftcastRule` 会主动开启瞬发（`AllowIdleOgcd = true`），否则由 `MovementFallback` 消耗 `异言`/`秽浊`、`悖论`、AF3 `云砧`、`火苗`、`灵极魂` 或 `崩溃`。`NextDowntimeInMs <= 10s` 时保留 `黑魔纹`，无目标停机期间自动转冰并使用 `灵极魂` 补满灵极冰 III、灵极心与魔力。
- **星灵移位待生效护栏与 UI1/UI2 退出**：`BlackMagePolicy.IsTransposeEffectPending` 追踪从灵极冰提交 `Transpose` 后的生效宽限窗（800ms）与 `IceMpPending` 回蓝状态，使 `SingleIce`、`Aoe` 与瞬发规则链在属性切换尚未落定前暂缓常规 GCD 与 `Triplecast`/`Swiftcast` 消耗，而 `Forecast` 仍可前瞻切火后的 `核爆`/`爆炎`。处于灵极冰 I/II（`UmbralIceStacks < 3`）时，`SingleIce` / `Aoe` 优先以 `冰封`（群体为 `高冰冻`/`冰冻`）与 `冰澈`/`玄冰` 补齐 3 层灵极冰、灵极心与魔力后再转火；退出冰阶段时，AoE 与 2 目标顺劈通过 `ShouldAoETranspose` 直接切入星极火 I 打 `核爆` + `耀星`，单体在持有 `火苗` 且完成冰悖论与灵极心后通过 `TransposeFirestarter` 切火打瞬发 `爆炎`。
- **无属性移动起手、战复恢复与异常保护**：处于无属性状态（如移动起手或战复后恢复）时，`Unattributed` 在可站定读条且魔力 `>= 4000` 时以 `爆炎` 切入星极火 III（低蓝转 `冰封`，低等级与 AoE 按解锁降级）；若处于移动或读条受限且尚无瞬发，`unattributedAwaitingInstant` 先由 `TriplecastRule` / `SwiftcastRule` 开启瞬发以直接切入火/冰，仅在均冷却时才落入 `崩溃` 兜底。`BlackMagePolicy` 复用 `MotionStateTracker` 追踪连续静止停稳（四人本小怪 `黑魔纹` 需停稳 `>= 1500ms`）与战斗内失目标防抖（`>= 1500ms` 后才经 `TransposeTargetLost` 转冰）；设置读取与可达性校验统一使用 `SettingQuery.ReadBoolOrDefault`、`DungeonTrashQuery.IsDungeonTrash` 与 `TargetQuery.CanReach`；低蓝星极火（`< 800 MP` 且魔泉冷却）保护 `火苗` 不被低蓝消耗并回转 `冰封` 恢复魔力。
- **Idle oGCD 魔泉接管**：当星极火耗尽魔力（`< 800`）且 `魔泉` 就绪时，经 `ResolverLane.Always`（`AllowIdleOgcd`）与 `IsHoldingForOgcdTransition` 守卫确保不误切 `冰封` 丢失星极火。
- **双模式预设与可选爆发药（`BlackMageSettings`）**：通过 `AddMutation` + `AddPreset` 提供 `preset.high_end`（开启 `countdown-pull` 与 `auto-umbral-soul`，关闭 `dungeon-save-burst`）与 `preset.dungeon`（开启 `countdown-pull`、`auto-umbral-soul` 与 `dungeon-save-burst`，显式关闭 `potion`）；另提供默认关闭的可选开关 `potion`（`"potion"`），开启后在双数分钟黑魔纹/魔泉/团辅对齐窗口（有团辅队友时等待 `InHighBuff || Raid.ExpectedInMs <= 2.5s` 让 `Amplifier` 先行织入，单人场景在黑魔纹/魔泉窗立即织入）经 `BurstPotionGuard.CanUse` 安全织入智力爆发药。
- **7.58 模拟事实校准（`7c62a676`）**：脱战/战内星极火与灵极冰均遵守 `AllowPassiveMpRegen == false`，黑魔纹同步施加 `LeyLinesStatus (737)` 与 `CircleOfPowerStatus (738)`，`UmbralSoul` 接入咏唱速度缩放。

## 基准观测快照（`BlackMageStrategyBenchmarkTests`，Seed 1）

| Scenario | Mode | rPPS | Support Window Share | FlareStarCount | PolyglotOvercapMs | Failed |
|---|---|---:|---:|---:|---:|---:|
| free-390 | reactive | `371.09` | `22.20%` | `11` | `0` | `0` |
| lindwurm | timeline | `375.13` | `25.16%` | `10` | `0` | `0` |
| m1s | timeline | `374.58` | `21.70%` | `15` | `0` | `0` |
| m2s | timeline | `344.92` | `15.40%` | `15` | `1000` | `0` |
| m3s | timeline | `371.51` | `20.63%` | `18` | `0` | `0` |

> `eval-acr --job blm --seeds 1,2,3` 6 场景均值（`v1`）：`rPPS=414.66`（基线 `408.44`，`+6.22` / `+1.52%`），`contrib=180890.1`（`+1784.1` / `+1.00%`），`supp=22.48%`（`+0.32pp`），`failed=0`。
>
> M9S（Enc 101 / `m1s` + `potion=true`）`JobSimDump` 对照：`rPPS=396.43`（基线 `390.71`），`contrib=220472.8`（基线 `217287.8`），`gcdCPM=25.00`（基线 `24.77`），`amplifier` 5/5（100% 团辅覆盖）、`ley-lines` 6/6、`high-thunder` 17/17、`Potion` W1 前移至 GCD 4 团辅内，`failed=0`。

## 验证

```powershell
dotnet build acr/src/AEAssist.ACR.BlackMageAI/AEAssist.ACR.BlackMageAI.csproj -c Debug -p:Platform=x64
dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll verify-acr --acr-dir Output/Debug/ACR --acr BlackMageAI --schedules-dir test/AEAssist4.Simulation/Schedules
```
