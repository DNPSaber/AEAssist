# data/duties — 非编译副本机制、攻略、标点与流程纯数据

仓库内非编译纯数据真源目录（不纳入任何 `.csproj` 编译）。发布构建（`build-release.bat`）会将其拷贝至 `Output/<Config>/Duties/`，运行时由 `RuntimePathLayout.ResolveDutiesDirectory` 解析，并支持通过可选热更新模块 `duties`（`Duties/`，仅允许 `.json` 与 `.cs`）独立分发。

## 目录布局与当前规模

- `manifest.json` — 单一真源索引（**422** 条 `entries`：**420** 条 `hasCustomScript: true` + 2 条高难深宫末层无专属脚本条目 PotD F191–200 `T607/C218` 与 HoH F91–100 `T785/C549`；禁止 `facts/` 目录与 `*.facts.json`）。
- `metadata/duties.json` — **422** 个经核实副本元数据（原 420 条脚本副本 + `T607/C218` 与 `T785/C549`；全部含 `zh/en/ja/de/fr` 五语官方名；零 `TerritoryId` 碰撞、零死引用；纯 ASCII / 0 `TODO` / 0 BOM / 0 `.bmp` / 0 >1 MB 文件）。
- `overworld/overworld.json` — **194** 条野外/任务/移除幻巧条目（66 恶名精英 + 9 世界 Boss FATE + 1 金碟 + 111 任务战 + 7 `RemovedUnreal`；`Un1Ultima` CFC `825` 由 `d05origenics` 复用，其余 6 个国服 Lumina `Terr=0`）。
- `deepdungeon/*.json` — 深层迷宫静态数据：`trash-casts.json`（**90** 条小怪读条）、`traps.json`（**14,176** 条 PalacePal 陷阱 + **8** 个显形陷阱 OID、`bronzeChestOids: []`）、`floors.json`（**40** floorsets / **3,920** 陷阱圈条目）。
- `quest-battles/*.json` — 任务战静态数据：`quest-flows.json`（**119** 流程 / **137** `interactableIds`）、`roleplay-ids.json`（**187** Roleplay `actionIds` / **20** `statusIds`）。
- `mechanics/` — **已移除**（旧版 131 份声明式 `*.mechanics.json` 已全部由 C# `IEncounterScript` 取代）。
- `strategies/*.strategies.json` — **37** 份多攻略预设（**13** 份在 `manifest.json` 启用：7 绝本 + `m9s`–`m12s` + `ex74`–`ex75`；**24** 份 BMR 配置参考脚手架）。
- `waymarks/*.waymarks.json` — **37** 份标点预设（**13** 份活跃真实 CFC `mapId` + **24** 份 BMR 配置参考脚手架）。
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
