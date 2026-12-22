# AEAssist4.CombatRoutine.Tests — 宿主回归测试

宿主侧业务行为回归测试（xUnit v3 3.2.2）：验证契约 ABI、Roslyn 分析器与增量源生成器、模拟世界、调度与线程、宿主生命周期、目标选择、Debug RPC 与 UI 纯逻辑。测试口径见 `docs/conventions/testing.md`。

`ProjectReference`：`AEAssist4.Analyzers`、`AEAssist4.CombatRoutine.Contracts`、`AEAssist4.Loader`、`AEAssist4.ReleaseTool.Core`、`AEAssist4.Timeline.Scripting`、`AEAssist4`、`AEAssist4.ImGuiEx`、`AEAssist4.Simulator.Mocks`、`AEAssist4.Simulation`、`AEAssist4.Simulator`、`AEAssist4.HostTestKit`。不引用 `AEAssist4.ReleaseTool`（WPF）与任何 `acr/` 工程。

## 目录与直属类型

| 子目录 | 职责 |
|---|---|
| `Analyzers/` | Roslyn 诊断规则（`AEAS0001`–`AEAS0004`、`AEAS0006`–`AEAS0012`、`AEAS0014`）与 3 个增量源生成器测试（`AnalyzerTestHarness`、`HostRulesAnalyzerTests`、`HostBoundaryInvariantsAnalyzerTests`、`ConcurrencyAndSharedStateAnalyzerTests`、`IncrementalGeneratorsTests`） |
| `Assets/` | 嵌入式测试夹具：`windurst-alexander-adds.json`（供 `WindurstAlexanderTargetRuleTests` 回放） |
| `Authoring/` | 帧查询、索引差分、AoE 几何与选靶回调、生命周期回调、热键输入、resolver 命名派生 |
| `Contracts/` | 契约 ABI 冻结、版本握手、v5 构建器校验、时间轴文档 schema v4 校验、23 个内置职业的双向查询与 22 个量谱分区的映射、目标选择 |
| `Framework/` | 战斗日志写入与打包回归测试（`CombatLogTests`、`CombatLogPackerTests`） |
| `Hosting/` | 框架线程与每帧管线、时间轴加载与解释、目标准入与排序、副本目标规则与 AoE 描边控制（`DutyTargetRuleAndOutlineTests`）、玩家占用门控、药水解析、在线数据与敌人 AoE 记录 |
| `Loader/` | Loader 自动更新纯逻辑：运行目录规则与 Core `RuntimePathLayout` 对齐、清单解析、可选内容包计划、自举更新器（`LoaderSelfUpdater`）、状态、安装器备份/回滚、路径安全 |
| `ReleaseTool/` | 发布工具纯逻辑：清单构建（OSS staging + ACR 选择/哈希）、差异/清理计划、JSON 读写与路径规则 |
| `Scheduling/` | 决策管线、attempt 记录、窗口与暂停线性化、时钟精度与剥离结算、优先请求、减伤与职能技调度、BossModReborn 正反向 IPC 与近战身位预测、手动动作与热键序列 |
| `Ui/` | `RotationUi`、`ActionSettings`、`CustomUiTab`、热键捕获/冲突/纹理生命周期、浮层契约与 `ImGuiEx` 纯逻辑 |

直属 `.cs` 顶层类型：
- 模拟世界与实体：`SimulatedCombatWorldCoreTests`、`SimulatedCombatWorldEventTests`、`SimulatedCombatWorldFidelityTests`、`SimulatedCombatWorldTimelineTests`、`SimulatedActionLedgerTests`、`SimulatedAoeSplashAndLayoutTests`、`SimulatedCountdownTests`、`SimulatedDancerTimingTests`、`SimulatedPartyModelTests`、`SimulatorCliAndVerifierTests`、`MemApiActionStateTests`、`MemApiEntityClassificationTests`、`CombatFrameAuraTests`
- Debug RPC：`DebugRpcAuthTests`、`DebugRpcCombatSectionsTests`、`DebugRpcEndToEndTests`、`DebugRpcHttpTests`、`DebugRpcProjectionTests`、`DebugRpcRuntimeSectionTests`、`DebugRpcSchedulerSurfaceTests`、`DebugRpcSettingsTests`、`DebugRpcStatsSectionTests`、`DebugRpcThreadAffinityTests`
- 时钟、边界与设置：`ClockPrecisionTests`、`ConfigurationMigrationTests`、`HostAbilitiesClockTests`、`HostAbilityRegistrationTests`、`JobFactsBoundaryTests`、`LogKeyPeriodicGateTests`、`MemApiClientTests`、`OverlayLayoutReconcileTests`、`OverlayLayoutSessionTests`、`PlanProgressSequenceTests`、`RecycledTargetIdentityTests`、`SettingPresetTests`、`TargetLifecycleCounterexampleTests`

## 本地约定与失败模式

1. **分析器错误**：`xUnit1051` / `xUnit1031` / `xUnit2013` / `xUnit2029` 在 `Directory.Build.props` 测试工程 `WarningsAsErrors` 属性组设为编译错误。
2. **无头进程禁触真 ImGui**：测试进程无 ImGui context，调用原生 ImGui 会引发进程级访问违例；UI 测试仅断言纯函数、状态机、订阅表与纹理句柄值。
3. **串行集合 — CoreLogger sink**：读写进程级 `CoreLogger` Dalamud sink 的测试必须标记 `[Collection("CoreLogger Dalamud sink")]`（定义在 `Contracts/CoreLoggerSinkCollection.cs`），当前包含 `DebugRpcEndToEndTests`、`DebugRpcRuntimeSectionTests`、`DebugRpcSettingsTests`、`Hosting/ConfigurationHardeningTests`、`OverlayHotkeyInvocationTests`、`RotationUiTests`。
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
