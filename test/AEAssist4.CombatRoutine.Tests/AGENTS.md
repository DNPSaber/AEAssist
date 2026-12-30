# AEAssist4.CombatRoutine.Tests — 宿主回归测试

宿主侧业务行为回归测试（xUnit v3 3.2.2）：验证契约 ABI、Roslyn 分析器与增量源生成器、模拟世界、调度与线程、宿主生命周期、目标选择、Debug RPC 与 UI 纯逻辑。测试口径见 `docs/conventions/testing.md`。

`ProjectReference`：`AEAssist4.Analyzers`、`AEAssist4.CombatRoutine.Contracts`、`AEAssist4.Scripting`、`AEAssist4.Mechanics`、`AEAssist4.DutyFlow`、`AEAssist4`、`AEAssist4.ImGuiEx`、`AEAssist4.Simulator.Mocks`、`AEAssist4.Simulation`、`AEAssist4.Simulator`、`AEAssist4.HostTestKit`。不引用任何 `acr/` 工程。机制纯库与副本流程纯库的独立零 Dalamud 单测分别位于 `test/AEAssist4.Mechanics.Tests/` 与 `test/AEAssist4.DutyFlow.Tests/`。

## 目录与直属类型

| 子目录 | 职责 |
|---|---|
| `Analyzers/` | Roslyn 诊断规则（`AEAS0001`–`AEAS0004`、`AEAS0006`–`AEAS0012`、`AEAS0014`）与 3 个增量源生成器测试（`AnalyzerTestHarness`、`HostRulesAnalyzerTests`、`HostBoundaryInvariantsAnalyzerTests`、`ConcurrencyAndSharedStateAnalyzerTests`、`IncrementalGeneratorsTests`） |
| `Assets/` | 嵌入式测试夹具：`windurst-alexander-adds.json`（供 `BuiltInDutyTargetRuleCatalog` 温达斯规则回放测试 `WindurstAlexanderTargetRuleTests`） |
| `Authoring/` | 帧查询、索引差分、AoE 几何与选靶回调、生命周期回调、热键输入、resolver 命名派生 |
| `Contracts/` | 契约 ABI 冻结、版本握手、v5 构建器校验、时间轴文档 schema v4 校验、23 个内置职业的双向查询与 22 个量谱分区的映射、目标选择 |
| `DutyFlow/` | 副本流程脚本行为及流加载后的插件目录引用解析（`DutyFlowScriptReferenceTests`） |
| `Formal/` | 基于 `CsCheck` 的宿主状态机与内容包属性测试：运动锁存/仲裁/位移归属（`MovementAndDisplacementStatefulPropertyTests`）、账本与 Plan 状态机（`LedgerAndPlanStatefulPropertyTests`）、路径策略与内容包故障注入回滚（`ContentPackSecurityAndLifecyclePropertyTests`） |
| `Framework/` | 战斗日志写入与打包回归测试（`CombatLogTests`、`CombatLogPackerTests`） |
| `Mechanics/` | 机制脚本与宿主求解回归，含贴墙圆形危险的连续帧落点检查（`WallCircleDispatchTests`） |
| `Hosting/` | 框架线程与每帧管线、时间轴加载与解释、目标准入与排序、副本目标规则与 AoE 描边控制（`DutyTargetRuleAndOutlineTests`）、玩家占用门控、药水解析、在线数据与敌人 AoE 记录 |
| `Scheduling/` | 决策管线、attempt 记录、窗口与暂停线性化、时钟精度与剥离结算、优先请求、减伤与职能技调度、BossModReborn 正反向 IPC 与近战身位预测、手动动作与热键序列 |
| `Ui/` | `RotationUi`、`ActionSettings`、`CustomUiTab`、热键捕获/冲突/纹理生命周期、浮层契约与 `ImGuiEx` 纯逻辑 |

直属 `.cs` 顶层类型：
- 模拟世界与实体：`SimulatedCombatWorldCoreTests`、`SimulatedCombatWorldEventTests`、`SimulatedCombatWorldFidelityTests`、`SimulatedCombatWorldTimelineTests`、`ReplayWorldTests`、`SimulatedActionLedgerTests`、`SimulatedAoeSplashAndLayoutTests`、`SimulatedCountdownTests`、`SimulatedDancerTimingTests`、`SimulatedPartyModelTests`、`SimulatorCliAndVerifierTests`、`CombatFrameAuraTests`（原生指针/`unsafe` 测试已独立至 `test/AEAssist4.NativeLayout.Tests`，本工程关闭 `AllowUnsafeBlocks`）
- Debug RPC：`DebugRpcAuthTests`、`DebugRpcCombatSectionsTests`、`DebugRpcEndToEndTests`、`DebugRpcHttpTests`、`DebugRpcProjectionTests`、`DebugRpcRuntimeSectionTests`、`DebugRpcSchedulerSurfaceTests`、`DebugRpcSettingsTests`、`DebugRpcStatsSectionTests`、`DebugRpcThreadAffinityTests`
- 时钟、边界与设置：`ClockPrecisionTests`、`ConfigurationMigrationTests`、`HostAbilitiesClockTests`、`HostAbilityRegistrationTests`、`JobFactsBoundaryTests`、`LogKeyPeriodicGateTests`、`MemApiClientTests`、`OverlayLayoutReconcileTests`、`OverlayLayoutSessionTests`、`PlanProgressSequenceTests`、`RecycledTargetIdentityTests`、`SettingPresetTests`、`TargetLifecycleCounterexampleTests`

## 本地约定与失败模式

1. **分析器错误**：`xUnit1051` / `xUnit1031` / `xUnit2013` / `xUnit2029` 在 `Directory.Build.props` 测试工程 `WarningsAsErrors` 属性组设为编译错误。
2. **无头进程禁触真 ImGui**：测试进程无 ImGui context，调用原生 ImGui 会引发进程级访问违例；UI 测试仅断言纯函数、状态机、订阅表与纹理句柄值。
3. **串行集合 — CoreLogger sink**：读写进程级 `CoreLogger` Dalamud sink 的测试必须标记 `[Collection("CoreLogger Dalamud sink")]`（定义在 `Contracts/CoreLoggerSinkCollection.cs`），当前包含 `DebugRpcEndToEndTests`、`DebugRpcRuntimeSectionTests`、`DebugRpcSettingsTests`、`Hosting/ConfigurationHardeningTests`、`OverlayHotkeyInvocationTests`、`RotationUiTests`。临时修改 `AppContext` 基目录的 `DutyFlowScriptReferenceTests` 也使用此独占集合，并在 `finally` 中恢复原值。
4. **测试隔离**：`RuntimePerfGateTests` 使用 `RuntimePerfCollection` 独占共享缓存与 GC。职业测试直接读 `JobCatalog`，自定义钩子只注入当前模拟世界。
5. **构建与平台对齐**：本工程属于 `AEAssist4.sln`，不属于 `acr/AEAssist.ACR.sln`。`bin/x64/<Cfg>/` 与 `bin/<Cfg>/` 并存，构建与运行务必显式指定 `-p:Platform=x64`，避免 `--no-build` 命中陈旧产物。
6. **冷启动 ABI 边界**：`JobFactsBoundaryTests.PackageResolvesTheJobDefinitionAbiFromItsOwnColdCoreContext`验证可回收 Core 上下文中的包解析 `IJobDefinition` 时回到同一 Core ALC。
7. **帧构造与接口约束**：`Scheduling/CombatSchedulerTests.cs` 经 `HeadlessCombatHarness` / `CombatFramePublisher.TryPublish` 发布帧；测试源在分区不可用时须如实返回 `false` 且 `count = 0`；给 `IRotationCallbackHost` 增加成员不使用带默认值的参数，避免绕开无参覆写。
8. **环境依赖**：引用 `$(DalamudDevPath)` 下 dev DLL（`Private=true`）；宿主 `InternalsVisibleTo` 见 `src/AEAssist4/AssemblyInfo.cs` 的 `[assembly: InternalsVisibleTo]`（覆盖本工程、`AEAssist4.CombatRoutine.Benchmarks`、`AEAssist4.Simulator`），ACR 测试走 `AEAssist4.HostTestKit` 公开面。

## 验证

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .agents/scripts/verify.ps1 -Scope host
# Linux / 云端：node .agents/scripts/verify.mjs --scope host（非 Windows 下自动关闭 UseWindowsForms 并排除依赖 System.Drawing 的 SimulatorCliAndVerifierTests.cs）
# 或手动：agent 沙箱内用 `dotnet <dll>`（直接起 apphost `.exe` 会报 0xC0000142）
dotnet build test/AEAssist4.CombatRoutine.Tests -c Debug -p:Platform=x64
dotnet test/AEAssist4.CombatRoutine.Tests/bin/x64/Debug/AEAssist4.CombatRoutine.Tests.dll -noColor

# 父进程 %TEMP% 权限受限时，将临时目录重定向到工作区内：
$env:TEMP="G:\Work\AEAssist4\.tmp\ae4test"; $env:TMP=$env:TEMP
New-Item -ItemType Directory -Force -Path $env:TEMP | Out-Null
dotnet test/AEAssist4.CombatRoutine.Tests/bin/x64/Debug/AEAssist4.CombatRoutine.Tests.dll -noColor
```

可选使用 `-class <全限定类名>` 或 `-method <全限定方法名>` 过滤单个测试。
