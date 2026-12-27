# CombatRoutine 性能基准与门禁

## 测量方法

基准工程为 `acr/test/AEAssist4.CombatRoutine.Benchmarks`，要求 Release x64、workstation GC（`GCSettings.IsServerGC == false`）。默认每档预热 10,000 帧（环境变量 `AE4_BENCH_WARMUP_FRAMES` 可覆盖），测量 100,000 帧（`AE4_BENCH_FRAMES` 可覆盖）。每档记录当前线程每帧分配 `B/frame`、mean、p95、p99 与 max 耗时以及测量期 `Gen0` / `Gen1` / `Gen2` 回收次数；初始化、磁盘 I/O 与结果落盘不计入计时区间。

```powershell
dotnet run --project acr/test/AEAssist4.CombatRoutine.Benchmarks -c Release -p:Platform=x64 -- --output artifacts/CombatRoutineBenchmarks
```

输出写至 `artifacts/CombatRoutineBenchmarks/benchmark-results.json` 与 `benchmark-results.md`，包含 runtime、x64、TieredPGO、Server GC、预热与测量帧数。

## 回归判定规则

基线数值以 `acr/test/AEAssist4.CombatRoutine.Benchmarks/Assets/benchmark-baseline.json` 为唯一事实源（可用 `--baseline <path>` 指定、`--update-baseline` 重写），各档硬上限以 `acr/test/AEAssist4.CombatRoutine.Benchmarks/Program.cs` 中 `caps` 字典为准。**门禁只比对 `B/frame` 分配与 GC 代次，不比对耗时**（同机重跑的延迟波动可超过 20%）。

1. **profile 集合严格匹配**：基线与本次运行的 profile 名称集合（40 档）必须完全一致，缺失基线文件或集合不一致直接失败。
2. **双腿相对回归判定**：单档同时满足 `actual - baseline > --min-absolute`（默认 `0.05 B/frame`）且 `actual > baseline * (1 + --max-regression / 100)`（默认 `+20%`）即判回归（exit 1）。
3. **绝对上限（Cap）**：每档在 `Program.cs` 声明硬上限 `caps`，`actual > cap` 直接判失败（防止基线被 `--update-baseline` 逐步抬高）；新增档位必须同时声明 cap。
4. **GC 代次门禁**：每个档位测量前均强制执行干净的 `GC.Collect()` + `WaitForPendingFinalizers()`；`cap <= 32` 的零分配档位在测量窗口内不允许触发任何 GC（`Gen0 == 0 && Gen1 == 0 && Gen2 == 0`），其余档位不允许触发 `Gen2` GC（`Gen2 == 0`）。
5. 配置或数据格式错误退出码 `2`，超门禁或触发禁用 GC 退出码 `1`，通过退出码 `0`。

## 40 档覆盖分组与上限

所有 40 档均进入分配与 GC 门禁，不设豁免分支；精确每档 `bytesPerFrame` 基线以 `benchmark-baseline.json` 为准。

| 分组 | 档数 | 覆盖范围与测量对象 | Cap (B/frame) | GC 门禁 |
|---|---:|---|---:|---|
| 调度与发布热路径 | 6 | `idle`（`16`）、`frame publisher`（`32`）、`full Bard no-decision`（`16`）、`diagnostics-disabled`（`16`）、`tracing enabled`（`64`）、`priority replacement`（`800`） | 16–800 | `cap <= 32` 禁任何 GC；其余禁 `Gen2` |
| 查询、几何与调度子系统 | 7 | `AoE geometry`（`32`）、`dynamic Plan wait/retry`（`32`）、`event correlation`（`64`）、`Submitted weave reservation`（`64`）、`action lookup`（`16`）、`status lookup`（`16`）、`timeline tree advance`（`32`） | 16–64 | `cap <= 32` 禁任何 GC；其余禁 `Gen2` |
| 作者 UI 与热键采样 | 2 | `rotation ui publish`（作者 UI 声明面每帧发布）、`hotkeys idle`（无按键热键采样） | 16 | 禁 `Gen0` / `Gen1` / `Gen2` |
| 高密度团队场景 | 2 | `HighDensityRaidScenario`：`multi-target AoE targeting & mitigation`、`8-party healer & raid-buff decisions` | 32 | 禁 `Gen0` / `Gen1` / `Gen2` |
| 全 23 职决策热路径 | 23 | `<job> decisions`（`RotationDecisionScenario` 覆盖诗人、机工士、绘灵法师、白魔法师、战士、骑士、暗黑骑士、绝枪战士、学者、占星术士、贤者、舞者、黑魔法师、召唤师、赤魔法师、武僧、龙骑士、忍者、武士、钐镰客、蝰蛇剑士、青魔法师、驯兽师） | 64 | 禁 `Gen2`（稳态实测均在零分配档附近） |

- 稳态档位极微小的读数（如 `0.00256 B/frame`）为单次运行固定开销（不随帧数增长），`GC.GetAllocatedBytesForCurrentThread` 按字节精确计量。

## 高压帧与活性统计（Heavy frames and liveness）

全部 23 个职业决策档（`<job> decisions`）均通过 `RotationDecisionScenario` 实现 `IScenarioFrameClass` 与 `IScenarioReport`，在报告中单独列出：

- **高压帧定义**：60 fps（`GcdFramesPerCycle = 156`）下 `GcdRemainingMs == 0` 的帧（占比约 0.64%），避免用大量 idle 帧稀释 p99/max。
- **单列指标**：高压帧数与占比、高压帧 p99/max 延迟、高压帧无方案率（`NoPlanRate`，应为 `0.00%`）以及 `Note` 判据计数。
- 所有决策档均通过可复用 `FrameView` 传递 `CombatFrame`，避免结构体装箱干扰测量。

## 协作新增热路径性能专档（B14，`--collaboration-perf`）

`AEAssist4.CombatRoutine.Benchmarks --collaboration-perf`（同机 Release，每档预热 10 000 / 测量 100 000 更新，A1/B/A2 交错 5 轮，逐帧 `Stopwatch` 取各轮 P99 中位数）比较三类协作新增热路径：`candidates`（三候选全被只读预检跳过 + 每 16 帧 4 项非法整批拒绝）、`forecast`（B07 缓存命中只读查询 + `NextWakeAtMs` 唤醒的 `Collect+Project` 重算）、`outlook-budget`（Outlook 预告 + `MechanicsSolverHintsAdapter.Convert` + 每 8 帧同源 `MotionConstraintBudget` 重算）；A/B 共享同量 adapter/预算基础工作与共享决策体。门槛只施加于**常态帧 P99 中位数**（B/A ≤110%）与 **A/A 噪声门**（两份旧行为基线常态 P99 比 ≤110%，超限判环境不合格、不放宽基线）；重算帧在基线 A 无对应重算路径（基线不等价），只记录比值/绝对值/触发频率，不作放行依据；同步回退率与排队年龄只记录。

最终 5 轮（`artifacts/collaboration/b14-performance.json`，`environmentQualified=True`、`gatePassed=True`、exit 0）：candidates 常态 B/A **1.090**（A/A 1.071；重算 1.068），forecast 常态 **1.000**（A/A 1.000；重算 16.923× 仅记录；B 分配 4,564,883 B/100k 帧 = 45.6 B/帧，全部为 B07 重算约 5.7KB/次 × 800 次；GC 0/0/0），outlook-budget 常态 **0.993**（A/A 1.005；重算 1.004）；candidates/outlook-budget 测量分配 0 B、GC 0/0/0。失败轮次保留：首轮全量 A/A 1.114 环境不合格、candidates 1.87×（基线 A 未含旧规则链成本，判定基线不等价，改进为共享决策体并关闭诊断隔离）；第二轮 candidates 1.185 >1.10 未通过；最终在 `ResolverCandidateGate`/`FacingGateEvaluator` 增加语义等价快路径后为 1.090（约 1% 余量、对负载敏感；未减少预检次数/未改拒绝顺序/未放宽门槛或基线）。`CollaborationPerfGateTests` 4/4 另断言三类新增稳态分配差 0 B、100k 帧三代 GC 0/0/0；`OnSubmissionFailed(..., ICombatFrame)` 对 `CombatFrame` 装箱约 1.9KB/次为既有共享路径（A/B 相同），不计入常态零分配口径。详见 [docs/combat-routine-release-baseline.md](../../docs/combat-routine-release-baseline.md) 与 `artifacts/collaboration/b14-performance.md`。

## Benchmark gate 修复与归因（B14，旧失败 → 40/40 通过）

- **旧失败（历史证据保留）**：B14 首次 FullGate 唯一失败为 `Benchmark gate`：14 个 `* decisions` 档超门（PCT 58.11、DRK 35.65、GNB 22.96、SCH 54.19、AST 50.87、DNC 36.84、BLM 4.59、SMN 71.43、MNK 56.97、DRG 11.52、NIN 8.98、RPR 30.81、VPR 23.94、BST 118.34；其中 SMN/BST 另超 cap 64；旧汇总按失败项记 16/40；baseline 均 `0.00256 B/frame`）。旧失败日志/结果目录保留在 `artifacts/collaboration/b14-benchmark-fullgate-failure.log`、`artifacts/collaboration/b14-benchmark-{before,current,attr2,runA,runB}/` 与 `artifacts/handoff/b14-perf-rollback.md`（历史）。旧“stale baseline”判断已被归因推翻：**不是基线漂移，也不是基线后故意新增功能所需分配**。
- **归因**（`artifacts/collaboration/b14-benchmark-attribution.md`）：基准工程 `RotationDecisionScenario` 的 `AE4_BENCH_ATTRIBUTE=1`（默认关闭的诊断开关，不参与 gate 判定/输出/基线）分阶段计量显示 14 个超门档全部 `total == other`（发布器内部、注入回调之前），`preamble=view=update=resolver=0.00`；修复前同机多轮值随 JIT 分层/PGO 波动（PCT 58.11/71.31/78.67、BST 118.34/132.96/131.11）。根因链：`HeadlessCombatHarness.Publish → CombatFramePublisher.TryPublishCore → NoteGaugeAnomalies → GaugeBounds → IJobClient.TryReadTimelineField`；**14 个 JobClient 的 `TryReadTimelineField` 对 `IReadOnlyList<CustomGaugeFieldMetadata>`（`Fields`；Scholar/Viper 为 `SnapshotFields`）使用 `foreach`**，走接口 `GetEnumerator()` 每次装箱枚举器（每 bound 每帧 1 次堆分配）。有自定义量谱字段的 14 个职业（BST/PCT/DRK/GNB/SCH/AST/DNC/BLM/SMN/MNK/DRG/NIN/RPR/VPR）恰为超门 14 档，其余 9 职业 `GaugeBounds` 为空或走 `switch` 为 0；生产每帧发布都经过该路径，属意外分配，不在 B14 的 `SchedulerDiagnostics`/`FrameworkUpdateScope`/候选/方向/Outlook 路径，也非 ACR resolver/`OnUpdate`（归因均 0）。
- **修复（语义不变）**：14 个 `src/AEAssist4.Jobs/<Job>/<Job>JobClient.cs` 的 `TryReadTimelineField` 改为按索引 `for (var index = 0; index < Fields.Count; index++)` 遍历并 `Fields[index]` 匹配（Scholar/Viper 用 `SnapshotFields`）；匹配顺序、`StringComparison.Ordinal` 比较、`value = Read(reading, metadata.Slot)` 与返回值完全一致，不改变量谱读取、诊断或 ACR 决策输出；`NoteGaugeAnomalies` 语义未改。
- **修复后读数**：按 FullGate 相同命令/判定 `...Benchmarks.dll --output artifacts/CombatRoutineBenchmarks` → **exit 0**，`all 40 profiles within the gate (max +20% or +0.05 B/frame).`；**40/40 档通过**，**24 个 `*decisions` 档（23 职业 + `8-party healer & raid-buff decisions`）全部 `0.00256 B/frame`**（修复前超标 14 档全部回到 0.00256，其余 9 个职业档原本即 0.00256）；连续第二次完整运行同样 exit 0 且全部 decisions 0.00256；`AE4_BENCH_ATTRIBUTE=1` 复测 23 个职业 decisions 的 `total/preamble/view/update/other` 均 0.00。日志 `artifacts/agent-logs/b14-benchmark-{before,attribution-before,attribution-after,gate-final,after-gaugefix}.log`、结果目录 `artifacts/collaboration/b14-benchmark-{before,current,attr2,runA,runB,after-gaugefix,attr-after}/`；最终 FullGate 的 `artifacts/CombatRoutineBenchmarks/benchmark-results.json` 确认 40 档、24 个 `*decisions` 全部 0.00256。
- **baseline/caps 未改**：**未更新 `benchmark-baseline.json`**（旧值/新值均 0.00256，无 `--update-baseline`、无 note；文件无 diff），**未调整 `caps`**（SMN/BST 不再接近/超过 64；64/32/16/800 等上限保持原值），未放宽任何门禁；旧失败由意外分配造成，不属于评审接受的基线更新情形。聚焦验证（Release）：Benchmarks/Host/AcrTests 构建 0 error；Host `JobCatalogTests` 10/10、`GameFactsSnapshotTests` 5/5、`JobFactsBoundaryTests` 2/2、`CombatContractsTests` 37/37；ACR 代表职业 `BeastmasterCombatRunTests` 19/19、`SummonerCombatRunTests` 43/43、`PictomancerCombatRunTests` 45/45；均 0 failed、exit 0。最终统一 verify all/FullGate/build-release full 读数见 [docs/combat-routine-release-baseline.md](../../docs/combat-routine-release-baseline.md)。
- **边界**：`AE4_BENCH_ATTRIBUTE=1` 为基准工程诊断开关（默认关闭，不影响 gate 判定/输出/基线；保留便于后续回归定位）；归因在本机 `.NET 10.0.16/x64/Server GC off` 下测得；修复前存在 JIT 分层相关运行间波动（旧值多轮已保留）；修复后两次完整运行一致归零。
