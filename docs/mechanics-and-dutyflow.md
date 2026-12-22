# 机制避险、副本流程与统一运动架构

本文档记录 AEAssist4 重构后的真实代码架构、运行期边界与当前 `data/duties/` 覆盖现状。全部数字均与仓库内现行资产逐项核对，不作未核实承诺。

## 1. 三层分离架构

重构彻底废除了原预编译 14 分区剧本包、C# 代码生成四人本流程与宿主全局共享黑板，收敛为职责正交的三层：

1. **通用纯库层（零 Dalamud / 零 Roslyn / 零 Core 依赖）**
   - `src/AEAssist4.Mechanics/`：声明式机制引擎（`DeclarativeEncounterEngine` / `DutyDataCatalog`）、几何与多边形计算、组合槽位求解器（`CombinatorialSlotSolver`，`MaxStages=8` 分阶段隔离）、单阶段轨迹内核（`TacticalPipelineKernel`）、惰性单后台求解宿主（`AsyncTacticalComputeHost`，P0 边沿哈希抢占防活锁）、延迟与量化仿真组件（`DeterministicDelayedTacticalExecutor` / `ClientPositionPacketQuantizer`）。
   - `src/AEAssist4.DutyFlow/`：单一纯数据驱动流程状态机（`DutyFlowEngine`）、外层进退本状态机（`DutyCycleOrchestrator`）、战备确认状态机（`PrepAndRecoveryPlanner`）、三段式防卡死看门狗（`StuckWatchdog`）与静态校验器（`DutyFlowValidator`）。
   - `src/AEAssist4.Scripting/`：统一 Roslyn 隔离编译与安全扫描底座（`RoslynScriptCompiler` + 严格 O(1) 无锁内存负缓存 + `ScriptSafetyScanner` SemanticModel 白名单 + `CollectibleScriptLoadContext` 拒绝解析 Core），同时保留时间轴 `scripts[]` 编译与确定性计划提取能力。
2. **薄宿主惰性模块层（`src/AEAssist4/Modules/`）**
   - `Modules/Movement/`（命名空间 `AEAssist4.Movement`）：`MovementService`（`UpdatePriorities.MovementArbitration = 11`）、`MovementArbiter`、`MacroNavexController`、`RollingPatchSampler`、`MovementOwner`、`MovementModuleStartup`。避险与副本流程分别经 `IMicroMovementSource` / `IMacroMovementSource` 声明意图，只有仲裁器能启动寻路；同一目标不重复算路，失败后按 1 秒间隔重试。优先级固定为 `UserManual > Mechanics(微观) > DutyFlow(宏观)`；主动抢占显式通知 `MacroNavexController.NotifyArbitrationPreempted()`。
   - `Modules/Mechanics/`（命名空间 `AEAssist4.Mechanics`）：`MechanicsCoordinator`、`MechanicsSolveDispatcher`、`EncounterHost`、`EncounterScriptCompiler`、`EncounterMechanicSink`、`BossArenaGate`、`AutoHazardSensor`、`CompositeWorldHintsProvider`、`MechanicsWorldHintsChannel`、`MechanicsUnplannedHitTracker`、`RadarRenderSnapshot`、`MechanicsRadarOverlayRenderer`、`MechanicsModule`、`MechanicsModuleStartup`（`ModuleOrder.Mechanics = 185`）。
   - `Modules/DutyFlow/`（命名空间 `AEAssist4.DutyFlow`）：`DutyFlowService`（`UpdatePriorities.DutyFlowFrameUpdate = 10`）、`DutyFlowWorldSensor`、`DutyFlowPortAdapters`、`DutyFlowModule`、`DutyFlowModuleStartup`（`ModuleOrder.DutyFlow = 190`）。
3. **非编译纯数据层（`data/duties/`）**
   - 不参与任何 `.csproj` 编译；按副本拆分元数据、声明式机制 JSON、多攻略 JSON、标点 JSON、3D 流程 JSON 与极少数非编译绝本扩展 `.cs` 脚本。

## 2. 关键运行期边界与不变量

- **非用户零侵入（彻底惰性）**：当 `Mechanics.Enabled == false && Radar.Enabled == false` 时，不启动 `AsyncTacticalComputeHost` 后台线程、不读盘解析 `data/duties/`、不分配 `SolverWorkspace`；关闭时停止线程并卸载可回收脚本 ALC。`DutyFlow` 未启用时同样零 JSON 读取与实体扫描。
- **同一份世界状态**：`MechanicsCoordinator` 与 `DutyFlowWorldSensor` 都实现 `ICombatFrameConsumer`，由 `CombatRoutineService` 每帧分发同一份 `CombatFrame`（含 NPC 队友与敌人）；消费方不得自行重扫或另判副本状态。门、钥匙等物件不在帧内，仍经 `IMemApiWorldInteraction` 读取。
- **首领场地边界只在首领战内生效**：`BossArenaGate` 要求本场战斗已与首领交战，且玩家在该场地内（容许越出 1y）；赶路、清小怪或在其他房间时按无边界处理，雷达也不画场地。首领转阶段暂时消失时保持生效，脱战后清除。
- **副本流程只由用户当次开启**：重启后不自动恢复，默认只跑 1 次；停止时取消自己发起的排本，出错后关闭开关并在界面显示原因。
- **合法移动（`MemApiMovement`）**：基于主线程原生 `RMIWalk` Hook 写入相机投影输入，配合 `SetFacing(radians)` 执行凝视/强移/回返预锁向与 `IsManualMovementActive()` 原生人工抢占检测；**零 WASD 键位轮询、零 `/automove`、零 `SetPos` 瞬移**。
- **黑板归位**：已移除全局共享黑板服务与契约。时间轴跨阶段黑板归位为 `TimelineInterpreter` 专属的单局 `TimelineBlackboard`（随 `RunGeneration` 原子清空，写 `enc.bb.write` / `enc.bb.reset`）；`EncounterHost` 拥有单局私有 `EncounterRunState`（切图/团灭/会话切换原子复位并解除熔断）。
- **安全脚本隔离**：非编译扩展脚本通过 `RoslynScriptCompiler` + `ScriptSafetyPolicy.CreateTrustPolicy()` 在 Emit 前基于 Roslyn `SemanticModel` 执行白名单检查（穿透 `using` 别名与 `global::`，阻断 `unsafe`/`dynamic`/`extern`/`SetPos`/`System.IO` 等），失败结果立即进入内存负缓存，杜绝 60fps 主线程重复编译；后台预热按请求代号序列化防切本竞态。
- **感知去重与真实确认**：`AutoHazardSensor` 按 `SourceOrdinal` 分轨去重，且本副本声明式规则或脚本激活时停用泛化头标/连线/MapEffect 污染；`DutyFlow` 全链路使用 64 位 `GameObjectId`，`SelectYesno` 无回调显式返回 `Failed`，修理/精炼须经真实前后状态确认。

## 3. 当前 `data/duties/` 覆盖现状（实测基线）

下表反映仓库 `data/duties/` 的真实文件与校验结果（`AEAssist4.DutyDataGen validate --data data/duties` 报告 `Errors: 0`）：

| 资产类型 | 路径 | 当前数量与核实口径 |
|---|---|---|
| 单一真源索引 | `data/duties/manifest.json` | **132** 条 `entries` |
| 副本元数据 | `data/duties/metadata/duties.json` | **132** 个副本（6 绝本 + 126 个 `BossModReborn/maplist.json` 验证副本；0 碰撞、0 假回退） |
| 声明式机制 JSON | `data/duties/mechanics/*.mechanics.json` | **131** 份文件，**3,544** 条规则（0 `trigger.id == 0`、0 `Circle(6f)` 假兜底） |
| 绝本多攻略 presets | `data/duties/strategies/*.strategies.json` | **6** 份（`ucob`/`uwu`/`tea`/`dsw2`/`top`/`fru`） |
| 标点 presets | `data/duties/waymarks/*.waymarks.json` | **6** 份，均已修正为真实 CFC `mapId`（`ucob=280`、`uwu=539`、`tea=694`、`dsw2=788`、`top=908`、`fru=1006`） |
| 3D 示范流程 | `data/duties/flows/*.flow.json` | **1** 份（`1040.flow.json`，27 节点，首领房、钥匙与门已按客户端数据核对；最大跳距 ≤ 120y） |
| 非编译绝本脚本 | `data/duties/scripts/<key>/*EncounterScript.cs` | **6** 份（`ucob`/`uwu`/`tea`/`dsw2`/`top`/`fru`，基于 `IEncounterScript`） |

**已知边界与诚实缺口**：
- 机制 JSON 没有写明每个阶段对应的首领，引擎也不会按首领切换阶段：同一副本的第 2、3 个首领战仍使用第一个阶段的场地，玩家不在该场地内时按无边界处理。
- `1040.flow.json` 已在游戏内单人解除限制分段走通（基于 `eac581e6`）：钥匙、门、血书纸片与封印结界均通过，3 号首领倒下后判定通关并退本。首领被一击击杀的判定修复、开启自动避险以及现行节点表的完整连续一轮尚未在游戏内验证。
- 静语庄园二楼的白百合门在“庄园的守卫”（`275`）倒下后自动打开，不需要小钥匙门 `2000345`。寄生树钥匙与血书纸片由敌人掉落，位置不固定，因此搜索半径放宽到 30y。
- NPC 修理只在当前区域的搜索范围内进行，不会传送去找修理 NPC；找不到、费用未付成或窗口关不掉都会停止排本并说明原因。
- 副本内的确认框（`SelectYesno`）只回答由流程自己的交互弹出的那一个：交互前就打开的、不在事件占用状态下出现的、属于返回/复活/修理界面的都不碰。
- 返回节点只在脱战后使用返回；读条被打断会重试，限时内用不了（例如复唱中）时，写明落点的节点改为步行，否则停止并说明原因。
- 排本前可吃所选食物，剩余不足 `FoodRefreshRemainingSec`（默认 300 秒）时补吃；背包没有或 30 秒内没有出现进食增益时，界面与日志会说明，但不中断循环。精炼药、经验卷轴与魔晶石精炼仍未接入。
- 返回与进食已在游戏内实测（基于 `eac581e6`）；副本内确认框依据 FFXIVClientStructs 实现，尚未在游戏内触发过。
- 其余 22 份旧流程因存在 `> 120y` 断点未被导出，未合成 `Y=0` 或 `+26z` 假节点；后续需实采真实 3D 坐标后增量补齐。
- `dmu` 因未能核实无碰撞真实 `TerritoryId` 已从索引排除；`dsw1`（同处 `968/788`）已并入 `dsw2` 的 `P1_Door` 阶段。
- `TacticalPipelineKernel` 当前为单阶段轨迹内核，未整体搬运旧版多阶段耦合巨型规划器；后续按实测需要增量演进。

## 4. 配套工具与热更新分发

- **`tools/AEAssist4.DutyDataGen/`**：纯 JSON 数据导出与 `validate` 离线校验 CLI（零硬编码本机路径，验证零死引用、零 ID 碰撞、零 `MapID` 错填、零假流程、脚本安全禁用词）。
- **`tools/AEAssist4.CombatReplay/`**：三引擎离线回放与 FFLogs 闭环仿真工具（直接复用 `AEAssist4.Mechanics` 与宿主单一 DI 实例）。
- **`tools/AEAssist4.Studio/`**（入口 `open-studio.bat`）：本地 127.0.0.1 可视化回放与 `data/duties/` 编辑工作台（校验 `Host`/`Origin` 与 `X-Studio-Token`，拒绝前端透传任意本地目录或文件路径）。
- **`Duties` 随包数据分发**：`build-release.bat` 将 `data/duties/` staging 到 `Output/<Config>/Duties/` 并直接打入扁平发布包 `AEAssist4.zip` 的 `Duties/` 目录；运行时由 `RuntimePathLayout.ResolveDutiesDirectory` 按优先级解析（`{RuntimeRoot}/Duties` → 开发兄弟目录 → 仓库 `data/duties`），也支持通过配置 `Mechanics.CustomDutiesDirectory` 覆盖。
- **结构化战斗日志**：`combat-log-v1` 的 `cat="trust"` 保留 10 类低频边沿事件（见 [combat-log-schema-v1.md](combat-log-schema-v1.md)），可用 `node tools/combat-log-analyzer.mjs diagnose <target> --focus trust` 聚合分析。

## 5. 常用验证命令

```powershell
# 纯库构建与单元测试（零 Dalamud）
dotnet build src/AEAssist4.Mechanics -c Debug -p:Platform=x64
dotnet build src/AEAssist4.DutyFlow -c Debug -p:Platform=x64
dotnet build src/AEAssist4.Scripting -c Debug -p:Platform=x64

# 离线纯数据严格校验
dotnet Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll validate --data data/duties
```
