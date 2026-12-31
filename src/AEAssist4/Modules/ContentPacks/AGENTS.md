# ContentPacks — 官方内容包 Pack v2 索引、三层惰性解析与生命周期

命名空间 `AEAssist4.ContentPacks`（目录名不入命名空间）；不引用 ACR 源码。Pack v2 采用副本中心化物理布局（`pack.json` + `index/{duties,timeline}/` + `global/` + `duties/<dutyKey>/`）与三层 Merkle 索引树，唯一允许的条目根别名是 `bundle`（包自身物理根：仓库内 `data/packs/_official`、运行时 `Packs/_official`）。完整契约与工具链见 `docs/content-packs.md`。

## 本目录顶层类型与直属子目录

直属子目录：
- `UI/` — `RepositoryUiPrimitives`（机制避险与副本流程共用的配置仓库绘制基元）、`ContentPacksViewModel`（纯逻辑视图模型）与 `ContentPacksPanel`（四卡浮岛配置仓库面板，嵌入 `MechanicsModule.TabRepositories` 与 `SystemDataModule.TabContentPacks`；官方只读置顶且不触发 L1/L2 全量读盘；暴露独立 `jobAxisScripts` 开关与脚本警示，不暴露 `overworldScript`）。

直属 `.cs`：
- `ContentPackRoots.cs` — `ContentPackRoots(BundleRoot)`、`ContentPackSource`；`AllowedAliases = ["bundle"]`；提供 `IndexRoot`/`GlobalRoot`/`DutiesRoot`/`OverworldRegistryPath`；`FromRepository` → `data/packs/_official`。
- `ContentPackModels.cs` — 10 角色 `ContentPackRoles`（`jobAxis` 以 `files[]` 折叠脚本，`overworldScript` 仅限官方包 `_official`）、`ContentPackEntry`、`ContentPackFile`、`ContentPackFlowScriptNode`、三层描述符（`ContentPackDutyIndexDescriptor`/`ContentPackBucketDescriptor`/`ContentPackJobShardDescriptor`）、`ContentPackValidationMode`（`Full`/`IndexOnly`）、校验结果与 `ContentPackResolutionKind`（`Pack`/`NotFound`）。
- `ContentPackPathPolicy.cs` — 根内路径、前缀与 packId 规则：拒绝 `..`/绝对/盘符/ADS/反斜杠/设备名/尾点空格/控制字符与逐段重解析点（`TryResolveWithinRootLexical` 零 IO 词法校验）；`static` 须以 `global/` 开头，`overworldScript` 仅官方包且限 `global/overworld/scripts/<dutyKey>`，其余角色须以 `duties/<dutyKey>/` 开头。
- `ContentPackValidator.cs` — Pack v2 三层校验（L0 `aeassist4-content-pack-v2` → L1 `duty-v2`/`bucket-v2` → L2 `job-shard-v2`）：`Full` 校验整树、三分支内容哈希（脚本组目录聚合、`jobAxis` 主文件+折叠 `files[]`、其余单文件）、重复/同源冲突、交叉引用及官方 `overworld/registry` ↔ `overworldScript` 1:1 对账；`IndexOnly` 仅校验 L0 与静态表词法边界。
- `ContentPackResolver.cs` — 三层惰性解析器：`LoadOfficial`/`Load`/`IsEmpty`（默认 `Full`，支持 `IndexOnly`）、分片计数与 `EnsureAllShardsLoaded`；查询 `TryResolve`/`ResolveAll`/`TryResolveEncounterAxis`/`TryResolveJobAxis`/`TryResolveJobScriptByRelativePath`/`TryResolveFlowByTerritory`/`TryResolveFlowByConditionId`/`TryResolveFlowScript`/`TryResolveEntryFiles`/`GetEntriesByRole`/`GetEncounterAxes`/`GetJobAxes`。`IndexOnly` 按查询维度仅验 SHA-256 并加载命中的 L1/L2，命中时复核磁盘路径与哈希。
- `ContentPackLocator.cs` — 运行期 `IndexOnly` 缓存 `pack.json`；`TryCreate` / `TryResolvePackDirectory` 仅按 `pack.json` 存在定位；`TryResolvePackRootFromPack`（及别名 `TryResolveDutiesRootFromPack`）核验 `duties/manifest` + `duties/metadata` 同根有效。
- `OfficialPackTrustAnchor.cs` — 官方包 `_official` 信任锚：仅信任随插件安装的只读内置目录或 `Output/<Cfg>/Packs/_official` 开发布局，拒绝用户可写目录或第三方伪造 `_official`。
- `ICharacterIdentityProvider.cs` / `CharacterIdentityService.cs` — 按 64 位 `ContentId` 识别登录角色（`IFrameworkUpdate` 优先级 13），触发 `CharacterChanged` 驱动按角色隔离快照。
- `ContentPackLifecycleModels.cs` / `ContentPackLifecycleService.cs` — 受管包安装/更新/卸载（`.staging`/`.backups`/`.trash`、失败回滚、`_official` 只读）、按 `ContentId` 隔离的显式角色授权（`schemaVersion=2`，绑定版本 + L0 哈希，`jobAxisScripts` 独立授权）、本地稿（独立写、基包变更禁用保稿、显式 `RebaseLocalDraft`/`DeleteLocalDraft`）与会话临时覆写。
- `IContentPackRuntime.cs` / `ContentPackRuntimeService.cs` / `ContentPackRuntimeSnapshot.cs` — 统一懒加载运行时服务与不可变快照（`source-selections.json` 持久化来源选择，损坏 fail-closed 备份；非框架线程 `StateChanged` 经 `FrameworkDispatcher.Post` 切回框架线程）。
- `ContentPackArchiveExtractor.cs` — ZIP 安全解压（条目 ≤8192、单文件 ≤16 MB、总 ≤256 MB、拒绝 symlink 与大小写重名、唯一 `pack.json` 根探测与 Pack v2 头校验）。
- `ContentPackRemoteModels.cs` / `IContentPackInstallService.cs` / `ContentPackInstallService.cs` / `ContentPackInstallService.Repositories.cs` — 本地 `.zip`/目录导入与 HTTPS-only 远程 `aeassist4-pack-index-v1` 安装更新（SSRF 防护、流式 SHA-256、`sources.json` 追踪、`repositories.json` 仓库源持久化与按需探查、有界 2s 关闭排空）。
- `ContentPackWorkspacePublisher.cs` — 工作区发布到本地稿与导出打包（`ContentPackDraftPublishResult`/`ContentPackExportResult`）。
- `LegacyLocalPacksMigration.cs` — 自由目录 `Packs/local/{duties,timeline}`（不含 `draft.json`）向工作区 `migrated-local/` 的非破坏迁移工具。

## 本地约定

- **整包原子与隔离**：任一校验问题整包拒绝；重复 `packId` 或同 `sourceId` 冲突整组排除；不同 `sourceId` 同名同哈希并存不折叠；未指定 `sourceId` 多解返回 `ambiguous-sources`；`removed_*` 恒返 `NotFound("overworld-removed")`。
- **消费点**：
  - `EncounterTimelineLoader`：读 `duties/<dutyKey>/timeline/`；折叠脚本经 `TryResolveJobScriptByRelativePath` 核验并缓存于 `Packs/.cache`；`TimelineSessionCoordinator.EffectiveTimelinesDirectory = OfficialPackDirectory`。
  - `EncounterHost`：`ResolveDutiesDirectories` 返回 `(OfficialDutiesDirectory, LocalDutiesDirectory)`；`DutyDataCatalog.LoadFromDirectory(packRoot)` 读 `global/duties/{manifest,metadata}.json` 与可选 `global/overworld/overworld.json`。
  - `DutyFlowService`：进本按 territory/conditionId 单图惰性加载（≤1 份 L1 桶、0 份 L2）；全量目录按需走 `GetEntriesByRole("flow")`（0 份 L2）。
  - `DutyFlowScriptHost`：override > 用户本地脚本 > 官方包 `TryResolveFlowScript`；缓存写 `Packs/.cache/flow-scripts`。
  - `CombatReplay`：经 `TryResolvePackRootFromPack` 获取 `<packRoot>`。

## 验证

```powershell
dotnet build src/AEAssist4 -c Debug -p:Platform=x64
dotnet test/AEAssist4.CombatRoutine.Tests/bin/x64/Debug/AEAssist4.CombatRoutine.Tests.dll -class AEAssist4.CombatRoutine.Tests.Content.ContentPackResolutionTests -noColor
dotnet test/AEAssist4.CombatRoutine.Tests/bin/x64/Debug/AEAssist4.CombatRoutine.Tests.dll -class AEAssist4.CombatRoutine.Tests.Content.ContentPackLifecycleTests -noColor
dotnet Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll validate-pack --pack data/packs/_official
```
