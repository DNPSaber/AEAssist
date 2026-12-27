# 旧 v1 / v2 二进制包夹具（B04）

`LegacyBinaryCollaborationTests` 使用**未重编**的旧包验证新宿主仍能装载、选择、调用、热重载、卸载并回收旧 ALC。

## 为什么用预编译最小旧包

B01 留存的真实 v1 `BardAI.dll` 缺 `BardAI.jobpack.dll`（闭包中不存在），无法在宿主内完整加载；真实 v2 包依赖大量旧 ACR 运行库且行为面过宽。B04 只需证明旧 ABI 的装载/回调/生命周期，因此用 B01 冻结的旧 Contracts DLL 预编译两个最小旧包：

| 夹具 | 旧 Contracts 来源（B01 冻结，未重编） | Contracts SHA256 | 程序集声明 | 产物 SHA256 |
|---|---|---|---|---|
| `LegacyV1Package/LegacyV1Package.dll` | `artifacts/collaboration/packages/v1-bard-20251120/AEAssist4.CombatRoutine.Contracts.dll` | `4246e4872a6eb5ea13e874eec77d184de7d86be99549abdcd178a30168a9f4a1` | `[assembly: CombatRoutinePackage("test.legacy.v1")]`（无 `ContractVersion` 命名参数 → 按 v1） | `52129b2101a9cc9d1148423ada21f9b1923987a825872dfd32931111f56fdb16` |
| `LegacyV2Package/LegacyV2Package.dll` | `artifacts/collaboration/packages/v2-release/host/AEAssist4.CombatRoutine.Contracts.dll` | `10b9f66b6aae231fe547c9e3f018d0bea0225bcda70251c17c8c00ae4ca7b341` | `[assembly: CombatRoutinePackage("test.legacy.v2", ContractVersion = 2)]` | `487970ce05a2d541516fd506079c60f6f34b7d7722983a07b3211c187c79915c` |

两个夹具只引用旧 Contracts 的公开面（`IRoutinePackage`/`Rotation`/`Resolver`/`Command`/生命周期回调；v2 另读旧 `WorldHints` 字段），`Probe.cs` 只用 BCL 的 `AppDomain` 数据向测试回传回调轨迹与程序集弱引用。真实值见 `fixture-manifest.json`（构建脚本自动写出）。

## 重建（仅当夹具源码或旧 Contracts 来源明确变更时手动执行）

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File test/AEAssist4.CombatRoutine.Tests/Assets/legacy-packages/build-legacy-fixtures.ps1
```

- 脚本定位 SDK 自带 Roslyn `csc.dll` 与 `Microsoft.NETCore.App.Ref` 的 `net10.0` 引用包，直接以旧 Contracts DLL 为 `-r:` 引用编译；**不得**改成引用当前仓库 Contracts 或测试工程输出。
- 源码位于 `src/*.cs.txt`（扩展名 `.txt` 防止被测试工程默认 `Compile` glob 收走）；脚本复制到临时目录编译后删除临时目录。
- 产物以 EmbeddedResource 嵌入测试程序集（LogicalName 见测试 csproj）：

| EmbeddedResource LogicalName | 对应文件 |
|---|---|
| `AEAssist4.CombatRoutine.Tests.Assets.legacy-packages.LegacyV1Package.dll` | `LegacyV1Package/LegacyV1Package.dll` |
| `AEAssist4.CombatRoutine.Tests.Assets.legacy-packages.LegacyV2Package.dll` | `LegacyV2Package/LegacyV2Package.dll` |

测试只把嵌入字节写到临时 ACR 目录 `<root>/<Folder>/<Folder>.dll` 后交给 `RotationManager` 装载；运行期不重新编译夹具。

## 夹具行为（供测试断言）

- 入口：`LegacyV1Package.Entry` / `LegacyV2Package.Entry`，单一 rotation `main`（Bard），version 2 显式声明。
- 旧 resolver 键 `Gcd:legacy-gcd` 返回 `Execute`，`ActionIntent.Source` 分别为 `legacy-v1` / `legacy-v2`，并写轨迹 `v1.gcd` / `v2.gcd`（含 `Player.JobId`）。
- v2 旧 resolver 额外读取旧 `WorldHints` 字段（`IsAvailable`/`MaxCastTimeMs`/`NextDowntimeInMs`/`ImminentSpecialMode`/`IsPositionSafe`/`IsDashSafe`）与 `ICombatFrame.HoldCasts`，轨迹 `v2.gcd.hints=...` / `v2.gcd.hold=...`，证明旧字段语义未被新视图影响。
- v1 旧 command 由 `Command(handler)` 派生名 `LegacyCommand`；v2 为显式名 `legacy.cmd`；均返回 `Completed`。
- 生命周期 / 更新回调写轨迹 `v1.enter|exit|update` / `v2.enter|exit|update`；`OnEnter` 还向 `AEASSIST.B04.WEAK` 列表登记当前包程序集弱引用，供测试验证卸载/重载后旧 ALC 可被 GC 回收。
