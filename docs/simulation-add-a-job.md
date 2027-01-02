# 内置职业引用与扩展

## 已有职业：引用内置定义

1. 在策略项目中通过 `ProjectReference` 引用宿主纯库（`Private="false"`，不向包目录复制宿主 DLL）。以下相对路径适用于 `acr/src/AEAssist.ACR.<Job>AI/`，外部仓库按宿主源码位置调整：

   ```xml
   <ProjectReference Include="../../../src/AEAssist4.Jobs/AEAssist4.Jobs.csproj" Private="false" />
   ```

2. 在策略代码中使用 `AEAssist4.Jobs` 及对应职业命名空间，经 `JobCatalog.For(job)` 或 `ForGauge(kind)` 查询定义；判断支持情况用 `Has(job)`，枚举用 `All`。
3. 构建并部署到 `ACR/<Name>/` 目录，仅分发入口 DLL 与私有依赖，不包含 `AEAssist4.Jobs.dll`（详见 [combat-routine-package-authoring.md](combat-routine-package-authoring.md) 与 [templates/ExternalAcr/README.md](../templates/ExternalAcr/README.md)）。

## 新职业：扩展宿主

参见[内置职业契约](contracts/jobs.md)。游戏新增职业时，先检查 `JobId`、`JobGaugeKind`、`JobGaugePayload` 和 `IJobGaugeSource` 是否覆盖所需读数，按需扩展契约与 `MemApiJobGauge`。游戏内存访问只留在 MemApi。

### 1. 在现有纯库中增加职业目录

```text
src/AEAssist4.Jobs/<Job>/
    <Job>JobDefinition.cs      IJobDefinition 实现
    <Job>JobWorld.cs           IJobWorld 实现
    <Job>JobClient.cs          IJobClient 实现
    <Job>ActionTable.cs        动作表
    <Job>GaugeModel.cs         JobGaugeModel 实现
    <Job>ProbeTracker.cs       IJobProbeTracker 实现
```

不新建职业工程，不引用 Core、Simulation 或 Dalamud。可参考 `src/AEAssist4.Jobs/Bard/`。

### 2. 实现 `IJobWorld`

实现 `src/AEAssist4.Jobs/Simulation/IJobWorld.cs`：
- 提供 `Actions`、`ActionsForLevel`、`Potion`、`Timing`（`JobWorldTiming` 含 `GcdRecastMs`、`GcdRecastGroup`、`DotTickMs`、`DefaultAnimationLockMs`、`HasteStatusId`、`HasteMultiplier`）、`GaugeRules`、`DamageModifiers`、`RateModifiers`、`PotencyScalings`、`LinearPotencyScalings`、`HitScalings`、`TryReadGaugeField`、`TryGetActionId`。
- 若通用动作表无法表达特殊职业机制，覆写 `SimulationHooks`（`IJobSimulationHooks`）；若需自定义量谱槽位，声明 `CustomGaugeFields`（`CustomGaugeFieldMetadata`）并在 `JobGaugeModel` 中实现 `TryReadCustomField` / `TryWriteCustomField`。
- `CreateGaugeModel()` 每次调用必须返回独立新实例，禁止返回共享实例。

### 3. 实现 `IJobClient`

实现 `src/AEAssist4.Jobs/Client/IJobClient.cs`：
- `TryReadGauge(IJobGaugeSource, out JobGaugePayload)`：从宿主原始量谱构造本职业 `JobGaugePayload`。
- `GaugeBounds`：按官方技能表声明 `JobGaugeBound(FieldId, Field, Max)` 供钳位诊断使用。
- `CreateProbeTracker()`：返回本职业 `IJobProbeTracker`（每个探针独立实例）；使用 `JobProbeLines` 拼装行首与通用字段，不自造分隔符；`gauge` 行若已由 tracker 输出则宿主不重复补打。
- `TryReadTimelineField`：按字段名从量谱载荷读取整数值（供钳位诊断回退与职业契约测试使用）。
- `StatsDebugFields`：暴露调试面板 `stats` section 附加字段。
- `TankStance`：坦克职业返回 `(ActionId, StatusId)` 供框架统一自动盾姿使用，非坦克保持默认 `null`。

### 4. 实现 `IJobDefinition`

实现 `Id`、`Job`、`GaugeKind`、`FactsHash`、`World`、`Client`。定义、世界接口与客户端接口实例不持有可变状态；确认 `GaugeKind` 与 `World.CreateGaugeModel().Kind` 一致。

### 5. 职业事实与 `FactsHash`

各职业定义在 `<Job>JobFacts.cs` 中直接定义事实常量并计算 SHA-256 `FactsHash`（参考诗人/机工/白魔/战士/绘灵），由 `AcrTests` 的哈希一致性测试核对。

### 6. 加入只读目录

将 `<Job>JobDefinition` 纳入 `JobCatalog` 的内置定义集合。检查职业键及可查询的量谱键不冲突，按两种键可取到同一份定义。即使没有策略目录，宿主与模拟器也应能使用这份定义。职业变更随宿主发布，不能靠重载策略生效。

### 7. 补齐测试

| 覆盖面 | 建议位置 |
|---|---|
| 世界动作/威力/量谱结算与多世界隔离 | `acr/test/AEAssist4.CombatRoutine.AcrTests/World/` |
| 探针行与 `TryReadTimelineField` 字段读取 | `acr/test/AEAssist4.CombatRoutine.AcrTests/` |
| 真机量谱映射 | `test/AEAssist4.CombatRoutine.Tests/Contracts/JobGaugeMappingTests.cs` |
| 事实哈希一致性 | `acr/test/AEAssist4.CombatRoutine.AcrTests/` |

### 8. 验证命令

```powershell
dotnet build AEAssist4.sln -c Release -p:Platform=x64
dotnet build acr/AEAssist.ACR.sln -c Release -p:Platform=x64
dotnet build test/AEAssist4.CombatRoutine.Tests -c Release -p:Platform=x64
dotnet test/AEAssist4.CombatRoutine.Tests/bin/x64/Release/AEAssist4.CombatRoutine.Tests.dll -automated -noColor
dotnet acr/test/AEAssist4.CombatRoutine.AcrTests/bin/x64/Release/AEAssist4.CombatRoutine.AcrTests.dll -automated -noColor
dotnet Output/Release/Simulator/AEAssist4.Simulator.dll --headless-smoke
dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll verify-acr --acr=BardAI --duration-sec=10
```
