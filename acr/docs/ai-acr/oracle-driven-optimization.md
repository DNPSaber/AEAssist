# 1~3 层预言机驱动 ACR 策略推导与 Route A/B 闭环优化体系

本文档定义面向 AEAssist4 全 23 个纯优先级 ACR 包的「离线双源预言机求解 → 栈上确定性微前瞻 → 多维网格证伪（CEGIS）→ `eval-worker` / `optimize-acr` Route A/B 闭环优化」策略体系，并汇总武僧（`MonkAI`）与黑魔法师（`BlackMageAI`）实证读数。第 1~3 层、离线工具链加速引擎（`--workers` / `eval-worker` / `optimize-acr`）、Route A（残差规则提升）与 Route B（微前瞻参数寻优）均已落地并交付上线读数；早先探索的第 4 层全量 CART 蒸馏（`distill-acr` / `*DistilledRules.g.cs` / `use-distilled-dps`）及自动 CART 残差挖掘因长视界泛化与过拟合问题已退场移除（详见 [negative-results.md](negative-results.md)）。

---

## 一、体系定位与运行时 / 离线边界

沿用 [negative-results.md](negative-results.md) 的架构界线：在 60fps 在线执行路径中引入状态树规划器（~7 KB 帧投影）或在线搜索会破坏零堆分配约束并引入复杂的账本一致性风险；连续权重黑盒搜参则易受代理指标塑形与机制边界噪声干扰。

本体系将「全局长视界最优解发现、反事实收益归因与多维边界证伪」全部后移至离线工具链，在线决策热路径始终收敛为 `PriorityChain` + 栈上紧凑微前瞻：

| 层次 | 运行域 | 核心载体 | 职责与边界 | 落地状态 |
|---|---|---|---|---|
| 第 1 层 | 离线 | `AcrOracleSolver`、`FflogsJobAuditLoader`、`AuditAcrCommand`（`audit-acr`） | 模型驱动长视界上界求解（含中间剪枝残留资源启发式）、FFLogs 共识与结构不变量审计、真实 ACR 策略续演反事实归因、`--workers` 多进程并发 | 已落地 |
| 第 2 层 | 在线热路径 | `<Job>MiniState`（`<= 64 B`）、`<Job>MicroRollout`、`BurstWindowSnapshot` / `SelfBurstCadence`、`*Tuning` | `0.00 B/frame` 栈上 `K <= 6` 步直线/终战微搜索、实时 `GcdMs` 无量纲尺度、统一爆发窗快照与栈上只读调参向量 | 已落地（`MonkAI`、`BlackMageAI`、`PictomancerAI`、`NinjaAI`） |
| 第 3 层 | 离线 | `AuditAcrCommand.RunGridFalsifier`（`audit-acr --grid`）、`AcrStressFixtures` | 5 维 19 格扰动网格（`--grid-suite default`）+ 4 格高难压力扩展（长移动/±5s 漂移/Add 斩杀/近战拉远，`--grid-suite stress\|all`）与 `eval-acr` / `Benchmarks` 回归闭环 | 已落地 |
| Route A/B 闭环优化 | 离线筛选 + 在线零分配规则 | `AcrOptimizationRegistry`、`EvalWorkerCommand`、`OptimizeAcrCommand`、`*ResidualRules.g.cs`、`<Job>Tuning` | 覆盖全 23 职业的免重编译单进程评估器（`eval-worker --suite fast\|full\|grid-full\|stress`）、约定式反射发现、Agent 诊断 + Route A/B 寻优闭环 | 已落地 |

---

## 二、第 1 层：离线双源预言机与反事实首分歧归因（`audit-acr`）

第 1 层由 [AcrOracleSolver.cs](../../tools/AEAssist4.Timeline.Validator/Validation/AcrOracleSolver.cs)、[FflogsJobAuditLoader.cs](../../tools/AEAssist4.Timeline.Validator/Validation/FflogsJobAuditLoader.cs) 与 [AuditAcrCommand.cs](../../tools/AEAssist4.Timeline.Validator/Validation/AuditAcrCommand.cs) 实现，通过「模型物理上界」与「高玩实战共识」双源对照定位纯优先级策略的结构性损失。

### 1. 模型驱动预言机（`AcrOracleSolver`）

- **纯模拟世界求解**：直接基于 `JobCatalog`（`src/AEAssist4.Jobs/`）与 `SimulatedCombatWorld` 构建无宿主开销的模拟环境（束搜索期 `RecordDiagnostics = false`，终局确定序列重放时开启以输出 `UseLog`），面板（`RealisticLevel100Stats = (3100, 2100, 2000)`）、默认 4 人小队（`BuildParty`）及时间轴口径与 `eval-acr` 保持同源。
- **事件驱动分层束搜索（`Solve`）**：按 `SliceDurationMs = 2_500ms` 切片推进，`MaxWeavesPerGcd = 2`，默认时域 `HorizonMs = 150_000`、束宽 `BeamWidth = 96`。每个决策点经 `AdvanceToNextDecision` 跃迁至下一个 GCD 就绪或插槽时刻，避免固定步长空转。
- **非支配候选动作集（`CollectCandidates`）**：过滤非进攻型减伤/治疗/位移技能（`ExcludedNonOffensiveKeys`）、单目标模式下被严格支配的群攻技能（`SingleTargetDominatedAoeKeys`）及战斗中零威力整备动作（`CombatZeroPotencyDowntimeOnlyGcds`）；保留可触发跨周期高收益状态转移的特殊候选（如黑魔单体下的 `flare` 以推进 6 层星极魂接 `flare-star`、短窗口长 CD 等待 `SuggestGcdWaitMs <= 1_200ms`、停手期间自身整备 GCD 与跳过停手 `OpWait`）。
- **分层状态桶、中间剪枝启发式与无塑形终局目标**：`ComputeBucketKey` 将核心量谱、关键战略 Buff 掩码（`IsStrategicBuffStatus`）与长 CD/爆发药就绪掩码哈希为桶键，由 `SelectStratifiedBeam` 跨桶轮选；切片中间剪枝阶段通过 `ComputeResidualResourceHeuristic` 计算 `OpNode.TieBreakScore`（仅用于量化分桶内部 `list.Sort` 平局裁决：黑魔按战斗剩余比例渐隐折算未消费 `AstralSoulStacks` / `PolyglotStacks` / `Firestarter`，武僧折算未消费 `BeastChakra` / `FiresReply` / `WindsReply` / `PerfectBalance`，由 `fade = Math.Min(1.0, remainingMs / 15_000.0)` 随终战归零），使黑魔 `free-390` Oracle 上界由 `398.89` 提升至 **`403.94 rPPS`**；终局在 `horizonMs` 处仍严格按无塑形真实期望贡献 `TotalExpectedDamage + PartyBuffDamage + RemainingDotExpectedDamage` 选出最优动作序列（`OracleSolveResult`）。

### 2. 数据驱动预言机（`FflogsJobAuditLoader`）

- **样本解析**：自动扫描 `artifacts/fflogs/rotation-diff/<job>-enc101/raw-r*.json`（或 `--fflogs-dir` 指定目录）中前排玩家的 `cast` 事件序列，经 `BuildActionKeyMap` 映射至标准 `ActionKey`。
- **起手共识与编辑距离**：提取前 12 个动作构建共识起手序列（`ConsensusOpener`），与 ACR 实测前 12 技能计算 `OpenerEditDistance`（Levenshtein 编辑距离，门禁 `<= 6`）及全时域 `GcdCastsPerMin`（门禁 `>= FFLogs 中位数 * 85%`）。
- **职业结构不变量（`EvaluateInvariants`）**：
  - **武僧（`JobId.Monk`）**：`MaxPbPerRofWindow`（`<= 1.0`，禁止单红莲极意内双开震脚）、`MeanPbPerRofWindow`（`<= 1.35`）、`OpenerPbBeforeGcd3Rate`（`>= 1.0`）、`BlitzCasts150s`（`>= 中位数 - 1.0`）、`CoreOpenerEditDistance`（`<= 5`，剔除 `thunderclap` 与 `potion` 后对比 12 技能核心起手骨架）。
  - **黑魔法师（`JobId.BlackMage`）**：`OpenerFlareStarCount42s`（`>= 中位数`，开场 42s 内双耀星）、`OpenerLeyLinesTimeMs`（`<= 8000ms`）、`OpenerAmplifierTimeMs`（`<= 6000ms`）、`OpenerTriplecastTimeMs`（`<= 8000ms`）、`XenoglossyIn2mShare`（`>= 0.25`）。

### 3. 真实 ACR 策略反事实归因（`AnalyzeDivergences`）

`AuditAcrCommand` 通过 `ResolverTracingProxy` 拦截每帧决策并提取调试环（`DecisionTraceRing`）中的精确 `RuleId` 与执行序号 `ExecuteSeq`（`MatchRuleAndSeq` 在 `4_500ms` 窗内对齐长读条），将 ACR 轨迹与 Oracle 序列按 GCD 索引（`<= 4_000ms` 窗口）及漏插进攻型 oGCD/爆发药（锚定前序 GCD `+ 600ms` 记为 `<pass-weave>` / `<no-ogcd>`）对齐生成候选分歧点；基准模拟每 `100ms` 记录真实无舍入累计期望贡献 `ContributionTimeline`（`TotalExpectedDamage + PartyBuffDamage + RemainingDotExpectedDamage`）。

对每处候选分歧点，构造 `ForcedOverrideSpec` 并执行**真实 ACR 策略反事实续演（Real ACR Policy Rollout，`RunAcrSimulation(..., forcedOverride)`）**：
1. 从 `0ms` 重新运行同一真实 ACR 模拟至 `windowEndMs = min(horizonMs, ceil100(TimestampMs + 60_000))`，保证分歧前状态与世界时钟完全一致；
2. 在目标 `TargetExecuteSeq`（GCD 分歧）或 `[AtMs - 500, AtMs + 1_500]` 首个可用插槽帧（oGCD/爆发药漏插）经 `TryBuildOverrideIntent` 校验 `FrameQuery.Action`（`Availability.Available`、`IsUnlocked`、`IsUsable`、`IsResourceSufficient != false`）与 `_world.CheckActionRange` 射程合法性后，单次注入 `IntentBuild.Gcd` / `IntentBuild.Ogcd` / `IntentBuild.Potion`；
3. 注入后交还真实 ACR 策略自行续演至 `windowEndMs`（最长 `60_000ms`），与基准 `ContributionTimeline[windowEndMs]` 做 60s 同窗对照并折算为增量速率 `CounterfactualDeltaRpps`；该机制由真实策略完成后续决策，消除独立窄束搜索剪枝与动作分布偏差导致的假阳性收益，且在未能注入（`[not-ready]`）、注入后导致失败数上升（`[rejected]`，`FailedActions > baselineFailed`）或序列未匹配（`[unmatched-seq]`）时由合法性/拒收保护回落为 `0.00`；
4. 按 `CounterfactualDeltaRpps` 降序输出 Top-5 `DivergenceBlameEntry`：`(TimestampMs, AcrActionKey, AcrRuleId, OracleActionKey, CounterfactualDeltaRpps, StateSummary)`。

### 4. `audit-acr` CLI 用法

```powershell
dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll audit-acr `
  --job <job> `
  [--acr-dir Output/Release/ACR] `
  [--schedules-dir test/AEAssist4.Simulation/Schedules] `
  [--fflogs-dir artifacts/fflogs/rotation-diff] `
  [--scenario free-390|m1s] `
  [--horizon-sec 150] `
  [--beam-width 96] `
  [--potion true|false] `
  [--grid] `
  [--grid-suite default|stress|all] `
  [--workers <N>] `
  [--setting <key>=<value>] `
  [--json artifacts/acr-eval/<job>-audit.json] `
  [--markdown artifacts/acr-eval/<job>-audit.md]
```

| 参数 | 默认值 | 说明 |
|---|---|---|
| `--job` | 必填 | 职业简写或全称（支持全 23 职业，如 `mnk`、`blm`、`bard`、`pct` 等） |
| `--scenario` | `free-390` | 审计基准场景（`free-390` 反应式木桩或 `m1s` 时间轴；亦支持 `m2s`/`m3s`/`m4s1`/`m4s2`/`lindwurm`） |
| `--horizon-sec` | `150` | Layer 1 模拟与束搜索审计时域（秒） |
| `--beam-width` | `96` | `AcrOracleSolver` 分层束搜索宽度 |
| `--potion` | `true` | 是否启用爆发药（`true`/`false`） |
| `--grid` | 关闭 | 启用第 3 层多维网格证伪扫描（配合 `--grid-suite default\|stress\|all`） |
| `--workers` | `1` | 多进程并发度（`--grid` 下子进程按网格块分片执行并聚合，`eval-acr` 同样支持 `--workers <N>` 按场景分片） |
| `--setting` | 可选 | 覆写 ACR 设置项（`<key>=<value>`，可重复传入） |
| `--json` / `--markdown` | 可选 | 输出完整 `AcrAuditReport` JSON 与可读 Markdown 报告 |

---

## 三、第 2 层：栈上零分配确定性微前瞻与 `GcdMs` 无量纲化

当第 1 层或第 3 层暴露出「单帧快照无法直接看清未来 2~5 个 GCD 因果链（资源溢出、爆发尾窗落空、短窗收尾路线选择）」的问题时，在对应职业包内实现第 2 层栈上微前瞻，替代手写硬编码毫秒常数或重型树搜索。

### 1. 值类型快照与推演约束

- **紧凑值类型 `<Job>MiniState`**：声明为 `readonly struct`（推荐 `[StructLayout(LayoutKind.Sequential)]` 与位标志压缩），总尺寸严格 **`<= 64 B`**，仅在栈上按 `in` 只读引用传递，保证在 `AEAssist4.CombatRoutine.Benchmarks` 下维持 **`0.00 B/frame`**。
- **有限步确定性推演（`K <= 5`）**：推演逻辑为纯静态无副作用方法（`static class <Job>MicroRollout`），只基于当前帧资源、冷却、咏唱时间与剩余窗口做直线因果推进（如扣减即将过期的回应技 GCD、推演星极魂/查克拉/MP 消耗路径），不做分支搜索或堆集合分配。

### 2. `GcdMs` 无量纲时间准则

策略中所有与技能周期耦合的时间窗口（起手爆发延迟、预开爆发提前量、充能防溢出裕度、团辅/DoT/ Trigger 抢救窗口、停手与终战倾泻预算），均以帧上实时 `GcdMs`（经 `ExecutionWindow.GcdDurationMs` 与 `黑魔纹` 等加速状态缩放后的当前有效 GCD）的无量纲倍数表达，消除裸毫秒常数在技速/咏速变化或加速 Buff 下的临界翻转。

### 3. 统一爆发窗快照与自身节奏追踪准则（`BurstWindowSnapshot` / `SelfBurstCadence`）

策略决策规则禁止基于绝对战斗经过时间（`CombatElapsedMs`、`TimelineNowMs` 或 `CombatElapsedMs % 120_000`）以及硬编码起手切分（如 `IsOpening`、`OpenerBurstDelay`）来判定起手或 2 分钟爆发窗（仅单人高难 / 木桩讨伐战 `1191` 虚拟练习除外）。所有爆发窗判断统一由 [BurstWindowSnapshot.cs](../../src/AEAssist4.ACR.Common/BurstWindowSnapshot.cs) 与 [SelfBurstCadence.cs](../../src/AEAssist4.ACR.Common/SelfBurstCadence.cs) 提供零堆分配只读快照与标量追踪器：

- **两源分层读数（`BurstWindowSnapshot.Read`）**：
  1. **来源 1（时间轴权威窗：`BurstSource.Timeline`）**：当 `AcrTimelineView.ReadBurstState(timelineNowMs)` 存在爆发窗时（支持脚本实时阶段推送 `ICombatTimeline.BurstState` 与静态 `TimelineSchedule.BurstWindows`），直接返回 `TimelineBurstPolicy`（`Allowed`/`Forbidden`）、`TimelineWindowRemainingMs`、`NextTimelineBurstInMs`、`SinceBurstStartMs` 与 `UntilNextBurstMs`，`Forbidden` 时硬拦截爆发并无视队友误开团辅；`TimelineSettleDelayMs` / `MinSettledWindowMs` 支持延迟开窗（如机工提前野火）；
  2. **来源 2（自身核心爆发节奏 + 当前帧瞬时团辅：`BurstSource.SelfCadence`）**：无时间轴爆发窗时，由 `SelfBurstCadenceTracker.ObserveOwnBurst` 在自身核心爆发（或预开动作）上升沿按不应期（默认 `refractoryMs = 30_000`）记录起手时刻与 `OwnBurstCount`（同步校验 60s 职业奇偶交替），结合当前帧瞬时团辅 `RaidBuffQuery.ActiveRemainingMs`、自身主爆发 CD 剩余时长与可选 `OwnBurstLeadDelayMs` 计算爆发窗，在 Boss 停手错峰或野队乱轴后零取模自适应。
- **语义化判定**：规则层通过 `BurstWindowSnapshot.IsWithinBurstWindow(postStartMs, preStartMs)` / `IsWithinPostBurstWindow` / `ExpectedWithin` / `CanCarry` 替代相位取模；`CombatElapsedMs` / `TimelineNowMs` 仅用于 `Timeline.*` 查询与 `BurstWindowSnapshot.Read` 时间轴输入。`MonkTracker` / `BlackMageTracker` 等跨帧追踪器嵌入 `SelfBurstCadenceTracker` 并经各自 `*Context` 向规则层暴露统一 `BurstWindowSnapshot`。

### 4. 标准范式参考

| 职业包 | 值快照与推演类 | 核心推演原语与无量纲用法 |
|---|---|---|
| 武僧 [MonkMicroRollout.cs](../../src/AEAssist.ACR.MonkAI/MonkMicroRollout.cs) | `MonkMiniState`（40 B） / `MonkMicroRollout` | `CanCompleteBlitzInsideRof`（扣除迫近 `乾坤斗气弹`/`绝空拳` 后推演 `3 - BeastChakraCount` GCD 必杀技是否仍在 `红莲极意` 内）、`CanHoldForNextRofWithoutOvercap`（推演下轮红莲前震脚充能溢出与停手/终战余量）、`ComputeOptimalPbPreBurstLeadMs`（`((2 * remainingPbGcds - 1) * GcdMs) / 2` 无量纲预开提前量） |
| 黑魔法师 [BlackMageMicroRollout.cs](../../src/AEAssist.ACR.BlackMageAI/BlackMageMicroRollout.cs) | `BlackMageMiniState`（40 B） / `BlackMageMicroRollout` | `ShouldUseFlareToCompleteFlareStar`（Lv100 星极火 3..5 层星极魂时按 AF3 折算威力与均摊 `515/GCD` 在 `SimulateNormalRoute` 下对比 `炽炎/悖论/绝望` 与 `核爆 -> 耀星` 路线）、`ShouldPreferParadoxForBuffExpiry`（团辅尾 1 GCD 抢打 `悖论` 且扣除 `GcdRemainingMs` 并守卫 `!InstantReady` 与不丢 `耀星`）、`CanFitCastBeforeWindowEnd` / `ShouldUseInstantFinisherForWindowEnd` / `EstimateUsefulFireGcdsRemaining`（`GcdMs` 缩放停手与黑魔纹火相评估） |

---

## 四、第 3 层：反例引导多维网格证伪闭环（CEGIS，`audit-acr --grid`）

`AuditAcrCommand.RunGridFalsifier`（`--grid` 开关）对目标 ACR 扫描跨越五个正交维度的 **19 个测试单元（Grid Cells）**，专门捕获在单一默认木桩下隐藏的边界死锁、等级同步缺失、速度失配、远程断档、停手错峰爆发偏移与移动读条退化。

### 1. 五维扰动网格（19 格）与门禁不变量

| 维度 | 覆盖切片 | 对应 CellId |
|---|---|---|
| 速度档位 | 默认面板、+1200 SkS/SpS、+2000 SkS/SpS | `free-lv100-default`、`free-lv100-speed1200`、`free-lv100-speed2000`、`m1s-lv100-speed1200` |
| 起手与时间轴偏移 | 战斗中直接接手（`in-combat`）、5s 倒计时开怪（`countdown-5s`）、`m1s`/`m2s` 时间轴 | `free-lv100-countdown5s`、`m1s-lv100-default`、`m2s-lv100-timeline` |
| 停手、错峰爆发、移动与远程工况 | 68s–75s / 108s–116s 不可选中、95s–130s（35s 停手将 2 分钟爆发顺延至 ~155s，`DurationMs = 190_000`、`MinUptime = 0.72`）、25–37s 与 85–97s 拉远至 6.0y 后返近战（`ranged-6y`）、每 22s 注入 2.5s 移动窗（`moving-windows`） | `free-lv100-dt-68-75`、`free-lv100-dt-108-116`、`free-lv100-shifted-burst`、`free-lv100-ranged6y`、`free-lv100-moving` |
| 药水与目标数配置 | 无爆发药（`no-potion`）、单目标、`m2s` 双目标（200s）、3 目标 AoE（120s） | `free-lv100-nopotion`、`m2s-lv100-timeline`、`aoe-3target-lv100` |
| 等级切片 | Lv50 / Lv60 / Lv70 / Lv80 / Lv90（90s 时域）与 Lv100（120s–200s 时域） | `free-lv50-default`、`free-lv60-default`、`free-lv70-default`、`free-lv80-default`、`free-lv90-default` |

其中在原 12 格基础上先后扩展的 7 个专项工况格为：`free-lv100-nopotion`、`free-lv100-ranged6y`、`free-lv100-moving`、`m2s-lv100-timeline`、`aoe-3target-lv100`、`free-lv60-default`、`free-lv100-shifted-burst`。

每个单元强制核验三类通用不变量与职业领域不变量（`EvaluateGridCellInvariants`）：
- **零失败提交**：`FailedActions == 0`。
- **GCD 活跃度下限**：`GcdUptime >= MinUptime`（常规 Lv90/100 `0.85`；`moving-windows` 与 Lv60/70/80 `0.82`；Lv50、`m1s`、常规停手切片与 `ranged-6y` `0.78`；`free-lv100-shifted-burst` `0.72`；`m2s` 双目标位移轴 `0.65`）。
- **防长时停转**：非长距豁免格 `MaxActiveGcdGapMs <= 10_000ms`（剔除不可选中强制停手后，活跃期内连续 GCD 最大间隔超过 10s 即报 `ResourceOrRotationStallMaxGapMs`）。
- **武僧领域不变量**：检测远程斗气满溢停滞 `RangedChakraStallMs`（目标可选中、碰撞箱距离 `(3.2f, 9.8f]`、`Chakra >= 5` 且无动作连续停滞 `> 4_000ms` 报 `RangedChakraStallMs=<ms>`）；`Lv60` 校验 `perfect-balance >= 1` 与必杀技 `>= 1`（`Lv50` 校验 `perfect-balance >= 1` 与 `dragon-kick >= 1`；`Lv70+` 与 `Lv100` 校验对应红莲/义结金兰/震脚/必杀/绝空拳次数）。
- **黑魔领域不变量**：Lv100 单目标格检测早交 `flare` 计数 `PrematureSingleTargetFlareCount`（施放 `flare` 前 `AstralSoulStacks <= 3 && PlayerMp >= nextFireIvCost + 800`，`> 0` 报 `PrematureSingleTargetFlare=<count>`）；`Lv60` 校验 `fire-iv >= 2`、`blizzard-iii >= 1`、`ley-lines >= 1`；`aoe-3target` 校验 `flare >= 2`、`flare-star >= 2` 且兼容 `xenoglossy + foul >= 2` 与 `high-thunder + high-thunder-ii >= 2`。

### 2. 标准 CEGIS 迭代闭环

1. **证伪与归因**：执行 `audit-acr --job <job> --scenario free-390 --grid` 与 `--scenario m1s`，收集 Grid 违规单元（`FailureCellIds`）、FFLogs 结构不变量失败项与 Top-5 高后悔分歧（`DeltaRpps`）。
2. **规则或微前瞻精炼**：针对具体反例格修复等级门禁/停手守卫/远程通道，或在第 2 层 `<Job>MicroRollout` 中将硬编码时间窗转为 `GcdMs` 无量纲因果推演；对因起始条件差异或强测试契约而保留稳健对齐的分歧项，在单测与基线文档中显式留存依据。
3. **三端回归门禁**：每次迭代后依次执行 [strategy-optimization-playbook.md](strategy-optimization-playbook.md) 规定的 `eval-acr --compare ... --fail-below-baseline`、`audit-acr --grid`（全 19 格 `PASS`）、`AEAssist4.CombatRoutine.AcrTests.dll` 全绿与 `AEAssist4.CombatRoutine.Benchmarks.dll` 全 40 档 `<= 64 B/frame` 验证。

---

## 五、离线加速与闭环优化工具链（`eval-worker` / `optimize-acr`）

为支撑无需重编译的策略探索与严格回归门禁，工具链在 L1–L3 之外提供三项离线提速与闭环优化原语（Release x64 实测）：

### 1. 离线加速原语

| 工具 / 机制 | 关键参数 / 实现 | 实测耗时与加速效果 |
|---|---|---|
| 多进程分片（`--workers N`） | `EvalAcrCommand` 按场景分片、`AuditAcrCommand --grid` 按网格块分片启动子进程合并报告（支持 `--suite`/`--grid-suite`） | `eval-acr --workers 4` 约 **`4.5s`**、`audit-acr --grid --workers 4` 约 **`23.1s`** |
| 免重编译评估器（`eval-worker`） | 经 `AcrOptimizationRegistry` 反射发现 `<Job>Tuning.SetValues` / `<Job>ResidualOverride.SetCandidateRules`，支持全 23 职业与 `--suite fast\|full\|grid-full\|stress` | `fast`（4 场景 + 2 格网格守卫）仅 **`2.9s`** |
| 统一闭环优化（`optimize-acr`） | `--mode residual`（Route A 残差提升，**需显式指定 `--candidates <path.json>`**，支持全职业 `<Job>ResidualRules.g.cs` 生成）与 `--mode param`（Route B 坐标模式 + `(1+λ)` 演化搜参，配合 `--param-spec <path.json>`） | 并行 `eval-worker --suite fast` 快筛，严选后以 `full` + `grid-full` 单调门禁接收 |

### 2. `eval-worker` 与 `optimize-acr` CLI 用法

```powershell
dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll eval-worker `
  --job <job> --acr-dir Output/Release/ACR --suite <fast|full|grid-full|stress> `
  [--tuning-json <path.json>] [--residual-json <path.json>] [--setting <key>=<value>] [--out <path.json>]

dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll optimize-acr `
  --job <job> --mode <residual|param> --acr-dir Output/Release/ACR [--workers <N>] `
  [--rounds <N>] [--population <N>] [--candidates <path.json>] [--param-spec <path.json>] `
  [--emit-cs <path>] [--json <out.json>] [--markdown <out.md>]
```

> 使用 `--mode residual` 时必须通过 `--candidates <path.json>` 提供由 Agent 基于 `audit-acr` 分歧与网格反例诊断产出的结构化候选规则集；任意新职业只要按 `AcrOptimizationRegistry` 约定暴露 `internal <Job>Tuning`（静态 `SetValues(double[])` + 可选 `ParameterNames`/`DefaultValues`）或 `internal <Job>ResidualOverride`（静态 `SetCandidateRules`、`GcdFeatureNames`/`OgcdFeatureNames`、`ResolveLaneAndActionCode`）即可零硬编码接入离线寻优工具链。早先的自动 CART 残差挖掘因对 `fast` 筛选集过拟合已移除。

### 3. 高难压力扩展套件（`--suite stress` / `--grid-suite stress`）

在不改变默认 6 场景与 19 格基线的前提下，`AcrStressFixtures` 提供 4 类专项高难压力靶子以暴露长移动断档、团辅漂移脱节、低血量 Add 切目标与近战拉远空转：

- `stress-long-move`（240s，4 段 10s 连续移动窗 `[22s..32s)` / `[78s..88s)` / `[134s..144s)` / `[190s..200s)`，`stress-lv100-long-move` 下限 `0.68`）；
- `stress-buff-drift`（390s / 270s，队友团辅相对 120s 周期在 `120s`(-5s) / `250s`(+5s) / `365s`(-5s) 漂移并通过真实队友团辅状态可观测，`stress-lv100-buff-drift` 下限 `0.85`）；
- `stress-add-execute`（240s，Boss + 周期性低血量 Add 30s/105s/180s 刷新，HP 线性 35%→3%，死后自动切回 Boss，`stress-lv100-add-execute` 下限 `0.82`）；
- `stress-melee-disengage`（240s，周期性被迫远离 Boss 8y–15y，`stress-lv100-melee-disengage` 下限 `0.65`）。

---

## 六、Route A 与 Route B 闭环优化及实证读数

基于完整 L1–L3 确定性骨架，现行优化按职业特性分化为两条零分配闭环路径：

1. **Route A（单调残差规则提升，武僧 `MonkAI` 试点）**：完整保留 L1–L3 确定性与微前瞻骨架，由 Agent 诊断反事实分歧与网格反例并构造候选 JSON，通过 `OptimizeAcrCommand`（`--mode residual --candidates <path.json>`）与 `MonkResidualOverride` 注入，在全量 `eval-acr`（6 场景 × 3 种子）、`19/19 GRID` 与全量 `AcrTests` 严格门禁下筛选 `override` 与 `suppress-ogcd` 规则，最终固化为零分配 [MonkResidualRules.g.cs](../../src/AEAssist.ACR.MonkAI/MonkResidualRules.g.cs)（2 条震脚残差规则）。武僧 `eval-acr` 6 场景均值由 `427.57` 提升至 **`429.98 rPPS`**（较原始基线 `385.57` **`+44.41 rPPS / +11.52%`**，`contrib=192736.6`，`supp=27.26%`），`free-390` 审计达 **`467.36 rPPS`**（vs Oracle `462.39`，`gap=-1.38%`），`19/19 GRID` 全通，热路径维持 **`0.00 B/frame`**。
2. **Route B（参数化微前瞻直接寻优 + 结构精炼，黑魔法师 `BlackMageAI` 试点）**：将微前瞻与阈值抽离为 18 维栈上只读结构体 `BlackMageTuning`（零堆分配），先完成 5 项结构精炼（高难 null-`IsBoss` 目标团辅/爆发药识别 `ResolveEffectiveRaidBurst` / `IsBossOrHighEndTarget`、移除 AF3 `悖论` 抢打导致的低蓝退化 `核爆` 分支、修复 `LeyLinesRule` 末轮爆发后 `NextBurstStartInMs == long.MaxValue` 加法溢出、停手/终战短窗 `NeedsWindowEndInstant` 瞬发抢救与多枚 `通晓` 终战倾泻），再以 `optimize-acr --mode param` 交替执行坐标模式搜索（步长衰减 `*= 0.6`）与 `(1+λ)` 演化搜索。黑魔 `eval-acr` 6 场景均值由 `414.88` 提升至 **`415.56 rPPS`**（较原始基线 `408.44` **`+7.12 rPPS / +1.74%`**，`contrib=181436.1`，`supp=23.09%`），`19/19 GRID` 全通、`FFLogs 7/7`、`m2s` 180s 审计由 `384.53` 大幅提升至 **`399.47 rPPS`**（`+14.94 rPPS`、`FFLogs 6/7 -> 7/7`），热路径维持 **`0.00 B/frame`**。
3. **跨职业推广（Phase 3 Batch 1–2 + Phase 4 全收口）**：沿同一套零分配 `MiniState`（≤ 64 B）与 `Tuning` / `ResidualOverride` 契约完成 Phase 3（`PCT` 22 维 `383.16 rPPS`、`NIN` `427.94 rPPS`、`MNK` `429.98 rPPS`、`BLM` `415.56 rPPS`；`VPR` `485.16`、`RPR` `465.93`、`SAM` `500.17`、`RDM` `384.74`、`SMN` `400.06`）与 Phase 4 定点补强（Route B：`DNC` 16 维 `308.40 -> 309.84 rPPS` / `stress 272.12`、`MCH` 16 维 `317.40` / `stress 290.77`、`DcCmOvercapMs` `-1900ms`；Route A：`WAR` 34/34 特征 `372.74 -> 373.23`、`OnslaughtOvercapMs` `-29,500ms`、`DRK` 30/35 特征 `355.01 -> 356.22`、`m2s +7.25`），`DRG`/`PLD`/`GNB`/`BARD` 与 6 个 P3 职业经 `23/23 GRID` 安全复核保持轻量或纯安全门禁，全仓 23 职业达成 **`23/23 GRID PASS`** 与 **`0.00 B/frame`**。

### 1. 横向实证读数（武僧 & 黑魔）

以下读数均采集自 `Release` x64 构建下的离线模拟（`audit-acr` `horizon = 150s`、`beam = 96`、`potion = true`；`eval-acr` 6 场景 × 3 种子均值；`AEAssist4.CombatRoutine.Benchmarks` 100,000 帧测量）：

| 职业 | 口径 / 指标 | Oracle (`beam=96`, `free-390`) | 当前生产默认（L1–L3 + 相对爆发时钟 + Route A/B） |
|---|---|---:|---:|
| 武僧（`mnk`） | `eval-acr` 6 场景均值 | — | **`429.98 rPPS`**（较原始基线 `385.57` **`+11.52%`**，`192736.6` 贡献，`27.26%` 团辅，`0` 失败） |
| 武僧（`mnk`） | `audit-acr`（`free-390`, 150s） | `462.39 rPPS`（`77030.3` 贡献） | **`467.36 rPPS`**（`78091.9` 贡献，Gap `-1.38%`，`0` 失败） |
| 武僧（`mnk`） | `audit-acr --grid` | — | **`19/19 PASS`**（`minRpps=234.01`，`minUptime=99.9%`，`0` 失败） |
| 黑魔（`blm`） | `eval-acr` 6 场景均值 | — | **`415.56 rPPS`**（较原始基线 `408.44` **`+1.74%`**，`181436.1` 贡献，`23.09%` 团辅，`0` 失败） |
| 黑魔（`blm`） | `audit-acr`（`free-390`, 150s） | `403.94 rPPS` | **`409.59 rPPS`**（`66230.0` 贡献，Gap `-0.41%`，`0` 失败） |
| 黑魔（`blm`） | `audit-acr`（`m2s`, 180s） / FFLogs / `--grid` | — | `m2s` **`399.47 rPPS`**（`+14.94`）；FFLogs **`7/7 PASS`**；**`19/19 PASS`**（`minRpps=156.66`，`minUptime=97.2%`） |

### 2. 武僧（`AEAssist.ACR.MonkAI`）实现要点

详见 [monk-baseline.md](monk-baseline.md)、[MonkMicroRollout.cs](../../src/AEAssist.ACR.MonkAI/MonkMicroRollout.cs) 与 [MonkResidualRules.g.cs](../../src/AEAssist.ACR.MonkAI/MonkResidualRules.g.cs)。

- **统一爆发快照与网格反例消除**：`MonkTracker` 嵌入 `SelfBurstCadenceTracker` 与 `EngagementGcdCount`，移除 `OpenerBurstDelay` 与相位取模硬切分，统一由 `BurstWindowSnapshot` 驱动爆发期判定；`Level >= MasterfulBlitzLevel` 守卫消除 `free-lv50-default` 停转死锁；`MonkPackageEntry` 注册 `ResolverLane.Always` 经 `MonkPolicy.IdleOgcd` 放行 `OgcdHowlingFistRanged`（`RangedChakraStallDebounceMs = 3_000ms`）保持 `free-lv100-ranged6y` 零违例。
- **Route A 残差增强与零分配门控**：`MonkResidualRules.g.cs` 在手工与微前瞻骨架上固化 2 条经全量门禁与契约单测验证的残差规则（`mnk.r2.ogcd.pb-preburst-1charge` 带 `rof_cd_gcds > 0.05 && !rof_ready && !bh_ready && !chakra_spend_now` 让位守卫，解决奇数分钟/停手后单层 `震脚` 预开对齐；`mnk.r2.sup.pb-hold-before-dt-4.0` 消除停手前 `4 GCD` 误开 `震脚`，严格遵守 5 斗气 `> 1s` 即泄契约），将 `m2s` 提升 `+8.53 rPPS`（`256.61 -> 265.14`）；`MonkResidualOverride` 提供离线免重编译注入接口，实测决策热路径 **`0.00 B/frame`**（100,000 帧 GC `0/0/0`）。

### 3. 黑魔法师（`AEAssist.ACR.BlackMageAI`）实现要点

详见 [black-mage-baseline.md](black-mage-baseline.md)、[BlackMageMicroRollout.cs](../../src/AEAssist.ACR.BlackMageAI/BlackMageMicroRollout.cs) 与 [BlackMageTuning.cs](../../src/AEAssist.ACR.BlackMageAI/BlackMageTuning.cs)。

- **统一爆发快照、微前瞻与结构修复**：`BlackMageTracker` 嵌入 `SelfBurstCadenceTracker` 并由 `BlackMageContext` 暴露 `Burst`（`BurstWindowSnapshot`）、`InBurstOpenPhase`、`IsFreshBurstOpen` 与 `InPotionBurstWindow`；`BlackMageMicroRollout`（**40 B**）与 `BlackMageTuning`（18 维只读调参向量）结合 `ResolveEffectiveRaidBurst` / `IsBossOrHighEndTarget`、`ShouldPreferParadoxForBuffExpiry` 守卫、`LeyLinesRule` `long.MaxValue` 溢出守卫、`NeedsWindowEndInstant` 瞬发抢救与多枚 `通晓` 终战倾泻，消除 11 个单目标格 `PrematureSingleTargetFlare` 并打通 `m2s` null-`IsBoss` 目标爆发药与团辅对齐，FFLogs 审计 **`7/7 PASS`**（`OpenerEditDistance = 3`）。
- **Route B 参数收敛与零分配门控**：`BlackMageTuning.Default` 固化 `CycleBaselinePotencyPerGcd=536.0`、`FirestarterTransitionBonus=260.0`、`PolyOvercapWindowGcds=2.8`、`AmpSoonWindowGcds=2.6`、`ThunderMinSurviveSingleMs=17400.0`、`DeferThunderForFlareStarGcds=2.45`、`LeyLinesCapGuardMs=12600.0`、`LeyLinesSpareChargeSlackMs=6800.0`、`LeyLinesEndFightDumpMs=19000.0` 等收敛值；实测 `black mage decisions` 为 **`0.00 B/frame`**（100,000 帧 GC `0/0/0`）。

### 4. 全量 CART 蒸馏退场说明

早期尝试过的第 4 层整策略 CART 蒸馏（`distill-acr` / `*DistilledRules.g.cs` / `use-distilled-dps`）与自动 CART 残差挖掘因浅层轴对齐分裂难以表达多步滚动不变量、跨轮次重拟合震荡及在 `fast` 集上过拟合，已在验证后正式退场并从工具链移除；实测对比读数与根因归档见 [negative-results.md](negative-results.md)。
