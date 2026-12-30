# CombatRoutine 性能基准与门禁

## 测量方法

基准工程为 `acr/test/AEAssist4.CombatRoutine.Benchmarks`，要求 Release x64、workstation GC（`GCSettings.IsServerGC == false`）。默认每档预热 10,000 帧（环境变量 `AE4_BENCH_WARMUP_FRAMES` 可覆盖），测量 100,000 帧（`AE4_BENCH_FRAMES` 可覆盖）。每档记录当前线程每帧分配 `B/frame`、mean、p95、p99 与 max 耗时以及测量期 `Gen0` / `Gen1` / `Gen2` 回收次数；初始化、磁盘 I/O 与结果落盘不计入计时区间。

```powershell
dotnet acr/test/AEAssist4.CombatRoutine.Benchmarks/bin/x64/Release/AEAssist4.CombatRoutine.Benchmarks.dll --output artifacts/CombatRoutineBenchmarks
```

输出写至 `artifacts/CombatRoutineBenchmarks/benchmark-results.json` 与 `benchmark-results.md`，包含 runtime、x64、TieredPGO、Server GC、预热与测量帧数。

基准工程另支持诊断环境变量 `AE4_BENCH_ATTRIBUTE=1`（默认关闭，不参与门禁判定、输出或基线）：开启后对 `RotationDecisionScenario` 分阶段计量 `preamble` / `view` / `update` / `resolver` / `other` 分配，用于定位发布器与决策热路径的分配来源。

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
| 全 23 职决策热路径 | 23 | `<job> decisions`（`RotationDecisionScenario` 覆盖诗人、机工士、绘灵法师、白魔法师、战士、骑士、暗黑骑士、绝枪战士、学者、占星术士、贤者、舞者、黑魔法师、召唤师、赤魔法师、武僧、龙骑士、忍者、武士、钐镰客、蝰蛇剑士、青魔法师、驯兽师） | 64 | 禁 `Gen2`（稳态实测均在 `0.00256 B/frame` 零分配档） |

- 稳态档位极微小的读数（如 `0.00256 B/frame`）为单次运行固定开销（不随帧数增长），`GC.GetAllocatedBytesForCurrentThread` 按字节精确计量。

## 高压帧与活性统计（Heavy frames and liveness）

全部 23 个职业决策档（`<job> decisions`）均通过 `RotationDecisionScenario` 实现 `IScenarioFrameClass` 与 `IScenarioReport`，在报告中单独列出：

- **高压帧定义**：60 fps（`GcdFramesPerCycle = 156`）下 `GcdRemainingMs == 0` 的帧（占比约 0.64%），避免用大量 idle 帧稀释 p99/max。
- **单列指标**：高压帧数与占比、高压帧 p99/max 延迟、高压帧无方案率（`NoPlanRate`，应为 `0.00%`）以及 `Note` 判据计数。
- 所有决策档均通过可复用 `FrameView` 传递 `CombatFrame`，避免结构体装箱干扰测量。

## 协作热路径耗时专档（`--collaboration-perf`）

`AEAssist4.CombatRoutine.Benchmarks.dll --collaboration-perf`（`CollaborationPerfBenchmark`）为独立运行模式，不修改默认 40 档分配基准与基线。该专档在 Release x64 下对三类协作热路径做 A1/B/A2 交错 5 轮测量（每档默认预热 10,000 / 测量 100,000 更新，逐帧 `Stopwatch` 取各轮 P99 中位数）：

- **`candidates`**：三候选全被只读预检跳过 + 每 16 帧 4 项非法整批拒绝（经 `ResolverCandidateGate` / `FacingGateEvaluator`）；
- **`forecast`**：预报缓存命中只读查询 + `NextWakeAtMs` 唤醒的 `Collect+Project` 重算；
- **`outlook-budget`**：Outlook 预告 + `MechanicsSolverHintsAdapter.Convert` + 每 8 帧同源 `MotionConstraintBudget` 重算。

判定口径：

- 门禁施加于**常态帧 P99 中位数**（B/A ≤ 110%）与 **A/A 噪声门**（两份基线常态 P99 比 ≤ 110%，超限判环境不合格）；
- 重算帧因基线 A 无对应重算路径，仅记录比值、绝对值与触发频率，不作为放行依据；同步回退率与排队年龄仅记录；
- 宿主侧 `CollaborationPerfGateTests` 另断言三类协作热路径稳态分配差为 `0 B`、100,000 帧三代 GC 为 `0/0/0`；`OnSubmissionFailed(..., ICombatFrame)` 的 `CombatFrame` 装箱（约 1.9 KB/次）为共享异常回执路径，不计入常态零分配口径。
