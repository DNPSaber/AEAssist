# AEAssist4.HostTestKit — 跨半公开测试面

宿主纯库，无 `OutputPath`，随宿主工程构建输出；供 `AEAssist4.CombatRoutine.Tests` 与 `acr/test/AEAssist4.CombatRoutine.AcrTests` 共同引用。所有类型均为 `public`，使 ACR 半边不依赖 `InternalsVisibleTo` 即可构造无头宿主与测试夹具。引用 Core、`AEAssist4.CombatRoutine.Contracts`、`AEAssist4.Simulation` 与 `Dalamud.dll`（`Private=true`）。

## 目录与直属类型

| 子目录 | 职责 |
|---|---|
| `Harness/` | 无头战斗驱动：`HeadlessCombatHarness`、`HarnessExecutionHost`、`HarnessRotation`、`CombatRoutineTestHost.Create`（装配调度、动作、帧输入与协作服务）、`CombatRoutineServiceFixture`（含 `CombatRoutineServiceStubs`、`ReportingExecutionHost`）、`MeleeEncounterBridge` |
| `Fixtures/` | 调度、时钟、HTTP、职责与日志替身：`DispatchProxyStub`、`FakeClock`、`NullDataManager`、`RecordingDispatcher`、`RecordingInput`、`RecordingPluginLog`、`RepoPaths`、`RotationManagerTestHarness`、`SchedulerDoubles`（`Host`/`Source`/`ItemSource`/`CountdownSource`）、`SchedulerRotations`、`SchedulerScaffold`、`StubDutyState`（含 `StubDutyEventArgs`）、`StubHttpMessageHandler`、`StubLocalization`、`TemporaryDirectory` |

## 本地约定与失败模式

1. **跨半边界**：不引用任何 `acr/` 工程；依赖具体 ACR 或训练器的夹具留在 ACR 测试工程。
2. **公开 ABI 契约**：所有公开类型与成员均被 ACR 测试引用，修改签名或名称后需同步重建宿主与 ACR 两侧。
3. **受控发帧**：`CombatRoutineServiceFixture.Execute` 经 `CombatRoutineService.TryPublishFrame` 转发发帧，不通过私有反射访问发布器；内部 rotation 必须使用 `PackageRotationProxy` 以触发 `ConfigureActions`（`CombatRoutineServiceFixture` 类头注释）。

## 验证

```powershell
dotnet build test/AEAssist4.HostTestKit -c Release -p:Platform=x64
```
