# AEAssist4.ContentPacks

独立 `net10.0` 纯库。宿主、DutyDataGen、CombatReplay、Studio 与 Timeline.Validator 共享 Pack v2 模型、路径与校验。仅引用 Contracts 与编译期分析器。

## 顶层类型

- `ContentPackRoots.cs` — `ContentPackRoots(BundleRoot)`、`ContentPackSource`；`AllowedAliases = ["bundle"]`；提供 `IndexRoot`/`GlobalRoot`/`DutiesRoot`/`OverworldRegistryPath`；`FromRepository` → `data/packs/_official`。
- `ContentPackModels.cs` — 10 角色 `ContentPackRoles`（`jobAxis` 以 `files[]` 折叠脚本，`overworldScript` 仅限官方包 `_official`）、`ContentPackEntry`、`ContentPackFile`、`ContentPackFlowScriptNode`、三层描述符（`ContentPackDutyIndexDescriptor`/`ContentPackBucketDescriptor`/`ContentPackJobShardDescriptor`）、`ContentPackValidationMode`（`Full`/`IndexOnly`）、校验结果与 `ContentPackResolutionKind`（`Pack`/`NotFound`）。
- `ContentPackPathPolicy.cs` — 根内路径、前缀与 packId 规则：拒绝 `..`/绝对/盘符/ADS/反斜杠/设备名/尾点空格/控制字符与逐段重解析点（`TryResolveWithinRootLexical` 零 IO 词法校验）；`static` 须以 `global/` 开头，`overworldScript` 仅官方包且限 `global/overworld/scripts/<dutyKey>`，其余角色须以 `duties/<dutyKey>/` 开头。
- `ContentPackValidator.cs` — Pack v2 三层校验（L0 `aeassist4-content-pack-v2` → L1 `duty-v2`/`bucket-v2` → L2 `job-shard-v2`）：`Full` 校验整树、三分支内容哈希（脚本组目录聚合、`jobAxis` 主文件+折叠 `files[]`、其余单文件）、重复/同源冲突、交叉引用及官方 `overworld/registry` ↔ `overworldScript` 1:1 对账；`IndexOnly` 仅校验 L0 与静态表词法边界。发布工具调用 `ValidateForDistribution`，额外要求预报具有同源、同副本且标识相符的副本轴。
- `ContentPackResolver.cs` — 三层惰性解析器：`LoadOfficial`/`Load`/`IsEmpty`（默认 `Full`，支持 `IndexOnly`）、分片计数与 `EnsureAllShardsLoaded`；查询 `TryResolve`/`ResolveAll`/`TryResolveEncounterAxis`/`TryResolveJobAxis`/`TryResolveJobScriptByRelativePath`/`TryResolveFlowByTerritory`/`TryResolveFlowByConditionId`/`TryResolveFlowScript`/`TryResolveEntryFiles`/`GetEntriesByRole`/`GetEncounterAxes`/`GetJobAxes`。`IndexOnly` 按查询维度仅验 SHA-256 并加载命中的 L1/L2，命中时复核磁盘路径与哈希。
- `ContentPackForecastBinding` 校验副本轴注解与 `liveCasts.contentHash` 语义版本。纯脚本预报使用 `ecs-<dutyKey>`，须含 `liveCasts`，禁用阶段时间窗。

## 验证

`dotnet build src/AEAssist4.ContentPacks -c Release -p:Platform=x64`。整包检查见 [内容包规范](../../docs/content-packs.md)。
