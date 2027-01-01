# AEAssist4.CombatReplay — 离线机制回放、三引擎对账与四轴基准 CLI

离线回放与机制评测工具工程（`net10.0`，`x64`，输出 `Output/Tools/CombatReplay/`），消费 `AEAssist4.CombatReplay.Core`、`AEAssist4.Mechanics`、`AEAssist4.DutyFlow`、`AEAssist4.Scripting`、`AEAssist4.ContentPacks` 与 Pack v2 官方内容包（经 `ContentPackLocator` 解析）。

## 顶层类型与直属子目录

直属 `.cs`：
- `Program`（`Program.cs`）— CLI 入口与子命令分发：`replay`、`replay-log`、`export-fixture`、`compare`、`fetch`、`fetch-cohort`、`mine-turret-analysis`、`tri-replay`、`matrix`、`waymarks`、`four-axis-bench`。

| 子目录 | 职责 |
|---|---|
| `Adjudication/` | 机制物理仿真与受击裁决：`MechanicAdjudicator`、`MechanicPhysicsSimulator`、`CoopGroupingAdjudicator`、`LiveParityComparator` |
| `Benchmarks/` | 四轴内置场景基准套件：`FourAxisBenchmarkRunner`、`FourAxisBenchmarkFormatter`、`FourAxisBenchmarkModels` 与 6 项专项场景基准 |
| `Compare/` | 策略 A/B 对比器（`StrategyAbComparator`） |
| `Data/` | FFLogs v2 拉取与磁带构建：`FflogsV2Client`、`EncounterTapeBuilder`、`EncounterSignalSynthesizer`、`ArenaCoordinateCalibrator`、`SparseTrajectoryReconstructor`、`RaidBuffCatalog`、`SubstitutionTargetSelector` |
| `Engine/` | FFLogs/三引擎闭环回放执行器：`FflogsCombatReplayRunner`、`TriEngineReplayRunner`（分文件的 `ReplaySession` 管理单场状态，`Frame` 保存本帧数据）、`ReplayCombatEventCapture`、`ReplayActionGeometryFactory`、`ActionDisplacementCatalog`、`DefensiveActionMap`、`ReplayOverrideStaging` |
| `Export/` | 回放轨迹与 `combat-log-v1` 导出（`CombatLogV1Exporter`、`ReplayTraceExporter`），`CombatLogFixture` 生成切片与回归预期 |
| `Optimize/` | 三轴矩阵运行器与炮台分析挖掘（`TriAxisMatrixRunner`、`TurretAnalysisMiner`） |
| `Waymarks/` | 标点库与预设编解码（`WaymarkLibrary`、`WaymarkPresetCodec`、`WaymarkPresetModels`） |

## 验证

```powershell
dotnet build tools/AEAssist4.CombatReplay -c Release -p:Platform=x64
dotnet Output/Tools/CombatReplay/AEAssist4.CombatReplay.dll four-axis-bench
```
