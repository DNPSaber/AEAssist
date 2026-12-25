# data/duties — 非编译副本机制、攻略、标点与流程纯数据

仓库内非编译纯数据真源目录（不纳入任何 `.csproj` 编译）。发布构建（`build-release.bat`）会将其拷贝至 `Output/<Config>/Duties/`，运行时由 `RuntimePathLayout.ResolveDutiesDirectory` 解析，并支持通过可选热更新模块 `duties`（`Duties/`，仅允许 `.json` 与 `.cs`）独立分发。

## 目录布局与当前规模

- `manifest.json` — 单一真源索引（155 条 `entries`；已移除 `mechanicsFile`，全部 **155/155** 条标注 `hasCustomScript: true`）。
- `metadata/duties.json` — 155 个经核实副本元数据（含国服 `DawnContent` 全量 76 条有效条目：68 四人迷宫 + 8 讨伐战；已修正 `d12aurum_vale` `172 -> 1331`、`d02shisui_of_the_violet_tides` `616 -> 1367`；零 `TerritoryId` 碰撞、零死引用）。
- `mechanics/` — **已移除**（旧版 131 份声明式 `*.mechanics.json` 已全部由 C# `IEncounterScript` 取代）。
- `strategies/*.strategies.json` — 6 份绝本多攻略预设（`ucob`/`uwu`/`tea`/`dsw2`/`top`/`fru`）。
- `waymarks/*.waymarks.json` — 6 份标点预设，`mapId` 对齐真实 CFC ID（`ucob=280`、`uwu=539`、`tea=694`、`dsw2=788`、`top=908`、`fru=1006`）。
- `flows/*.flow.json` — 49 份经校验 3D 流程（共 1,003 节点、132 个 `BossArena`、54 处 warp/转场），均为 0 Error、0 Warning、0 图连通问题：
  - **37** 份来自 TrustConfig 审计与精校（937 节点、111 场首领、54 处 warp；含 15 条仅剧情辅助器 Lv.15–69 + 22 条亲信战友 Lv.71–100）：保留人工精校实测 `1040.flow.json`（27 节点，零回归），其余 36 份经 `tools/AEAssist4.DutyDataGen.Lumina` 的 `import-trust` 导入并分片精校（`1036`/`1065`/`836` 均已补齐为 3/3 首领；`1063` 保留 2 处运行时掉落密钥 `DataId=0` 并收紧 `searchRadiusYalms=12`）。
  - **12** 份既有非 TrustConfig `DawnContent` 流程（66 节点：7 份单场地主线讨伐战 `995`/`1045`/`1046`/`1047`/`1195`/`1200`/`1295` + 5 份迷宫草稿 `884`/`1037`/`1062`/`1267`/`1367`）。
  - 其余 **27** 条 `DawnContent` 副本（`76 - 49`）留待游戏内 `DutyFlowRecorder` 实采 + Studio 可视化编辑器补齐。
- `scripts/<key>/*EncounterScript.cs` — **155** 组非编译副本机制脚本（150 组 CFC 副本：6 份既有绝本 + 2 份精校基准 `d12mistwake`/`d05origenics` + 142 份经 `AEAssist4.DutyDataGen import-bmr` 从 BossModReborn `GroupType.CFC` 转换生成；另含 5 组 `Special` 探索/CE 区域脚本：`ba1art` / `cll1brionac4thlegionhelldiver` / `criticalengagement` / `criticalengagement_1252` / `criticalengagement_1346`，共 133 个活跃首领模块，4 份 Hydatos `CFC` 桩在 BMR 源中已全部注释跳过）。全部 155 组脚本均实现 **0 `TODO(BMR-CUSTOM)`**、0 非 ASCII/CJK，并经 `AEAssist4.DutyDataGen validate` 并行 Roslyn + SHA-256 缓存编译、`ScriptSafetyPolicy.CreateTrustPolicy()` 语义扫描与 `IEncounterScript` 实例化校验（0 Error / 0 Warning / 0 SafetyFail）。
- `flow-scripts/<scriptKey>.cs` — 非编译 DutyFlow 隔离流程脚本（基于 `AEAssist4.DutyFlow.IDutyFlowScript`，经 `DutyFlowScriptHost` + `ScriptSafetyPolicy.CreateDutyFlowPolicy()` 隔离编译；现含 `1036_sastasha.cs` 读便笺选珊瑚脚本与 `1062_snowcloak.cs` 钥匙/门与多波次大厅脚本，纳入 `AEAssist4.DutyDataGen validate` 引用与安全词扫描）。

## 修改与校验

- 严禁写入 `return cfcGroupId` 假回退 `TerritoryId`、`Y=0` 塌缩或盲 `+26z` 假流程节点、以及违反 `ScriptSafetyPolicy` 的禁用命名空间/成员（如 `SetPos`/`System.IO`）。
- 流程文件可通过游戏内 `DutyFlowRecorder` 实采导出或 `tools/AEAssist4.Studio/`（`POST /api/flow/validate`、`POST /api/flow/save`）可视化编辑保存；两处均强制经 `DutyFlowValidator.Validate` 0 Error 才原子落盘。`DutyFlowValidator` 豁免 `Interactable(Portal|Lift)`、校验传送落点到下一非传送节点水平跳距 `<= 120y`，并对缺 `ExpectedDestination`（`DF_TRANSITION_MISSING_DEST`）与陡峭竖直落差 `|ΔY| > 15f && |ΔY| > horizontalDist`（`DF_LARGE_ELEVATION_STEP`）发出告警。
- `strategies` 与 `waymarks` 的 `dutyKey` / `strategyId` 必须严格一致；`ArenaShape` / `PartyPosition` 枚举序列化格式须与 `MechanicsJsonContext` 对齐。
- 元数据、LGB 提取与 TrustConfig 批量导入使用独立工具 `tools/AEAssist4.DutyDataGen.Lumina`（输出隔离至 `artifacts/{obj,bin}/DutyDataGen.Lumina/`）；改动后必须跑通离线严格校验：

```powershell
dotnet Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll import-bmr --bmr-dir "<BossmodReborn目录>" --data data/duties --preserve d12mistwake,d05origenics --update-manifest --report artifacts/handoff/bmr-transpile-report.md
dotnet Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll validate --data data/duties
```
