# AEAssist4.DutyFlow — 通用副本流程状态机纯库

独立纯计算库（`net10.0` / `x64`，命名空间 `AEAssist4.DutyFlow`）：零 Dalamud、零 Core、零 Mechanics、零 Contracts 依赖，仅引用编译期分析器 `AEAssist4.Analyzers`。

## 本目录顶层类型与直属子目录

直属子目录：
- `Loc/` — 步骤可读标签中英文嵌入资源（`node-labels.json`），供 `DutyFlowNodeLabeler` 加载。

直属 `.cs`：

- `DutyFlowSchema.cs` — `*.flow.json` 纯数据模型（含不可变 `DutyFlowArenaBounds`）与源生成 `DutyFlowJsonContext`。
- `DutyFlowGeometry.cs` — 内部共享几何辅助（水平距离平方、旋转矩形与凸多边形判定/凸性校验，零分配无状态）。
- `DutyFlowNodeLabeler.cs` — 步骤可读自动命名器（按 Boss 阶段分段并附加动作语义标签，支持 `Zh`/`En` 嵌入式模板与机械标签识别，含 `Script` 与 `Wait(InCombat)`）。
- `DutyFlowValidator.cs` — 严格静态校验器（空节点、非有限坐标、相邻跳距/显式跳转衔接、全图 `Y=0` 塌缩、环路/断链/重复职能参数/凸多边形面积与凸性校验）。
- `DutyFlowCatalog.cs` — 目录驱动扫描与单文件增量装载（支持 Pack v2 `duties/<dutyKey>/flow.json` 与传统 `*.flow.json`，跳过 `.cache`）、只读集合暴露、严格校验、`TryUpsertFile`/`RemoveByTerritory` 与基于 `_fileHashes` 哈希门控的原子热重载（跳过未变更文件的反序列化与校验，无硬编码路径、无后台线程）。
- `DutyFlowContracts.cs` — `DutyFlowContext`、64 位 `GameObjectId` 的 `DutyFlowActor`、三态 `DutyFlowPortResult`、`IDutyFlowPort` 及状态/失败枚举（含 `RunScripts` 能力与 `ScriptFailed`/`ScriptUnavailable`）。
- `DutyFlowScriptContracts.cs` — 隔离流程脚本契约：`DutyFlowScriptCommandKind`、`DutyFlowScriptContext`、`DutyFlowScriptResult`、`IDutyFlowScript` 与 `IDutyFlowScriptResolver`（含 `dutyKey`/`territoryId` 提示重载）。
- `DutyFlowEngine.cs` — 单一纯数据驱动状态机（`Idle → RunningNode → CombatHold → Interacting → WaitingTransition → Completed / Failed`，支持 `DutyFlowNodeKind.Script`、`Optional`/`MissingSkipTimeoutSec`、`BypassNavmesh`/`DirectMoveDurationSec`、`PostCombatWaveGraceSec` 与 `DutyFlowWaitCondition.InCombat`）。
- `DutyCycleOrchestrator.cs` — 亲信/剧情辅助器/常规排本外层进退本状态机（`IDutyCyclePort`）。
- `PrepAndRecoveryPlanner.cs` — 装备推荐/修理/精炼/消耗品战备状态机（`IDutyPrepPort`，须经 `IsRepairConfirmed` / `IsMateriaExtractionConfirmed` 真实确认）。
- `StuckWatchdog.cs` — 确定性三段式防卡死看门狗（3s 微偏 → 7s 重算 → 默认 180s 中止，零墙钟依赖）。
- `QuestBattleDataCatalog.cs` / `QuestBattleRuntimeAdapter.cs` — 读取 `data/packs/_official/global/quest-battles/`（119 流程 / 137 交互物 / 187 Roleplay AID / 20 SID）并提供单人任务战运行时适配。
- `DeepDungeonFloorCatalog.cs` / `DeepDungeonFloorPathfinder.cs` — 读取 `data/packs/_official/global/deepdungeon/`（90 小怪读条、14,176 陷阱与 8 显形 OID、40 floorsets / 3,920 陷阱圈条目）并提供深宫楼层寻路。

## 约束与验证

- 所有类型均为纯被动 `Tick(in ...)`：无后台线程、无可变静态状态、无墙钟依赖。
- `Stop()` / `Reset()` 必须彻底清空活跃文档、节点索引、64 位交互目标与等待态。
- 移动只通过 `DutyFlowStepResult.MoveRequest` / `DutyCycleStepResult.MoveRequest` 声明，端口不提供移动方法；执行、去重与优先级归宿主 `MovementArbiter`。
- “已提交”不等于“已完成”：交互须等物件消失或不可再交互，首领须曾开打且脱战后持续不存活，通关以 `IsDutyOver` 为准；每个等待都有超时与原因。
- `InDuty` 只表示是否真正身处副本；`IsDutyStarted` 在开场前、团灭重置与通关后均为 false。
- 进食只是增益：吃不上时由 `DutyFoodIssue` 说明原因并继续排本，不得让循环停止。
- 可选宿主能力（弹窗确认、返回、流程脚本）由 `IDutyFlowPort.Capabilities` 声明，`CheckRunnable` 在排本前拒绝跑不完的文档。
- 隔离流程脚本通过 `DutyFlowNodeKind.Script` 挂接，纯被动单帧 `TickStep` 返回高层意图，执行/交互/弹窗/超时/卡死恢复仍由 `DutyFlowEngine` 托管。
- `SelectYesno` 必须依赖 `IDutyFlowPort.TryConfirmSelectYesNo(bool)` 三态结果；无回调或失败显式进入 `Failed`，绝不静默跳过。

```powershell
dotnet build src/AEAssist4.DutyFlow -c Debug -p:Platform=x64
```

## 录制数据与离线生成职责

- `DutyFlowRecording.cs` 定义原始采样和事件，序列化统一使用 `DutyFlowSchema.cs` 中的 `DutyFlowJsonContext`。
- `DutyFlowRecordingImporter.cs` 将原始录制按时间切段、抽稀并校验生成的流程。主路径为宿主录制、导出 `*.recording.json`、DutyDataGen 离线生成 `*.flow.json`，同时支持直接保存流程。
- `InCombat` 采样视为战斗窗口：结束当前路段且不进入路线，脱战后从新的非战斗采样重新开始。
- 首领交战/击杀事件只记为候选（报告 `BossCandidates` 与警告），不自动生成 `BossArena`。只有 `ManualMark(BossArena)` 生成无边界占位并计入 `BossArenaManualRequired`，场地边界必须在 Studio 人工配置。
- 生成路线的 `ClearRadiusYalms` 由 `RouteClearRadiusYalms` 控制，默认 18，与录制器直接保存的路点一致。
- 路线按 `MaxRouteSegmentYalms`（默认 80）以水平距离切成多个 `PullAnchor`，段末点为 `Position`、段内点为 `Waypoints`，保证不触发校验器 120y 相邻节点上限。
- 同毫秒排序：仅 `Transition` 事件先于同毫秒采样处理；其余事件让同毫秒采样先进入路线。
- 抽稀、跨区/瞬移判断与转场落点查找用 3D 距离；最大分段、去重与校验器相邻节点限制保持水平距离。
- 录制器只能自动观测经 DutyFlow 端口触发的交互；纯手动点击的门/开关需录制时用「标交互」/「标捷径」补记。
- 路径校验基于静态坐标与配置边界，不含动态地形检测与导航网格扫描。
