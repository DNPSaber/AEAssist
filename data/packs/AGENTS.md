# data/packs — 官方内容包与纯数据真源（Pack v2）

仓库内非编译纯内容真源（不纳入任何 `.csproj` 编译）。直属子目录 `_official/` 为唯一运行时内容根（全局静态表、副本脚本、3D 流程、流程脚本、策略、标点、高难时间轴与野外脚本）；构建镜像至 `Output/<Config>/Packs/_official/`，发布随 `Packs/_official/` 分发。离线作者资产位于 `acr/config/timelines/`，不参与运行时读取；完整契约见 `docs/content-packs.md`。

## 布局与规模（Pack v2）

- **三层 Merkle 索引**（`_official/pack.json` + `_official/index/**` 共 **295** 份生成文件，两次 `index --pack` 字节一致）：
  - **L0 `pack.json`**（`aeassist4-content-pack-v2` v2）：`static[9]` + `dutyIndexes[13]` + `dutyBuckets[8]`。
  - **L1 `index/duties/<dutyKey>.index.json`**（**13** 份高难副本索引）：副本直属条目 + 21 个 L2 `jobShards[]`。
  - **L1 `index/duties/bucket-<exp>.index.json`**（**8** 份分桶：`arr`/`hw`/`sb`/`shb`/`ew`/`dt`/`global` + 官方专用 `overworld`）：常规副本 `encounterScript`/`forecast`/`flow`/`flowScript`（`bucket-arr` 含 `scriptKeys: ["1036_sastasha","1062_snowcloak"]`）+ `bucket-overworld`（194 条 `overworldScript`）。
  - **L2 `index/timeline/<dutyKey>/<acrId>.shard.json`**（**273** 份 = 13×21）：`jobAxis` 以 `files[{path,sha256,phaseIds}]` 折叠 **1,576** 份职业脚本。
  - 合计 **1,585** 逻辑条目、**10** 角色（`overworldScript` 仅限官方包 `_official`）：`static` 9、`encounterAxis` 13、`encounterScript` 428、`overworldScript` 194、`jobAxis` 273、`forecast` 428、`flow` 76、`flowScript` 2、`strategy` 81、`waymark` 81。全部 `root=bundle`；`static` 限 `global/`（`overworld/registry` 仅官方包），`overworldScript` 限官方包 `global/overworld/scripts/<entryKey>`，其余限 `duties/<dutyKey>/`。
- **`_official/global/`**（**203** 文件 = 8 份静态表 + 195 份野外资产）：
  - `duties/manifest.json` — **430** 条 `entries`（**428** `hasCustomScript: true` + 2 条深宫末层无专属脚本 PotD F191–200 `T607/C218`、HoH F91–100 `T785/C549`；路径全部相对包根，零 `..`；禁 `facts/` 与 `*.facts.json`）。
  - `duties/metadata.json` — **430** 副本五语元数据（零 `TerritoryId` 碰撞/零死引用；纯 ASCII、0 BOM、单文件 ≤1 MB）。
  - `i18n/game-dict.json` — 多语言时间轴游戏词典（`variant="timeline/game-dict"`）。
  - `deepdungeon/*.json` — `trash-casts.json`（90 读条）、`traps.json`（14,176 陷阱 + 8 显形 OID）、`floors.json`（40 floorsets / 3,920 陷阱圈）。
  - `quest-battles/*.json` — `quest-flows.json`（119 流程 / 137 `interactableIds`）、`roleplay-ids.json`（187 `actionIds` / 20 `statusIds`）。
  - `overworld/overworld.json` + `overworld/scripts/*.cs` — **194** 条野外记录与 **194** 份野外脚本，由官方包专属 `static:overworld/registry` 与 `bucket-overworld` 索引；运行时受 `EnableOverworldEncounters`/`PreferBuiltInHunts`/`OverworldMaturity`（默认 `VerifiedOnly`）门控，`removed_*` 恒返回 `NotFound("overworld-removed")`。
- **`_official/duties/<dutyKey>/`**（**428** 目录，**2,871** 文件；全包内容 **3,074** 文件）：
  - `scripts/*EncounterScript.cs` — **428** 组机制脚本（**449** `.cs`），经 Roslyn 编译、`ScriptSafetyPolicy` 扫描与实例化。
  - `flow.json` — **76** 份 3D 流程（`DawnContent` 76/76，0 `Unbounded`，0 Error/Warning）。
  - `flow-script.cs` — **2** 份隔离脚本（`d01sastasha` `1036_sastasha`、`d26snowcloak` `1062_snowcloak`）。
  - `strategies.json` / `waymarks.json` — 各 **27** 份配置（各 81 条预设）。
  - `timeline/` — **13** 高难：`encounter.json`（13，schema v4）、`forecast.json`（428 份，含 415 份纯脚本预报）、`jobs/<acrId>/<dutyKey>.job.json`（273）与平铺 `P*.cs`（1,576）。

## 脚本编写关键不变量

- **三桶归属与诊断 ID**：组件在 `RegisterOwnedIds` 中完整注册关联 `ActionId`（含预告/视觉读条 ID）、`HeadmarkerId` 与 `TetherId`，防止 `AutoHazardSensor` 漏出重复泛化原语；全部 `HazardSpec` 显式传 `actionId:` 保留复盘归因。
- **延迟快照与读条重同步**：瞬时判定 AoE 用 `StartSec = Max(nowSec, endSec - 0.35f)`（持续地面/不可穿行区用 `nowSec`）；预测型定时波次在 `OnCastStarted` 重同步 `EndSec`、等待 `OnCastFinished` 期间下限保活，多波序列用 `SubmitFutureHazard` 发射第 `+1/+2` 波前瞻。
- **BlinkBarrier 与扫掠**：真实危险区设置 `HazardSpec.BlinkBarrier`（时间窗含提前保护量）；连续扫掠短期定时危险经 `SubmitHazard` 参与雷达与原地判定，后续波次以同 ID/时窗提交 `SubmitFutureHazard`；同心反向扇形用独立 ID。
- **坦克定向死刑与多目标提交**：定向坦克扇形/直线死刑（`Cone`/`Rect`）以 `HazardCertainty.AllyOwnedDynamic` + `ownerEntityId` 提交交 SRD；多塔/多分摊统一用零分配 `IMechanicSink.SubmitSlotAssignment`，禁止循环内覆盖式 `SubmitGoal`。
- **场地边界与连线**：未解析场地用 `ArenaBoundsSpec.Unbounded()`（禁占位圆）；多孤岛/隔间按玩家所在房间提交精确边界并附 `PlatformIslandSpec`/`AffordanceSpec`。`Chains`/`TetherComponent` 默认 `relativeBreakDeltaYalms = 0f`，自定义 `OnUntethered` 兼容 `TetherId == 0u`。
- **跨本泛化**：共性机制修复同步排查 `data/packs/_official/duties/*/scripts/`。

## 修改与校验

- 禁写 `return cfcGroupId` 假回退 `TerritoryId`、`Y=0` 塌缩、盲 `+26z` 假节点，以及违反 `ScriptSafetyPolicy` 的禁用命名空间/成员（如 `SetPos`/`System.IO`）。
- 流程可经游戏内 `DutyFlowRecorder` 实采或 `tools/AEAssist4.Studio/`（`POST /api/flow/validate`、`POST /api/flow/save`）编辑，须过 `DutyFlowValidator.Validate` 0 Error 才原子落盘（传送落点到下一非传送节点水平跳距 `<= 120y`，缺 `ExpectedDestination` 报 `DF_TRANSITION_MISSING_DEST`，陡峭竖直落差报 `DF_LARGE_ELEVATION_STEP`）。
- `strategies.json` 与 `waymarks.json` 的 `dutyKey`/`strategyId` 须严格一致；`ArenaShape`/`PartyPosition` 枚举序列化与 `MechanicsJsonContext` 对齐。
- 改动内容后须校验资产并重建索引（`validate --data` 规范参数为 `data/packs/_official`）：

```powershell
dotnet Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll validate --data data/packs/_official
dotnet Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll derive-forecasts --pack data/packs/_official
dotnet Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll index --pack data/packs/_official
dotnet Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll validate-pack --pack data/packs/_official
dotnet exec Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll validate --level=all --pack data/packs/_official
node tools/check-pack-hashes.mjs
```

- BMR AST 解析在 `tools/AEAssist4.DutyDataGen/Bmr/`；Lumina/sqpack 元数据、LGB 与地形提取见 `tools/AEAssist4.DutyDataGen.Lumina/AGENTS.md`。
