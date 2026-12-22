# data/duties — 非编译副本机制、攻略、标点与流程纯数据

仓库内非编译纯数据真源目录（不纳入任何 `.csproj` 编译）。发布构建（`build-release.bat`）会将其拷贝至 `Output/<Config>/Duties/`，运行时由 `RuntimePathLayout.ResolveDutiesDirectory` 解析，并支持通过可选热更新模块 `duties`（`Duties/`，仅允许 `.json` 与 `.cs`）独立分发。

## 目录布局与当前规模

- `manifest.json` — 单一真源索引（132 条 `entries`）。
- `metadata/duties.json` — 132 个经核实副本元数据（6 绝本 + 126 个 `BossModReborn/maplist.json` 验证副本，零 `TerritoryId` 碰撞）。
- `mechanics/*.mechanics.json` — 131 份声明式机制文件（3,544 条规则，零 `trigger.id == 0`、零 `Circle(6f)` 假兜底）。
- `strategies/*.strategies.json` — 6 份绝本多攻略预设（`ucob`/`uwu`/`tea`/`dsw2`/`top`/`fru`）。
- `waymarks/*.waymarks.json` — 6 份标点预设，`mapId` 对齐真实 CFC ID（`ucob=280`、`uwu=539`、`tea=694`、`dsw2=788`、`top=908`、`fru=1006`）。
- `flows/*.flow.json` — 1 份经校验 3D 示范流程（`1040.flow.json`，27 节点，坐标与交互物 ID 须取自客户端图层数据，最大跳距 ≤ 120y）。
- `scripts/<key>/*EncounterScript.cs` — 6 份非编译绝本扩展脚本（基于 `AEAssist4.Mechanics.IEncounterScript`，经 `AEAssist4.Scripting.RoslynScriptCompiler` + `ScriptSafetyPolicy.CreateTrustPolicy()` 隔离编译）。

## 修改与校验

- 严禁写入 `return cfcGroupId` 假回退 `TerritoryId`、`Y=0` 塌缩或盲 `+26z` 假流程节点、以及违反 `ScriptSafetyPolicy` 的禁用命名空间/成员（如 `SetPos`/`System.IO`）。
- `strategies` 与 `waymarks` 的 `dutyKey` / `strategyId` 必须严格一致；`ArenaShape` / `PartyPosition` 枚举序列化格式须与 `MechanicsJsonContext` 对齐。
- 改动后必须跑通离线严格校验：

```powershell
dotnet Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll validate --data data/duties
```
