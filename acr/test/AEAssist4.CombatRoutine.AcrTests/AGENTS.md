# AEAssist4.CombatRoutine.AcrTests — ACR 侧场景与门禁测试

覆盖全部 23 个职业（诗人、机工士、白魔法师、战士、绘灵法师、骑士、暗黑骑士、绝枪战士、学者、占星术士、贤者、舞者、黑魔法师、召唤师、赤魔法师、武僧、龙骑士、忍者、武士、钐镰客、蝰蛇剑士、青魔法师、驯兽师）的端到端场景、纯优先级规则链、公共库、时间轴五级校验与脚本联动、包生命周期、宿主接线与 UI 行为。对宿主内部面一律经 `AEAssist4.HostTestKit` 访问。

工程依赖：宿主侧直接引用 `AEAssist4`、`Simulation`、`Simulator.Mocks`、`Contracts`、`ImGuiEx`、`HostTestKit`、`Jobs`（`AEAssist4.Scripting` 经 `Timeline.Validator` 传递引入）；ACR 侧引用 `AEAssist4.ACR.Common`、`BardAI`、`Timeline.Validator`，以及其余 22 个生产 ACR 包工程（`MachinistAI`、`WhiteMageAI`、`WarriorAI`、`PictomancerAI`、`PaladinAI`、`DarkKnightAI`、`GunbreakerAI`、`ScholarAI`、`AstrologianAI`、`SageAI`、`DancerAI`、`BlackMageAI`、`SummonerAI`、`RedMageAI`、`BlueMageAI`、`BeastmasterAI`、`MonkAI`、`DragoonAI`、`NinjaAI`、`SamuraiAI`、`ReaperAI`、`ViperAI`，均设 `ReferenceOutputAssembly=false`，仅作构建依赖以确保产物落盘）。

## 直属类型

- 公共与契约门禁：`AcrCommonTests`、`AcrStructureRefactorTests`、`AuditRemediationRegressionTests`、`HighLatencyServerDelaySmokeTests`、`LevelSyncJobTableTests`、`LevelSyncMatrixTests`、`PackageOutputHygieneTests`、`PendingEffectQueryTests`、`ProactiveAttackTests`、`RepositoryRoots`、`SimulatedActionKeyTableTests`、`SimulatedActionTableTests`、`UnifiedAcrControlSurfaceTests`
- 各职业全链路战斗与策略基准（诗人位于 `Bard/` 子目录）：`AstrologianCombatRunTests`、`AstrologianStrategyBenchmarkTests`、`BeastmasterCombatRunTests`、`BeastmasterStrategyBenchmarkTests`、`BlackMageCombatRunTests`、`BlackMageStrategyBenchmarkTests`、`BlueMageCombatRunTests`、`BlueMageStrategyBenchmarkTests`、`DancerCombatRunTests`、`DancerStrategyBenchmarkTests`、`DarkKnightCombatRunTests`、`DarkKnightStrategyBenchmarkTests`、`DragoonCombatRunTests`、`DragoonStrategyBenchmarkTests`、`GunbreakerCombatRunTests`、`GunbreakerStrategyBenchmarkTests`、`MachinistCombatRunTests`、`MachinistStrategyBenchmarkTests`、`MonkCombatRunTests`、`MonkStrategyBenchmarkTests`、`NinjaCombatRunTests`、`NinjaStrategyBenchmarkTests`、`PaladinCombatRunTests`、`PaladinStrategyBenchmarkTests`、`PictomancerCombatRunTests`、`PictomancerStrategyBenchmarkTests`、`ReaperCombatRunTests`、`ReaperStrategyBenchmarkTests`、`RedMageCombatRunTests`、`RedMageStrategyBenchmarkTests`、`SageCombatRunTests`、`SageStrategyBenchmarkTests`、`SamuraiCombatRunTests`、`SamuraiStrategyBenchmarkTests`、`ScholarCombatRunTests`、`ScholarStrategyBenchmarkTests`、`SummonerCombatRunTests`、`SummonerStrategyBenchmarkTests`、`ViperCombatRunTests`、`ViperStrategyBenchmarkTests`、`WarriorCombatRunTests`、`WarriorStrategyBenchmarkTests`、`WhiteMageCombatRunTests`、`WhiteMageStrategyBenchmarkTests`

## 目录

| 目录 | 职责 |
|---|---|
| `Assets/` | 测试静态资产：`benchmark-profile.json`、`m10s-strategy.json` 与内嵌坏翻译 `broken.loc.zh-cn.json` |
| `Bard/` | 诗人纯优先级规则（`BardPriorityRuleTests`）、策略基准（`BardStrategyBenchmarkTests`）、控制/防御/复活锁（`BardControlAndDefensiveTests`）、全链路战斗（`BardCombatRunTests`）、复唱推进检测（`RecastAdvanceDetectorTests`）、时间轴与 C# 脚本联动（`BardTimelineIntegrationTests`）、指纹与世界探针测试 |
| `Hosting/` | 宿主服务目标准入与真实目录射程门禁测试（`CombatRoutineServiceTargetTests`、`RealCatalogRangeGateTests`） |
| `Lifecycle/` | 包会话、ALC 可回收性、生产验收、作者 UI 门面与独占串行集合 `CoreLoggerSinkCollection` |
| `Timeline/` | 副本/职业时间轴生成、阶段合成（`EncounterComposeTests`）、机制窗口绑定（`MechanicBindingTests`）、M10S 双轴策略回放（`M10StrategyTests`）、DSR 圣杖防击退（`DsrSanctityTests`）、L1–L5 校验器、`replay-simulator` 回放对账（`SimulatorReplayTests`）、`export-api` 与参数化脚本 L4 校验（`ExportApiCommandTests`）、Studio 服务与 CLI 诊断测试 |
| `Ui/` | 覆层与模拟器接线测试（`OverlaySimulatorWiringTests`）；ACR 文案跟随界面语言且切换当场生效（`AcrLanguageSwitchTests`，用诗人包程序集的 `loc` 表当外部源） |
| `World/` | 模拟世界内容、量谱规则与事件记录反例测试 |

## 本地约定与失败模式

1. **仓库与产物路径**：ACR 根以 `AEAssist.ACR.sln` 为标记（`RepositoryRoots.Find()`）；包输出通过 `RepositoryRoots.OutputRoot()` 定位 `Output/<配置>/ACR/`；夹具从构建期复制的 `host-fixtures/` 读取。
2. **IVT 边界**：ACR 包的 `InternalsVisibleTo` 面向本工程；宿主 `InternalsVisibleTo` 不包含本工程，宿主能力统一经 `HostTestKit` 暴露。
3. **进程级静态串行化**：`[Collection(CoreLoggerSinkCollection.Name)]`（集合定义类 `CoreLoggerSinkCollection`，`DisableParallelization = true`，集合名 `CoreLoggerSinkCollection.Name = "CoreLogger Dalamud sink"`）是本工程唯一允许修改进程静态（`CoreLogger` 双写 sink、`HostSharedAssemblies`）的集合。任何改动 sink 或 `CoreEntry` 的新测试必须加入该集合，不可另建独占集合（不同独占集合之间仍会被 xUnit 交错调度，导致探针断言空集或重放注册表失准）。

## 验证

```powershell
dotnet build acr/AEAssist.ACR.sln -c Debug -p:Platform=x64
dotnet acr/test/AEAssist4.CombatRoutine.AcrTests/bin/x64/Debug/AEAssist4.CombatRoutine.AcrTests.dll -automated -noColor
```
