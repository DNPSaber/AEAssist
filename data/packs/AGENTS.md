# data/packs — 官方内容包与纯数据真源（Pack v2）

仓库内非编译纯内容真源（不纳入任何 `.csproj` 编译）。`data/packs/_official/` 是**唯一运行时内容根**（全局静态表、副本脚本、3D 流程、流程脚本、策略、标点、高难时间轴与非索引野外脚本）；构建只把它镜像到 `Output/<Config>/Packs/_official/`，发布只携带 `Packs/_official/`。离线作者资产（`guides/`、`plans/`、`reports/`、`fights.*`、`tools/`、`_bmr_drafts/`、`BASELINE-README.md`）位于 `acr/config/timelines/`，不参与运行时读取；完整契约见 `docs/content-packs.md`。

## 布局与当前规模（Pack v2）

- **三层 Merkle 索引**（`_official/pack.json` + `_official/index/**`，共 **295** 份生成文件，两次 `index --pack` 字节一致）：
  - **L0 `pack.json`**（`aeassist4-content-pack-v2` v2，**33,356 B**，SHA `e0f200bc23714a48d980b62d7a7f4f93cf602081be362a73bc6fff21cc319246`）：`static[9]` + `dutyIndexes[13]` + `dutyBuckets[8]`。
  - **L1 `index/duties/<dutyKey>.index.json`**（**13** 份高难副本索引，**96,800 B**，7,340–7,684 B/份）：副本直属条目 + 21 个 L2 `jobShards[]`。
  - **L1 `index/duties/bucket-<exp>.index.json`**（**8** 份分桶 `arr/hw/sb/shb/ew/dt/global` + 官方专用 `overworld`，**409,723 B**）：407 常规副本 `encounterScript`/`flow`/`flowScript`（`bucket-arr` 含 `scriptKeys: ["1036_sastasha","1062_snowcloak"]`）+ `bucket-overworld`（**137,090 B**，SHA `de034516bcd45594c3bd003311e61dc6d5631fb5d2a93661c99016b6fd39a77f`，194 条 `overworldScript`）。
  - **L2 `index/timeline/<dutyKey>/<acrId>.shard.json`**（**273** 份 = 13×21，**542,963 B**，1,337–3,460 B/份）：`jobAxis` 折叠 **1,576** 份职业脚本至 `files[{path,sha256,phaseIds}]`。
  - 合计 **1,065** 逻辑条目、**10** 角色（`jobScript` 已移除；`overworldScript` 仅限官方包 `_official`）：`static` 9、`encounterAxis` 13、`encounterScript` 420、`overworldScript` 194、`jobAxis` 273、`forecast` 0、`flow` 76、`flowScript` 2、`strategy` 39、`waymark` 39。全部 `root=bundle`；`static` 限 `global/`（`overworld/registry` 仅官方包），`overworldScript` 限官方包 `global/overworld/scripts/<entryKey>`，其余限 `duties/<dutyKey>/`。
- **`_official/global/`**（**203** 文件 = 8 份静态表 + 195 份非索引野外资产）：
  - `duties/manifest.json` — **422** 条 `entries`（**420** `hasCustomScript: true` + 2 条深宫末层无专属脚本 PotD F191–200 `T607/C218`、HoH F91–100 `T785/C549`；路径全部相对包根，零 `..`；禁 `facts/` 与 `*.facts.json`）。
  - `duties/metadata.json` — **422** 副本五语元数据（零 `TerritoryId` 碰撞/零死引用；纯 ASCII、0 BOM、0 >1 MB）。
  - `i18n/game-dict.json` — 多语言时间轴游戏词典（`variant="timeline/game-dict"`）。
  - `deepdungeon/*.json` — `trash-casts.json`（90 读条）、`traps.json`（14,176 PalacePal 陷阱 + 8 显形 OID）、`floors.json`（40 floorsets / 3,920 陷阱圈）。
  - `quest-battles/*.json` — `quest-flows.json`（119 流程 / 137 `interactableIds`）、`roleplay-ids.json`（187 `actionIds` / 20 `statusIds`）。
  - `overworld/overworld.json` + `overworld/scripts/*.cs` — **194** 条野外/任务/移除幻巧记录与 **194** 份野外脚本（共 **195** 文件），由官方包专属 `static:overworld/registry` 与 `bucket-overworld`（194 条 `overworldScript`）索引；运行时受 `EnableOverworldEncounters`/`PreferBuiltInHunts`/`OverworldMaturity`（默认 `VerifiedOnly`）门控，`removed_*` 恒返回 `NotFound("overworld-removed")`。
- **`_official/duties/<dutyKey>/`**（**420** 目录，**2,407** 文件；全包内容 **2,610** 文件；已清 24 组空 BMR 脚手架与 `timeline-repo.json`，绝龙诗统一 `dsw2`）：
  - `scripts/*EncounterScript.cs` — **420** 组机制脚本（**441** `.cs`），经 Roslyn 编译、`ScriptSafetyPolicy` 扫描与实例化。
  - `flow.json` — **76** 份 3D 流程（`DawnContent` 76/76；1,461 节点、214 `BossArena`、188 warp/转场、0 `Unbounded`、0 Error/Warning）。
  - `flow-script.cs` — **2** 份隔离脚本（`d01sastasha` `1036_sastasha`、`d26snowcloak` `1062_snowcloak`）。
  - `strategies.json` / `waymarks.json` — 各 **13** 份活跃高难配置（7 绝本 + `m9s`–`m12s` + `ex74`–`ex75`，各 3 预设 = 39 条）。
  - `timeline/` — **13** 高难：`encounter.json`（13，schema v4）、可选 `forecast.json`（0）、`jobs/<acrId>/<dutyKey>.job.json`（273）与平铺 `P*.cs`（1,576）。

## 脚本编写关键不变量

- **三桶归属与诊断 ID**：组件在 `RegisterOwnedIds` 中完整注册关联 `ActionId`（含预告/视觉读条 ID）、`HeadmarkerId` 与 `TetherId`，防止 `AutoHazardSensor` 漏出重复泛化原语；全部 `HazardSpec` 显式传 `actionId:` 保留复盘归因。
- **延迟快照与读条重同步**：瞬时判定 AoE 用 `StartSec = Max(nowSec, endSec - 0.35f)`（仅持续地面/不可穿行区用 `nowSec`）；预测型定时波次须在 `OnCastStarted` 重同步 `EndSec`、等待 `OnCastFinished` 期间下限保活（配合超时清理），多波序列用 `SubmitFutureHazard` 发射第 `+1/+2` 波前瞻。
- 在真实危险区设置 `HazardSpec.BlinkBarrier`，时间窗含提前保护量，默认空窗。连续扫掠的短期定时危险通过 `SubmitHazard` 参与雷达显示和原地安全判定。后续波次以相同 ID 和时间窗提交到 `SubmitFutureHazard`，供宿主合并前瞻。同心反向扇形各用独立 ID。
- **坦克定向死刑与多目标提交**：Boss 发射的定向坦克扇形/直线死刑（`Cone`/`Rect`）以 `HazardCertainty.AllyOwnedDynamic` + `ownerEntityId` 提交交 SRD（避免坦克拉向期间抢跑再折返）；多塔/多分摊统一用零分配 `IMechanicSink.SubmitSlotAssignment`，禁止循环内多次覆盖式 `SubmitGoal`。
- **场地边界与连线**：未解析场地用 `ArenaBoundsSpec.Unbounded()`（禁占位 `Circle(0,0,20f)`）；多孤岛/多隔间按玩家所在房间提交精确边界并附 `PlatformIslandSpec`/`AffordanceSpec`，禁止跨虚空单一外接矩形触发 `trust.arena_mismatch`。`Chains`/`TetherComponent` 默认 `relativeBreakDeltaYalms = 0f`，自定义 `OnUntethered` 兼容 `TetherId == 0u` 且避免误清仍活跃追踪状态。
- **跨本泛化**：共性机制修复后须全仓检索 `data/packs/_official/duties/` 下的 `scripts/` 统一泛化。

## 修改与校验

- 严禁写入 `return cfcGroupId` 假回退 `TerritoryId`、`Y=0` 塌缩、盲 `+26z` 假流程节点，以及违反 `ScriptSafetyPolicy` 的禁用命名空间/成员（如 `SetPos`/`System.IO`）。
- 流程可通过游戏内 `DutyFlowRecorder` 实采或 `tools/AEAssist4.Studio/`（`POST /api/flow/validate`、`POST /api/flow/save`，落盘 `Packs/<packId>/duties/<dutyKey>/flow.json`）编辑保存，均经 `DutyFlowValidator.Validate` 0 Error 才原子落盘；`DutyFlowValidator` 豁免 `Interactable(Portal|Lift)`、校验传送落点到下一非传送节点水平跳距 `<= 120y`，并对缺 `ExpectedDestination`（`DF_TRANSITION_MISSING_DEST`）与陡峭竖直落差 `|ΔY| > 15f && |ΔY| > horizontalDist`（`DF_LARGE_ELEVATION_STEP`）告警。
- `strategies.json` 与 `waymarks.json` 的 `dutyKey`/`strategyId` 必须严格一致；`ArenaShape`/`PartyPosition` 枚举序列化须与 `MechanicsJsonContext` 对齐。
- 新增/修改内容后须校验资产并重建索引（`validate --data` 规范参数为包根 `data/packs/_official`，传入 `.../duties` 会自动归一；`--pack` 不编译 1,576 份职业脚本、不跑 job L4–L5）：

```powershell
dotnet Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll validate --data data/packs/_official
dotnet Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll index --pack data/packs/_official
dotnet Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll validate-pack --pack data/packs/_official
dotnet exec Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll validate --level=all --pack data/packs/_official
node tools/check-pack-hashes.mjs
```

- BMR AST 解析在 `tools/AEAssist4.DutyDataGen/Bmr/BmrAstParser`（+ `.Components`/`.Handlers`）；元数据、LGB、TrustConfig 批量导入用独立工具 `tools/AEAssist4.DutyDataGen.Lumina`（`sync-cfc` 等；输出隔离至 `artifacts/{obj,bin}/DutyDataGen.Lumina/`）。改动后须跑通离线严格校验：

```powershell
dotnet Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll import-bmr --bmr-dir "<BossmodReborn目录>" --data data/packs/_official --format ecs-cs --preserve d12mistwake,d05origenics --update-manifest --report artifacts/handoff/bmr-transpile-report.md
dotnet Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll validate --data data/packs/_official
```
