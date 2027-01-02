# AEAssist4.CombatReplay.Core — 共享回放输入模型

纯库（`net10.0`，零 Dalamud/Core 依赖），只引用 `AEAssist4.CombatRoutine.Contracts`，供 `tools/AEAssist4.CombatReplay`、`test/AEAssist4.Simulation`、`test/AEAssist4.Simulator` 与时间轴校验工具共用：

- `FflogsBundleModels.cs` — FFLogs 缓存模型（`FflogsCachedFightBundle`、`FflogsEncounterActor`、`FflogsAbilityRef`、`FflogsResourceSnapshot`、`FflogsEncounterEvent`、`FflogsPhaseTransition`、`ReplayAugmentDocument`、`ReplayActionHitRule`）。
- `ReplayTimelineModels.cs` — 统一回放时间轴（`ReplayFightTimeline`、`ReplayActorTrack`、`ReplayActorWaypoint`、`ReplayTimelineEvent`、`ReplayRecordedLiveDecision`；离散事件可携带来源/目标血量字段）。
- `ReplayInputLoader.cs` — FFLogs 缓存、`combat-log-v1` 与脱敏 ZIP 的统一入口。分文件的 `FflogsReader` 和 `CombatLogReader` 各自持有单次加载状态。共用角色轨迹、`ReplayCastGeometry` 与阶段记录。
- `Evaluation/` — 四轴自动化评测与门禁纯库（`FourAxisEvaluationModels`、`FourAxisMetricsTracker`、`FourAxisMetricsCalculator`、`FourAxisReportFormatter`、`FourAxisGateThresholds`、`FourAxisGateResult`、`FourAxisComparisonModels`、`FourAxisBenchmarkGate`、`FourAxisGateReportFormatter`）。

约定：不要在其它工程里另建第二套 FFLogs bundle 或回放事件模型；新增回放输入字段先改这里，再同步 `tools/AEAssist4.CombatReplay` 与模拟世界驱动器。

```powershell
dotnet build src/AEAssist4.CombatReplay.Core -c Release -p:Platform=x64
```
