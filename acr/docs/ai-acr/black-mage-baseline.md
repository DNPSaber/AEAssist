# 黑魔法师 PvE 基线（国服 7.58）

适用 1–100 级 PvE，按有效等级处理等级同步。循环键 `AEAssist.ACR.BlackMageAI::ai.blm`，策略包位于 `Output/<配置>/ACR/BlackMageAI/`（`BlackMageAI.dll`）。内置 `BlackMageJobDefinition` 暴露 `polyglot`、`umbralIce`、`astralFire`、`umbralHearts`、`astralSoul` 与 `paradox` 六项时间轴与探针字段。

## 核心循环与目标选择

- **倒计时开怪与起手（`BlackMageOpener`）**：设置「倒计时预读爆炎」（`countdown-pull`）默认开启，依据帧上实际咏唱时长在归零前预读 `爆炎`（低等级回退 `火炎`/`冰结`）。无倒计时且双方均未进战时选中敌人不主动开怪；目标已进战时由常规循环跟进。
- **单体循环（1–100 级）**：
  - 满级遵循星极火 III / 灵极冰 III 循环：`炽炎` 积攒 6 层星极魂 → `耀星` → `悖论`（触发 `火苗`）→ 星极火悖论后双插窗提前开启 `即刻咏唱`/`三连咏唱`（`PrecastInstantBeforeDespair`）→ 瞬发 `绝望`；进冰优先经瞬发增益 + `星灵移位` 切 UI1 打瞬发 `冰封`（无瞬发时不硬读 3.5s 冰封）→ `冰澈` → `冰悖论` → `星灵移位` 切 AF1，持 `火苗` 打瞬发 `爆炎`，无 `火苗`（满 3 灵极心）打 `AF1 悖论` 接瞬发 `爆炎`。火末 `魔泉`（84 级起 100s 冷却）余 `1.5–4.5 GCD` 时走迷你冰（`星灵移位(UI1)` → `冰悖论` + 瞬发填充 → `星灵移位(AF1)` → `魔泉`）；火末 `魔泉` 就绪但无织入槽时先打无损瞬发衔接。
  - 等级同步：35–57 级冰相回蓝可用 `即刻咏唱` 打瞬发 `冰封`；66–89 级火相尾用 `三连咏唱` 覆盖 `冰封 III`、`冰澈` 与 `爆炎`（`TransposeInstantFireIII` 覆盖冰相 III 瞬发爆炎出口）；90–99 级在火相尾 `悖论` 窗开启 `三连咏唱` 转星灵进冰；无瞬发时回退星极火 III 硬读 `冰封 III`。
- **通晓、黑魔纹与瞬发调度**：
  - `通晓` 随 30 秒天语计时与 `详述` 累积，满层前消耗 `异言`（2+ 目标打 `秽浊`）；`异言`、`秽浊`、`星灵移位` 与 `崩溃` 经 `RequiresExactActionId` 校验实际解析 ID 与原技能一致，错配时跳过并继续选招（避免第三方宏/连击替换 `星灵移位 -> 灵极魂` 卡死冰相）。临近 2m 团辅且不溢层时保留 `详述`/`通晓` 进爆发，团辅期内先完成出冰进火与 `耀星` 再集中倾泻，并在药水、团辅尾窗、终战与停手前倾泻。
  - `黑魔纹`（2 层充能、15% 加速）允许在 UI3 爆发窗提前铺纹，高难/首领在充能可于下次爆发开窗 +`6.8s` 内回满且处于新火相时自动释放冗余层数；四人本小怪需 `MotionStateTracker` 连续静止 `>= 1500ms` 才落纹，距停手 `<= 10s` 保留。
  - `三连咏唱` 与 `即刻咏唱` 优先分配给 `UI1 冰封`、移动、防充能溢出、高优能力技插槽、团辅尾窗快照、`3.0s` 群体读条与停手/终战短窗抢救。
- **DoT 与群体循环**：
  - `云砧` 触发的 `高闪雷` / `高震雷` 遵守时间轴 `DotBlacklist` 与 `min(TargetAliveMs, NextDowntimeInMs)` 门禁（`HighThunder >= 17.4s`、2+ 目标 `>= 14s`、低等级 `>= 9s`）；2 目标顺劈下若副目标持高残余单体 `高闪雷`（`> 9s`），改对主目标打单体 `高闪雷`。
  - 2 目标顺劈与 100 级 3+ 目标统一走 `耀星` → `星灵移位` → `玄冰` → 填充（`秽浊`/`高震雷`/`悖论`/`玄冰`）→ `星灵移位` → 双 `核爆` → `耀星`（并在 GCD 尾段排队窗内强插 `星灵移位`；火末若当前目标位于怪群边缘但范围内仍有可达多目标中心怪，同样触发 `星灵移位` 进冰，不再跌入单体硬读 `冰封`；低等级回退 `高冰冻`）。启用宿主目标选择器（`BlackMageTargeting`）时按 5m 圆预期总威力选点并遵守排除标记。
- **异常与恢复保护**：常规 GCD 连续被本地拒绝时遵循 `IsGcdRetryDeferred` 短暂让位；无属性状态下可站定且魔力 `>= 4000` 用 `爆炎` 进火（低蓝转 `冰封`），移动/读条受限先开瞬发增益，否则落入 `崩溃`；战斗内失目标经 `MotionStateTracker` 防抖 `>= 1500ms` 后由 `TransposeTargetLost` 转冰；星极火低蓝（`< 800 MP`）且 `魔泉` 就绪时经 `ResolverLane.Always`（`OgcdWeavePolicy.AllowIdle`）接管，无 `魔泉` 时回转 `冰封`；星灵移位与星灵进冰宽限（`1200ms` / `4000ms`）按受理后的冷却启动或量谱证据建立，一次性请求（`LeyLines`/`Retrace`/`BetweenTheLines`）仅在观测到实际使用或窗口过期后释放。

## 架构、微前瞻与停手/需求预算

- **纯优先级与微前瞻（`BlackMagePolicy` + `BlackMageMicroRollout` + `BlackMageTuning`）**：
  - `BlackMagePackageEntry` 注册 `ResolverLane.Pull`、`ResolverLane.Always`、`ResolverLane.Gcd` 与 `ResolverLane.Ogcd`；`BlackMagePolicy` 构建栈上只读 `BlackMageContext`，驱动 `BlackMageGcdRules` 与 `BlackMageOgcdRules`（`PriorityChain.EvaluatePhases`）零堆分配求值。
  - 爆发时钟由 `BlackMageTracker` 嵌入的 `SelfBurstCadenceTracker` 与 `BurstWindowSnapshot` 驱动，支持停手错峰后的 2 分钟爆发自动重锚。
  - `BlackMageMiniState`（56 B `readonly struct`）与 `BlackMageMicroRollout` 提供终战/停手短窗（`<= 6 * GcdMs`）确定性栈上微搜索，配合 **28 维**只读调参结构体 `BlackMageTuning`（接入 `eval-worker` / `optimize-acr --mode param`）。
- **同源停手/读条预算与瞬发需求合并（`BlackMageForecastBudget.cs`）**：
  - `BlackMageDowntimeBudget.Resolve` 每帧解析单一停手/读条预算（时间轴显式窗口、宿主停手预测阶段校验与 `WorldHints` / `MovementPlan` 先过滤单目标/已撤回/不可达阶段，再取较早，未知返回 `long.MaxValue` 哨兵），统一供给 `BlackMageContext.CastLimitMs`、`BlackMageTracker` 与 `BlackMageMicroRollout`。
  - `BlackMageForecastDemand` 合并计划移动需求与随机先验需求（重叠窗口取 `max` 不相加，`rInst = max(scriptReserveMin, min(rMax, mergedDemand))`），仅在随机先验视界 `StochasticWindowHorizonMs > 0`（由求解器有效分支交集或外部先验填充）且覆盖成立时放宽保守门控；未知或撤回后维持保守阻断，不提前用未来停手回复抵扣早期移动需求。
- **v3 受限窗口候选与纯前瞻（`BlackMagePolicy.WindowCandidates.cs`）**：
  - 在 `Gcd:blackmage-gcd` 之前声明 `Gcd:blackmage-gcd-window`（`.WithCandidates` + `.WithOutlook`）；仅在普通战斗且 `CastConstrained` 受限窗口内产出至多 1 项候选，非受限帧返回 0 项交由标准 `Gcd:blackmage-gcd` 处理（`Ogcd` / `Always` / `Pull` 使用标准 `Resolve`）。
  - `BuildOutlook` 为只读纯前瞻：在 `GcdRemainingMs ∈ [0, 500]` 且下发为当前目标可信硬读条时发布 1 步 `OutlookPlan`（`HorizonMs = 500`），不写任何状态或承诺；`OnWindowGcdCandidateAccepted` 仅记录受理事实，待确认状态在 `Observe` 按 `ExecutionHistory` 对账。

## 减伤、命令、设置与离线/实验模块

- **自动减伤与命令**：`BlackMageMitigation` 经 `CasterMitigationQuery.TrySelectAddle` 优先对可达施法源施放 `昏乱`（98 级起 15s），不可用时回退自身 `魔罩`。`BlackMageCommands` 注册 `mit.party.addle`、`mit.self.manaward` 与 `util.anti_kb`（沉稳咏唱）及热键 `Ctrl+Alt+1..3`。
- **面板设置、预设与调试面板（`BlackMageSettings` / `BlackMageDebugPanel`）**：
  - 提供 `countdown-pull`（默认开）、`auto-umbral-soul`（默认开）、`swiftcast-ice-entry`（即刻火转冰，默认关，开启后实战单体火转冰允许直接用 `即刻咏唱` + `星灵移位` → 瞬发 `冰封`）、`potion`（默认关）与双预设 `preset.high_end` / `preset.dungeon`；道中留爆发遵循宿主 `DungeonSaveBurstDisabled`。
  - 独立调试面板 `blm.debug`（`BlackMageDebugPanel`）展示通晓、星极魂、灵极心、火/冰层数、天语计时、黑魔纹冷却与最近 24 条决策轨迹。
- **离线首步续演模块（`BlackMageContinuationEngine`）**：位于 `BlackMageContinuationTypes.cs` / `BlackMageContinuationPolicy.cs` / `BlackMageContinuationEngine.cs`，提供 128 节点硬上限、T/T2 双终点稳定检验与缺对照回退的离线续演评估，**不接入线上 resolver**，由 `BlackMageContinuationTests` 覆盖。
- **默认关闭私有实验（`BlackMageExperiments`）**：私有设置 `experiment-double-ley-lines` 默认 `false`（不进入公开 `ui.Controls` 浮层），开启且满足 30s 双点窗口、两锚点驻留、实际位移/停稳与 ≥ 4 加速 GCD 完整证据时允许第二锚点提前开第二层黑魔纹，证据缺失即回退原规则；发布 `blm.experiment.double_ley_lines_{strategy,triggers,hasted_gcds,saved_ms}` 事实。

## 验证

```powershell
dotnet build acr/src/AEAssist.ACR.BlackMageAI/AEAssist.ACR.BlackMageAI.csproj -c Release -p:Platform=x64
dotnet acr/test/AEAssist4.CombatRoutine.AcrTests/bin/x64/Release/AEAssist4.CombatRoutine.AcrTests.dll -automated -noColor -class AEAssist4.CombatRoutine.Tests.BlackMageCombatRunTests -class AEAssist4.CombatRoutine.Tests.BlackMageForecastBudgetTests -class AEAssist4.CombatRoutine.Tests.BlackMageStrategyBenchmarkTests
dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll verify-acr --acr-dir Output/Release/ACR --acr BlackMageAI
dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll eval-acr --job blm --acr-dir Output/Release/ACR --schedules-dir test/AEAssist4.Simulation/Schedules --seeds 1,2,3
dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll audit-acr --job blm --acr-dir Output/Release/ACR --grid --grid-suite all
```
