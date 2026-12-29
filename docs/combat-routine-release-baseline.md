# CombatRoutine 发布与客户端基线

## 支持范围

- **Contracts ABI 版本握手**：`CombatRoutineContractVersion`（`Current = 3`、`MinSupported = 1`，支持区间 `[1, 3]`）与 `[assembly: CombatRoutinePackage(..., ContractVersion = ...)]`。宿主按程序集特性的命名参数判定版本：未显式写 `ContractVersion` 的旧包按 v1，显式版本不兼容即在入口前拒绝加载；旧 v1/v2 包不重编仍可加载并保持旧回调，v3 且显式注册 `WithCandidates`/`WithOutlook` 才启用协作能力。Contracts 程序集始终由宿主默认加载上下文提供，保证类型身份唯一。
- **ACR 信任模型**：仓库与发布流程控制的同进程受信任内部 DLL，不做安全沙箱、签名或程序集黑名单。
- **生产 ACR identity**（23 个）：
  - 防护职能：骑士 `AEAssist.ACR.PaladinAI::ai.pld`、战士 `AEAssist.ACR.WarriorAI::ai.war`、暗黑骑士 `AEAssist.ACR.DarkKnightAI::ai.drk`、绝枪战士 `AEAssist.ACR.GunbreakerAI::ai.gnb`
  - 治疗职能：白魔法师 `AEAssist.ACR.WhiteMageAI::ai.whm`、学者 `AEAssist.ACR.ScholarAI::ai.sch`、占星术士 `AEAssist.ACR.AstrologianAI::ai.ast`、贤者 `AEAssist.ACR.SageAI::ai.sge`
  - 近战输出：武僧 `AEAssist.ACR.MonkAI::ai.mnk`、龙骑士 `AEAssist.ACR.DragoonAI::ai.drg`、忍者 `AEAssist.ACR.NinjaAI::ai.nin`、武士 `AEAssist.ACR.SamuraiAI::ai.sam`、钐镰客 `AEAssist.ACR.ReaperAI::ai.rpr`、蝰蛇剑士 `AEAssist.ACR.ViperAI::ai.vpr`
  - 远程物理：吟游诗人 `AEAssist.ACR.BardAI::ai.bard`、机工士 `AEAssist.ACR.MachinistAI::ai.mch`、舞者 `AEAssist.ACR.DancerAI::ai.dnc`
  - 远程魔法：黑魔法师 `AEAssist.ACR.BlackMageAI::ai.blm`、召唤师 `AEAssist.ACR.SummonerAI::ai.smn`、赤魔法师 `AEAssist.ACR.RedMageAI::ai.rdm`、绘灵法师 `AEAssist.ACR.PictomancerAI::ai.pct`
  - 设限特职：青魔法师 `AEAssist.ACR.BlueMageAI::ai.blu`、驯兽师 `AEAssist.ACR.BeastmasterAI::ai.bst`
- **游戏客户端**：Dawntrail 7.x，等级同步 1–100，动作与状态数据以当前客户端为准。
- **运行环境**：Windows 10+ x64、.NET 10 SDK、XIVLauncherCN / Dalamud dev API（`%AppData%\XIVLauncherCN\addon\Hooks\dev\`）。

## 发布门禁

仓库为单仓双根（宿主 `AEAssist4.sln`、ACR `acr/AEAssist.ACR.sln`），构建顺序**先宿主、后 ACR**（或单独构建 `acr/AEAssist.ACR.sln`，其经 `ProjectReference` 自动编所需宿主工程），配置仅 `Debug` / `Release`，平台固定 `x64`。全部 `AEAS0001`–`0015` 分析器均为 `Error` 级别、源生成器均为 `IIncrementalGenerator`，日常门禁默认增量构建；`-t:Rebuild` 仅在 `-Tier full` 或干净构建/警告基线核对时启用。

```powershell
# 1) 宿主整体构建（增量；干净重建/警告基线加 -t:Rebuild）
dotnet build AEAssist4.sln -c Release -p:Platform=x64

# 2) ACR 半边构建（包输出到 Output/<配置>/ACR/<目录名>/；常规校验加 -p:GenerateTimelineApiDocs=false）
dotnet build acr/AEAssist.ACR.sln -c Release -p:Platform=x64 -p:GenerateTimelineApiDocs=false

# 3) 宿主与 ACR 自动化测试（-p:Platform=x64 必填，使用 in-process runner）
dotnet test/AEAssist4.CombatRoutine.Tests/bin/x64/Release/AEAssist4.CombatRoutine.Tests.dll -trait- gate=perf -automated -noColor
dotnet test/AEAssist4.CombatRoutine.Tests/bin/x64/Release/AEAssist4.CombatRoutine.Tests.dll -trait gate=perf -automated -noColor
dotnet acr/test/AEAssist4.CombatRoutine.AcrTests/bin/x64/Release/AEAssist4.CombatRoutine.AcrTests.dll -automated -noColor

# 4) 时间轴 schema v4 与 ACR 无头校验
dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll --dir test/AEAssist4.Simulation/Schedules
dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll verify-acr --acr=BardAI --duration-sec=10

# 4b) 内容包逻辑索引（宿主索引完整性 + ACR --pack L1–L3；不编译 1576 份职业脚本）
dotnet Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll validate-pack --pack data/packs/_official
dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll validate --level=all --pack data/packs/_official

# 5) 性能分配门禁（超基线阈值即 exit 1）
dotnet acr/test/AEAssist4.CombatRoutine.Benchmarks/bin/x64/Release/AEAssist4.CombatRoutine.Benchmarks.dll --output artifacts/CombatRoutineBenchmarks

# 5b) 协作新增热路径性能专档（5 轮交错；常态 P99 110% 门 + A/A 噪声门；不属 gate-run 固定步骤）
dotnet acr/test/AEAssist4.CombatRoutine.Benchmarks/bin/x64/Release/AEAssist4.CombatRoutine.Benchmarks.dll --collaboration-perf

# 6) 职业无关模拟器校验（无头 / OpenGL 窗口）
dotnet Output/Release/Simulator/AEAssist4.Simulator.dll --headless-smoke
dotnet Output/Release/Simulator/AEAssist4.Simulator.dll --combat-smoke

# 7) 规格校验（需本地安装 openspec CLI）
openspec validate --all --strict
```

### 配置与重载约束

- **宿主与 ACR 配置必须一致**：`Output/<配置>/ACR/` 按配置分层，Release 宿主只读取 `Output/Release/ACR/`。配置不一致会导致包缺席或加载期契约成员不匹配。
- **修改 Contracts 需重载插件**：Core 与 Contracts 在插件加载时装配，仅点击「重载 ACR」不会刷新已加载的 Contracts，需在 `/xlplugins` 中重新加载插件。
- **发布目录约束**：每个 ACR 包位于 `Output/<配置>/ACR/<目录名>/<目录名>.dll`（目录名等于入口程序集名，同目录放必要私有依赖），不得包含 `AEAssist4.CombatRoutine.Contracts.dll` 或 `AEAssist4.Jobs.dll`。
- **break-before-make 重载**：候选目录校验或容量失败时撤掉该候选全部资源，本轮该目录缺席，不保留旧 publication。

### 性能门禁口径

`AEAssist4.CombatRoutine.Benchmarks` 对比 `acr/test/AEAssist4.CombatRoutine.Benchmarks/Assets/benchmark-baseline.json` 的每档 `B/frame`：任一档同时超过相对 `+20%` 且绝对 `+0.05 B/frame` 时返回退出码 1；基线文件缺失同样返回 1。`cap <= 32` 的零分配档位在测量窗口内不允许触发任何 GC（`Gen0 == 0 && Gen1 == 0 && Gen2 == 0`），其余档位不允许触发 `Gen2` GC。门禁只比较分配量与 GC 代次、不比较耗时。有意的分配变动需显式运行 `--update-baseline` 并随代码提交。

宿主侧另由 `gate=perf` 测试（`Perf & GC gate`）守卫核心热路径零分配、快照/IPC 调用次数复杂度与可回收 ALC 卸载。

### 协作新增热路径性能专档（B14）

`--collaboration-perf` 以同机 Release、每档预热 10 000 / 测量 100 000 更新、A1/B/A2 交错 5 轮、逐帧 `Stopwatch` 取各轮 P99 中位数的口径，测量三类新增热路径：`candidates`（三候选最坏分支：3 候选全被只读预检跳过；重算帧为每 16 帧 4 项非法整批拒绝）、`forecast`（B07 缓存命中查询；重算帧为 `NextWakeAtMs` 唤醒的 `Collect+Project`）、`outlook-budget`（Outlook 预告 + `MechanicsSolverHintsAdapter.Convert`；重算帧为每 8 帧 `MotionConstraintBudget.Compute/EvaluateCast`）。A/B 共享同量 `MechanicsSolverHintsAdapter.Convert`、同源预算基础工作与共享决策体（模拟旧规则链成本），差异只剩新增机制。门槛只施加于**常态帧 P99 中位数**（B/A ≤ 110%）与 **A/A 噪声门**（两份旧行为基线常态 P99 比 ≤ 110%，超限判环境不合格、不放宽基线）；重算帧在基线 A 无等价路径（基线不等价），只记录比值/绝对值/触发频率，不作放行依据；同步回退率与排队年龄只记录。

最终 5 轮（`artifacts/collaboration/b14-performance.json`，`environmentQualified=True`、`gatePassed=True`、exit 0）：

| 专档 | A/A 常态 P99 比 | 常态 P99 B/A | 重算 P99 B/A | B 测量分配 | B GC (0/1/2) | 结论 |
|---|---:|---|---:|---|---:|---|
| `candidates` | 1.071（合格） | **1.090 ≤1.10（通过）**：A 21.0/22.5µs、B 23.7µs（+约 2µs/帧） | 1.068（观测） | 0 B | 0/0/0 | gate=True |
| `forecast` | 1.000（合格） | **1.000 ≤1.10（通过）**（缓存命中读取） | 16.923×（基线无等价重算路径；仅记录，不适用/不宣称通过） | 4,564,883 B/100k 帧（45.6 B/帧均摊；B07 重算约 5.7KB/次 × 800 次） | 0/0/0 | gate=True（仅常态帧） |
| `outlook-budget` | 1.005（合格） | **0.993 ≤1.10（通过）** | 1.004（观测） | 0 B | 0/0/0 | gate=True |

迭代/失败轮次保留：首轮全量 A/A 1.114 环境不合格、candidates 1.87×（基线 A 未含旧规则链成本，判定基线不等价，改进为共享决策体并关闭诊断隔离）；第二轮 candidates 常态 **1.185 > 1.10 未通过**（原始失败轮次保留）；最终在 `ResolverCandidateGate`/`FacingGateEvaluator` 增加语义等价快路径后为 **1.090**（约 1% 余量、对负载敏感；未减少预检次数/未改拒绝原因与顺序/未放宽基线或门槛）。forecast 常态 0 分配；`CollaborationPerfGateTests`（4/4，10 000/100 000 帧、诊断关闭）断言三类新增稳态分配差 0 B、且测量窗口三代 GC 0/0/0；共享 `OnSubmissionFailed(..., ICombatFrame)` 对 `CombatFrame` 装箱约 1.9KB/次为既有路径（A/B 相同），不计入常态零分配口径。B07 缓存未命中重算的 `Collect+Project` 分配按 Lead 指示只测量报告、未改 B07。

未验证边界：真机 Dalamud/网络回包/RTT/角度与真实 FFLogs 副本回放未跑；跨机器/跨 CPU 绝对耗时不具可比性（仅同机 5 轮中位数）；candidates 余量约 1%，对并发负载/机器抖动敏感；`RuntimePerfGateTests` 12/12 与 `CollaborationComparisonTests` 10/10 为定向回归，不等于真机性能结论。

### Benchmark gate 修复与真实归因（B14）

- **旧失败（历史证据保留）**：B14 首次 FullGate 18 步中 17 步 exit 0，唯一失败为 `Benchmark gate`，实际 **14 个 `* decisions` 档超门**（PCT 58.11、DRK 35.65、GNB 22.96、SCH 54.19、AST 50.87、DNC 36.84、BLM 4.59、SMN 71.43、MNK 56.97、DRG 11.52、NIN 8.98、RPR 30.81、VPR 23.94、BST 118.34；SMN/BST 超 cap 64；baseline 均 `0.00256 B/frame`）。当时曾暂判为“HEAD 既有 stale baseline”；**后续归因推翻了该判断**：不是基线漂移、不是基线后故意新增功能所需分配。旧失败日志与快照保留在 `artifacts/collaboration/b14-benchmark-fullgate-failure.log`、`artifacts/collaboration/b14-benchmark-{before,current,attr2,runA,runB}/` 与 `artifacts/handoff/b14-perf-rollback.md`（历史）。
- **归因**（`artifacts/collaboration/b14-benchmark-attribution.md`）：`AE4_BENCH_ATTRIBUTE=1`（默认关闭的基准工程诊断开关）分阶段计量显示 14 个超门档全部 `total == other`（**发布器内部、回调之前**），`preamble=view=update=resolver=0.00`；修复前同机多轮值随 JIT 分层/PGO 波动（PCT 58.11/71.31/78.67、BST 118.34/132.96/131.11）。根因链：`HeadlessCombatHarness.Publish → CombatFramePublisher.TryPublishCore → NoteGaugeAnomalies → GaugeBounds → IJobClient.TryReadTimelineField`；**14 个职业 JobClient 的 `TryReadTimelineField` 对 `IReadOnlyList<CustomGaugeFieldMetadata>`（`Fields`，Scholar/Viper 为 `SnapshotFields`）使用 `foreach`**，走接口 `GetEnumerator()` 每次装箱枚举器（每 bound 每帧 1 次堆分配）。有自定义量谱字段的 14 个职业（BST/PCT/DRK/GNB/SCH/AST/DNC/BLM/SMN/MNK/DRG/NIN/RPR/VPR）恰为超门 14 档，其余 9 职业 `GaugeBounds` 为空或走 `switch` 为 0；生产每帧发布都经过该路径，属**意外分配**，不在 B14 的 `SchedulerDiagnostics`/`FrameworkUpdateScope`/候选/方向/Outlook 路径，也非 ACR resolver/`OnUpdate`（归因均为 0）。
- **修复（语义不变）**：14 个 `src/AEAssist4.Jobs/<Job>/<Job>JobClient.cs` 的 `TryReadTimelineField` 改为按索引 `for (var index = 0; index < Fields.Count; index++)` 遍历并 `Fields[index]` 匹配（Scholar/Viper 用 `SnapshotFields`）；匹配顺序、`StringComparison.Ordinal` 比较、`value = Read(reading, metadata.Slot)` 与返回值完全一致，不改变量谱读取、诊断或 ACR 决策输出；`NoteGaugeAnomalies` 语义未改。
- **修复后读数**：按 FullGate 相同命令/判定 `...Benchmarks.dll --output artifacts/CombatRoutineBenchmarks` → **exit 0**，`all 40 profiles within the gate (max +20% or +0.05 B/frame).`；**40/40 档通过**，**24 个 `*decisions` 档（23 职业 decisions + `8-party healer & raid-buff decisions`）全部 `0.00256 B/frame`**（修复前超标 14 档全部回到 0.00256；其余 9 个职业档原本即 0.00256）；连续第二次完整运行同样 exit 0 且全部 decisions 0.00256；`AE4_BENCH_ATTRIBUTE=1` 复测 23 个职业 decisions 的 `total/preamble/view/update/other` 均 0.00（日志 `artifacts/agent-logs/b14-benchmark-gate-final.log`、`b14-benchmark-attribution-after.log`，结果目录 `artifacts/collaboration/b14-benchmark-{after-gaugefix,attr-after}/`；最终 FullGate 结果见 `artifacts/CombatRoutineBenchmarks/benchmark-results.json`）。
- **baseline/caps 未改**：**未更新 `benchmark-baseline.json`**（旧值/新值均 0.00256，无 `--update-baseline`、无 note；文件无 diff），**未调整 `caps`**（SMN/BST 不再接近/超过 64；64/32/16/800 等上限保持原值），未放宽任何门禁；旧失败由意外分配造成，不属于评审接受的基线更新情形。
- **聚焦验证**（Release）：Benchmarks/Host/AcrTests 构建 0 error；Host `JobCatalogTests` 10/10、`GameFactsSnapshotTests` 5/5、`JobFactsBoundaryTests` 2/2、`CombatContractsTests` 37/37；ACR 代表职业 `BeastmasterCombatRunTests` 19/19、`SummonerCombatRunTests` 43/43、`PictomancerCombatRunTests` 45/45；均 0 failed、exit 0。
- **边界**：`AE4_BENCH_ATTRIBUTE=1` 仅用于基准工程归因诊断（默认关闭，不参与 gate 判定/输出/基线）；归因在本机 `.NET 10.0.16/x64/Server GC off` 下测得；修复前存在 JIT 分层相关运行间波动（旧值多轮已保留）；全量迁移（旧根删除、2446 条全部 `bundle`）后的全量 `verify all`/`FullGate`/`build-release.bat full` 已由 Lead 统一重跑并全绿，结果见下节。

### 验证现状与存量失败处置（B14 → S2 全量迁移）

- **全量迁移前（bundle 样本阶段，历史）**：上一轮统一验收为 `verify all` 9209 用例 0 failed、FullGate 18/18 步 exit 0、`build-release.bat full` exit 0/42.7s、ZIP 2859 files/14.44 MB、readback 2446 条；当时仅 116 条 `bundle` 搬迁、其余条目仍走旧根。该批数字**不再代表当前全量迁移后状态**，保留作历史对照；当前最终读数见下节。
- **S2 全量迁移收尾（Lead，2026-12-28）**：首次统一 verify（`lead-migration-verify-all.log`）ACR 41 失败全部由 content 迁移 AcrTests 修复（AcrTests 全量单跑 4261/4261，`artifacts/agent-logs/s2-acrtests-full-final.log`）；host 的 `FrameworkActionTests` 单失败修复；`ContentPackDistributionTests` 的“路径不得含 repoRoot”断言在 TEMP 重定向到仓库 `.tmp` 时误判，改为校验不引用源码内容根（`data/packs/_official`/`acr/config/timelines`），仓库内 TEMP 下 3/3 通过后重跑 FullGate 全绿（详见 `artifacts/handoff/s2-full-content.md`、`s2-full-acrtests.md`）。content-packs §7 另记 `uwu` 逐轴 L1–L5 PASS（16.6s，2 既有 warning）。
- **定向**：`RuntimePerfGateTests` **12/12**、`CollaborationComparisonTests` **10/10**；`CollaborationPerfGateTests` 4/4、`CollaborationRollbackTests` 5/5、`CollaborationRollbackAcrTests` 4/4；既有 `LegacyBinaryCollaborationTests` 3、`CollaborationOutlookTests` 30、`UpdateRequestBudgetTests` 10、`UpdatePipelineTests` 4、`CombatSchedulerTests` 92、`MovementClosedLoopPipelineTests` 17、`EncounterForecastFusionTests` 13、`JobMobilityProfileTests` 6、`GameFactsSnapshotTests` 5 全绿。
- **存量失败处置**（B14 期间修复/验证，均非放宽）：BlueMage 11389 由 Lead 补 `Jobs` snapshot 后复跑 `JobMobilityProfileTests` 6/6、`GameFactsSnapshotTests` 5/5，BlueMage ACR 含于 `verify all`/FullGate Test ACR 全绿；`BaseClassAI` 的 `timeline-api.*` 定位为 HEAD 既有工具/门禁口径缺陷，`Timeline.Validator` 的 `RunExportApi` 跳过 `BaseClassAI` 文件夹（`export-capabilities` 不变、`GenerateTimelineApiDocs=false` 语义一致），`PackageOutputHygieneTests` 1/1；`UnifiedAcrControlSurfaceTests` 的 MachinistAI `no-splash` 期望按 #252 默认可见开关修正，3/3；`UpdatePipelineTests.RunUpdatesFailureInvalidatesPublications_NextUpdateStartsClean` 因 `FrameworkUpdateScope` 按线程复用、旧作用域序号被下一次 Update 复位，改为在失败当次 Update 内捕获序号断言递增（语义不变），4/4；B15b 实验文案 6 处超限由 b15b 修复后 `check-ui-copy` 0 问题；B15b 导致的 `BlackMageCombatRunTests` 1/131 断言由 Lead 改为允许唯一默认关闭的实验设置，最终 131/131 通过。

### 最终验收读数（S2 全量迁移，Lead 统一运行）

- `verify.ps1 -Configuration Release -Scope all -AllTests`（合并 `origin/main` 21 个上游提交后最终复验）：**exit 0，all green，371s；9551 用例 0 failed / 0 skipped**：host **4520**、native **86**、ACR **4279**、mechanics **452**、dutyflow **125**、dutydatagen **89**（日志 `artifacts/agent-logs/lead-merged-verify-all2.log` / `.exit.txt`）。上游新增测试中 6 处仍指向已删除的 `data/duties`，已改到官方包路径；`CurrentContractsSurface.txt` 按上游新增 ExactAction 表面重生成；15 个上游修改的 duties 脚本已落入 `data/packs/_official/duties/` 并重建索引（2446 条，SHA-256 `20ba61ae4fb8d3d6216e56be82a2a92c11f5365b110faec54fd9d5791e34a151`）。
- `tools/gate/gate-run.ps1 -Tier full`（合并上游后最终复验）：**exit 0，18/18 步全部 exit 0**：PowerShell AST 1s、UI copy 0s、Build host 25s、Build ACR 20s、ContentPack validate-pack 1s、Timeline pack validate 5s、Export timeline API docs 1s、Plugin output layout 0s、Timeline schema verify 0s、sync overrides 0s、override tests 4s、pos-plan audit 19s、audit-legacy 0s、Test ACR 220s、Verify ACR 2s、Test host 132s、Test native 1s、Perf & GC 2s、**Benchmark gate 19s exit 0（40/40 档、24 个 `*decisions` 全部 0.00256）**；日志 `artifacts/agent-logs/lead-merged-fullgate.log`、`artifacts/gate-run.log`、`artifacts/CombatRoutineBenchmarks/benchmark-results.json`。
- `cmd /c build-release.bat full`（合并上游后最终复验）：**exit 0，44.9s**；`Output/Release` 仅 `Packs/_official`（2660 files = `pack.json` + 2659 内容文件），**无 `Duties/`、无 `Timelines/`**；`AEAssist4.zip` **2746 files / 14.28 MB**，仅 `Packs/_official/`（2660 条），无旧 `Duties/`/`Timelines/` 条目；**readback 2446 entries verified**；Studio tools zip **25.87 MB/181 files**；TimelineSkills smoke L1–L5 PASS（warnings=2）+ `PACK PASS 2446`（日志 `artifacts/agent-logs/lead-merged-build-release-full.log` / `.exit.txt`）。
- **边界**：overworld 195 文件物理迁移但不入索引、激活未验证；用户内容包授权/生命周期 UI 未接（`ContentPackLifecycleService` 仅核心；Studio 写入的 `Packs/local` 运行时不会自动加载）；Linux/CI/真机未跑；Studio 无浏览器/真机冒烟；`--pack` 不编译 1576 份 job 脚本；无真实 forecast（`forecast=0`）；`sync-timeline-i18n-dict.mjs` 未联网运行；全量迁移后未重跑 `DutyDataGen validate --data .../duties`（443 脚本严格 Roslyn；逐轴 L5 抽测 `uwu` L1–L5 PASS、AcrTests 4279 全绿）。OpenSpec 规格已同步并归档（13 delta → 39 个主规格；`openspec validate --specs` 39/39；归档 `openspec/changes/archive/2026-12-28-unified-combat-collaboration-architecture/`）；`TimelineRepositoryLayout` 仅作为已退役 public 类型保留以维持 Contracts ABI。详见 [content-packs.md](content-packs.md) §8。

### 能力回滚（B14）

不新增生产默认行为；能力关闭点与回退证据见 [architecture.md](architecture.md) 的「协作能力回滚与关闭点（B14）」与 `artifacts/collaboration/b14-rollback.md`：候选/Outlook 关闭（不注册/不注入 channel）恢复旧 `Resolve` 唯一选路与 1 请求/1 attempt；无 forecast 源/投影关闭保持 `Unknown`、不伪造许可；B08 缺 `MaxStationaryMs` 回退旧 `MaxCastTimeMs`、B10 缺 `FacingGate` 快照回退旧 `SuppressTargetFacingActions`；旧 v2 DLL 运行前后哈希一致并走旧调度；赤魔/白魔/武僧旧 resolver 同帧确定性不变。**B05 `FrameworkUpdateScope` 与 B13 SAM `WithOutlook` 无运行时开关**（最小回退分别为代码级回退接线/移除声明或旧包）；B15a 离线续演不接线上，B15b 四项实验均为独立默认关闭的私有设置。

## 动画锁读数

`WORLD lock` 探针记录每次动作提交后的 `peak`（期间 `ActionManager.AnimationLock` 最大值）与 `spanMs`（非零跨度）。两次真机样本（195 s / 347 次提交 / 20 动作；2026-11-23 `Log-2026112301.log`，205 s / 134 次提交 / 19 动作）实测：

- 全部测试动作 `peak` 落在 **582–593 ms**（2026-11-23 样本全域 588.95–592.96 ms），逐动作差异小于采样噪声。
- 实测双插中位延迟：GCD 后第一发 oGCD 139 ms、第二发 666 ms。
- 模拟世界 `SimulatedActionTiming.DefaultAnimationLockMs = 600` 与调度器 `ActionExecutionHost.WeaveLockBudgetMs = 600` 均为 0.6 s 建模档位，不设按动作分表；真机运行期 `AnimationLockMs` 由 `MemApiAction` 直接读取 `ActionManager.AnimationLock`。

## CI

PR 检查独立运行：
- `.github/workflows/commit-messages.yml` 在 GitHub 托管的 Ubuntu 上检查[提交规范](../CONTRIBUTING.md)并运行更新日志/工具测试，无需 Dalamud。
- `.github/workflows/ui-copy.yml` 在本地化 JSON、`src/AEAssist4/**/*.cs` 或 `tools/check-ui-copy*.mjs` 变更时校验 UI 文案规范（`.githooks/pre-commit` 在本地同样覆盖增删了 `Loc(` / `Translate(` 的 `src/AEAssist4/**/*.cs` 改动）。
- `.github/workflows/linux-headless.yml` 在 `pull_request`（跳过纯文档及无关工作流）下自动检测改动范围并按需构建/测试 `host` 与 `acr`；支持 `workflow_dispatch` 指定 `region` 与 `rebuild`。

构建门禁流水线为 `.github/workflows/gate.yml`（仅支持 `workflow_dispatch` 手动触发，提供 `subset: all|host|acr` 与 `rebuild: true|false` 输入；日常门禁在本地运行 `tools/gate/gate-run.ps1` 或 `.agents/scripts/verify.ps1 -Full`），拆分为 `host` 与 `acr` 两个独立 job，均运行在自建 runner `[self-hosted, windows, x64, dalamud-dev]`，所有 `run` 步骤显式指定 `shell: powershell`（Windows PowerShell 5.1）。

| job | 步骤名 | 执行命令 / 口径 |
|---|---|---|
| `host` | `Verify Dalamud dev assemblies` | 检查 `%AppData%\XIVLauncherCN\addon\Hooks\dev`（或 `DALAMUD_HOME`）存在 `Dalamud.dll`、`Lumina.dll`、`Dalamud.Bindings.ImGui.dll` |
| `host` | `PowerShell AST gate` | `powershell -NoProfile -ExecutionPolicy Bypass -File tools/gate/check-powershell.ps1` |
| `host` | `UI copy gate` | `node tools/check-ui-copy.mjs` |
| `host` | `Content pack index validate` | `DutyDataGen validate-pack --pack data/packs/_official`（报告 `artifacts/content-pack/host-validate-pack.log`；末尾 `Upload content pack report (host)`） |
| `host` | `Build host` | `dotnet build AEAssist4.sln -c Release -p:Platform=x64`（`rebuild=true` 时加 `-t:Rebuild`） |
| `host` | `Plugin output layout gate` | 核对扁平 `Output/Release/AEAssist4` 与 `artifacts/bin/DutyDataGen.Lumina/AEAssist4.DutyDataGen.Lumina.dll`，禁遗留 `Core/`、`AEAssist4.Loader.*` 与 `*.log` |
| `host` | `Test host` | `run-tests.ps1 -Dll ...CombatRoutine.Tests.dll -Shards 4 -TraitNot gate=perf` + `dotnet test test/AEAssist4.NativeLayout.Tests -c Release -p:Platform=x64 --no-build --filter "gate!=perf"` |
| `host` | `Perf & GC gate` | `dotnet test` 串行运行 `CombatRoutine.Tests` 与 `NativeLayout.Tests` 的全部 `gate=perf` 用例 |
| `acr` | `Verify Dalamud dev assemblies` | 同上 |
| `acr` | `Build ACR` | `dotnet build acr/AEAssist.ACR.sln -c Release -p:Platform=x64 -p:GenerateTimelineApiDocs=false`（`rebuild=true` 时加 `-t:Rebuild`；不再冗余构建 `AEAssist4.sln`） |
| `acr` | `Export timeline API docs` | `dotnet exec Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll export-api --acr-dir Output/Release/ACR`（单次批量导出，取代 23 次按工程触发） |
| `acr` | `Timeline sync overrides check` | `python acr/config/timelines/tools/apply-sync-overrides.py --check` |
| `acr` | `Timeline sync override tests` | `python acr/config/timelines/tools/test_apply_sync_overrides.py` |
| `acr` | `Timeline content pack validate` | `Timeline.Validator validate --level=all --pack data/packs/_official`（报告 `artifacts/content-pack/acr-timeline-pack.log`；末尾 `Upload content pack report (acr)`） |
| `acr` | `Timeline audit legacy tests` | 规划源审计工具单测（`acr/config/timelines/tools/`） |
| `acr` | `Timeline pos-plan audit` | `python acr/config/timelines/tools/audit_pos_matrix.py --slug m10s` |
| `acr` | `Timeline schema verify` | `dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll --dir test/AEAssist4.Simulation/Schedules` |
| `acr` | `Test ACR` | `run-tests.ps1 -Dll acr/test/AEAssist4.CombatRoutine.AcrTests/bin/x64/Release/AEAssist4.CombatRoutine.AcrTests.dll` |
| `acr` | `Verify ACR` | `dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll verify-acr --acr=BardAI --duration-sec=10` |
| `acr` | `Benchmark gate` | `dotnet acr/test/AEAssist4.CombatRoutine.Benchmarks/bin/x64/Release/AEAssist4.CombatRoutine.Benchmarks.dll --output artifacts/CombatRoutineBenchmarks` |
| `acr` | `Upload benchmark report` | `if: always()` 上传 `artifacts/CombatRoutineBenchmarks` |

未进 CI 的两项：
- `--combat-smoke` 需要 OpenGL 窗口环境，本地验证；无头健康校验可用 `--headless-smoke`。
- `openspec validate --all --strict` 依赖外部 CLI，本地执行。

两条工作流均已静态更新为全量迁移后的路由（host 侧 `validate-pack`、acr 侧 `validate --pack` 与规划源审计），并上传 `artifacts/content-pack` 报告；旧根校验对象 `_baseline` 与 `data/duties` 路由已移除。但顶层尚未做跨侧报告绑定对账（读取两侧报告核对输入版本/绑定，缺任一侧即失败），且 `gate.yml`（仅手动）与 `linux-headless.yml`（Ubuntu）当前未在本机实际触发，YAML 仅人工审阅；`verify.mjs` 在 Windows Node 上以 `test-verify-routes.mjs` 验证与 `verify.ps1` 同构的路由，不代表 Linux 实跑。`--pack` 只做 L1–L3 微索引/forecast、encounter L1–L2 与 jobAxis L1，不编译 1576 份职业脚本、不跑 job L4/L5；完整 L1–L5 仍用逐轴 `validate --level=all --encounter ... --job ...`。内容包索引/授权/本地稿与边界见 [content-packs.md](content-packs.md)。

### 本地等价脚本（`tools/gate/gate-run.ps1`）

本地开发机若遇到 VSTest testhost 权限受限（`Win32Exception (5)`）或 `%TEMP%` 不可写，使用 `tools/gate/gate-run.ps1`：

- 将 `$env:TEMP` / `$env:TMP` 重定向至 `.tmp\ae4test`。
- 测试套件直接运行 xUnit v3 in-process runner（`dotnet bin/x64/Release/<工程>.dll -automated -noColor`），绕过 testhost 与沙箱 apphost 限制。
- 支持 `-Subset host|acr|all|auto`（默认 `all`）：`-Subset acr` 跳过 `AEAssist4.sln` 与宿主布局门禁，直接构建 `acr/AEAssist.ACR.sln`；`-Subset auto` 按 `git diff`（可选 `-BaseRef`，默认 `HEAD` + 未跟踪文件）自动路由，纯文档/Markdown 仅跑适用轻量静态检查；非 `full` 档下，纯作者规划源 `acr/config/timelines/{tools,plans}/**` 变更自动窄化为 `timeline-only`（仅跑 `Timeline.Validator --dir`、同步覆盖校验、规划源审计与 `*Baseline*,*Timeline*` 测试，跳过 23 职业 `CombatRunTests`、`LevelSyncMatrixTests`、`Verify ACR` 与 `Benchmark gate`），纯 `data/packs/**` 变更窄化为 `content-pack-only`（仅构建/复用 `DutyDataGen` 与 `Timeline.Validator`，跑两侧 pack 校验与规划源审计，跳过全量测试与布局门禁）；`data/packs` 与其它代码混合走保守 `all`；`data/duties` 路由与 `duty-data-only` 已移除；新增 `-ChangedFiles <a,b>`（实际参数名 `ChangedFileProbe`，`ChangedFiles` 为别名）探测参数仅用于路由复现/测试；`-Changed` 为 `-Subset auto -Incremental` 快捷开关。
- 支持 `-Tier quick|perf|std|full`（默认 `std`）：`quick` 跳过 `Verify ACR`、`Perf & GC gate` 与 `Benchmark gate`；`perf` 跳过全量单元测试与 `Verify ACR`，直跑 `Perf & GC gate` 与权威全量 `Benchmark gate`；`std` 为日常提交全覆盖（默认增量构建）；`full` 默认加 `-t:Rebuild`。可用 `-Incremental` / `-Rebuild` / `-NoBuild` 显式覆盖构建模式。
- 内容包与规划源路由（`verify.ps1`/`verify.mjs` 与 gate 同口径，Pack v2）：`data/packs/**` 触发 `ContentPack validate-pack` + `Timeline pack validate --level=all`；`global/duties/**` 或非 `timeline/` 的 `duties/<dutyKey>/**` 变更按受影响副本触发 `DutyDataGen validate --data data/packs/_official`；`forecast.json`/`*.forecast.json` 追加 `Timeline forecast companion L1`（同目录 `encounter.json` / `<slug>.encounter.json` 的 `validate --level=L1`）；`data/packs/_official/duties/<dutyKey>/timeline/{encounter.json,jobs/<acrId>/<dutyKey>.job.json}` 变更追加逐文件 `Timeline encounter axis` / `Timeline job axis` 校验（索引面由 `--pack` 核对）；作者规划源 `acr/config/timelines/{tools,plans}/**` 触发 `Timeline tools unit tests` 与 `Timeline pos-plan audit (m10s)`；`acr/config/timelines/tools` 或基准副本轴变更触发同步覆盖检查。正常 `all`/`acr` 构建后两侧各跑一次 pack 校验（及 `DutyDataGen validate --data data/packs/_official --strict-warnings`），失败即停。`test-verify-routes.mjs` 验证两脚本实际检查集合相等（`PASSED`）。
- 构建完成后按依赖分组执行：内容包两侧校验、`Timeline schema verify`、`Timeline sync overrides`、`Timeline sync override tests`、`Timeline pos-plan audit`、`Timeline audit legacy tests`、`Test ACR`、`Verify ACR`（`std|full`）、`Test host` 与 `Test native layout` 并行跑完后，再按 `-Tier` 串行执行 `Perf & GC gate` 与 `Benchmark gate`（不包含 `--headless-smoke`，需单独执行）。
