# 1~3 层预言机驱动 ACR 策略推导与 Route A/B 闭环优化体系

本文档定义面向 AEAssist4 全 23 个特职纯优先级 ACR 包的「离线双源预言机求解 → 栈上确定性微前瞻 → 多维网格证伪（CEGIS）→ `eval-worker` / `optimize-acr` Route A/B 闭环优化」体系。架构硬边界见 [negative-results.md](negative-results.md)。

---

## 一、体系定位与运行时 / 离线边界

在 60fps 在线执行路径中，ACR 热路径收敛为 `PriorityChain` + 栈上紧凑微前瞻（`0.00 B/frame`）；长视界最优解发现、反事实收益归因、多维边界证伪与离线寻优全部放在 `AEAssist4.Timeline.Validator` 离线工具链：

| 层次 | 运行域 | 核心载体 | 职责与边界 |
|---|---|---|---|
| 第 1 层 | 离线 | `AcrOracleSolver`、`FflogsJobAuditLoader`、`AuditAcrCommand`（`audit-acr`） | 模型驱动长视界上界求解（含中间剪枝残留资源启发式）、FFLogs 共识与结构不变量审计、真实 ACR 策略续演反事实归因、`--workers` 多进程并发 |
| 第 2 层 | 在线热路径 | `<Job>MiniState`（`<= 64 B`）、`<Job>MicroRollout`、`BurstWindowSnapshot` / `SelfBurstCadenceTracker`、`*Tuning` | `0.00 B/frame` 栈上 `K <= 6` 步直线/终战微推演、实时 `GcdMs` 无量纲尺度、统一爆发窗快照与栈上只读调参结构体（已覆盖 16 个职业包：`BlackMage`、`Dancer`、`DarkKnight`、`Dragoon`、`Gunbreaker`、`Machinist`、`Monk`、`Ninja`、`Paladin`、`Pictomancer`、`Reaper`、`RedMage`、`Samurai`、`Summoner`、`Viper`、`Warrior`） |
| 第 3 层 | 离线 | `AuditAcrCommand.RunGridFalsifier`（`audit-acr --grid`）、`AcrStressFixtures` | 20 格默认五维扰动网格（`--grid-suite default`）+ 4 格高难压力扩展（`--grid-suite stress`，`all` 合计 24 格），配合 `eval-acr` 与 `Benchmarks` 回归门禁 |
| Route A/B 闭环优化 | 离线筛选 + 在线零分配规则 | `AcrOptimizationRegistry`、`EvalWorkerCommand`、`OptimizeAcrCommand`、`*ResidualOverride` / `*ResidualRules.g.cs`、`<Job>Tuning` | 免重编译单进程评估器（`eval-worker --suite fast\|full\|grid-full\|stress`）、约定式反射发现与 Route A（残差规则提升）/ Route B（参数寻优）闭环 |

---

## 二、第 1 层：离线双源预言机与反事实首分歧归因（`audit-acr`）

第 1 层由 [AcrOracleSolver.cs](../../tools/AEAssist4.Timeline.Validator/Validation/AcrOracleSolver.cs)、[FflogsJobAuditLoader.cs](../../tools/AEAssist4.Timeline.Validator/Validation/FflogsJobAuditLoader.cs) 与 [AuditAcrCommand.cs](../../tools/AEAssist4.Timeline.Validator/Validation/AuditAcrCommand.cs) 实现，通过「模型物理上界」与「高玩实战共识」双源对照定位纯优先级策略的结构性损失。

### 1. 模型驱动预言机（`AcrOracleSolver`）

- **纯模拟世界求解**：基于 `JobCatalog`（`src/AEAssist4.Jobs/`）与 `SimulatedCombatWorld` 构建无宿主开销的模拟环境（束搜索期 `RecordDiagnostics = false`，终局确定序列重放时开启以输出 `UseLog`），面板（`RealisticLevel100Stats = (3100, 2100, 2000)`）、默认 4 人小队（`BuildParty`）及时间轴口径与 `eval-acr` 同源。
- **事件驱动分层束搜索（`Solve`）**：按 `SliceDurationMs = 2_500ms` 切片推进，`MaxWeavesPerGcd = 2`，默认时域 `HorizonMs = 150_000`、束宽 `BeamWidth = 96`。每个决策点经 `AdvanceToNextDecision` 跃迁至下一个 GCD 就绪或插槽时刻。
- **非支配候选动作集（`CollectCandidates`）**：过滤非进攻型减伤/治疗/位移技能（`ExcludedNonOffensiveKeys`）、单目标模式下被严格支配的群攻技能（`SingleTargetDominatedAoeKeys`）及战斗中零威力整备动作（`CombatZeroPotencyDowntimeOnlyGcds`）；保留可触发跨周期高收益状态转移的特殊候选（如黑魔单体下的 `flare` 推进 6 层星极魂接 `flare-star`、短窗口长 CD 等待 `SuggestGcdWaitMs <= 1_200ms`、停手期间自身整备 GCD 与跳过停手 `OpWait`）。
- **分层状态桶、中间剪枝启发式与无塑形终局目标**：`ComputeBucketKey` 将核心量谱、战略 Buff 掩码（`IsStrategicBuffStatus`）与长 CD/爆发药就绪掩码哈希为桶键，由 `SelectStratifiedBeam` 跨桶轮选；切片中间剪枝阶段通过 `ComputeResidualResourceHeuristic` 计算 `OpNode.TieBreakScore`（用于分桶内平局裁决，并随终战 `fade = Math.Min(1.0, remainingMs / 15_000.0)` 归零）；终局在 `horizonMs` 处按无塑形真实期望贡献 `TotalExpectedDamage + PartyBuffDamage + RemainingDotExpectedDamage` 选出最优动作序列（`OracleSolveResult`）。

### 2. 数据驱动预言机（`FflogsJobAuditLoader`）

- **样本解析**：扫描 `artifacts/fflogs/rotation-diff/<job>-enc101/raw-r*.json`（或 `--fflogs-dir` 指定目录）中前排玩家的 `cast` 事件序列，经 `BuildActionKeyMap` 映射至标准 `ActionKey`。
- **起手共识与编辑距离**：提取前 12 个动作构建共识起手序列（`ConsensusOpener`），与 ACR 实测前 12 技能计算 `OpenerEditDistance`（Levenshtein 编辑距离，门禁 `<= 6`）及全时域 `GcdCastsPerMin`（门禁 `>= FFLogs 中位数 * 85%`）。
- **职业结构不变量（`EvaluateInvariants`）**：
  - **武僧（`JobId.Monk`）**：`MaxPbPerRofWindow`（`<= 1.0`）、`MeanPbPerRofWindow`（`<= 1.35`）、`OpenerPbBeforeGcd3Rate`（`>= 1.0`）、`BlitzCasts150s`（`>= 中位数 - 1.0`）、`CoreOpenerEditDistance`（`<= 5`，剔除 `thunderclap` 与 `potion` 后对比 12 技能核心起手骨架）。
  - **黑魔法师（`JobId.BlackMage`）**：`OpenerFlareStarCount42s`（`>= 中位数`）、`OpenerLeyLinesTimeMs`（`<= 8000ms`）、`OpenerAmplifierTimeMs`（`<= 6000ms`）、`OpenerTriplecastTimeMs`（`<= 8000ms`）、`XenoglossyIn2mShare`（`>= 0.25`）。

### 3. 真实 ACR 策略反事实归因（`AnalyzeDivergences`）

`AuditAcrCommand` 通过 `ResolverTracingProxy` 拦截每帧决策并提取 `DecisionTraceRing` 中的精确 `RuleId` 与执行序号 `ExecuteSeq`（`MatchRuleAndSeq` 在 `4_500ms` 窗内对齐长读条），将 ACR 轨迹与 Oracle 序列按 GCD 索引（`<= 4_000ms` 窗口）及漏插进攻型 oGCD/爆发药对齐生成候选分歧点；基准模拟每 `100ms` 记录无舍入累计期望贡献 `ContributionTimeline`。

对每处候选分歧点构造 `ForcedOverrideSpec` 并执行真实 ACR 策略反事实续演（`RunAcrSimulation(..., forcedOverride)`）：
1. 从 `0ms` 重新运行同一真实 ACR 模拟至 `windowEndMs = min(horizonMs, ceil100(TimestampMs + 60_000))`；
2. 在目标 `TargetExecuteSeq`（GCD 分歧）或 `[AtMs - 500, AtMs + 1_500]` 首个可用插槽帧（oGCD/爆发药漏插）经 `TryBuildOverrideIntent` 校验动作可用性与射程合法性后，单次注入覆盖动作；
3. 注入后交还真实 ACR 策略续演至 `windowEndMs`（最长 `60_000ms`），与基准同窗对照折算 `CounterfactualDeltaRpps`；未能注入、注入后失败数上升或序列未匹配时回落为 `0.00`；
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
| `--scenario` | `free-390` | 审计基准场景（`free-390`、`m1s`、`m2s`、`m3s`、`lindwurm` 等） |
| `--horizon-sec` | `150` | 第 1 层模拟与束搜索审计时域（秒） |
| `--beam-width` | `96` | `AcrOracleSolver` 分层束搜索宽度 |
| `--potion` | `true` | 是否启用爆发药（`true`/`false`） |
| `--grid` | 关闭 | 启用第 3 层多维网格证伪扫描（配合 `--grid-suite default\|stress\|all`） |
| `--workers` | `1` | 多进程并发度（`--grid` 按网格块分片执行并聚合，`eval-acr` 同样支持 `--workers <N>` 按场景分片） |
| `--setting` | 可选 | 覆写 ACR 设置项（`<key>=<value>`，可重复传入） |
| `--json` / `--markdown` | 可选 | 输出完整 `AcrAuditReport` JSON 与可读 Markdown 报告 |

---

## 三、第 2 层：栈上零分配确定性微前瞻与 `GcdMs` 无量纲化

### 1. 值类型快照与推演约束

- **紧凑值类型 `<Job>MiniState`**：声明为 `readonly struct`（推荐 `[StructLayout(LayoutKind.Sequential)]` 与位标志压缩），总尺寸严格 **`<= 64 B`**，在栈上按 `in` 只读引用传递，维持 `AEAssist4.CombatRoutine.Benchmarks` 零分配约束。
- **有限步确定性推演（`K <= 6`）**：推演逻辑为纯静态无副作用方法（`static class <Job>MicroRollout`），基于当前帧资源、冷却、咏唱时间与剩余窗口做确定性直线或终战短窗推演，不做堆集合分配。

### 2. `GcdMs` 无量纲时间准则

策略中与技能周期耦合的时间窗口（爆发延迟、预开提前量、充能防溢出裕度、团辅/DoT/预备抢救窗口、停手与终战倾泻预算），均以帧上实时 `GcdMs`（经 `ExecutionWindow.GcdDurationMs` 与加速状态缩放后的当前有效 GCD）的无量纲倍数表达，自适应技速/咏速与加速 Buff。

### 3. 统一爆发窗快照与自身节奏追踪准则（`BurstWindowSnapshot` / `SelfBurstCadenceTracker`）

策略决策规则禁止基于绝对战斗经过时间（`CombatElapsedMs`、`TimelineNowMs` 或 `% 120_000` 取模）硬切分起手或 2 分钟爆发窗。爆发窗判断统一由 [BurstWindowSnapshot.cs](../../src/AEAssist4.ACR.Common/BurstWindowSnapshot.cs) 与 [SelfBurstCadence.cs](../../src/AEAssist4.ACR.Common/SelfBurstCadence.cs) 提供零堆分配只读快照与标量追踪器：

- **两源分层读数（`BurstWindowSnapshot.Read`）**：
  1. **时间轴权威窗（`BurstSource.Timeline`）**：`AcrTimelineView.ReadBurstState(timelineNowMs)` 存在爆发窗时（支持脚本实时阶段推送 `ICombatTimeline.BurstState` 与静态 `TimelineSchedule.BurstWindows`），返回 `TimelineBurstPolicy`（`Allowed`/`Forbidden`）、`TimelineWindowRemainingMs`、`NextTimelineBurstInMs`、`SinceBurstStartMs` 与 `UntilNextBurstMs`，`Forbidden` 时硬拦截爆发并无视队友团辅；`TimelineSettleDelayMs` / `MinSettledWindowMs` 支持延迟开窗；
  2. **自身核心爆发节奏 + 当前帧瞬时团辅（`BurstSource.SelfCadence`）**：无时间轴爆发窗时，由 `SelfBurstCadenceTracker.ObserveOwnBurst` 在自身核心爆发上升沿按不应期（默认 `refractoryMs = 30_000`）记录起手时刻与 `OwnBurstCount`（同步校验 60s 职业奇偶交替），结合当前帧瞬时团辅 `RaidBuffQuery.ActiveRemainingMs`、自身主爆发 CD 剩余时长与可选 `OwnBurstLeadDelayMs` 计算爆发窗。
- **语义化判定**：规则层通过 `BurstWindowSnapshot.IsWithinBurstWindow(postStartMs, preStartMs)` / `IsWithinPostBurstWindow` / `ExpectedWithin` / `CanCarry` 替代相位取模。

### 4. 代表实现

| 职业包 | 值快照与推演类 | 核心推演原语 |
|---|---|---|
| 武僧 [MonkMicroRollout.cs](../../src/AEAssist.ACR.MonkAI/MonkMicroRollout.cs) | `MonkMiniState` / `MonkMicroRollout` | `CanCompleteBlitzInsideRof`、`CanHoldForNextRofWithoutOvercap`、`ComputeOptimalPbPreBurstLeadMs`、`TryPickEndWindowAction` |
| 黑魔法师 [BlackMageMicroRollout.cs](../../src/AEAssist.ACR.BlackMageAI/BlackMageMicroRollout.cs) | `BlackMageMiniState` / `BlackMageMicroRollout` | `ShouldUseFlareToCompleteFlareStar`、`ShouldPreferParadoxForBuffExpiry`、`CanFitCastBeforeWindowEnd`、`TryPickEndgameGcd` |

---

## 四、第 3 层：反例引导多维网格证伪闭环（CEGIS，`audit-acr --grid`）

`AuditAcrCommand.RunGridFalsifier`（`--grid` 开关）提供 **20 个默认扰动单元（`--grid-suite default`）** 与 **4 个高难压力单元（`--grid-suite stress`）**，`--grid-suite all` 合计 **24 格**。

### 1. 默认 20 格五维扰动网格（`BuildGridCells`）

| 维度 | 覆盖切片 | 对应 CellId |
|---|---|---|
| 速度档位 | 默认面板、+1200 SkS/SpS、+2000 SkS/SpS | `free-lv100-default`、`free-lv100-speed1200`、`free-lv100-speed2000`、`m1s-lv100-speed1200` |
| 起手与时间轴 | 战斗中直接接手、5s 倒计时开怪、`m1s` / `m2s` 时间轴 | `free-lv100-countdown5s`、`m1s-lv100-default`、`m2s-lv100-timeline` |
| 停手、错峰爆发、移动与远程 | 68–75s / 108–116s 不可选中、95–130s 错峰停手（190s）、25–37s 与 85–97s 6y 拉远、每 22s 注入 2.5s 移动窗 | `free-lv100-dt-68-75`、`free-lv100-dt-108-116`、`free-lv100-shifted-burst`、`free-lv100-ranged6y`、`free-lv100-moving` |
| 药水、目标数与开关 | 无爆发药、`m2s` 双目标（200s）、3 目标 AoE（120s）、关闭 AoE（`AoeDisabled = true`） | `free-lv100-nopotion`、`m2s-lv100-timeline`、`aoe-3target-lv100`、`free-lv100-aoe-disabled` |
| 等级切片 | Lv50 / Lv60 / Lv70 / Lv80 / Lv90（90s 时域） | `free-lv50-default`、`free-lv60-default`、`free-lv70-default`、`free-lv80-default`、`free-lv90-default` |

### 2. 通用与职业领域不变量（`EvaluateGridCellInvariants`）

- **零失败提交**：`FailedActions == 0`。
- **GCD 活跃度下限**：`GcdUptime >= MinUptime`（常规 Lv90/100 `0.85`；`moving-windows` 与 Lv60/70/80 `0.82`；Lv50、`m1s`、常规停手切片与 `ranged-6y` `0.78`；`free-lv100-shifted-burst` `0.72`；`m2s` 双目标位移轴 `0.65`；青魔有效下限按 `min(MinUptime, 0.50)`）。
- **防长时停转**：非长距豁免格 `MaxActiveGcdGapMs <= 10_000ms`（青魔 `<= 21_000ms`）。
- **武僧不变量**：检测远程斗气停滞 `RangedChakraStallMs`（`> 4_000ms` 告警），并按等级校验 `perfect-balance` / 必杀技 / 红莲 / 义结金兰 / 乾坤斗气弹次数。
- **黑魔不变量**：Lv100 单目标格检测早交 `flare`（`PrematureSingleTargetFlareCount == 0`），校验 Lv60 与 `aoe-3target` 核心法术使用次数。

### 3. 标准 CEGIS 迭代闭环

1. **证伪与归因**：执行 `audit-acr --job <job> --scenario free-390 --grid` 与 `--scenario m1s`，收集 Grid 违规单元（`FailureCellIds`）、FFLogs 结构不变量失败项与 Top-5 高后悔分歧。
2. **规则或微前瞻精炼**：针对反例格修复等级门禁/停手守卫/远程通道，或在第 2 层 `<Job>MicroRollout` 中将硬编码时间窗转为 `GcdMs` 无量纲推演。
3. **三端回归门禁**：依次执行 [strategy-optimization-playbook.md](strategy-optimization-playbook.md) 规定的 `eval-acr --compare ... --fail-below-baseline`、`audit-acr --grid`（20/20 或 `--grid-suite all` 24/24）、`AEAssist4.CombatRoutine.AcrTests.dll` 与 `AEAssist4.CombatRoutine.Benchmarks.dll` 全 40 档验证。

---

## 五、离线加速与闭环优化工具链（`eval-worker` / `optimize-acr`）

### 1. 工具原语

| 工具 / 机制 | 关键参数 / 实现 | 用途 |
|---|---|---|
| 多进程分片（`--workers N`） | `EvalAcrCommand` 按场景分片、`AuditAcrCommand --grid` 按网格块分片启动子进程合并报告（支持 `--suite` / `--grid-suite`） | 并行加速多场景与网格扫描 |
| 免重编译评估器（`eval-worker`） | 经 `AcrOptimizationRegistry` 反射发现 `<Job>Tuning.SetValues` / `<Job>ResidualOverride.SetCandidateRules`，支持全 23 职业与 `--suite fast\|full\|grid-full\|stress` | 免重编译快速评估候选参数或残差规则 |
| 统一闭环优化（`optimize-acr`） | `--mode residual`（Route A 残差提升，需显式 `--candidates <path.json>`）与 `--mode param`（Route B 坐标模式 + `(1+λ)` 演化搜参，配合 `--param-spec <path.json>`） | `eval-worker --suite fast` 并行快筛后，经 `full` + `grid-full` 单调门禁验收 |

### 2. CLI 用法

```powershell
dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll eval-worker `
  --job <job> --acr-dir Output/Release/ACR --suite <fast|full|grid-full|stress> `
  [--tuning-json <path.json>] [--residual-json <path.json>] [--setting <key>=<value>] [--out <path.json>]

dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll optimize-acr `
  --job <job> --mode <residual|param> --acr-dir Output/Release/ACR [--workers <N>] `
  [--rounds <N>] [--population <N>] [--candidates <path.json>] [--param-spec <path.json>] `
  [--emit-cs <path>] [--json <out.json>] [--markdown <out.md>]
```

使用 `--mode residual` 时必须通过 `--candidates <path.json>` 注入结构化候选规则集；新职业按 `AcrOptimizationRegistry` 约定暴露 `internal <Job>Tuning`（静态 `SetValues(double[])` + `ParameterNames`/`DefaultValues`）或 `internal <Job>ResidualOverride`（静态 `SetCandidateRules`、`GcdFeatureNames`/`OgcdFeatureNames`、`ResolveLaneAndActionCode`）即可接入离线寻优。

### 3. 高难压力扩展套件（`--suite stress` / `--grid-suite stress`）

`AcrStressFixtures` 提供 4 类专项高难压力场景：

- `stress-long-move`（240s，4 段 10s 连续移动窗，`stress-lv100-long-move` 下限 `0.68`）；
- `stress-buff-drift`（390s / 270s，队友团辅相对 120s 周期 ±5s 偏移，`stress-lv100-buff-drift` 下限 `0.85`）；
- `stress-add-execute`（240s，Boss + 周期性低血量 Add 刷新与切回 Boss，`stress-lv100-add-execute` 下限 `0.82`）；
- `stress-melee-disengage`（240s，周期性远离 Boss 8y–15y，`stress-lv100-melee-disengage` 下限 `0.65`）。

---

## 六、现行 Route A / Route B 接入清单

| 路径 | 现行接入职业包 | 核心载体 |
|---|---|---|
| **Route A（残差规则提升）** | `MonkAI`（已固化 2 条零分配残差规则至 [MonkResidualRules.g.cs](../../src/AEAssist.ACR.MonkAI/MonkResidualRules.g.cs)），以及 `DarkKnightAI`、`NinjaAI`、`ReaperAI`、`SamuraiAI`、`ViperAI`、`WarriorAI`（已暴露 `*ResidualOverride` 离线注入接缝） | `<Job>ResidualOverride`、`MonkResidualRules.g.cs` |
| **Route B（参数化微前瞻）** | `BlackMageAI`（28 维 `BlackMageTuning`）、`PictomancerAI`（22 维 `PictomancerTuning`）、`DancerAI`（16 维 `DancerTuning`）、`MachinistAI`（16 维 `MachinistTuning`）、`RedMageAI`（16 维 `RedMageTuning`）、`SummonerAI`（14 维 `SummonerTuning`） | `<Job>Tuning`（栈上只读结构体，零堆分配） |
