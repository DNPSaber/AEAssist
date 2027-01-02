# AEAssist4.DutyDataGen — 离线数据生成、校验与录制导入工具

`tools/AEAssist4.DutyDataGen/` 为独立离线工具工程，输出至 `Output/Tools/DutyDataGen/`；不引用 Dalamud/Core，不读 ACR 实现源码。数据格式、内容包 Pack v2 三层 Merkle 索引与校验口径见 `docs/content-packs.md` 与 `docs/mechanics-and-dutyflow.md`。

## 本目录顶层类型与直属子目录

直属 `.cs`：
- `Program.cs` — CLI 入口与命令路由：`validate`、`index`（支持 `--if-stale` 增量跳过并校验整包）、`derive-forecasts`、`audit-navigation`、`validate-pack`、`generate-from-recording`、`import-bmr`、`import-bmr-overworld`、`export-bmr-timelines`、`export-bmr-extras`、`export-metadata`、`audit-bmr`、`diff-facts`、`mine-deathwall`。
- `DutyDataValidator.cs` — `DutyDataValidator`/`DutyDataValidationReport`：`validate --data data/packs/_official` 资产校验（自动归一 `<packRoot>/duties` 到 `<packRoot>`；并行 Roslyn 编译、`ScriptSafetyPolicy.CreateTrustEcsPolicy()`、实例化校验、禁止 `facts/` 与 `*.facts.json`；支持 `--duty`/`--all`/`--no-script-cache`/`--strict-warnings`）。
- `ArenaScriptInvariantChecker.cs` / `GroupingGuardrailChecker.cs` / `HazardAndActionGuardrailChecker.cs` / `RecordingCommand.cs` — 场地脚本两级不变量、分组机制/攻略护栏、危险原语常量几何与 `ActionId`/`RegisterOwnedActionId` 归属护栏（9 条高置信规则已升为 `Error`，存量豁免清单为空）、录制导入与路线生成/校验。

直属子目录：
- `Bmr/` — BossModReborn AST 解析、ECS 与组件脚本生成、野外导入、审计与转场导出（`BmrEcsScriptEmitter`、`BmrAstParser*`、`BmrFact*`、`BmrTimelineExporter`、`BmrOverworldImporter`、`BmrExtrasExporter`）。
- `Deathwall/` — 死亡之墙边界挖掘与 C# 发射（`DeathwallMineCommand`、`DeathwallBoundaryMiner`）。
- `ContentPacks/` — `ContentPackIndexBuilder` 与 `ContentPackIndexCodec` 生成 Pack v2 索引。`ContentPackCommand` 使用 `AEAssist4.ContentPacks` 共享的路径与整包校验。`ForecastDerivationCommand` 从副本轴和脚本派生预报，`--check` 只读检查漂移。

## 约定

- **官方索引禁止手改**：`data/packs/_official/pack.json` 与 `data/packs/_official/index/**` 由 `index --pack data/packs/_official` 生成；改 `data/packs/_official/{global,duties}` 后须重建，否则 `validate-pack`/`validate --pack`/verify/gate 会以哈希失配失败。
- **Pack v2 三层 Merkle 索引**：`index --pack <dir>` 从包根 `global/` + `duties/` 全量枚举并生成确定性三层索引（10 角色，`jobAxis` 以 `files[]` 折叠脚本，`overworldScript` 仅限官方包 `_official`）：
  - L0 `pack.json`（`aeassist4-content-pack-v2` v2）：`static[]`（9 全局静态表）+ `dutyIndexes[]`（13 高难 L1）+ `dutyBuckets[]`（7 大版本桶 + 官方 `overworld` 桶，含 `territoryIds[]`/`dutyKeys[]`/`scriptKeys[]`）。
  - L1 `index/duties/<dutyKey>.index.json`（`aeassist4-content-pack-duty-v2` v2，13 份）：高难直属条目 + 21 个 `jobShards[]`。
  - L1 `index/duties/bucket-<exp>.index.json`（`aeassist4-content-pack-bucket-v2` v2，8 份）：7 个常规副本桶 + 官方 `bucket-overworld`（194 条 `overworldScript`）。
  - L2 `index/timeline/<dutyKey>/<acrId>.shard.json`（`aeassist4-content-pack-job-shard-v2` v2，273 份）：`jobAxis`（主 `.job.json` SHA-256 + 折叠 `files[{path,sha256,phaseIds}]`，覆盖 1,576 份职业脚本）。
  - 合计 **1,585** 条逻辑条目（含 428 条 `forecast`），全部 `root=bundle`，生成 295 份索引文件。
- **根别名与路径**：仅允许 `bundle`（=包目录）；`static` 须以 `global/` 开头（`global/overworld/overworld.json` 仅官方包），`overworldScript` 仅官方包且限 `global/overworld/scripts/<entryKey>`，其余角色须以 `duties/` 开头；拒绝 `..`/绝对/盘符/ADS/反斜杠/尾点空格/设备名/符号链接逃逸；`@global` 仅静态表；非官方包拒绝 `OVERWORLD_NOT_INDEXABLE`。
- **三分支哈希口径**：`encounterScript` / `overworldScript` 为目录 + `ComputeScriptGroupHash(files)`；`jobAxis` 为 `.job.json` 单文件 SHA-256 + 逐个折叠脚本 `files[].sha256`（与 `.job.json` `scripts[]` 双向闭合）；其余角色为单文件 SHA-256。
- **确定性**：固定字段顺序、2 空格缩进、LF、结尾换行、UTF-8 无 BOM；先写临时目录全量自检，再逐个 `WriteTextAtomic` 并清理过期 `index/` 文件，最后原子更新 `pack.json`。

## 验证

```powershell
dotnet build tools/AEAssist4.DutyDataGen -c Release -p:Platform=x64
dotnet Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll index --pack data/packs/_official
dotnet Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll validate-pack --pack data/packs/_official
dotnet Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll validate --data data/packs/_official
```
