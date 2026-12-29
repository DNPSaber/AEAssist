# AEAssist4 架构

AEAssist4 是基于 Dalamud 的 FFXIV 插件，IoC 使用 `Microsoft.Extensions.DependencyInjection`，游戏数据访问收敛在 MemApi 层，UI 统一走 `AEAssist4.ImGuiEx`。文档索引见 [README.md](README.md)。

## 架构图

| 图 | 图源 | 渲染产物 |
|---|---|---|
| 整体框架架构图 | [framework-architecture.mmd](diagrams/framework-architecture.mmd) | [.svg](diagrams/framework-architecture.svg) |
| 单帧逻辑时序图 | [combat-routine-frame.mmd](diagrams/combat-routine-frame.mmd) | [.svg](diagrams/combat-routine-frame.svg) |
| ACR 架构图 | [acr-architecture.mmd](../acr/docs/diagrams/acr-architecture.mmd) | [.svg](../acr/docs/diagrams/acr-architecture.svg) |

图源是唯一出处，改图后按 [diagrams-and-guides.md](conventions/diagrams-and-guides.md) 重新渲染 SVG。

## 工程组成

宿主解决方案 `AEAssist4.sln` 与 ACR 解决方案 `acr/AEAssist.ACR.sln` 通过 `ProjectReference` 联动。外部策略同样引用宿主开源工程，不引用 Core 实现。

构建配置为 `Debug` / `Release`，平台为 `x64`。产物输出到根目录 `Output/`：`Output/<配置>/` 下分 `AEAssist4/`（插件主产物 `AEAssist4.dll`、`AEAssist4.json`、`AEAssist4.deps.json` 与 `images/icon.png`）、`ACR/`（各入口包与私有依赖）、`TimelineSkills/`、`Packs/_official/`（自 `data/packs/_official/` 镜像的官方内容包：`pack.json` + `index/` + `global/` + `duties/`，唯一运行时内容根）、`AEAssist4.zip`（扁平 Dalamud 发布包）、`pluginmaster.json` 与 `Simulator/`，日志位于 `Output/<配置>/Log/<AEAssist4|Simulator>/`；工具固定输出到 `Output/Tools/`（与配置无关）。宿主与 ACR 构建必须使用相同 `-c`。

工程清单一览与完整依赖关系见仓库根 [AGENTS.md](../AGENTS.md)、[acr/AGENTS.md](../acr/AGENTS.md) 与 [framework-architecture.svg](diagrams/framework-architecture.svg)；`AEAssist4.ImGuiEx` 内分 `Primitives/`、`Layout/`、`Controls/`、`Effects/`、`Safety/`、`Automation/`，不引用 Core。

## 依赖边界

- **标准 Dalamud 插件入口**：`src/AEAssist4/Plugin.cs` 直接实现 `IDalamudPlugin`，由 Dalamud 自身的 `PluginLoadContext` 装载与卸载，通过构造注入接收 21 个 Dalamud 服务并转发至 `CoreEntry.Initialize`。分发与版本更新由 GitHub Releases 与 Dalamud 自定义插件仓库承担，详见 [github-release-and-custom-repo.md](github-release-and-custom-repo.md)。
- **安装目录与持久化目录分离**：生产期只读随包内容（`AEAssist4.dll`、`TimelineSkills/`、随包 `ACR/` 与官方内容包 `Packs/_official/`）位于 Dalamud 版本化安装目录；用户持久化数据（`Log/`、用户 `ACR/`、受管 `Packs/` 与本地稿）位于 `pluginConfigs/AEAssist4/`。旧 `Duties/`、`Timelines/` 根不再存在。
- **Core 引用**：`CombatRoutine.Contracts`、`AEAssist4.Jobs`、`ImGuiEx`、`AEAssist4.Scripting`、`AEAssist4.Mechanics`、`AEAssist4.DutyFlow`、`Analyzers`（编译期）。
- **职业定义与策略独立**：宿主不引用任何 `acr/` 工程。Core 和模拟世界通过只读 `JobCatalog` 按 `JobId` 或 `JobGaugeKind` 查询内置定义。重载 ACR 只替换策略，不影响职业事实、动作表和量谱。详见 [contracts/jobs.md](contracts/jobs.md)。
- **ACR 包依赖**：`Contracts` 与 `AEAssist4.Jobs` 均以 `Private=false` 引用（不复制宿主 DLL 进包目录）；`AEAssist4.ACR.Common` 随包发布。包产出于 `Output/<配置>/ACR/{目录名}/{目录名}.dll`。
- **单仓双根与 Simulation 依赖**：`AEAssist4.Simulation` 目标为 `net10.0-windows`，直接引用 Core（`AEAssist4`）、`CombatRoutine.Contracts`、`AEAssist4.Jobs` 与 `AEAssist4.CombatReplay.Core`（继承编译期引用）。Dalamud 对象接口适配集中在 `test/AEAssist4.Simulator.Mocks`。
- **时间轴类型共享**：`TimelineSchedule`、`TimelineScheduleReader`、`TimelineDocumentValidator`、`CombatTimeline` 与 `TimelineResponsePayload` 均在 `CombatRoutine.Contracts` 内，宿主与 ACR 天然共享同一类型身份。

### Core 内部目录分工

- **顶层**：`Plugin`（`IDalamudPlugin` 入口）、`App`（静态门面与唯一 `IFramework.Update` 订阅点）、`CoreEntry`（线上 `Plugin` 与离线模拟器的 `Initialize` 汇聚点）、`IDalamudHost` / `DalamudServiceHost`、`Branding/`（Logo 嵌入主程序集）、`images/icon.png`（插件安装器图标）。
- **`Config/`**：`Configuration`、`CombatRoutineSettings`、`UpdatePriorities`、`loc/`（i18n JSON）。
- **`Framework/`**：顶层 `RuntimePathLayout.cs` 统一解析运行期路径，以及 13 个子目录——`Async/`、`Automation/`、`Di/`、`Diagnostics/`、`Lifecycle/`、`Localization/`、`Log/`、`MemApi/`、`MemApiInterface/`、`Modules/`、`OnlineData/`、`Services/`、`Windows/`。`Windows/` 通过通用动态浮层接口 `IUiOverlayRenderer` 与业务模块解耦，不引用模块命名空间。
- **`Modules/`**：13 个业务模块目录——`Actions/`、`Automation/`、`CombatRoutine/`、`ContentPacks/`、`DutyFlow/`、`Home/`、`Integrations/`、`Interface/`、`Mechanics/`、`Movement/`、`OnlineData/`、`TankSupportBar/`、`TargetSelector/`（目录名不参与命名空间；机制避险、纯 JSON 流程与统一运动架构见 [mechanics-and-dutyflow.md](mechanics-and-dutyflow.md)，内容包索引与三层惰性解析见 [content-packs.md](content-packs.md)）。`RotationOverlayRenderer`（`Modules/CombatRoutine/Ui/`）与 `MechanicsRadarOverlayRenderer`（`Modules/Mechanics/`）均实现 `IUiOverlayRenderer` 并经容器 `IEnumerable<IUiOverlayRenderer>` 接入 `CoreEntry`。

## 三条接入路径

1. **线上**：Dalamud 加载 `AEAssist4.dll` → `Plugin` 构造注入 Dalamud 服务 → 调用 `CoreEntry.Initialize` → 组装 `DalamudServiceHost` → `ServiceRegistrar.Build(host)`。
2. **离线**：`AEAssist4.Simulator` 直接引用 Core，先向 `IServiceCollection` 注册 `MockDalamudHost`，再调用 `CoreEntry.Initialize(services, overrides)` → `ServiceRegistrar.Register(services)` + `SimulatorEnvironment.Apply` 按环境面清单替换实现 → `BuildServiceProvider`。
3. **ACR 包**：宿主以流式加载 `Output/<配置>/ACR/{目录名}/{目录名}.dll` 进独立可回收 ALC，完成 `CombatRoutineContractVersion` 握手、声明冻结与容量校验后整目录原子发布。

## DI 组合根

组合根为 `src/AEAssist4/Framework/Di/ServiceRegistrar.cs`，提供 `Build(IDalamudHost)`（线上）与 `Register(IServiceCollection)`（离线，允许在 `Build` 前覆盖）。ME.DI 仅在 Core 内部使用。

`AddCore` 注册顺序固定：Dalamud 单服务提取 → `CoreVersionInfo` → `Configuration` 工厂 → `RuntimePathLayout` 工厂 → `[Service]` 服务与 MemApi 适配器 → 手工注册 → `[Module]` 模块。三个源生成器补齐 `partial` 钩子：

| 钩子 | 生成器 | 扫描依据 |
|---|---|---|
| `AddGeneratedDalamudServices` | `DalamudHostServiceGenerator` | `IDalamudHost` 属性 |
| `AddGeneratedServices` | `ServiceRegistrationGenerator` | `[Service]` 类；实现 `IFrameworkUpdate` 的另补 `TryAddEnumerable(IFrameworkUpdate, 实现类)` |
| `AddGeneratedModules` | `ModuleStartupGenerator` | `[Module]` 标记的 `IModule` / `IModuleStartup` |

手工注册：`Build` 传入 `services.AddSingleton(host)`；`AddCore` 手工注册 `Clock` 双接口转发（`IClock` 与 `IComputeClock`）、`ICombatRoutineService` / `IFaceAwayControl` / `ICombatPositioningRangeFeedbackSource` 单例转发、反序列化后的 `Configuration`。静态门面 `App` 持有 `IServiceProvider`（`Resolve<T>()` / `GetServices<T>()` / `Loc(key)`）供 ImGui 热路径访问。

## 每帧管线

整个 Core 仅 `App` 一处订阅 `IFramework.Update`（`AEAS0003`）。启动时按 `IFrameworkUpdate.Priority`（定义在 `Config/UpdatePriorities.cs`）排序缓存并每帧按序调用：

| 槽位 | 实现 | 每帧职责 |
|---|---|---|
| 0 | `FrameworkDispatcher` | 排空投递到框架线程的队列；`Post` 不内联 |
| 1 | `TimerManager` | 触发最小堆中的到期定时器并同步执行续体 |
| 3 | `MemApiAction` | 采集 `AnimationLock`；模拟环境下被 `IFrameworkUpdateSuppression` 排除 |
| 5 | `CombatRoutineFrameCoordinator` | 战斗循环唯一驱动入口：包侧观察 → `CombatRoutineService.ProcessFrame` |
| 6 | `ModuleManager` | 逐模块调用 `Update()`，单模块异常隔离 |
| 7 | `RotationOverlayRenderer` | 将拖动累积的窗格位置节流落盘（≥500ms），不读帧、不调度动作 |
| 8 | `CombatDtrBar` | 循环状态、临时停手、自动选敌开关或语言变化时刷新服务器信息栏 |
| 9 | `WaymarkPeerDiscoveryService` | 队友标点广播与对端发现心跳 |
| 10 | `DutyFlowService` | 惰性驱动纯 JSON 副本流程机与进退本编排，读取当帧 `CombatFrame` 投影并产出移动意图（`DutyFlowFrameUpdate`；未启用时零读盘/零扫描，见 [mechanics-and-dutyflow.md](mechanics-and-dutyflow.md)） |
| 11 | `MovementService` | 汇总避险与副本流程的移动意图，执行走廊采样与统一运动仲裁（`MovementArbitration`；两者都未启用时零移动调用） |
| 12 | `LogSanitizerTracker` | 低频（约 1 秒）同步本地角色名与真实小队成员名至 `LogSanitizer`（排除 NPC） |

槽位 2 与 4 为保留空槽，不复用。目标选择器经 `ICombatFrameTargetSelector` 消费同一战斗帧，在时间轴与调度器之前更新已确认硬目标（见 [target-selector.md](target-selector.md)）。

## 游戏数据访问层

- `Framework/MemApiInterface/`：`IMemApiXxx` 接口与纯值 DTO（无 `unsafe`），业务代码只注入接口。
- `Framework/MemApi/`：真实适配器，Core 内唯一直接访问 Dalamud / FFXIVClientStructs 内存结构的位置。

生成器对非每帧服务生成 `AddSingleton<IMemApiXxx, MemApiXxx>`，模拟环境按接口替换。

**环境面清单**：切换运行环境必须提供的四类通道为读世界（`ICombatFrameSnapshotSource`）、动作机制（`IMemApiAction`）、帧外标量（`IMemApiAura`、`IMemApiClient`）与时钟（`IClock`）。逐适配器归属与降级形态见 `test/AEAssist4.Simulator.Mocks/SimulatorEnvironment.cs` 与 [combat-routine-simulator-fixtures.md](combat-routine-simulator-fixtures.md)。

### 内容包（`Packs/_official`）与数据分发

`data/packs/_official/` 是唯一运行时内容真源（Pack v2）：`pack.json`（L0，26,781 B）+ `index/`（13 份高难 L1 + 7 份大版本桶 L1 + 273 份 L2 职业分片）+ `global/`（203 文件）+ `duties/`（420 个副本目录、2,407 文件）。三层 Merkle 索引覆盖 **870** 条逻辑条目、9 种角色（`jobAxis.files[]` 折叠 1,576 份职业脚本；`packId=_official`、`sourceId=_official`），全部 `root=bundle`、`path=global|duties/...`；`global/overworld/` 195 文件物理存在但不入索引，`TryResolve` 恒 `NotFound("overworld-legacy-only")`，`DutyDataCatalog` 从包根读取可选 `global/overworld/overworld.json`。`Modules/ContentPacks/`（命名空间 `AEAssist4.ContentPacks`）提供：

- `ContentPackResolver` / `ContentPackValidator` / `ContentPackRoots`：L0→L1→L2 三层惰性解析与整包原子校验，`IndexOnly` 启动 0 个 L1/L2 读盘，按查询维度按需验签加载命中分片并在返回 `Pack` 时复核磁盘路径与哈希；仅 `Pack`/`NotFound` 两种结果（`NotFound` 原因 `not-found`、`pack-entry-invalid:*`、`ambiguous-sources`、`overworld-legacy-only`）；多来源未指定 `sourceId` 返回 `ambiguous-sources`。
- `ContentPackLocator`：接受显式包目录、`global/`/`duties/`/`index/` 子目录、`<root>/Packs/_official`、`<root>/Packs` 或 `<root>`，只按 `pack.json` 实际存在判定；`TryResolvePackRootFromPack`（及兼容别名 `TryResolveDutiesRootFromPack`）要求 static `duties/manifest` 与 `duties/metadata` 同根有效，返回 `<packRoot>`。
- `ContentPackLifecycleService`：受管包安装/更新/卸载原子替换与失败回滚、显式角色授权（绑定版本+L0 `pack.json` Merkle 哈希）、本地稿（独立写、基包变更禁用保稿、禁静默 rebase）、会话级临时回放覆写；受管包布局 `<packsRoot>/<packId>/{pack.json,index/,global/,duties/}`。**仅可测试核心，生产无调用方**：运行时只加载 `_official`（及 `DutyFlow`/录制器的 `Packs/local/duties/` 覆盖），未接 UI/远端下载器/授权加载。

消费点：`EncounterHost`（`ResolveDutiesDirectories` 返回 `(OfficialDutiesDirectory, LocalDutiesDirectory)`，`Mechanics.CustomDutiesDirectory` 非空时完全替代；`DutyDataCatalog.LoadFromDirectory(packRoot)` 读 `global/duties/{manifest,metadata}.json` 与可选 `global/overworld/overworld.json`；机制脚本/策略/标点走官方包）、`EncounterTimelineLoader`（只从官方包 `duties/<dutyKey>/timeline/` 列候选：`jobAxis` 条目 + 未被职业轴覆盖的独立 `encounterAxis` 条目；`TimelineSessionCoordinator.EffectiveTimelinesDirectory = OfficialPackDirectory`、`EffectiveBundledTimelinesDirectory = null`；缓存写用户 `Packs/.cache`）、`DutyFlowService`（单图惰性加载：`TryResolveFlowByTerritory`/`TryResolveFlowByConditionId`/`TryResolve` 仅加载 ≤1 份 L1 桶、0 份 L2，优先 `Packs/local/duties/<dutyKey>/flow.json`；`AutoByLevel`/刷新全目录时按需 `GetEntriesByRole("flow")`）、`DutyFlowScriptHost`（override > 用户 `Packs/local/duties/<dutyKey>/flow-script.cs` > 官方包 `TryResolveFlowScript`）、`CombatReplay`（`TryResolvePackRootFromPack`）。

`ContentPackLifecycleService` 尚未接入 UI/远端；Studio 以 Pack v2 为根（指针 `runtime-paths.json` schemaVersion=2、`packsDir`/`bundledPacksDir`、发现 `<packsRoot>/<packId>/duties/*/timeline/{encounter.json,jobs/*/*.job.json}` 与 `duties/<dutyKey>/flow.json`、`_official`/内置只读、部署默认 `local`）；旧 v1 时间轴/外部 ACR 仓库安装器已退役。构建/打包/verify/gate/CI 与详细边界见 [content-packs.md](content-packs.md)。

## ACR 子系统

ACR 是受信任的同进程内部 DLL，宿主不实现安全沙箱、签名或程序集黑名单。正确性由以下机制保证：

- **显式 ABI 握手**：`CombatRoutineContractVersion`（`Current = 3`、`MinSupported = 1`，支持区间 `[1, 3]`）与 `[assembly: CombatRoutinePackage(..., ContractVersion = ...)]`，版本不兼容直接拒载。宿主按程序集特性的命名参数判定版本：未显式写 `ContractVersion` 的旧包按 v1 加载；旧 v1/v2 包不重编仍按旧回调运行，v3 且显式注册 `WithCandidates`/`WithOutlook` 才启用协作能力（详见 [combat-routine-package-authoring.md](combat-routine-package-authoring.md)）。
- **v3 候选事务（B09）**：普通战斗循环且无激活 Plan 时，候选键只调一次 `BuildCandidates`（不并行旧 `Resolve`）；`ResolverCandidateGate` 只读预检 1–3 项、4 项/跨 lane/非法整批拒绝，资源/动画锁/窗口/用户禁令交唯一正式提交校验，失败不试下一候选、不回退旧 handler；整批被环境跳过则停帧（仅唯一首选超距发布只读接敌需求）。`NotifyCandidateAccepted` 在请求受理且 attempt 记账后、`Submitted` 前恰一次，通知异常/拒绝不回滚不重发。`InvokeOutlook` 已由 B12/B13 接入调度（见下）；方向/位移归属已由 B10 接入（见下）；BLM/SAM 试点已推进（B11–B13）。
- **共享方向门与位移归属（B10）**：`CombatObjectiveBuilder` 逐帧发布 `FacingConstraintSnapshot`（多眼/反向/非眼同向/薄冰/强制移动/显式锁向/格挡/全局禁向保留原因与时窗；同观测宽窄弧按生效窗去重只计一次；无安全交集 `NoSafeArc`，不把兜底翻转当安全），经 `MechanicsSolverHintsAdapter → WorldHintsFrameOutput.FacingGate → ExecutionHostState.FacingGate` 同源供 B09 候选预检与 B08 提交门/`ValidateLive` 共用（`FacingGateEvaluator`）；未知/快照不可用回退旧 `SuppressTargetFacingActions`/实时护栏，外部/手操背对始终阻断，默认角度不变。`DisplacementAttributionTracker` 在受理记账后记预期，仅回执已到且实测进入匹配、安全落点才确认并暴露 `ReanchorAllowed`；FireAndForget 未落地、回执先于坐标、击退重叠、队友换位、跨坑、落点越界/坑内、拒绝/超时/取消/换代/过期均不重锚，过期只清空间预期、不改账本终态。`SyncRealtimeGuard` 尚未消费 `ReanchorAllowed`，attempt 终态实时回调未接，ACR 未跑。
- **v3 纯前瞻与只读停步预告桥（B12/B13）**：普通战斗 Resolver 决策点（无激活 Plan、未被抢占、非手操/脱战预拉等）在候选构建/旧 `Resolve` 前调用 `InvokeOutlook`，每帧至多一次且仅 v3 显式 `WithOutlook`；异常/非法/`NoPlan` 只记诊断并撤销旧预告，不影响候选/旧 `Resolve`、不占配额。只消费 `Gcd.GetStep(0)` 的可信硬读条（`CastTimeMs>0`、`0≤StartOffsetMs≤HorizonMs≤500`、当前目标、动作可用/解锁/资源足/已解析；不要求 `IsUsable`/冷却）并经 `OutlookCastPreviewChannel` 发布只读 `OutlookCastPreview`；P11 `MovementService`、P5 `CombatRoutineService` 仅在真实移动、非危险破锁、非手动接管时只读驱动 StopFlush，`CombatObjectiveBuilder` 只读消费预告。预告不是承诺：不建冻结、不写 `CasterMoveCommitment`、不置 `IsCasting`、不授滑步信用、不证明停稳。仅候选获选且请求受理、attempt 记账后的硬读条 GCD 才建立 pending queued cast 冻结；未获选/仅预告不冻结。暂停/停止/禁用/手操/换目标/切阶段（轴/阶段/代次变化）、拒绝/超时/取消/换代/卸载/异常均撤销预告与 pending；旧 v1/v2/无 `WithOutlook` 零行为变化。BLM 仅受限窗口 `Gcd:blackmage-gcd-window` 声明 `WithCandidates`+`WithOutlook`（旧 `Gcd:blackmage-gcd`/`Ogcd:blackmage-ogcd`/`Always:blackmage-idle-ogcd`/`Pull:blackmage-pull` 未迁移），SAM 仅 `WithOutlook`（未上 `WithCandidates`；自动夜天/默想为默认关闭的独立实验，见 B15b）。
- **协作能力回滚与关闭点（B14）**：不新增生产默认行为，也不增加配置开关。候选：v3 包不注册 `WithCandidates`（或 v2 包）即回退旧 `Gcd/Ogcd` 唯一路径，1 请求/1 attempt、无 `Candidate:` 诊断；Outlook：不 `WithOutlook` 且不注入 `IOutlookCastPreviewChannel` 即无预告、旧 `Resolve` 唯一选路（受理硬读条的 pending 冻结仍为既有提交语义）；预报：无源/无轴/`ProjectionEnabled=false` 保持 `DecisionView.Forecast` 未启用/`Unknown`，不伪造许可；B08：缺 `WorldHints.MaxStationaryMs` 回退旧 `MaxCastTimeMs`；B10：缺 `FacingGate` 快照/不可用回退旧 `SuppressTargetFacingActions`，旧包租约仅按 `MobilityLease` 语义；旧 v1/v2 DLL 不重编译走旧调度（运行前后 SHA-256 一致）；赤魔/白魔/武僧等非试点包旧 resolver 同帧确定性不变。**无运行时开关**：B05 `FrameworkUpdateScope` 常开（最小回退为代码级回退接线）；B13 SAM `WithOutlook` 在生产包恒声明（最小回退为移除声明或使用旧包）。`CollaborationRollbackTests` 5/5、`CollaborationRollbackAcrTests` 4/4；细节见 `artifacts/collaboration/b14-rollback.md`。
- **请求配额与 Update 作用域复用（B05/B14）**：`UpdateRequestBudget.FrameworkUpdateScope` 按线程缓存单实例复用（`Enter`/`EnterPipeline`/`TryEnterPipeline` 统一 `Rent+Reset`，`Release` 清 `_current` 放回缓存），每次进入复位序号/标志/暂停直发/运动裁决/P5 与 P10 发布槽；配额、顺序、发布槽与重入语义不变，复用后无跨 Update 泄漏。`SchedulerDiagnostics` 改为结构化无分配记录、`Format()` 延迟生成相同文本；`ResolverCandidateGate`/`FacingGateEvaluator` 增加语义等价快路径（无可证明位移否定信号时跳过动作表 switch；无 `FacingGate` 快照且无外部背对时直接返回），不减少预检次数、不改拒绝原因/顺序；`UpdatePipelineTests` 跨 Update 读取旧作用域序号改为当次捕获（语义不变）。
- **协作性能与实验边界（B14/B15）**：`--collaboration-perf` 同机 5 轮交错专档（常态 P99 110% 门 + A/A 噪声门）见 [combat-routine-release-baseline.md](combat-routine-release-baseline.md)：最终 candidates 1.090、forecast 1.000、outlook-budget 0.993；重算帧（forecast 16.923×、45.6 B/帧 B07 重算）与失败轮次（1.185）仅记录/保留。**Benchmark gate 已修复**：旧 14 个 `* decisions` 超门（SMN/BST 超 cap 64）不是 stale baseline 或新功能分配，而是 14 个 JobClient 的 `TryReadTimelineField` 对 `IReadOnlyList<CustomGaugeFieldMetadata>` 使用 `foreach` 走接口枚举器装箱（`CombatFramePublisher.NoteGaugeAnomalies` 每帧发布路径），改为按索引 `for` 后 **40/40 档通过、24 个 `*decisions` 档全部 `0.00256 B/frame`**；`benchmark-baseline.json`/`caps` 未改、未放宽，旧失败证据保留在 `artifacts/collaboration/b14-benchmark-*`；归因/修复/最终验收读数详见 release-baseline 与 `artifacts/collaboration/b14-benchmark-attribution.md`。B15a 离线首步续演不接线上；B15b 的 BLM 双点、SAM 回返预留/自动默想/夜天均为默认关闭的独立私有设置，不进入公开浮层控件，不宣称收益；模拟器为 SAM 默想补每跳/打断/取消建模（见 [acr/docs/ai-acr/samurai-baseline.md](../acr/docs/ai-acr/samurai-baseline.md)）。
- **可回收热重载**：collectible ALC + 整目录原子发布 + break-before-make（先彻底关闭并卸载旧加载，再流式读取新 DLL）。详见 `src/AEAssist4/Modules/CombatRoutine/AGENTS.md`。
- **宿主运行前提与执行窗口**：见 [combat-routine-package-authoring.md](combat-routine-package-authoring.md)。
- **当前运动约束与提交门**：内置机制求解器经 `MotionConstraintBudget` 同源产出纯驻留/净余量/起手等待/滑步/锁定预算（`WorldHints.MaxStationaryMs` 为纯驻留，旧 `MaxCastTimeMs` 保守、不含滑步信用）；`CastSubmissionGate` 同源判定并拦截实测移动下的硬读条，800ms `MovementStartLatch` 一次性防饥饿（不刷新、不因同一饥饿重武装），StopFlush 独立 150ms 超时/600ms 冷却；`MovementPlan`/预报只表示未来停步意图，不构成当前执行授权。详见 [mechanics-and-dutyflow.md](mechanics-and-dutyflow.md) 与 [combat-routine-package-authoring.md](combat-routine-package-authoring.md)。
- **容量与发布门禁**：见 [combat-routine-capacity-and-overflow.md](combat-routine-capacity-and-overflow.md) 与 [combat-routine-release-baseline.md](combat-routine-release-baseline.md)。
