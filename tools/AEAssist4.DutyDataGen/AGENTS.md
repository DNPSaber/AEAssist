# AEAssist4.DutyDataGen — 离线数据生成、校验与录制导入工具

`tools/AEAssist4.DutyDataGen/` 为独立离线工具工程，输出至 `Output/Tools/DutyDataGen/`；不引用 Dalamud/Core，不读 ACR 实现源码。数据格式、内容包 Pack v2 三层 Merkle 索引与校验口径见 `docs/content-packs.md`、`artifacts/handoff/pack-v2-spec.md` 与 `docs/mechanics-and-dutyflow.md`。

## 本目录顶层类型与直属子目录

- `Program.cs` — CLI 入口与命令路由：`validate`、`index`、`validate-pack`、`generate-from-recording`、`import-bmr`、`export-*` 等。
- `DutyDataValidator.cs` — `validate --data data/packs/_official` 资产校验（自动兼容 `<packRoot>/duties` 归一到 `<packRoot>`；并行 Roslyn 编译、`ScriptSafetyPolicy.CreateTrustEcsPolicy()`、实例化校验、遗留 `facts/` 与 `*.facts.json` 检查；`--duty`/`--all`/`--no-script-cache`/`--strict-warnings`）。
- `ArenaScriptInvariantChecker.cs` / `GroupingGuardrailChecker.cs` / `HazardAndActionGuardrailChecker.cs` / `RecordingCommand.cs` — 场地脚本两级不变量、分组机制/攻略护栏、危险原语常量几何与 `ActionId`/`RegisterOwnedActionId` 归属护栏、录制导入与路线生成/校验。
- `Bmr/` — BossModReborn AST 解析、ECS/旧式脚本生成、审计与转场导出（`BmrEcsScriptEmitter`、`BmrAstParser*`、`BmrFact*`、`BmrTimelineExporter`）。
- `Deathwall/` — 死亡之墙边界挖掘与 C# 发射（`DeathwallMineCommand`、`DeathwallBoundaryMiner`）。
- `ContentPacks/` — Pack v2 三层 Merkle 索引：`ContentPackIndexModels`、`ContentPackIndexBuilder`、`ContentPackIndexCodec`、`ContentPackPathPolicy`、`ContentPackPackValidator`、`ContentPackCommand`；`index`/`validate-pack` 子命令。

## 约定

- **官方索引禁止手改**：`data/packs/_official/pack.json` 与 `data/packs/_official/index/**` 由 `index --pack data/packs/_official` 生成；改 `data/packs/_official/{global,duties}` 后须重建，否则 `validate-pack`/`validate --pack`/verify/gate 会以哈希失配失败。
- **Pack v2 三层 Merkle 索引**：`index --pack <dir>` 从包根的 `global/` + `duties/` 全量枚举并生成确定性三层索引（10 角色，`jobScript` 已折叠进 `jobAxis.files[]`，`overworldScript` 仅限官方包 `_official`）：
  - L0 `pack.json`（`aeassist4-content-pack-v2` v2）：`static[]`（9 全局静态表，含官方 `overworld/registry`）+ `dutyIndexes[]`（13 高难 L1 描述符）+ `dutyBuckets[]`（7 大版本桶 `arr/hw/sb/shb/ew/dt/global` + 官方专用 `overworld` 描述符，含 `territoryIds[]`/`dutyKeys[]`/`scriptKeys[]`）。
  - L1 `index/duties/<dutyKey>.index.json`（`aeassist4-content-pack-duty-v2` v2，13 份）：高难直属条目 + 21 个 `jobShards[]` 描述符。
  - L1 `index/duties/bucket-<exp>.index.json`（`aeassist4-content-pack-bucket-v2` v2，8 份）：7 个常规副本桶 + 官方专用 `bucket-overworld`（194 条 `overworldScript`）。
  - L2 `index/timeline/<dutyKey>/<acrId>.shard.json`（`aeassist4-content-pack-job-shard-v2` v2，273 份）：`jobAxis`（单文件 `.job.json` SHA-256 + 折叠 `files[{path,sha256,phaseIds}]`，覆盖 1,576 份职业脚本）。
  - 合计 **1,065** 条逻辑条目，全部 `root=bundle`；两次生成 295 份索引文件字节完全一致。
- **根别名与路径**：仅允许 `bundle`（=包目录）；`static` 须以 `global/` 开头（`global/overworld/overworld.json` 仅官方包），`overworldScript` 仅官方包允许且限 `global/overworld/scripts/<entryKey>`，其余角色须以 `duties/` 开头；拒绝 `..`/绝对/盘符/ADS/反斜杠/尾点空格/设备名/符号链接逃逸；`@global` 仅静态表；非官方包拒绝 `OVERWORLD_NOT_INDEXABLE`。
- **三分支哈希口径**：`encounterScript` 为目录 + `ComputeScriptGroupHash(files)`；`jobAxis` 为 `.job.json` 单文件 SHA-256 + 逐个折叠脚本 `files[].sha256`（并与 `.job.json` `scripts[]` 双向闭合）；其余角色为单文件 SHA-256。
- **确定性**：固定字段顺序、2 空格缩进、LF、结尾换行、UTF-8 无 BOM；先写临时目录全量自检，再逐个 `WriteTextAtomic` 并清理过期 `index/` 文件与遗留 `shards/`，最后原子更新 `pack.json`。

## 验证

```powershell
dotnet build tools/AEAssist4.DutyDataGen -c Release -p:Platform=x64
dotnet Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll index --pack data/packs/_official
dotnet Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll validate-pack --pack data/packs/_official
dotnet Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll validate --data data/packs/_official
```
