# Contracts 公开表面基线（B04）

本目录保存 `AEAssist4.CombatRoutine.Contracts` 的反射公开表面快照，供 `ContractsPublicSurfaceTests` 执行“只做加法”的可执行门禁。

## 文件

| 文件 | 用途 |
|---|---|
| `LegacyContractsV2Surface.txt` | 从 B01 冻结的旧 v2 Contracts DLL 反射提取的旧公开表面（基线来源，**只读参考**）。 |
| `CurrentContractsSurface.txt` | 当前 Contracts 公开表面基线；任何公开面变化都必须显式刷新并在 review 中逐行核对。 |
| `generate-surface.ps1` | 生成工具：直接编译 `../../Contracts/ContractsPublicSurface.cs`（测试与工具共用同一份格式化实现），以临时 `dotnet run` 反射任意 Contracts DLL。 |

## 旧 v2 表面来源

- 源文件：`artifacts/collaboration/packages/v2-release/host/AEAssist4.CombatRoutine.Contracts.dll`
  （B01 构建前快照，未重编；同文件已复制为 `../legacy-contracts-v2/AEAssist4.CombatRoutine.Contracts.dll` 供测试运行时复核）。
- SHA256：`10b9f66b6aae231fe547c9e3f018d0bea0225bcda70251c17c8c00ae4ca7b341`（699392 B）。
- `LegacyContractsV2Surface.txt` 由下面命令生成（4824 行）：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File test/AEAssist4.CombatRoutine.Tests/Assets/contracts-surface/generate-surface.ps1 `
  -AssemblyPath artifacts/collaboration/packages/v2-release/host/AEAssist4.CombatRoutine.Contracts.dll `
  -OutputPath test/AEAssist4.CombatRoutine.Tests/Assets/contracts-surface/LegacyContractsV2Surface.txt
```

测试 `ContractsPublicSurfaceTests.OldV2PublicSurfaceIsSubsetOfCurrentSurface` 会在运行时把嵌入的旧 v2 DLL 载入独立可回收 ALC，用同一格式化器重新提取并与本基线逐行核对，再断言旧表面是当前表面（去掉允许的版本常量值后）的子集。

## 表面口径

- 枚举程序集内全部 public 类型（含嵌套 public 类型；跳过编译器生成类型）。
- 记录类型声明（`type|kind|name`）、基类、直接实现的接口、公开/受保护构造器、方法（含运算符 `op_*`、record 生成的 `<Clone>$`/`Equals`/`Deconstruct`/`GetHashCode`/`ToString`）、属性（含 `get`/`set`/`init` 与访问器可见性/抽象/虚）、字段（含 const/static/readonly 与常量字面量）、事件。
- 额外纳入 record 合成的 `PrintMembers`（在 sealed record / record struct 上是 private；仍纳入以便发现 record 合成成员变化）。
- 行内类型名使用 C# 别名（`int`/`string`/`void` 等）与完整泛型实参；行排序使用 `StringComparer.Ordinal`，文件为 LF 行尾。
- **允许的版本常量变化**：子集比较时把以下两处字面量归一化为 `*`，签名仍必须存在，其余行严格比较：
  1. `CombatRoutineContractVersion` 的 `const` 字段值（`Current` 2 → 3 不算破坏；`MinSupported` 仍为 1）；
  2. `AcrTimelineApiDocument.FromRotation/FromFrozenRotation` 末参 `contractVersion = CombatRoutineContractVersion.Current` 的默认值（旧 v2 编译为 `2`，当前为 `3`；旧二进制调用点已固化旧值，源码新调用取当前版本）。
  当前表面基线仍记录真实值（`Current = 3`、默认 `contractVersion = 3`）；其他类型/成员的常量值变化不在允许范围内。

## 刷新当前表面基线（API 变更后显式执行）

1. 构建当前 Contracts 到 Release：`dotnet build src/AEAssist4.CombatRoutine.Contracts -c Release -p:Platform=x64`
   （或直接使用宿主构建输出的 `Output/Release/AEAssist4/AEAssist4.CombatRoutine.Contracts.dll`）。
2. 生成候选基线：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File test/AEAssist4.CombatRoutine.Tests/Assets/contracts-surface/generate-surface.ps1 `
  -AssemblyPath Output/Release/AEAssist4/AEAssist4.CombatRoutine.Contracts.dll `
  -OutputPath test/AEAssist4.CombatRoutine.Tests/Assets/contracts-surface/CurrentContractsSurface.txt
```

3. `git diff -- test/AEAssist4.CombatRoutine.Tests/Assets/contracts-surface/CurrentContractsSurface.txt` 逐行审阅：只应出现新增类型/成员、`CombatRoutineContractVersion.Current` 的允许变化，以及变更说明登记的破坏性演化；删除或改签名必须拒绝。
4. 重新运行 `verify.ps1 -Configuration Release -Scope host -Class '*ContractsPublicSurfaceTests'`。

> 测试**不会**自动改写基线；`CurrentContractsSurfaceMatchesBaseline` 失败时报告缺失/新增行与刷新命令。
