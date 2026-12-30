# AEAssist4.CombatRoutine.AcrTests — ACR 侧场景与门禁测试

覆盖全部 23 个战斗职业及 `BaseClassAI` 的端到端场景、纯优先级规则链、公共库、协作契约、时间轴五级校验与脚本联动、包生命周期、宿主接线与 UI 行为。对宿主内部面一律经 `AEAssist4.HostTestKit` 访问。

工程依赖：宿主侧直接引用 `AEAssist4`、`Simulation`、`Simulator.Mocks`、`Contracts`、`ImGuiEx`、`HostTestKit`、`Jobs`（`AEAssist4.Scripting` 经 `Timeline.Validator` 传递引入）；ACR 侧直接引用 `AEAssist4.ACR.Common`、`BardAI`、`Timeline.Validator`，其余 22 个职业包与 `BaseClassAI` 设 `ReferenceOutputAssembly=false` 作为构建依赖确保产物落盘。

## 直属类型

- 公共、契约与跨职业回归：`AcrCommonTests`、`AcrStructureRefactorTests`、`AcrSystemicFixesTests`、`AcrTimelineRetireForecastTests`、`AoeTargetingAllJobsTests`、`AuditRemediationRegressionTests`、`BaseClassAcrTests`、`Batch1OptimizationRegressionTests`、`Batch2OptimizationRegressionTests`、`BmrCatalogAndHealerTests`、`CollaborationComparisonTests`、`CollaborationCoverageTests`、`CollaborationExperimentTests`、`CollaborationRollbackAcrTests`、`CrossAcrPitfallInvariantsTests`、`FastMeleePositionalAndSafetyTests`、`HealerThreatQueryTests`、`HighLatencyServerDelaySmokeTests`、`LevelSyncJobTableTests`、`LevelSyncMatrixTests`、`MeleePositionalCoDesignTests`、`MobilityLeaseAcrTests`、`OutOfMeleeAoeRegressionTests`、`PackageOutputHygieneTests`、`PendingEffectQueryTests`、`Phase4OptimizationRegressionTests`、`PosCommandTargetingTests`、`ProactiveAttackTests`、`RepositoryRoots`、`SamuraiDisengageTests`、`SimulatedActionKeyTableTests`、`SimulatedActionTableTests`、`UnifiedAcrControlSurfaceTests`、`Wave4AcrSweepTests`
- 各职业全链路战斗与策略基准（诗人位于 `Bard/` 子目录）：`Astrologian`、`Beastmaster`、`BlackMage`（含 `BlackMageTurretAndTimelineP2Tests`）、`BlueMage`、`Dancer`、`DarkKnight`、`Dragoon`、`Gunbreaker`、`Machinist`（多 `partial` 文件）、`Monk`、`Ninja`、`Paladin`、`Pictomancer`（多 `partial` 文件）、`Reaper`、`RedMage`、`Sage`、`Samurai`、`Scholar`、`Summoner`、`Viper`、`Warrior`、`WhiteMage` 各一套 `*CombatRunTests` 与 `*StrategyBenchmarkTests`。

## 直属子目录

| 目录 | 职责 |
|---|---|
| `Architecture/` | 跨职业规则结构不变量测试（`PriorityRuleUniquenessTests`） |
| `Assets/` | 测试静态资产：`benchmark-profile.json`、`m10s-strategy.json` 与内嵌坏翻译 `broken.loc.zh-cn.json` |
| `Bard/` | 诗人纯优先级规则、策略基准、控制/防御/复活锁、全链路战斗、复唱推进、时间轴联动、指纹与世界探针测试 |
| `BlackMage/` | 黑魔法师机动、续演、视界预算、等级同步恢复与协作回归测试 |
| `Collaboration/` | 协作覆盖率与 A/B 对照实验支撑夹具 |
| `Hosting/` | 宿主服务目标准入与真实目录射程门禁测试（`CombatRoutineServiceTargetTests`、`RealCatalogRangeGateTests`） |
| `Lifecycle/` | 包会话、ALC 可回收性、生产验收、作者 UI 门面与独占串行集合 `CoreLoggerSinkCollection` |
| `Timeline/` | 副本/职业时间轴生成、阶段合成、机制窗口绑定、策略回放、DSR 圣杖防击退、L1–L5 校验、`replay-simulator`、`export-api`、Studio 服务与 CLI 诊断测试 |
| `Ui/` | 覆层与模拟器接线测试（`OverlaySimulatorWiringTests`）与 ACR 界面语言实时切换测试（`AcrLanguageSwitchTests`） |
| `World/` | 模拟世界内容、量谱规则与事件记录反例测试 |

## 本地约定与失败模式

1. **仓库与产物路径**：ACR 根以 `AEAssist.ACR.sln` 为标记（`RepositoryRoots.Find()`）；包输出通过 `RepositoryRoots.OutputRoot()` 定位 `Output/<配置>/ACR/`；夹具从构建期复制的 `host-fixtures/` 读取。
2. **IVT 边界**：ACR 包的 `InternalsVisibleTo` 面向本工程；宿主 `InternalsVisibleTo` 不包含本工程，宿主能力统一经 `HostTestKit` 暴露。
3. **进程级静态串行化**：`[Collection(CoreLoggerSinkCollection.Name)]`（`DisableParallelization = true`，集合名 `"CoreLogger Dalamud sink"`）是本工程唯一允许修改进程静态（`CoreLogger` 双写 sink、`HostSharedAssemblies`）的集合。任何改动 sink 或 `CoreEntry` 的测试必须加入该集合，不可另建独占集合。

## 验证

```powershell
dotnet build acr/AEAssist.ACR.sln -c Debug -p:Platform=x64
dotnet acr/test/AEAssist4.CombatRoutine.AcrTests/bin/x64/Debug/AEAssist4.CombatRoutine.AcrTests.dll -automated -noColor
```
