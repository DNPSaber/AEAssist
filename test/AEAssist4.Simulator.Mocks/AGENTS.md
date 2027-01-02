# AEAssist4.Simulator.Mocks — Dalamud/MemApi 离线替身库

纯库，无 `OutputPath`，供 `Simulator`/`CombatRoutine.Tests`/`AcrTests` 共用。引用 Core、Contracts、`Simulation`；Dalamud/Lumina/ImGui/Serilog 为 `Private=false`。无源码子目录；`WorldGameObject.cs` 属 `AEAssist4.Simulation`，其余属 `AEAssist4.Simulator.Mocks`。

## 直属类型

- 装配：`SimulatorEnvironment` (`EnvironmentMember`/`AdapterVerdict`/`AdapterLedgerEntry`/`NarrowPortBinding`/`FrameworkUpdateSuppression`), `MockDalamudHost`
- 对象视图 (`WorldGameObject.cs`)：`WorldGameObject`, `WorldCharacter`, `WorldBattleChara`, `WorldPlayerCharacter`, `WorldPartyMember`, `WorldObjects`, `WorldObjectFacts`, `WorldObjectReader`, `WorldCustomizeData`
- Dalamud：`MockBuddyList`, `MockChatGui`, `MockClientState`, `MockCommandManager`, `MockCondition`, `MockDataManager`, `MockDebouncer`, `MockDtrBar`, `MockDutyState`, `MockExposedPlugin`, `MockFramework`, `MockGameConfig`, `MockGameInteropProvider`, `MockJobGauges`, `MockKeyState`, `MockManifest`, `MockObjectTable`, `MockPartyList`, `MockPlayerState`, `MockPluginInterface` (`MockSanitizer`), `MockPluginLog`, `MockSigScanner`, `MockTargetManager`, `MockTextureProvider`, `MockToastGui`, `MockUiBuilder`, `MockWindowHost`
- MemApi：`MockMemApiAction`, `MockMemApiCollision`, `MockMemApiCombat`, `MockMemApiCombatEventCapture`, `MockMemApiData`, `MockMemApiDuty`, `MockMemApiDutyControl`, `MockMemApiEventDialog`, `MockMemApiFieldMarkers`, `MockMemApiIcon`, `MockMemApiJobGauge`, `MockMemApiManualActions`, `MockMemApiMovement`, `MockMemApiNavigation`, `MockMemApiNpcRepair`, `MockMemApiReturn`, `MockMemApiWorldInteraction`, `MockTargetFacts`

## 环境面与替换边界

`SimulatorEnvironment.Apply(services, world)` 为唯一替换入口，按 `Face` → `Ledger` → `Ports` → `ApplySuppressions` 注册：

- `SimulatorEnvironment.Face`：`ICombatFrameSnapshotSource`/`IMemApiAction`/`IClock` 由世界供给；`IMemApiAura`/`IMemApiClient` 跑生产实现。
- `SimulatorEnvironment.Ledger` + `SimulatorEnvironment.Ports`：
  - 生产：`IMemApiAura`/`IMemApiClient`/`IMemApiTextures`/`IMemApiTexture`。
  - 窄口子：`IMemApiTarget` 跑生产实现，3 处内存/表读由 `ITargetFacts` (`MockTargetFacts`) 回答。
  - 整体替身：`IMemApiAction`（`MockMemApiAction` 透传世界并抑制真 `MemApiAction` 每帧槽）, `IMemApiCollision`（默认 `IsAvailable=false`，支持可编程地面/挖洞/空气墙）/`IMemApiCombat`/`IMemApiCombatEventCapture`/`IMemApiData`/`IMemApiDuty`/`IMemApiDutyControl`/`IMemApiEventDialog`/`IMemApiFieldMarkers`（默认全未激活）/`IMemApiIcon`/`IMemApiJobGauge`/`IMemApiManualActions`/`IMemApiMovement`/`IMemApiNavigation`/`IMemApiNpcRepair`/`IMemApiReturn`/`IMemApiWorldInteraction`。
  - 无替身：`IMemApiTargetOutline` (`Address==0` 跳过), `IMemApiEnemyActionEffects`/`IMemApiDamageVfx`/`IMemApiCountdown`/`IMemApiStatus`（`Address==0` 返回 false）。
  - `IMemApiWorldProjection` 使用生产实现，模拟角色的 `Address == 0`，因此返回 false 并跳过原生相机读取。
- `IKeyState` 由 `MockDalamudHost.MockKeyState` 单例替换。
- `IGameConfig` 由 `MockDalamudHost.MockGameConfig` 提供；`MoveMode` 可设为 0、1 或 null（读取失败）。

## 约定与失败模式

1. 可变战斗态仅归 `SimulatedCombatWorld`，替身与对象视图实时转发（`WorldGameObject` 与 `WorldObjectReader`）。
2. `Address` 恒 0，缺失报默认；`StatusList`/`Statuses`、`MockTargetFacts`（`CanUseActionOn`/`TryCanUseActionOn`/`ShieldPercent` 等）未声明项与 `MockDataManager`/`MockJobGauges`/`MockGameInteropProvider`/`MockTextureProvider` 创建成员抛 `NotSupportedException`/`NotImplementedException`。
3. `MockFramework.RunOnFrameworkThread` 仅框架线程内联，否则入队至 `TriggerFrame`；`MockWindowHost.Draw` 替代 Dalamud `WindowSystem` 防进程外阻塞。

## 验证

```powershell
dotnet build test/AEAssist4.Simulator.Mocks -c Release -p:Platform=x64
```
