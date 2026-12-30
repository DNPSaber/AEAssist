# AEAssist4.CombatRoutine.Benchmarks — 每帧分配基准

独立 x64 可执行基准，测量 `CombatScheduler` 与全部 23 个职业决策热路径的每帧字节分配（`B/frame`）及测量窗口 GC 代次增量（`Gen0` / `Gen1` / `Gen2`），不以耗时作回归门禁。无头 harness 取自 `AEAssist4.HostTestKit`；职业事实经宿主 `JobCatalog` 静态查表，无需注册。

要求关闭 Server GC 且运行在 x64 进程（`Program.cs` 顶层语句中的 `GCSettings.IsServerGC` / `Environment.Is64BitProcess` 判断）。默认预热 10 000 帧、测量 100 000 帧（`gate-run.ps1 -Tier perf|std|full` 均按此权威帧数执行），可通过 `AE4_BENCH_WARMUP_FRAMES` / `AE4_BENCH_FRAMES` 覆盖探索（解析失败直接抛异常，不静默回退，局部函数 `BenchFrames` / `WarmupFrames` / `MeasurementFrames`）。

## 直属类型

- `Program.cs`：顶层入口，声明 40 档分配基准场景、判定接口与模型（`Scenario`、`IFrameScenario`、`IScenarioReport`、`IScenarioFrameClass`、`PublisherScenario`、`TimelineScenario`、`GeometryScenario`、`ActionLookupScenario`、`StatusLookupScenario`、`RotationDecisionScenario`、`ReplacementScenario`、`RotationUiPublishScenario`、`HotkeyIdleScenario`、`HighDensityRaidScenario`、`StatusLayout`、`LookupSource`、`NoopBindingDispatcher`、`NoInput`、`BenchmarkJsonOptions`、`BenchmarkArtifact`、`BenchmarkProfile`、`BaselineFile`、`BaselineProfile`、`BenchmarkOptions`）。
- `CollaborationPerfBenchmark.cs`：`CollaborationPerfBenchmark`（含 `PerfHost`/`CandidateBench`/`OutlookBench`/`Options`/`Report` 等），在 Release 下按轮交错运行 A/A 与 B 协作热路径耗时基准（默认 5 轮、预热 10,000 / 测量 100,000 更新，P99 中位数门槛 110%，输出 `artifacts/collaboration/b14-performance.json`）。

## 目录

| 目录 | 职责 |
|---|---|
| `Assets/` | 40 档每帧分配基线 `benchmark-baseline.json`（从仓库源路径读取） |

## 基准覆盖

共 40 档（`Program.cs` 顶层的 `profiles` 数组），包含 17 档调度器/发布器/几何/查表/时间轴/作者 UI/高密度团队场景（`rotation ui publish` cap `16 B/frame`、`hotkeys idle` cap `16 B/frame`、`priority replacement` cap `800 B/frame`，以及由 `HighDensityRaidScenario` 驱动的 `multi-target AoE targeting & mitigation` 与 `8-party healer & raid-buff decisions` 2 档，cap 均为 `32 B/frame`）及全部 23 个职业的决策热路径：
- `<job> decisions`（覆盖全部 23 个职业：诗人、机工士、绘灵法师、白魔法师、战士、骑士、暗黑骑士、绝枪战士、学者、占星术士、贤者、舞者、黑魔法师、召唤师、赤魔法师、武僧、龙骑士、忍者、武士、钐镰客、蝰蛇剑士、青魔法师、驯兽师，每档 cap `64 B/frame`）：均由 `RotationDecisionScenario` 通过可复用 `FrameView` 测量真实决策调用的每帧分配。

## 回归判定

回归判定由「相对倍数 + 绝对地板」、每档绝对上限 `caps` 与测量窗口 GC 代次门禁共同构成（`Program.cs` 顶层的 `caps` 字典与局部函数 `Compare`）：

1. **相对回归**：同时满足 `overshoot > --min-absolute`（默认 `0.05 B/frame`，常量 `DefaultMinAbsoluteBytes`）且 `actual > baseline * (1 + --max-regression / 100)`（默认 `20%`，`ParseOptions` 内 `maxRegressionPercent` 初值）时判回归（`Compare` 内的 `overshoot` 判断）。纯百分比会在 `0 B/frame` 基线档把任何微弱抖动误报为回归；纯绝对地板无法约束高分配档的倍增。
2. **绝对上限 `caps`**：每档必须在 `caps` 字典声明硬上限，缺 cap 抛错，超 cap 判失败（`Compare` 内的 `uncapped` 检查与 `cap` 判断），防止基线随回归被 `--update-baseline` 逐步抬高。
3. **GC 代次门禁**：每个档位在测量前强制执行干净的 `GC.Collect` + `WaitForPendingFinalizers`；`cap <= 32` 的零分配档位在测量窗口内不允许触发任何 GC（`Gen0 == 0 && Gen1 == 0 && Gen2 == 0`），其余档位不允许触发 `Gen2` GC。
4. **集合一致性**：实测 profile 集合与 `Assets/benchmark-baseline.json` 必须一一对应且无重名；增删 profile 后需执行 `--update-baseline` 更新基线。
5. **退出码**：`0` 达标（或 `--update-baseline` 写完基线）；`1` 超阈值、触发禁用 GC 或基线缺失；`2` 用法错误、选项非法或基线格式错误。

## 验证

```powershell
dotnet run --project acr/test/AEAssist4.CombatRoutine.Benchmarks -c Release -p:Platform=x64 -- --output artifacts/CombatRoutineBenchmarks
```
