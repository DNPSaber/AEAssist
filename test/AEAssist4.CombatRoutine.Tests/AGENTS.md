# AEAssist4.CombatRoutine.Tests — 宿主回归测试

宿主侧业务行为回归测试（xUnit v3 3.2.2）：验证契约 ABI、Roslyn 分析器与增量源生成器、模拟世界、调度与线程、宿主生命周期、目标选择、Debug RPC 与 UI 纯逻辑。测试口径见 `docs/conventions/testing.md`。

`ProjectReference`：`AEAssist4.Analyzers`、`AEAssist4.CombatRoutine.Contracts`、`AEAssist4.Scripting`、`AEAssist4.Mechanics`、`AEAssist4.DutyFlow`、`AEAssist4`、`AEAssist4.ImGuiEx`、`AEAssist4.Simulator.Mocks`、`AEAssist4.Simulation`、`AEAssist4.Simulator`、`AEAssist4.HostTestKit`。不引用任何 `acr/` 工程。独立测试工程：`test/AEAssist4.Mechanics.Tests/`、`test/AEAssist4.DutyFlow.Tests/`、`test/AEAssist4.DutyDataGen.Tests/`、`test/AEAssist4.NativeLayout.Tests/`（原生指针/`unsafe` 测试，本工程关闭 `AllowUnsafeBlocks`）。

## 直属子目录与直属类型

| 子目录 | 职责 |
|---|---|
| `Analyzers/` | Roslyn 诊断（`AEAS0001`–`0004`、`0006`–`0015`）与 3 个增量源生成器测试 |
| `Assets/` | 嵌入式测试夹具（如 `windurst-alexander-adds.json`） |
| `Authoring/` | 帧查询、索引差分、AoE 几何与选靶回调、生命周期回调、热键与 resolver 命名 |
| `CombatReplay/` | 回放工具与保真度回归测试 |
| `CombatRoutine/` | `GlobalTrueNorthPlannerTests` 等通用循环辅助测试 |
| `Content/` | Pack v2 激活一致性、分发、安全、安装、生命周期、运行时、UI、野外与 Studio 工作区测试 |
| `Contracts/` | 契约 ABI 冻结、版本握手、时间轴 v4 校验、23 职业与 22 量谱映射、目标选择 |
| `DutyFlow/` | 副本流程、路点编辑、脚本行为与插件目录引用解析（`DutyFlowScriptReferenceTests`） |
| `Formal/` | `CsCheck` 状态机属性测试：运动/位移、`AttemptLedger`/Plan、内容包安全与生命周期 |
| `Framework/` | 战斗日志写入与打包回归测试（`CombatLogTests`、`CombatLogPackerTests`） |
| `Hosting/` | 框架线程与每帧管线、时间轴加载、目标准入与排序、副本规则与描边、占用门控、药水与在线数据 |
| `Mechanics/` | 机制脚本与宿主求解回归（含 `WallCircleDispatchTests`） |
| `Mobility/` | 四轴指标、职业位移档案与位移租约仲裁/集成测试 |
| `Movement/` | 平面机制礼让与走廊寻路测试（`PlanarMechanicsYieldAndCorridorRoutingTests`） |
| `Perf/` | 协作热路径性能门禁测试（`CollaborationPerfGateTests`） |
| `Replay/` | 四轴门禁与内置基准回归、`ReplayInputLoaderTests` 与矩阵脚本门禁 |
| `Scheduling/` | 决策管线、attempt 记录、窗口与暂停线性化、优先请求、减伤与职能技、近战身位与手动动作 |
| `Simulation/` | 效果落地延迟、模拟盲区与空间回放保真测试 |
| `TankSupportBar/` | 四坦支援减热键栏动作、服务、设置与输入测试 |
| `TargetSelector/` | 友军硬目标、禁攻抑制、高优目标/背对、快速切敌与 IPC 提供器测试 |
| `Timeline/` | 异步预热、黑板、战斗日志与炮台桥接测试 |
| `Ui/` | `RotationUi`、`ActionSettings`、`CustomUiTab`、热键捕获/冲突、雷达、精简胶囊、浮层契约与 `ImGuiEx` 纯逻辑 |

直属 `.cs` 顶层类型：
- 模拟世界与回放：`SimulatedCombatWorldCoreTests`、`SimulatedCombatWorldEventTests`、`SimulatedCombatWorldFidelityTests`、`SimulatedCombatWorldTimelineTests`、`SimulatedActionLedgerTests`、`SimulatedAoeSplashAndLayoutTests`、`SimulatedCountdownTests`、`SimulatedDancerTimingTests`、`SimulatedMeleePositionalTests`、`SimulatedPartyModelTests`、`SimulatorCliAndVerifierTests`、`ReplayWorldFixtures`、`ReplayWorldTests`、`CombatFrameAuraTests`
- Debug RPC：`DebugRpcAuthTests`、`DebugRpcCombatSectionsTests`、`DebugRpcEndToEndTests`、`DebugRpcHttpTests`、`DebugRpcProjectionTests`、`DebugRpcRuntimeSectionTests`、`DebugRpcSchedulerSurfaceTests`、`DebugRpcSettingsTests`、`DebugRpcStatsSectionTests`、`DebugRpcThreadAffinityTests`
- 宿主边界、机制与系统性回归：`A20detectorEncounterScriptTests`、`ClockPrecisionTests`、`CombatHostSystemicFixesTests`、`ConfigurationMigrationTests`、`CrossDutyEngineRegressionTests`、`HostAbilitiesClockTests`、`HostAbilityRegistrationTests`、`JobFactsBoundaryTests`、`LogKeyPeriodicGateTests`、`MechanicsSystemicFixesTests`、`MemApiClientTests`、`OverlayLayoutReconcileTests`、`OverlayLayoutSessionTests`、`PlanProgressSequenceTests`、`PlatformSystemicFixesTests`、`PositionalAvoidanceCoordinationTests`、`RecycledTargetIdentityTests`、`SettingPresetTests`、`TargetLifecycleCounterexampleTests`、`UiSystemicFixesTests`

## 本地约定与失败模式

1. **分析器错误**：`xUnit1051` / `xUnit1031` / `xUnit2013` / `xUnit2029` 在 `Directory.Build.props` 测试工程 `WarningsAsErrors` 设为编译错误。
2. **无头进程禁触真 ImGui**：测试进程无 ImGui context，调用原生 ImGui 会引发访问违例；UI 测试仅断言纯函数、状态机、订阅表与纹理句柄值。
3. **串行集合 — CoreLogger sink**：读写进程级 `CoreLogger` Dalamud sink 或临时修改 `AppContext` 基目录的测试必须标 `[Collection("CoreLogger Dalamud sink")]`（定义在 `Contracts/CoreLoggerSinkCollection.cs`），并在 `finally` 中恢复原值。
4. **测试隔离**：`RuntimePerfGateTests` 使用 `RuntimePerfCollection` 独占共享缓存与 GC。职业测试直接读 `JobCatalog`，自定义钩子只注入当前模拟世界。
5. **构建与平台对齐**：本工程属于 `AEAssist4.sln`；构建与运行须显式指定 `-p:Platform=x64`。
6. **冷启动 ABI 边界**：`JobFactsBoundaryTests.PackageResolvesTheJobDefinitionAbiFromItsOwnColdCoreContext` 验证可回收 Core 上下文中的包解析 `IJobDefinition` 时回到同一 Core ALC。
7. **帧构造与接口约束**：`Scheduling/CombatSchedulerTests.cs` 经 `HeadlessCombatHarness` / `CombatFramePublisher.TryPublish` 发布帧；测试源在分区不可用时须返回 `false` 且 `count = 0`；给 `IRotationCallbackHost` 增加成员不使用带默认值的参数。
8. **环境依赖**：引用 `$(DalamudDevPath)` 下 dev DLL（`Private=true`）；宿主 `InternalsVisibleTo` 见 `src/AEAssist4/AssemblyInfo.cs`（覆盖本工程、`AEAssist4.NativeLayout.Tests`、`AEAssist4.CombatRoutine.Benchmarks`、`AEAssist4.Simulator`），ACR 测试走 `AEAssist4.HostTestKit` 公开面。

## 验证

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .agents/scripts/verify.ps1 -Scope host
# Linux / 云端：node .agents/scripts/verify.mjs --scope host（非 Windows 下自动关闭 UseWindowsForms 并排除 SimulatorCliAndVerifierTests.cs）
dotnet build test/AEAssist4.CombatRoutine.Tests -c Release -p:Platform=x64
dotnet test/AEAssist4.CombatRoutine.Tests/bin/x64/Release/AEAssist4.CombatRoutine.Tests.dll -noColor
```

可选使用 `-class <全限定类名>` 或 `-method <全限定方法名>` 过滤单个测试。
