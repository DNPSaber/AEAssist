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

构建配置为 `Debug` / `Release`，平台为 `x64`。产物输出到根目录 `Output/`：`Output/<配置>/` 下分 `AEAssist4/`（插件主产物 `AEAssist4.dll`、`AEAssist4.json`、`AEAssist4.deps.json` 与 `images/icon.png`）、`ACR/`（各入口包与私有依赖）、`TimelineSkills/`、`Packs/_official/`（自 `data/packs/_official/` 镜像的官方内容包：`pack.json` + `index/` + `global/` + `duties/`）、`AEAssist4.zip`（扁平 Dalamud 发布包）、`pluginmaster.json` 与 `Simulator/`，日志位于 `Output/<配置>/Log/<AEAssist4|Simulator>/`；工具固定输出到 `Output/Tools/`（与配置无关）。宿主与 ACR 构建必须使用相同 `-c`。

工程清单一览与完整依赖关系见仓库根 [AGENTS.md](../AGENTS.md)、[acr/AGENTS.md](../acr/AGENTS.md) 与 [framework-architecture.svg](diagrams/framework-architecture.svg)；`AEAssist4.ImGuiEx` 内分 `Primitives/`、`Layout/`、`Controls/`、`Effects/`、`Safety/`、`Automation/`，不引用 Core。

## 依赖边界

- **标准 Dalamud 插件入口**：`src/AEAssist4/Plugin.cs` 直接实现 `IDalamudPlugin`，由 Dalamud 自身的 `PluginLoadContext` 装载与卸载，通过构造注入接收 22 项 Dalamud 服务并转发至 `CoreEntry.Initialize`。分发与版本更新由 GitHub Releases 与 Dalamud 自定义插件仓库承担，详见 [github-release-and-custom-repo.md](github-release-and-custom-repo.md)。
- **安装目录与持久化目录分离**：生产期只读随包内容（`AEAssist4.dll`、随包 `ACR/` 与官方内容包 `Packs/_official/`）位于 Dalamud 版本化安装目录；用户持久化数据（`Log/`、用户 `ACR/`、受管 `Packs/` 与本地稿、`DutyFlowRepos/`、`Tools/`）位于 `pluginConfigs/AEAssist4/`（或 `Configuration.DataRootOverride`）。
- **Core 引用**：`CombatRoutine.Contracts`、`AEAssist4.Jobs`、`ImGuiEx`、`AEAssist4.Scripting`、`AEAssist4.Mechanics`、`AEAssist4.DutyFlow`、`AEAssist4.ContentPacks`、`Analyzers`（编译期）。
- **职业定义与策略独立**：宿主不引用任何 `acr/` 工程。Core 和模拟世界通过只读 `JobCatalog` 按 `JobId` 或 `JobGaugeKind` 查询 23 个内置职业定义。重载 ACR 只替换策略，不影响职业事实、动作表和量谱。详见 [contracts/jobs.md](contracts/jobs.md)。
- **ACR 包依赖**：`Contracts` 与 `AEAssist4.Jobs` 均以 `Private=false` 引用（不复制宿主 DLL 进包目录）；`AEAssist4.ACR.Common` 随包发布。包产出于 `Output/<配置>/ACR/{目录名}/{目录名}.dll`。
- **单仓双根与 Simulation 依赖**：`AEAssist4.Simulation` 目标为 `net10.0-windows`，直接引用 Core（`AEAssist4`）、`CombatRoutine.Contracts`、`AEAssist4.Jobs` 与 `AEAssist4.CombatReplay.Core`。Dalamud 对象接口适配集中在 `test/AEAssist4.Simulator.Mocks`。
- **时间轴类型共享**：`TimelineSchedule`、`TimelineScheduleReader`、`TimelineDocumentValidator`、`CombatTimeline` 与 `TimelineResponsePayload` 均在 `CombatRoutine.Contracts` 内，宿主与 ACR 共享同一类型身份。

### Core 内部目录分工

- **顶层**：`Plugin`（`IDalamudPlugin` 入口）、`App`（静态门面与唯一 `IFramework.Update` 订阅点）、`CoreEntry`（线上 `Plugin` 与离线模拟器的 `Initialize` 汇聚点）、`IDalamudHost` / `DalamudServiceHost`、`Branding/`（Logo 嵌入主程序集）、`images/icon.png`（插件安装器图标）。
- **`Config/`**：`Configuration`、`CombatRoutineSettings`、`UpdatePriorities`、`loc/`（i18n JSON）。
- **`Framework/`**：顶层 `RuntimePathLayout.cs` 统一解析运行期路径，以及 13 个子目录——`Async/`、`Automation/`、`Di/`、`Diagnostics/`、`Lifecycle/`、`Localization/`、`Log/`、`MemApi/`、`MemApiInterface/`、`Modules/`、`OnlineData/`、`Services/`、`Windows/`。`Windows/` 通过通用动态浮层接口 `IUiOverlayRenderer` 与业务模块解耦，不引用模块命名空间。
- **`Modules/`**：14 个业务模块目录——`Actions/`、`Automation/`、`CombatRoutine/`、`ContentPacks/`、`DutyFlow/`、`Home/`、`Integrations/`、`Interface/`、`Mechanics/`、`Movement/`、`OnlineData/`、`SystemData/`、`TankSupportBar/`、`TargetSelector/`（目录名不参与命名空间；机制避险、纯 JSON 流程与统一运动架构见 [mechanics-and-dutyflow.md](mechanics-and-dutyflow.md)，内容包索引与三层惰性解析见 [content-packs.md](content-packs.md)）。`RotationOverlayRenderer`（`Modules/CombatRoutine/Ui/`）与 `MechanicsRadarOverlayRenderer`（`Modules/Mechanics/`）等均实现 `IUiOverlayRenderer` 并经容器 `IEnumerable<IUiOverlayRenderer>` 接入 `CoreEntry`。

## 三条接入路径

1. **线上**：Dalamud 加载 `AEAssist4.dll` → `Plugin` 构造注入 22 项 Dalamud 服务 → 调用 `CoreEntry.Initialize` → 组装 `DalamudServiceHost` → `ServiceRegistrar.Build(host)`。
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

手工注册：`Build` 传入 `services.AddSingleton(host)`；`AddCore` 手工注册 `Clock` 双接口转发（`IClock` 与 `IComputeClock`）、`ICombatRoutineService` / `IFaceAwayControl` / `ICombatPositioningRangeFeedbackSource` / `IContentPackRuntime` / `IContentPackInstallService` 单例转发、反序列化后的 `Configuration`。静态门面 `App` 持有 `IServiceProvider`（`Resolve<T>()` / `GetServices<T>()` / `Loc(key)`）供 ImGui 热路径访问。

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
| 13 | `CharacterIdentityService` | 零分配读取登录态与 64 位 `ContentId`，角色切换时刷新按角色隔离的内容包运行时快照（`ContentPackCharacterSync`） |

槽位 2 与 4 为保留空槽，不复用。目标选择器经 `ICombatFrameTargetSelector` 消费同一战斗帧，在时间轴与调度器之前更新已确认硬目标（见 [target-selector.md](target-selector.md)）。

`ManagedBackgroundWorkHost` 管理内容安装、亲信仓库、Studio 工具、在线数据、配置落盘、战斗与求解器预热、脚本编译和时间轴加载。关闭时停止接收任务、发出取消并限时等待，超时任务结束后再释放取消源。需要变更主线程状态时经 `FrameworkDispatcher` 回送。后台异常和边界兜底由 `BoundaryDiagnostics` 聚合，提供 Debug RPC 计数和限频战斗日志。

## 游戏数据访问层

- `Framework/MemApiInterface/`：`IMemApiXxx` 接口与纯值 DTO（无 `unsafe`），业务代码只注入接口。
- `Framework/MemApi/`：真实适配器，Core 内唯一直接访问 Dalamud / FFXIVClientStructs 内存结构的位置。

生成器对非每帧服务生成 `AddSingleton<IMemApiXxx, MemApiXxx>`，模拟环境按接口替换。

**环境面清单**：切换运行环境必须提供的四类通道为读世界（`ICombatFrameSnapshotSource`）、动作机制（`IMemApiAction`）、帧外标量（`IMemApiAura`、`IMemApiClient`）与时钟（`IClock`）。28 个适配器的逐项归属与降级形态见 `test/AEAssist4.Simulator.Mocks/SimulatorEnvironment.cs` 与 [combat-routine-simulator-fixtures.md](combat-routine-simulator-fixtures.md)。

## 内容包（`Packs/_official`）与数据分发

`data/packs/_official/` 是官方运行时内容真源（Pack v2）：`pack.json`（L0 Merkle 根）+ `index/`（13 份高难副本 L1 索引 + 8 份资料片/野外分桶 L1 索引 + 273 份 L2 职业分片）+ `global/` + `duties/`。三层 Merkle 索引覆盖 10 种角色（`static`、`encounterAxis`、`encounterScript`、`overworldScript`、`jobAxis`、`forecast`、`flow`、`flowScript`、`strategy`、`waymark`），全部条目使用唯一根别名 `bundle`，1,576 份职业阶段脚本折叠在 `jobAxis.files[]` 内；`overworldScript` 与 `bucket-overworld` 仅限官方包 `_official`。

`Modules/ContentPacks/`（命名空间 `AEAssist4.ContentPacks`）提供：

- 纯库 `AEAssist4.ContentPacks` 中的 `ContentPackResolver` / `ContentPackValidator` / `ContentPackRoots`：L0→L1→L2 三层惰性解析与整包原子校验。`IndexOnly` 启动时零 L1/L2 读盘，按查询维度按需验签加载命中分片并在返回 `Pack` 时复核磁盘路径与 SHA-256；仅返回 `Pack` 或 `NotFound`。
- `ContentPackLocator`：按 `pack.json` 定位包目录，支持包根、包内子目录或运行期根路径；`TryResolvePackRootFromPack` 核验 `duties/manifest` 与 `duties/metadata` 同根有效。
- `ContentPackLifecycleService` / `ContentPackRuntimeService`（`IContentPackRuntime`）：提供按 64 位 `ContentId` 隔离的不可变运行时快照、受管包安装/更新/卸载原子替换与失败回滚、显式角色授权（绑定版本与 L0 `pack.json` 哈希；`jobAxisScripts` 与 `jobAxis` 独立授权）、本地稿管理与会话级临时回放覆写。
- `ContentPackInstallService`（`IContentPackInstallService`）与 `UI/ContentPacksPanel` 提供本地归档和目录导入，在「系统与数据 → 内容包」管理 `aeassist4-pack-index-v1` 和 `trust-repo.json`。两类仓库通过 `ManagedBackgroundWorkHost` 管理后台任务，复用下载和解压逻辑。`TrustRepositoryManifestAdapter` 将亲信包交由 `DutyFlowRepositoryService` 管理，保留独立的来源、凭据和目录。

主要消费点：`EncounterHost`、`EncounterTimelineLoader`、`TimelineSessionCoordinator`、`DutyFlowService`、`DutyFlowScriptHost`、`CombatReplay` 均经 `IContentPackRuntime` 或 `ContentPackLocator` 按需解析官方包及当前角色显式授权的叠加来源；`DutyFlowService` 与 `DutyFlowScriptHost` 另支持 `DutyFlowRepos/` 第三方配置包（见 [contracts/trust-repository-v1.md](contracts/trust-repository-v1.md)）。构建、打包、Studio 布局、校验与增量路由详见 [content-packs.md](content-packs.md)。

## ACR 子系统

`CombatRoutineService` 负责逐帧编排。`CombatActionServices` 提供动作读写与副本动作，`CombatFrameInputs` 构造帧发布器，`CombatCollaborationHub` 聚合动作协商、运动和身位通道。`CombatCastTracker` 跟踪活跃读条、断条和移动锁，排队读条冻结与停步由 `CombatRoutineService` 和 `CombatScheduler` 协调。`CombatRoutineTelemetry` 记录战斗生命周期、阶段和事件，动作提交结果由调度器记录，`CombatIpcFacade` 成对管理循环和选敌 IPC。

ACR 是受信任的同进程内部 DLL，宿主不实现安全沙箱、签名或程序集黑名单。正确性由以下机制保证：

- **显式 ABI 握手**：`CombatRoutineContractVersion`（`Current = 3`、`MinSupported = 1`，支持区间 `[1, 3]`）与 `[assembly: CombatRoutinePackage(..., ContractVersion = ...)]`。宿主按程序集特性的命名参数判定版本：未显式声明 `ContractVersion` 的程序集按 v1 加载；版本不兼容直接拒载。v1/v2 包沿用 `Resolve` 回调运行；v3 包显式注册 `WithCandidates`/`WithOutlook` 后启用候选事务与只读停步预告（详见 [combat-routine-package-authoring.md](combat-routine-package-authoring.md)）。
- **v3 候选事务**：普通战斗循环且无激活 Plan 时，注册了 `WithCandidates` 的键仅调用一次 `BuildCandidates`（不并行调用 `Resolve`）；`ResolverCandidateGate` 对 1–3 项候选做只读环境预检，非法批次（超 3 项、跨 lane、重复 ID、未知动作键等）整批拒绝；首个通过预检的候选进入唯一正式提交校验，失败不试下一候选、不回退；整批被环境跳过则结束本帧新动作（仅唯一首选超距时发布只读接敌需求）。`NotifyCandidateAccepted` 在请求受理且 attempt 记账后、`Submitted` 前恰好调用一次。
- **共享方向门与位移归属**：`CombatObjectiveBuilder` 逐帧发布 `FacingConstraintSnapshot`（多眼/反向/非眼同向/薄冰/强制移动/显式锁向/定向格挡/全局禁向，同观测宽窄弧按生效窗去重切片，无安全交集标 `NoSafeArc`），经 `MechanicsSolverHintsAdapter → WorldHintsFrameOutput.FacingGate → ExecutionHostState.FacingGate` 由 `FacingGateEvaluator` 供候选预检与正式提交门/`ValidateLive` 共用；快照不可用时回退 `SuppressTargetFacingActions`，外部/手动背对始终阻断。`DisplacementAttributionTracker` 在位移受理记账后登记预期，仅回执已到且实测坐标安全落入预期范围时确认并置 `ReanchorAllowed`。`SyncRealtimeGuard.TryReanchorAfterDisplacement` 校验当前坐标和可行走性后重置轨迹与速度，并禁止旧后台轨迹覆盖新落点。
- **v3 纯前瞻与只读停步预告**：普通战斗 Resolver 决策点在候选构建/`Resolve` 前对显式声明 `WithOutlook` 的 v3 包调用一次 `InvokeOutlook`；异常或无效结果隔离记诊断并撤销预告，不阻塞决策。仅首步可信硬读条经 `OutlookCastPreviewChannel` 发布只读 `OutlookCastPreview`，供 P11 `MovementService`、P5 `CombatRoutineService` 与 `CombatObjectiveBuilder` 在真实移动且非危险/非手操时只读驱动 StopFlush 预停。预告不建立冻结、不写 `CasterMoveCommitment`、不授予滑步信用；仅实际受理并记账的硬读条 GCD 建立 pending queued cast 冻结。
- **请求配额与 Update 作用域复用**：`UpdateRequestBudget.FrameworkUpdateScope` 按线程缓存单实例复用，每次进入复位序号、标志、运动裁决与发布槽，避免跨 Update 泄漏；`SchedulerDiagnostics` 以无分配结构记录诊断并延迟格式化。
- **当前运动约束与提交门**：内置机制求解器经 `MotionConstraintBudget` 同源产出纯驻留/净余量/滑步/锁定预算（`WorldHints.MaxStationaryMs` 为纯驻留上限，不含滑步信用；`WorldHints.MaxCastTimeMs` 为保守上限）。`CastSubmissionGate` 结合实测移动拦截、`MovementStartLatch`（800ms 一次性防饥饿锁存）与独立的 StopFlush 机制（150ms 超时 / 600ms 冷却）裁决硬读条提交；`MovementPlan` 与预报窗口仅表示未来停步意图，不构成当前执行授权。详见 [mechanics-and-dutyflow.md](mechanics-and-dutyflow.md) 与 [combat-routine-package-authoring.md](combat-routine-package-authoring.md)。
- **可回收热重载**：collectible ALC + 整目录原子发布 + break-before-make（先彻底关闭并卸载旧加载，再流式读取新 DLL）。详见 `src/AEAssist4/Modules/CombatRoutine/AGENTS.md`。
- **容量与发布门禁**：见 [combat-routine-capacity-and-overflow.md](combat-routine-capacity-and-overflow.md) 与 [combat-routine-release-baseline.md](combat-routine-release-baseline.md)。
