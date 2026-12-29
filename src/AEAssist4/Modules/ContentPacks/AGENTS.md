# ContentPacks — 官方内容包 Pack v2 索引、三层惰性解析与生命周期

命名空间 `AEAssist4.ContentPacks`（目录名不入命名空间）；不引用 ACR 源码。Pack v2 采用副本中心化物理布局（`pack.json` + `index/{duties,timeline}/` + `global/` + `duties/<dutyKey>/`）与三层 Merkle 索引树，唯一允许的条目根别名是 `bundle`（=包自身物理根，官方源码 `data/packs/_official`、运行时 `Packs/_official`）。**无 v1 索引兼容、无旧根回退、无 `LegacyFallback`**。完整契约与工具链见 `docs/content-packs.md`。

## 本目录顶层类型

- `ContentPackRoots.cs` — `ContentPackRoots(BundleRoot)`；`AllowedAliases = ["bundle"]`；提供 `IndexRoot`/`GlobalRoot`/`DutiesRoot`/`OverworldRegistryPath`；`FromRepository` → `data/packs/_official`。
- `ContentPackModels.cs` — 10 角色 `ContentPackRoles`（`jobScript` 已折叠进 `jobAxis.files[]` 并移除；`overworldScript` 仅限官方包 `_official`）、`ContentPackEntry`（含 `DataId`/`OverworldCategory`/`Maturity`）、`ContentPackFile(Path, Sha256, PhaseIds?)`、三层描述符 `ContentPackDutyIndexDescriptor` / `ContentPackBucketDescriptor` / `ContentPackJobShardDescriptor`、`ContentPackValidationMode`（`Full`/`IndexOnly`）、校验问题（含可选 `ShardId`）与 `ContentPackResolutionKind`（仅 `Pack`/`NotFound`）。
- `ContentPackPathPolicy.cs` — 根内路径、前缀与 packId 规则：拒绝 `..`/绝对/盘符/ADS/反斜杠/设备名/尾点空格/控制字符与逐段重解析点（`TryResolveWithinRootLexical` 供零 IO 词法校验）；`static` 须以 `global/` 开头（仅官方包允许 `global/overworld/overworld.json`），`overworldScript` 仅官方包允许且限 `global/overworld/scripts/<dutyKey>`，其余角色须以 `duties/<dutyKey>/` 开头，拒绝 `index/`、`pack.json`、`shards/`、`timeline/`；提供 L1/L2 索引路径与三分支哈希辅助。
- `ContentPackValidator.cs` — 与工具侧同口径的 Pack v2 三层校验（L0 `aeassist4-content-pack-v2` v2 → L1 `duty-v2`/`bucket-v2` → L2 `job-shard-v2`）：`Full`（默认）校验整树、三分支内容哈希（`encounterScript`/`overworldScript` 目录聚合哈希、`jobAxis` `.job.json` 单文件哈希 + 折叠 `files[]`、其余单文件哈希）、重复/同源冲突、交叉引用及官方 `static:overworld/registry` ↔ `overworldScript` 1:1 对账（非官方包拒绝 `OVERWORLD_NOT_INDEXABLE`）；`IndexOnly` 仅校验 L0 `pack.json` 与静态表词法边界，启动期 0 个 L1/L2 读盘。
- `ContentPackResolver.cs` — 三层惰性解析器：`LoadOfficial`/`Load`/`IsEmpty`（默认 `Full`，支持 `IndexOnly`）；分片计数 `DeclaredDutyIndexCount`/`LoadedDutyIndexCount`、`DeclaredBucketCount`/`LoadedBucketCount`、`DeclaredJobShardCount`/`LoadedJobShardCount` 及汇总 `DeclaredShardCount`/`LoadedShardCount`、`EnsureAllShardsLoaded`；查询 API 包括 `TryResolve`（+ `sourceId`/2 参重载）、`ResolveAll`、`TryResolveEncounterAxis`、`TryResolveJobAxis`、`TryResolveJobScriptByRelativePath`、`TryResolveFlowByTerritory`、`TryResolveFlowByConditionId`、`TryResolveFlowScript`（含 `dutyKey`/`territoryId`/`sourceId` 重载）、`TryResolveEntryFiles`（支持 `encounterScript`/`overworldScript`/`jobAxis`）、`GetEntriesByRole`（仅实例化声明该 `role` 的 L1，如 `flow` 加载 0 个 L2 且跳过 `bucket-global`/`bucket-overworld`）、`GetEncounterAxes`、`GetJobAxes`。`IndexOnly` 下按查询维度仅验 SHA-256 并加载命中的 L1/L2，绝不拉起无关副本或其余职业分片；命中条目复核磁盘路径与哈希；整包原子、多来源 `ambiguous-sources`、`removed_*` 恒 `NotFound("overworld-removed")`、错误角色/非官方野外键恒 `NotFound("overworld-legacy-only")` / `"overworld-official-only"`。
- `ContentPackLocator.cs` — 运行期以 `IndexOnly` 加载并缓存 `pack.json`；`TryCreate`（1 参/2 参）与 `TryResolvePackDirectory` 接受包目录、`Packs` 根、运行时根或 `global/`/`duties/`/`index/` 子目录（仅按 `pack.json` 存在判定，不向仓库祖先自动探测）；`TryResolvePackRootFromPack`（及兼容别名 `TryResolveDutiesRootFromPack`）核验 static `duties/manifest`（`global/duties/manifest.json`）+ `duties/metadata`（`global/duties/metadata.json`）同根有效并返回 `<packRoot>`。
- `ContentPackLifecycleModels.cs` — 安装结果、授权记录、草稿记录/状态/解析结果模型。
- `ContentPackLifecycleService.cs` — 受管包安装/更新/卸载（`.staging`/`.backups`/`.trash`、失败回滚、`_official` 只读）、显式角色授权（`schemaVersion=2` 按 64 位 `ContentId` 隔离，绑定版本 + L0 `pack.json` Merkle 哈希，`jobAxisScripts` 与 `jobAxis` 独立授权）、本地稿（独立写、基包变更禁用保稿、禁静默 rebase、支持显式 `RebaseLocalDraft` 与 `DeleteLocalDraft`）、会话临时回放覆写；受管包布局 `<packsRoot>/<packId>/{pack.json,index/,global/,duties/}`。
- `ContentPackRuntimeService.cs` — `IContentPackRuntime` 统一懒加载运行时服务与不可变快照（`source-selections.json` 持久化显式来源选择、损坏 fail-closed 备份；非框架线程 `StateChanged` 经 `FrameworkDispatcher.Post` 切回框架线程）。
- `ContentPackArchiveExtractor.cs` — ZIP 安全解压器（条目 ≤8192、单文件 ≤16 MB、总 ≤256 MB、逐条目路径策略、拒绝 Unix symlink `0xA000` 与大小写不敏感重名、唯一 `pack.json` 根探测与 Pack v2 `aeassist4-content-pack-v2` 头校验、失败先释放流再清理目录）。
- `ContentPackRemoteModels.cs` / `IContentPackInstallService.cs` / `ContentPackInstallService.cs` — 本地 `.zip`/目录导入与 HTTPS-only 远程 `aeassist4-pack-index-v1` 索引/归档安装更新服务（首跳与重定向 SSRF 防护、流式 SHA-256、独立 `sources.json` 追踪、有界 2s 关闭排空）。
- `UI/ContentPacksViewModel.cs` / `UI/ContentPacksPanel.cs` — 内容包管理纯逻辑视图模型与 `AEAssist4.ImGuiEx` 浮岛面板（嵌入 `SystemDataModule.TabContentPacks`；官方只读置顶且不触发 L1/L2 全量读盘；暴露独立 `jobAxisScripts` 开关与脚本警示，不暴露 `overworldScript`）。

## 本地约定

- **三层 Merkle 与规模**：`data/packs/_official/pack.json`（33,356 B，SHA `900dc5bf…`）+ `index/duties/`（13 份高难 L1 共 96,800 B + 8 份分桶 L1 共 409,723 B，含 `bucket-overworld.index.json` 137,090 B SHA `de034516…`）+ `index/timeline/`（273 份 L2 职业分片共 542,963 B，折叠 1,576 份职业脚本）组成 **1,065** 条逻辑索引（10 角色，全部 `root=bundle`；2,610 内容文件 = 203 `global/` + 2,407 `duties/`）。`Pack` 命中时复核路径/重解析点/存在性/哈希，失效即 `NotFound`。
- **整包原子与隔离**：任一校验问题整包拒绝；重复 `packId` 或同 `sourceId` 冲突整组排除；不同 `sourceId` 同名同哈希并存不折叠；未指定 `sourceId` 多解返回 `ambiguous-sources`。`ContentPackLocator` 仅按 `pack.json` 实际存在定位，不命中仓库内临时目录。
- **消费点**：
  - `EncounterTimelineLoader`：只读官方包 `duties/<dutyKey>/timeline/`；`jobAxis` 候选 `Name` = `<dutyKey>.job.json` stem，独立 `encounterAxis` 候选 `Name` = `encounterId ?? dutyKey`，内部 `RepositoryId = "_baseline"`；折叠脚本经 `TryResolveJobScriptByRelativePath` 核验并缓存于 `Packs/.cache`；`TimelineSessionCoordinator.EffectiveTimelinesDirectory = OfficialPackDirectory`。
  - `EncounterHost`：`ResolveDutiesDirectories` 返回 `(OfficialDutiesDirectory, LocalDutiesDirectory)`（`CustomDutiesDirectory` 非空完全替代）；`DutyDataCatalog.LoadFromDirectory(packRoot)` 读 `global/duties/{manifest,metadata}.json` 与可选 `global/overworld/overworld.json`；机制脚本/策略/标点走官方包条目。
  - `DutyFlowService`：进本单图惰性加载（`TryResolveFlowByTerritory` / `TryResolveFlowByConditionId` / `TryResolve` 仅加载 ≤1 份 L1 桶、0 份 L2，读单份 `flow.json`，优先 `Packs/local/duties/<dutyKey>/flow.json`）；全量目录（`AutoByLevel`/UI 刷新）按需走 `GetEntriesByRole("flow")`（0 份 L2）。
  - `DutyFlowScriptHost`：override > 用户本地 `Packs/local/duties/<dutyKey>/flow-script.cs`（或平铺 `flow-scripts/<scriptKey>.cs`）> 官方包 `TryResolveFlowScript`；缓存写 `Packs/.cache/flow-scripts`。
  - `CombatReplay`：经 `TryResolvePackRootFromPack` 获取 `<packRoot>`，无旧 `Duties/` 回退。

## 验证

```powershell
dotnet build src/AEAssist4 -c Debug -p:Platform=x64
dotnet test/AEAssist4.CombatRoutine.Tests/bin/x64/Release/AEAssist4.CombatRoutine.Tests.dll -class AEAssist4.CombatRoutine.Tests.Content.ContentPackResolutionTests -noColor
dotnet test/AEAssist4.CombatRoutine.Tests/bin/x64/Release/AEAssist4.CombatRoutine.Tests.dll -class AEAssist4.CombatRoutine.Tests.Content.ContentPackLifecycleTests -noColor
dotnet Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll validate-pack --pack data/packs/_official
dotnet Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll validate --data data/packs/_official
dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll validate --level=all --pack data/packs/_official
```
