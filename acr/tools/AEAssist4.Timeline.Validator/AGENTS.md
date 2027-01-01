# AEAssist4.Timeline.Validator — 时间轴与 ACR 离线校验 CLI

时间轴、副本轴 JSON 与外部 ACR 包的离线校验/生成/评测 CLI（输出 `Output/Tools/Timeline.Validator/`）。

## 直属类型与子目录

- `Program`：CLI 子命令路由与退出码分发。
- `SharedAssemblyResolver`：模块初始化器兜底从 `Core/` 解析宿主共享 Roslyn 程序集，供打包后 `TimelineSkills/cli/` 运行。
- `TimelineCliConfig`：用户级持久化配置（`%LocalAppData%\AEAssist4\timeline-cli.json`），管理 FFLogs OAuth 凭据、区服与 `Packs/`（`packsDir`）探测；`runtime-paths.json` 指针按 schemaVersion=2 读取 `packsDir`/`bundledPacksDir`。
- `TimelineDeployer` / `TimelineDeployOptions` / `TimelineDeployResult`：校验后部署 `encounter.json` / `<dutyKey>.job.json` 及扁平 `P*.cs` 脚本到用户内容包 `<packsDir>/<packId>/duties/<dutyKey>/timeline/...`（默认 `local`，`_official` 只读），覆盖前自动 `.bak` 备份。
- `Validation/`：
  - `ContentPackValidateCommand` 通过 `AEAssist4.ContentPacks` 校验整包，再检查轴与阶段、职业脚本、预报及流程的语义绑定。
  - `VerifyAcrCommand` / `VerifyAcrEntryReport` / `VerifyAcrReport`（`verify-acr`）：加载冻结 ACR 包、导出能力清单、战斗烟雾检查。
  - `CapabilitiesCommand` / `ExportedAcrPackage`（`export-capabilities`、`export-api`）：经 `PackageAssemblyLoadContext` 与 `JobCatalog` 导出 `AcrCapabilityManifest` 与 `AcrTimelineApiDocument`（按目录缓存）。
  - `TimelineValidatorRunner` / `ValidationRequest` / `ValidationReport` / `ValidationReportSerializer` / `ValidationFinding` / `ValidationLevelResult` / `ValidationLevel` / `ValidationSeverity`、`TimelinePositionalScriptAnalyzer` 与 `TimelineL1Validator`–`TimelineL5Simulator`（`validate`）：L1–L5 五级校验（L1 清单、双端 `scripts[]` 与可选 `positionalLocks[]`/事件 `positionalLock`、L2 阶段图/`TLSC*`/`TLPL*`/`TLEN*`/`SEC*`/`CS*`/封包回退告警、`Variable` 与脚本真北引导参数校验、L3 绑定、CD 推演与近战 2 层/45s 真北充能可行性校验、L4 沙箱与 `<0.2ms` 预算/ALC 卸载、L5 多路径/`Variable` 分支仿真与真北/锁窗指标，支持 `FastSimulation` 与 `ScriptOverrides`）。
  - `SyncEncounterCommand`（`sync-encounter`）：副本轴改动后同步 `.job.json` `encounterHash` 并校验 L1–L3。
  - `EvalBardCommand` / `BardEvalModels` / `FflogsBardReferenceLoader`（`eval-bard`）：诗人多场景多种子仿真、FFLogs Top-20 对照与防退化门禁。
  - `EvalAcrCommand` / `AcrEvalModels`（`eval-acr`）：跨职业多场景多种子纯优先级策略评测与 `--compare` 基线对比，支持 `--suite <default|stress|all>` 切换默认 6 场景与 4 项高难压力场景、`--tape-dir <dir>` 真实 FFLogs `EncounterTape` 三引擎闭环评测（复用 `AEAssist4.CombatReplay`）、`--workers <N>` 多进程分片与 `--setting <key>=<value>` 覆写。
  - `AuditAcrCommand` / `AcrAuditModels` / `AcrOracleSolver`（含 `ComputeResidualResourceHeuristic`）/ `AcrStressFixtures` / `FflogsJobAuditLoader`（`audit-acr`）：Layer 1 模型驱动束搜索上界 + 真实 ACR 策略续演反事实归因 + FFLogs 共识与结构不变量 + Layer 3（`--grid`）20 格（`--grid-suite default`）及 4 格高难压力扩展（`stress|all`，共 24 格）网格证伪，支持 `--workers <N>`（网格多进程分片）与 `--setting <key>=<value>`。
  - `EvalWorkerCommand` / `EvalWorkerReport` / `AcrOptimizationRegistry`（`eval-worker`）：覆盖全 23 职业的免重编译单进程隔离评估器（`--suite fast|full|grid-full|stress`），约定式反射发现 `<Job>Tuning` / `<Job>ResidualOverride` 并注入 `--tuning-json` / `--residual-json` 与 `--setting <key>=<value>`。
  - `OptimizeAcrCommand` / `AcrOptimizeReport`（`optimize-acr`）：统一跨职业闭环优化命令——`--mode residual`（Route A 残差提升，需显式传入 `--candidates <path.json>`，按 `AcrOptimizationRegistry` 生成 `<Job>ResidualRules.g.cs`）与 `--mode param`（Route B 坐标模式 + `(1+λ)` 演化搜参，配合 `--param-spec <path.json>`），以并行 `eval-worker --suite fast`（`--workers <N>`）快筛并经 `full`/`grid-full` 严格门禁接收。
  - `EncounterReplay` / `ReplayOracle` / `ReplayBoundary` / `ReplayVisit` / `ReplayResult`（`replay-encounter`）：投影 FFLogs 读条、`ActionEffect`、状态、HP 与可选中边沿到阶段追踪器，校验入段顺序与 ≤500ms 误差。
  - `SimulatorReplay` / `ReplaySimulationResult`（`replay-simulator`）：用共享 `ReplayInputLoader` 加载上游 `ReplayFightTimeline`，经 `ReplayWorldPlayer` 喂给 `SimulatedCombatWorld` 阶段图并与同一份 `ReplayOracle` 按 ≤500ms 容差对账；支持 `--set`、`--drop-first-cast` 与 `--step-ms`（1..500ms）。
- `Generation/`：`generate-encounter`、`analyze-encounter`、`compose-encounter`、`enrich-encounter`、`generate-job`、`parse-job`、`audit-mechanics`、`inspect`。`FflogsEncounterSampler` 要求 `cacheSchemaVersion >= 2`（支持 `--resample`）；`DefensiveActionCatalog` 与 `PlayerResponseEventFilter` 执行 4 信号玩家响应蒸馏；`MultiLogPhaseAnalyzer` 合成阶段规格 DSL（`IEncounterPhaseSpecScript`/`EncounterPhaseSpecBuilder`/`TriggerSpec`/`PhaseSpecScriptCompiler`，支持 `pool`/`keepActions`/`eventKind`/`expectedDurationMs`）；`JobTimelineGenerator` 生成 `.job.json` + 扁平 `P*.cs`；`JobPlanProjector`（`parse-job`）输出 `JobPlanProjection`；`MechanicBinding` 审计机制语义。
- `Studio/`：`init`、`deploy`、`studio` 本地 Gantt Web 服务（`TimelineStudioServer`、`StudioStaticAssets`、`StudioWorkspaceDiscovery`、`StudioPathGuard`、`StudioApiContracts`、`StudioPackLayout`）；`studio` 参数为 `--packs-dir`/`--bundled-packs-dir`，按 `<packsRoot>/<packId>/duties/*/timeline/{encounter.json,jobs/*/*.job.json}` 发现包时间轴，从 `<pack>/global/duties/metadata.json` 解析难度分组，`_official` 与内置 Packs 只读，部署默认写用户包 `local`。

## 子命令与退出码

- `init` / `deploy` / `studio` / `export-capabilities` / `export-api` / `verify-acr`：凭据配置、时间轴部署、Gantt 服务、能力与文档导出及包自检。
- `eval-bard` / `eval-acr` / `eval-worker` / `optimize-acr`：策略评测、防退化门禁、免重编译单进程快筛与跨职业 Route A/B 闭环优化（支持 `--suite`、`--workers`、`--setting`；`optimize-acr --mode residual` 需显式传 `--candidates`）。
- `audit-acr`：离线双源预言机、真实 ACR 反事实归因与 `--grid` / `--grid-suite <default|stress|all>` 网格证伪（支持 `--workers`、`--setting`）。
- `validate` / `sync-encounter` / `replay-encounter` / `replay-simulator` / `generate-encounter` / `analyze-encounter` / `compose-encounter` / `enrich-encounter` / `generate-job` / `parse-job` / `audit-mechanics` / `inspect` / `--file` / `--dir`：时间轴 L1–L5 校验、同步、回放（生产追踪器 / 模拟世界阶段图）、生成、增强与审阅。
- 退出码：`0` 全部通过；`1` 校验/自检/评测退化失败、未匹配 ACR 或文件不可读；`2` 参数错误或未匹配 JSON。

## 验证

```powershell
dotnet exec Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll verify-acr --acr-dir Output/Release/ACR
dotnet exec Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll eval-acr --job pct --acr-dir Output/Release/ACR --seeds 1,2,3
dotnet exec Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll audit-acr --job mnk --acr-dir Output/Release/ACR --grid
```
