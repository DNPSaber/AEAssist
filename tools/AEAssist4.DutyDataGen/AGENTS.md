# AEAssist4.DutyDataGen — 离线数据生成、校验与录制导入工具

`tools/AEAssist4.DutyDataGen/` 为独立离线工具工程，输出至 `Output/Tools/DutyDataGen/`；不引用 Dalamud/Core，不读 ACR 实现源码。数据格式、内容包索引与校验口径见 `docs/content-packs.md` 与 `docs/mechanics-and-dutyflow.md`。

## 本目录顶层类型与直属子目录

- `Program.cs` — CLI 入口与命令路由：`validate`、`index`、`validate-pack`、`generate-from-recording`、`import-bmr`、`export-*` 等。
- `DutyDataValidator.cs` — `validate --data data/packs/_official/duties` 资产校验（并行 Roslyn 编译、`ScriptSafetyPolicy.CreateTrustEcsPolicy()`、实例化校验、遗留 `facts/` 与 `*.facts.json` 检查；`--duty`/`--all`/`--no-script-cache`/`--strict-warnings`）。
- `ArenaScriptInvariantChecker.cs` / `RecordingCommand.cs` — 场地脚本不变量检查、录制导入与路线生成/校验。
- `Bmr/` — BossModReborn AST 解析、ECS/旧式脚本生成、审计与转场导出（`BmrEcsScriptEmitter`、`BmrAstParser*`、`BmrFact*`、`BmrTimelineExporter`）。
- `Deathwall/` — 死亡之墙边界挖掘与 C# 发射（`DeathwallMineCommand`、`DeathwallBoundaryMiner`）。
- `ContentPacks/` — 内容包逻辑索引：`ContentPackIndexModels`、`ContentPackIndexBuilder`、`ContentPackIndexCodec`、`ContentPackPathPolicy`、`ContentPackPackValidator`、`ContentPackCommand`；`index`/`validate-pack` 子命令。

## 约定

- **官方索引禁止手改**：`data/packs/_official/pack.json` 由 `index --pack data/packs/_official` 生成；改 `data/packs/_official/{duties,timeline}`（索引/轴/脚本/词典/流程等）后须重建，否则 `validate-pack`/`validate --pack`/verify/gate 会以哈希失配失败。
- **全量 bundle 分片生成（无旧根）**：`index --pack <dir>` 从该包目录的 `duties/` + `timeline/` 物理文件全量枚举并生成确定性分片索引：根 `pack.json` 保留 177 条轻量路由条目与 14 条 `shards[]` 描述符（73,635 B，SHA-256 `3c81376fb0f919ce541f3e6897a271f84d842e461073616f273535b6f2f62743`），`shards/timeline/<dutyKey>.shard.json`（13 份）存放 `jobAxis`/`jobScript`/`forecast`，`shards/duties/encounter-scripts.shard.json`（1 份）存放 420 条 `encounterScript`（分片合计 1,109,903 B）。合计 **2446** 条全部 `root=bundle`、`path=duties|timeline/...`（`duties/` 795 文件、`timeline/` 1864 文件；`duties/overworld/` 195 文件物理存在但不入索引；作者资产不入索引），两次生成字节一致。
- **根别名与路径**：仅允许 `bundle`（=包目录，路径须以 `duties/` 或 `timeline/` 开头；`index` 自检与 `validate-pack` 以包目录为 `BundleRoot`）；`duties`/`timeline` 只是物理子目录，不是条目根别名。路径一律包内 `/` 相对路径，拒绝 `..`/绝对/盘符/ADS/反斜杠/尾点空格/设备名/符号链接逃逸；`@global` 仅静态表；overworld 永不入包（`OVERWORLD_NOT_INDEXABLE`，`duties/overworld/...` 逻辑路径与 overworld 键）。
- **确定性**：固定字段顺序、2 空格缩进、LF、结尾换行、UTF-8 无 BOM；条目按 `(dutyKey, role, variant, root, path)`、`files[]` 按文件名序数排序；先写临时目录自检，再 `WriteTextAtomic`；两次生成字节一致。
- **校验口径**：同 `(sourceId,dutyKey,role,variant)` 重复或同路径不同哈希/身份冲突整包拒绝；不同 `sourceId` 同名同哈希并存；`validate-pack` 错误定位 `entries[i]`（`packId`/`dutyKey`/`role`/`variant`/`path`），退出码 `0/1/2`；`bundle` 条目的路径/存在性/哈希与 overworld 逻辑路径均按同一规则校验；交叉引用覆盖 flow ↔ flowScript、jobAxis.scripts[] ↔ jobScript、21 轴同 `encounterHash`、jobScript `phaseIds` ⊆ encounterAxis、forecast 绑定。
- **`validate --data data/packs/_official/duties`**：细粒度资产/Roslyn 校验仍可用（不在 verify 自动路由内；全量迁移后 443 份脚本严格校验未重跑，以最终 verify/手跑为准）。

## 验证

```powershell
dotnet build tools/AEAssist4.DutyDataGen -c Release -p:Platform=x64
dotnet Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll index --pack data/packs/_official
dotnet Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll validate-pack --pack data/packs/_official
dotnet Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll validate --data data/packs/_official/duties
```
