# data/duties — 非编译副本机制、攻略、标点与流程纯数据

仓库内非编译纯数据真源目录（不纳入任何 `.csproj` 编译）。发布构建（`build-release.bat`）会将其拷贝至 `Output/<Config>/Duties/`，运行时由 `RuntimePathLayout.ResolveDutiesDirectory` 解析，并支持通过可选热更新模块 `duties`（`Duties/`，仅允许 `.json` 与 `.cs`）独立分发。

## 目录布局与当前规模

- `manifest.json` — 单一真源索引（180 条 `entries`；全部 **180/180** 条标注 `hasCustomScript: true`，禁止 `facts/` 目录与 `*.facts.json`）。
- `metadata/duties.json` — 180 个经核实副本元数据（含国服 `DawnContent` 全量 76 条有效条目：68 四人迷宫 + 8 讨伐战；已修正 `d12aurum_vale` `172 -> 1331`、`d02shisui_of_the_violet_tides` `616 -> 1367`；零 `TerritoryId` 碰撞、零死引用）。
- `mechanics/` — **已移除**（旧版 131 份声明式 `*.mechanics.json` 已全部由 C# `IEncounterScript` 取代）。
- `strategies/*.strategies.json` — 13 份高难多攻略预设（7 绝本：`ucob`/`uwu`/`tea`/`dsw2`/`top`/`fru`/`dmad`；现行 7.x 零式/极神：`m9s`–`m12s`、`ex74`–`ex75`）。
- `waymarks/*.waymarks.json` — 13 份标点预设，`mapId` 对齐真实 CFC ID（`ucob=280`、`uwu=539`、`tea=694`、`dsw2=788`、`top=908`、`fru=1006`、`dmad=1094`、`m9s=1069`、`m10s=1071`、`m11s=1073`、`m12s=1075`、`ex74=1077`、`ex75=1116`）。
- `flows/*.flow.json` — 49 份经校验 3D 流程（共 1,003 节点、132 个 `BossArena`、54 处 warp/转场），均为 0 Error、0 Warning、0 图连通问题：
  - **37** 份来自 TrustConfig 审计与精校（937 节点、111 场首领、54 处 warp；含 15 条仅剧情辅助器 Lv.15–69 + 22 条亲信战友 Lv.71–100）：保留人工精校实测 `1040.flow.json`（27 节点，零回归），其余 36 份经 `tools/AEAssist4.DutyDataGen.Lumina` 的 `import-trust` 导入并分片精校（`1036`/`1065`/`836` 均已补齐为 3/3 首领；`1063` 保留 2 处运行时掉落密钥 `DataId=0` 并收紧 `searchRadiusYalms=12`）。
  - **12** 份既有非 TrustConfig `DawnContent` 流程（66 节点：7 份单场地主线讨伐战 `995`/`1045`/`1046`/`1047`/`1195`/`1200`/`1295` + 5 份迷宫草稿 `884`/`1037`/`1062`/`1267`/`1367`）。
  - 其余 **27** 条 `DawnContent` 副本（`76 - 49`）留待游戏内 `DutyFlowRecorder` 实采 + Studio 可视化编辑器补齐。
- `scripts/<key>/*EncounterScript.cs` — **180** 组非编译副本机制脚本（200 个 `.cs` 文件，另加 2 份 `flow-scripts/*.cs`，共 **202** 个脚本文件；含 **7** 份绝本与 **24** 份 7.x 零式/极神/灭暗云/量子/异闻/幻巧脚本，共 **31** 份高难副本机制脚本；`ex73`/`ex75` 等采用纯 C# `EcsEncounterModule` + `DutyEcsBuilder` + 声明式 `SetArenaModifier`/`ClearArenaModifier` + 无状态 `IDutyRuleTransformer`）。全库 **179** 个被审计副本经 BMR Layer-1 事实审计 `matched=560/560, unmatched=0, P0=0, P1=0, P2=149`；全部 **202/202** 个 `.cs` 脚本均为 **100% 纯 ASCII** 且 **0 `TODO`**，经 `AEAssist4.DutyDataGen validate --no-script-cache --strict-warnings` 并行 Roslyn 编译、`ScriptSafetyPolicy.CreateTrustEcsPolicy()`（含 `SSEC006`）语义扫描与实例化校验（0 Error / 0 Warning / 0 SafetyFail）。
- `flow-scripts/<scriptKey>.cs` — 非编译 DutyFlow 隔离流程脚本（基于 `AEAssist4.DutyFlow.IDutyFlowScript`，经 `DutyFlowScriptHost` + `ScriptSafetyPolicy.CreateDutyFlowPolicy()` 隔离编译；现含 `1036_sastasha.cs` 读便笺选珊瑚脚本与 `1062_snowcloak.cs` 钥匙/门与多波次大厅脚本，纳入 `AEAssist4.DutyDataGen validate` 引用与安全词扫描）。

## 脚本编写关键不变量

- **三桶归属与诊断 ID**：组件在 `RegisterOwnedIds` 中完整注册关联 `ActionId`（含预告/视觉读条 ID）、`HeadmarkerId` 与 `TetherId`，防止 `AutoHazardSensor` 漏出重复泛化原语；全部 `HazardSpec` 显式传入 `actionId:` 以保留复盘归因。
- **延迟快照与读条重同步**：瞬时判定 AoE 统一 `StartSec = Max(nowSec, endSec - 0.35f)`（仅持续地面/不可穿行区用 `nowSec`）；预测型定时波次须在真实 `OnCastStarted` 重同步 `EndSec` 并在等待 `OnCastFinished` 期间下限保活（配合超时清理），多波序列用 `IMechanicSink.SubmitFutureHazard` 发射第 `+1/+2` 波前瞻供读条时长约束。
- **坦克定向死刑与多目标提交**：Boss 发射的定向坦克扇形/直线死刑（`Cone`/`Rect`）须以 `HazardCertainty.AllyOwnedDynamic` + `ownerEntityId` 提交交由 SRD 处理（避免坦克拉向期间提前抢跑再折返）；多塔/多分摊统一调用 `IMechanicSink.SubmitSlotAssignment`，禁止在循环内多次调用覆盖式 `SubmitGoal`。
- **多房间边界与跨本泛化**：多孤岛/多隔间阶段（如监狱）按玩家所在房间提交精确边界并附 `PlatformIslandSpec` / `AffordanceSpec`，禁止用跨虚空单一外接矩形触发 `trust.arena_mismatch`；共性机制修复后须全仓检索 `data/duties/scripts/` 统一泛化。

## 修改与校验

- 严禁写入 `return cfcGroupId` 假回退 `TerritoryId`、`Y=0` 塌缩或盲 `+26z` 假流程节点、以及违反 `ScriptSafetyPolicy` 的禁用命名空间/成员（如 `SetPos`/`System.IO`）。
- 流程文件可通过游戏内 `DutyFlowRecorder` 实采导出或 `tools/AEAssist4.Studio/`（`POST /api/flow/validate`、`POST /api/flow/save`）可视化编辑保存；两处均强制经 `DutyFlowValidator.Validate` 0 Error 才原子落盘。`DutyFlowValidator` 豁免 `Interactable(Portal|Lift)`、校验传送落点到下一非传送节点水平跳距 `<= 120y`，并对缺 `ExpectedDestination`（`DF_TRANSITION_MISSING_DEST`）与陡峭竖直落差 `|ΔY| > 15f && |ΔY| > horizontalDist`（`DF_LARGE_ELEVATION_STEP`）发出告警。
- `strategies` 与 `waymarks` 的 `dutyKey` / `strategyId` 必须严格一致；`ArenaShape` / `PartyPosition` 枚举序列化格式须与 `MechanicsJsonContext` 对齐。
- 元数据、LGB 提取与 TrustConfig 批量导入使用独立工具 `tools/AEAssist4.DutyDataGen.Lumina`（输出隔离至 `artifacts/{obj,bin}/DutyDataGen.Lumina/`）；改动后必须跑通离线严格校验：

```powershell
dotnet Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll import-bmr --bmr-dir "<BossmodReborn目录>" --data data/duties --format ecs-cs --preserve d12mistwake,d05origenics --update-manifest --report artifacts/handoff/bmr-transpile-report.md
dotnet Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll validate --data data/duties
```
