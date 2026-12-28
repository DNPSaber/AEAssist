# data/packs — 官方内容包与纯数据真源

仓库内非编译纯内容真源（不纳入任何 `.csproj` 编译）。`data/packs/_official/` 是**唯一运行时内容根**（副本轴、职业轴、脚本、流程、策略、标点、静态表与野外脚本）；构建只把它镜像到 `Output/<Config>/Packs/_official/`，发布只带 `Packs/_official/`。旧 `data/duties/` 与 `acr/config/timelines/_baseline/` 已删除，无旧根回退。离线作者资产（`guides/`、`plans/`、`reports/`、`fights.*`、`tools/`、`_bmr_drafts/`、`BASELINE-README.md`）在 `acr/config/timelines/`，不参与运行时读取；索引/解析契约见 `docs/content-packs.md`。

## 布局与当前规模

- `_official/pack.json` + `_official/shards/` — 分片逻辑索引：根 `pack.json`（73,635 B，177 条轻量启动/路由条目 + 14 条分片路由描述符 `shards[]`），`shards/timeline/<dutyKey>.shard.json`（13 份，按副本聚合 `jobAxis`/`jobScript`/`forecast`，39–112 KB/份），`shards/duties/encounter-scripts.shard.json`（1 份，420 条 `encounterScript`，240 KB）。合计 **2446** 条，全部 `root=bundle`、`path=duties|timeline/...`（角色：encounterAxis 13、encounterScript 420、flow 76、flowScript 2、jobAxis 273、jobScript 1576、strategy 39、waymark 39、static 8、forecast 0；`packId=_official`、`sourceId=_official`）。唯一根别名 `bundle` = 包自身物理根；`duties`/`timeline` 仅物理子目录，不是条目根别名；`TryResolve` 仅 `Pack`/`NotFound`。
- `_official/duties/`（795 文件）：
  - `manifest.json` — **422** 条 `entries`（**420** `hasCustomScript: true` + 2 条深宫末层无专属脚本 PotD F191–200 `T607/C218`、HoH F91–100 `T785/C549`；禁止 `facts/` 与 `*.facts.json`）。
  - `metadata/duties.json` — **422** 副本元数据（五语官方名；零 `TerritoryId` 碰撞/零死引用；纯 ASCII、0 BOM、0 >1 MB）。
  - `overworld/overworld.json` + `scripts/*.cs` — **194** 条野外/任务/移除幻巧条目（66 恶名精英 + 9 世界 Boss FATE + 1 金碟 + 111 任务战 + 7 `RemovedUnreal`）与 **194** 份野外脚本，共 **195** 文件**物理迁移但不入索引**（无 `overworld` 角色）：`overworld` 永不激活、`TryResolve` 恒 `NotFound("overworld-legacy-only")`；`DutyDataCatalog` 从官方 duties 根读取可选 `overworld/overworld.json`；激活链路未验证。
  - `deepdungeon/*.json` — `trash-casts.json`（90 读条）、`traps.json`（14,176 PalacePal 陷阱 + 8 显形 OID）、`floors.json`（40 floorsets / 3,920 陷阱圈）。
  - `quest-battles/*.json` — `quest-flows.json`（119 流程 / 137 `interactableIds`）、`roleplay-ids.json`（187 `actionIds` / 20 `statusIds`）。
  - `strategies/*.strategies.json` — **37** 份（13 份在 `manifest.json` 启用：7 绝本 + `m9s`–`m12s` + `ex74`–`ex75`；24 份 BMR 参考脚手架）。`waymarks/*.waymarks.json` — **37** 份（13 活跃 + 24 脚手架）。
  - `flows/*.flow.json` — **76** 份 3D 流程（`DawnContent` 76/76；1,461 节点、214 `BossArena`、188 warp/转场、0 `Unbounded`、0 Error/Warning）。`scripts/<key>/*EncounterScript.cs` — **420** 组非编译机制脚本（441 `.cs`）；`flow-scripts/*.cs` — 2 份 DutyFlow 隔离脚本（`1036_sastasha.cs`、`1062_snowcloak.cs`）。全部脚本经 Roslyn 编译、`ScriptSafetyPolicy` 语义扫描与实例化（0 Error/Warning/SafetyFail；`validate --no-script-cache --strict-warnings`）。
  - `mechanics/` 已移除（旧声明式 `*.mechanics.json` 全由 C# `IEncounterScript` 取代）。
- `_official/timeline/`（1864 文件）：`encounters/<savage|extreme|ultimate>/*.encounter.json`（13，schema v4）；`jobs/<zone>/<acrId>/<slug>.job.json`（273）与 `scripts/<slug>/P*.cs`（1576）；`i18n/game-dict.json`（多语言游戏词典）；`timeline-repo.json` 仅版本/展示元数据（非 v1 仓库安装清单）。职业脚本与各轴覆盖率、来源、L1–L5 口径见 `acr/config/timelines/BASELINE-README.md` 与 `docs/content-packs.md`。

## 脚本编写关键不变量

- **三桶归属与诊断 ID**：组件在 `RegisterOwnedIds` 中完整注册关联 `ActionId`（含预告/视觉读条 ID）、`HeadmarkerId` 与 `TetherId`，防止 `AutoHazardSensor` 漏出重复泛化原语；全部 `HazardSpec` 显式传 `actionId:` 保留复盘归因。
- **延迟快照与读条重同步**：瞬时判定 AoE 用 `StartSec = Max(nowSec, endSec - 0.35f)`（仅持续地面/不可穿行区用 `nowSec`）；预测型定时波次须在 `OnCastStarted` 重同步 `EndSec`、等待 `OnCastFinished` 期间下限保活（配合超时清理），多波序列用 `SubmitFutureHazard` 发射第 `+1/+2` 波前瞻。
- 在真实危险区设置 `HazardSpec.BlinkBarrier`，时间窗含提前保护量，默认空窗。连续扫掠的短期定时危险通过 `SubmitHazard` 参与雷达显示和原地安全判定。后续波次以相同 ID 和时间窗提交到 `SubmitFutureHazard`，供宿主合并前瞻。同心反向扇形各用独立 ID。
- **坦克定向死刑与多目标提交**：Boss 发射的定向坦克扇形/直线死刑（`Cone`/`Rect`）以 `HazardCertainty.AllyOwnedDynamic` + `ownerEntityId` 提交交 SRD（避免坦克拉向期间抢跑再折返）；多塔/多分摊统一用零分配 `IMechanicSink.SubmitSlotAssignment`，禁止循环内多次覆盖式 `SubmitGoal`。
- **场地边界与连线**：未解析场地用 `ArenaBoundsSpec.Unbounded()`（禁占位 `Circle(0,0,20f)`）；多孤岛/多隔间按玩家所在房间提交精确边界并附 `PlatformIslandSpec`/`AffordanceSpec`，禁止跨虚空单一外接矩形触发 `trust.arena_mismatch`。`Chains`/`TetherComponent` 默认 `relativeBreakDeltaYalms = 0f`，自定义 `OnUntethered` 兼容 `TetherId == 0u` 且避免误清仍活跃追踪状态。
- **跨本泛化**：共性机制修复后须全仓检索 `data/packs/_official/duties/scripts/` 统一泛化。

## 修改与校验

- 严禁写入 `return cfcGroupId` 假回退 `TerritoryId`、`Y=0` 塌缩、盲 `+26z` 假流程节点，以及违反 `ScriptSafetyPolicy` 的禁用命名空间/成员（如 `SetPos`/`System.IO`）。
- 流程可通过游戏内 `DutyFlowRecorder` 实采或 `tools/AEAssist4.Studio/`（`POST /api/flow/validate`、`POST /api/flow/save`）编辑保存，均经 `DutyFlowValidator.Validate` 0 Error 才原子落盘；`DutyFlowValidator` 豁免 `Interactable(Portal|Lift)`、校验传送落点到下一非传送节点水平跳距 `<= 120y`，并对缺 `ExpectedDestination`（`DF_TRANSITION_MISSING_DEST`）与陡峭竖直落差 `|ΔY| > 15f && |ΔY| > horizontalDist`（`DF_LARGE_ELEVATION_STEP`）告警。
- `strategies` 与 `waymarks` 的 `dutyKey`/`strategyId` 必须严格一致；`ArenaShape`/`PartyPosition` 枚举序列化须与 `MechanicsJsonContext` 对齐。
- 新增/修改内容后须重建索引并校验（`--pack` 指向包含 `pack.json` 的包目录；`validate` 与 `validate-pack` 对 bundle 条目做路径/哈希/根别名检查；`--pack` 不编译 1576 份 job 脚本、不跑 job L4–L5）：

```powershell
dotnet Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll validate --data data/packs/_official/duties
dotnet Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll index --pack data/packs/_official
dotnet Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll validate-pack --pack data/packs/_official
dotnet exec Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll validate --level=all --pack data/packs/_official
```

- BMR AST 解析在 `tools/AEAssist4.DutyDataGen/Bmr/BmrAstParser`（+ `.Components`/`.Handlers`）；元数据、LGB、TrustConfig 批量导入用独立工具 `tools/AEAssist4.DutyDataGen.Lumina`（`sync-cfc` 等；输出隔离至 `artifacts/{obj,bin}/DutyDataGen.Lumina/`）。改动后必须跑通离线严格校验：

```powershell
dotnet Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll import-bmr --bmr-dir "<BossmodReborn目录>" --data data/packs/_official/duties --format ecs-cs --preserve d12mistwake,d05origenics --update-manifest --report artifacts/handoff/bmr-transpile-report.md
dotnet Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll validate --data data/packs/_official/duties
```
