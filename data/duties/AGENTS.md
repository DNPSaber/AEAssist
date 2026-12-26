# data/duties — 非编译副本机制、攻略、标点与流程纯数据

仓库内非编译纯数据真源目录（不纳入任何 `.csproj` 编译）。发布构建（`build-release.bat`）会将其拷贝至 `Output/<Config>/Duties/`，运行时由 `RuntimePathLayout.ResolveDutiesDirectory` 解析，并支持通过可选热更新模块 `duties`（`Duties/`，仅允许 `.json` 与 `.cs`）独立分发。

## 目录布局与当前规模

- `manifest.json` — 单一真源索引（420 条 `entries`；全部 **420/420** 条标注 `hasCustomScript: true`，禁止 `facts/` 目录与 `*.facts.json`）。
- `metadata/duties.json` — 420 个经核实副本元数据（原 336 条含国服 `DawnContent` 全量 76 条、重量级普通 3 `m11n`、恩欧歼灭战 `t_enuo_1361` 与 154 个普通 PVE 副本，另经 `DutyDataGen.Lumina sync-cfc` 补齐 84 个副本：55 个高难 CFC [36 极神 + 15 零式 + 2 异闻零式 + 1 异闻进阶 `1084` + 1 零式女王古殿 `761`] + 22 个其他 CFC [7 任务战 + 8 宝物库 + 1 普通女王古殿 `760` + 5 新手学堂 + 1 PVP `599`] + 7 个 Special 探索/棋盘/假面狂欢区域 [优雷卡常风 `283` + 5 个 `CrucibleOfTheUnbroken` 棋盘 `1088..1092` + 青魔法师假面狂欢 `610`（合并 32 CFC / 60 模块）]；`criticalengagement_1346` 合并了新月岛零式魔力塔 `FTME1..4`；全部 **420/420** 条含 `zh/en/ja/de/fr` 五语官方名；零 `TerritoryId` 碰撞、零死引用）。
- `mechanics/` — **已移除**（旧版 131 份声明式 `*.mechanics.json` 已全部由 C# `IEncounterScript` 取代）。
- `strategies/*.strategies.json` — 13 份高难多攻略预设（7 绝本：`ucob`/`uwu`/`tea`/`dsw2`/`top`/`fru`/`dmad`；现行 7.x 零式/极神：`m9s`–`m12s`、`ex74`–`ex75`）。
- `waymarks/*.waymarks.json` — 13 份标点预设，`mapId` 对齐真实 CFC ID（`ucob=280`、`uwu=539`、`tea=694`、`dsw2=788`、`top=908`、`fru=1006`、`dmad=1094`、`m9s=1069`、`m10s=1071`、`m11s=1073`、`m12s=1075`、`ex74=1077`、`ex75=1116`）。
- `flows/*.flow.json` — **76** 份经校验 3D 流程（**`DawnContent` 76/76 100% 覆盖**；共 1,461 节点、214 个 `BossArena` [211 个具真实 `primaryBossDataId`]、188 处 warp/转场、0 `Unbounded`），均为 0 Error、0 Warning、0 图连通问题：
  - **37** 份来自 TrustConfig 审计与精校（937 节点、111 场首领、54 处 warp；含 15 条仅剧情辅助器 Lv.15–69 + 22 条亲信战友 Lv.71–100）：保留人工精校实测 `1040.flow.json`（27 节点，零回归），其余 36 份经 `tools/AEAssist4.DutyDataGen.Lumina` 的 `import-trust` 导入并分片精校。
  - **12** 份既有非 TrustConfig `DawnContent` 流程（66 节点：7 份单场地主线讨伐战 `995`/`1045`/`1046`/`1047`/`1195`/`1200`/`1295` + 5 份迷宫草稿 `884`/`1037`/`1062`/`1267`/`1367`）。
  - **27** 份经 `tools/AEAssist4.DutyDataGen.Lumina import-autoduty` 基于 `erdelf/AutoDuty/Paths` 导入并分 3 批精校的新增流程（`838`/`898`/`916`/`938`/`970`/`1043`/`1044`/`1050`/`1070`/`1097`/`1110`/`1111`/`1112`/`1113`/`1114`/`1126`/`1143`/`1146`/`1172`/`1173`/`1174`/`1245`/`1303`/`1330`/`1331`/`1345`/`1366`，83/83 `BossArena` 均具真实 `primaryBossDataId` 与具体 `arenaBounds`）。
- `scripts/<key>/*EncounterScript.cs` — **420** 组非编译副本机制脚本（441 个 `.cs` 文件，另加 2 份 `flow-scripts/*.cs`，共 **443** 个脚本文件；含 **7** 份绝本、**24** 份 7.x 高难、**`m11n`**、**84** 个 BMR 高难/其他/探索/棋盘/假面狂欢补齐副本与 `FTME1..4` 合并脚本）。全量非绝本 BMR Layer-1 事实审计（`412` 副本 + `7` 保留绝本）：**`matched=1163/1163, unmatched=0, P0=0, P1=2301, P2=378`**（经 4 批子 Agent 精修，`EW Savage` `505->0`、`EX+DRS` `486->0`、`DT/Criterion` `269->8`、`Alliance/Crucible` `591->152`，累计清理 `P1` **1,691** 项，保留 2 处同本阶段冲突副 OID `a8nbrutejustice/A8NOnslaughter` `0x15DD` 与 `a8sburdenoftheson/A8SOnslaughter` `0x1531`）；全部 **443/443** 个 `.cs` 脚本经 `AEAssist4.DutyDataGen validate --no-script-cache --strict-warnings` 并行 Roslyn 编译、`ScriptSafetyPolicy.CreateTrustEcsPolicy()`（含 `SSEC006`）语义扫描与实例化校验（0 Error / 0 Warning / 0 SafetyFail）。
- `flow-scripts/<scriptKey>.cs` — 非编译 DutyFlow 隔离流程脚本（基于 `AEAssist4.DutyFlow.IDutyFlowScript`，经 `DutyFlowScriptHost` + `ScriptSafetyPolicy.CreateDutyFlowPolicy()` 隔离编译；现含 `1036_sastasha.cs` 读便笺选珊瑚脚本与 `1062_snowcloak.cs` 钥匙/门与多波次大厅脚本，纳入 `AEAssist4.DutyDataGen validate` 引用与安全词扫描）。

## 脚本编写关键不变量

- **三桶归属与诊断 ID**：组件在 `RegisterOwnedIds` 中完整注册关联 `ActionId`（含预告/视觉读条 ID）、`HeadmarkerId` 与 `TetherId`，防止 `AutoHazardSensor` 漏出重复泛化原语；全部 `HazardSpec` 显式传入 `actionId:` 以保留复盘归因。
- **延迟快照与读条重同步**：瞬时判定 AoE 统一 `StartSec = Max(nowSec, endSec - 0.35f)`（仅持续地面/不可穿行区用 `nowSec`）；预测型定时波次须在真实 `OnCastStarted` 重同步 `EndSec` 并在等待 `OnCastFinished` 期间下限保活（配合超时清理），多波序列用 `IMechanicSink.SubmitFutureHazard` 发射第 `+1/+2` 波前瞻供读条时长约束。
- **坦克定向死刑与多目标提交**：Boss 发射的定向坦克扇形/直线死刑（`Cone`/`Rect`）须以 `HazardCertainty.AllyOwnedDynamic` + `ownerEntityId` 提交交由 SRD 处理（避免坦克拉向期间提前抢跑再折返）；多塔/多分摊统一调用零分配 `IMechanicSink.SubmitSlotAssignment`，禁止在循环内多次调用覆盖式 `SubmitGoal`。
- **场地边界与连线不变量**：`BmrEcsScriptEmitter` 对未解析场地统一回退为 `ArenaBoundsSpec.Unbounded()`（禁止占位 `Circle(0,0,20f)`）；多孤岛/多隔间阶段（如监狱）按玩家所在房间提交精确边界并附 `PlatformIslandSpec` / `AffordanceSpec`，禁止用跨虚空单一外接矩形触发 `trust.arena_mismatch`。`Chains` / `TetherComponent` 默认 `relativeBreakDeltaYalms = 0f`（按需开启），自定义 `OnUntethered` 回调按需兼容 `tether.TetherId == 0u` 并避免误清仍活跃追踪状态。
- **跨本泛化**：共性机制修复后须全仓检索 `data/duties/scripts/` 统一泛化。

## 修改与校验

- 严禁写入 `return cfcGroupId` 假回退 `TerritoryId`、`Y=0` 塌缩或盲 `+26z` 假流程节点、以及违反 `ScriptSafetyPolicy` 的禁用命名空间/成员（如 `SetPos`/`System.IO`）。
- 流程文件可通过游戏内 `DutyFlowRecorder` 实采导出或 `tools/AEAssist4.Studio/`（`POST /api/flow/validate`、`POST /api/flow/save`）可视化编辑保存；两处均强制经 `DutyFlowValidator.Validate` 0 Error 才原子落盘。`DutyFlowValidator` 豁免 `Interactable(Portal|Lift)`、校验传送落点到下一非传送节点水平跳距 `<= 120y`，并对缺 `ExpectedDestination`（`DF_TRANSITION_MISSING_DEST`）与陡峭竖直落差 `|ΔY| > 15f && |ΔY| > horizontalDist`（`DF_LARGE_ELEVATION_STEP`）发出告警。
- `strategies` 与 `waymarks` 的 `dutyKey` / `strategyId` 必须严格一致；`ArenaShape` / `PartyPosition` 枚举序列化格式须与 `MechanicsJsonContext` 对齐。
- BMR AST 解析位于 `tools/AEAssist4.DutyDataGen/Bmr/BmrAstParser`（+ `.Components` / `.Handlers`）；元数据、LGB 提取与 TrustConfig 批量导入使用独立工具 `tools/AEAssist4.DutyDataGen.Lumina`（含 `sync-cfc` 任意 CFC 元数据同步，输出隔离至 `artifacts/{obj,bin}/DutyDataGen.Lumina/`）；改动后必须跑通离线严格校验：

```powershell
dotnet Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll import-bmr --bmr-dir "<BossmodReborn目录>" --data data/duties --format ecs-cs --preserve d12mistwake,d05origenics --update-manifest --report artifacts/handoff/bmr-transpile-report.md
dotnet Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll validate --data data/duties
```
