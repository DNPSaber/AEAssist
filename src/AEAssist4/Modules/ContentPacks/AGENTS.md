# ContentPacks — 官方内容包索引、解析与生命周期

命名空间 `AEAssist4.ContentPacks`（目录名不入命名空间）；不引用 ACR 源码。唯一允许的条目根别名是 `bundle`（=包自身物理根/包目录，官方源码 `data/packs/_official`、运行时 `Packs/_official`）；`duties`/`timeline` 只是包内物理子目录，不是根别名。**无旧根回退、无 `LegacyFallback`**；旧 `data/duties`、`acr/config/timelines/_baseline` 已删除。索引格式、工具链与消费点见 `docs/content-packs.md`。

## 本目录顶层类型

- `ContentPackRoots.cs` — `ContentPackRoots(BundleRoot)`；`AllowedAliases = ["bundle"]`；`DutiesRoot`/`TimelineRoot` 为物理子目录；`FromRepository` → `data/packs/_official`。
- `ContentPackModels.cs` — 条目、分片描述符（`ContentPackShardDescriptor`）、来源、校验问题（含可选 `ShardId`）、校验模式 `ContentPackValidationMode`（`Full`/`IndexOnly`）、解析结果与 `ContentPackResolutionKind`（仅 `Pack`/`NotFound`）。
- `ContentPackPathPolicy.cs` — 根内路径与 packId 规则：拒绝 `..`/绝对/盘符/ADS/反斜杠/设备名/尾点空格/控制字符与逐段重解析点（`TryResolveWithinRootLexical` 供运行期零 IO 词法校验）；`bundle` 根下路径须以 `duties/` 或 `timeline/` 开头；`duties/overworld/` 逻辑路径拒绝；`_official` 仅官方保留，`local` 等保留给用户包。
- `ContentPackValidator.cs` — 与工具侧同口径的整包校验：`Full`（默认）校验角色键、分片哈希/作用域/条目、路径、存在性/逐文件与聚合哈希、重复键/同源冲突、交叉引用、overworld 拒绝；`IndexOnly` 仅校验根清单与分片描述符词法边界，跳过启动期全量分片与磁盘文件扫盘哈希（在分片按需加载或条目命中时复核）；未显式给 `BundleRoot` 时用包目录。
- `ContentPackResolver.cs` — `LoadOfficial`/`Load`/`IsEmpty`（默认 `Full`，支持 `IndexOnly`）、分片进度与显式加载（`DeclaredShardCount`/`LoadedShardCount`/`Shards`/`EnsureAllShardsLoaded`）、O(1) 内存索引查询（`GetEntriesByRole`/`GetEntriesByDutyAndRole`/`GetEncounterAxes`/`GetJobAxes`/`TryResolveJobScriptByRelativePath`）与 `TryResolve*`/`ResolveAll`/`TryResolveEncounterAxis`/`TryResolveJobAxis`/`TryResolveFlowScript`/`TryResolveEntryFiles`；`IndexOnly` 启动 0 分片加载，按 `territoryId`/`dutyKey`/`encounterId`/`acrId`/`role` 惰性校验 SHA-256 并加载匹配分片；整包原子、多来源未指定 `sourceId` 返回 `ambiguous-sources`、overworld 恒 `NotFound("overworld-legacy-only")`。`root=bundle` 解析到 `<packDir>/<duties|timeline>/...` 并在查询时复核路径/哈希；`NotFound` 原因：`not-found`、`pack-entry-invalid:*`、`ambiguous-sources`、`overworld-legacy-only`。**无旧根回退**：条目失效或整包校验失败即无可用内容。
- `ContentPackLocator.cs` — 以 `ContentPackValidationMode.IndexOnly` 加载并缓存 `pack.json`（查询命中时按需校验磁盘文件与哈希，避免启动期全量扫盘）；接受显式包目录、其子目录（如 `.../duties`、`.../timeline/jobs/...`）、`<root>/Packs/_official`、`<root>/Packs` 或 `<root>`，只按 `pack.json` 实际存在判定；不从仓库祖先自动探测、不扫描旧根。`TryResolveDutiesRootFromPack` 要求 static `duties/manifest` 与 `duties/metadata` 同根有效才返回 `<packDir>/duties`（官方 `Packs/_official/duties`），失败返回 false。
- `ContentPackLifecycleModels.cs` — 安装结果、授权记录、草稿记录/状态/解析结果模型。
- `ContentPackLifecycleService.cs` — 受管包安装/更新/卸载（`.staging`/`.backups`/`.trash`、失败回滚、`_official` 只读）、显式角色授权（版本+内容哈希绑定，升级失效）、本地稿（独立目录、基包变更禁用保稿、禁止静默 rebase）、会话临时回放覆写；用户包布局 `<packsRoot>/<packId>/{pack.json,duties,timeline}`（bundle 根=包目录）。**仅可测试核心，生产无调用方**（运行时只加载 `_official`）。

## 本地约定

- **全量 bundle 与按需分片，无旧根**：`data/packs/_official/pack.json`（73,635 B，177 条根条目 + 14 个 `shards[]` 路由描述符）与 `shards/`（13 个高难时间轴分片 + 1 个机制脚本分片，共 1,109,903 B）组成 2446 条只读逻辑索引，全部 `root=bundle`、`path=duties|timeline/...`（`duties/` 795 文件、`timeline/` 1864 文件；`overworld/` 195 文件物理迁移但不入索引）；`packId=_official`、`sourceId=_official`；SHA/大小见 `docs/content-packs.md`。`Pack` 结果在查询时重新校验根内路径/重解析点/存在性/哈希；失效即 `NotFound`，不静默回退任何旧根。
- **整包原子**：任一校验问题整包拒绝；重复 `packId` 或同 `sourceId` 冲突整组排除；不同 `sourceId` 同名同哈希并存不折叠；未指定 `sourceId` 多解返回 `ambiguous-sources`，不按 `priority` 暗中择一。
- **定位器隔离**：`ContentPackLocator` 只认显式包目录/包内子目录/`<root>/Packs/_official`/`<root>/Packs`/`<root>` 且必须有 `pack.json`；仓库内 `.tmp` 等任意临时根不会命中。
- **消费点（均无旧根回退）**：`EncounterTimelineLoader`（只从官方包列候选：`jobAxis` 条目 + 未被职业轴覆盖的独立 `encounterAxis` 条目（encounter-only）；候选名=文件 stem、内部来源 `_baseline`；encounterAxis/jobScript 从同一官方包解析；缓存写用户 `Packs/.cache`）；`DutyFlowService`（`CustomDutiesDirectory` 完全替代，否则经内容包索引解析出真实物理文件路径列表后直接交由 `DutyFlowCatalog` 合并加载（零临时目录复制），物理 `duties/flows` 补齐、用户目录覆盖优先）；`DutyFlowScriptHost`（override > 用户 `Duties/flow-scripts` > 官方包 > bundled）；`EncounterHost`（`ResolveDutiesDirectories`：`CustomDutiesDirectory` 非空完全替代，否则只用 `OfficialDutiesDirectory`；catalog 根=`Packs/_official/duties`，读 `manifest.json`/`metadata/duties.json`/可选 `overworld/overworld.json`）；`CombatReplay`（显式包目录经 `TryResolveDutiesRootFromPack` → `<pack>/duties`）；`overworld` 不经条目激活。详见 `docs/content-packs.md` §3。
- **生命周期/验证边界**：`_official` 拒绝安装/卸载；升级或内容变更使旧授权失效；草稿不原地改写基包、不自动启用；临时回放不写包/草稿/授权且新实例不可见；未接 UI/远端下载器/授权加载（Studio 写入的 `Packs/local/...` 运行时不会自动加载）；overworld 激活未验证；bundle 全量严格 Roslyn/L4–L5、草稿/回放专测与 Linux/CI/真机未做。

## 验证

```powershell
dotnet build src/AEAssist4 -c Debug -p:Platform=x64
dotnet test/AEAssist4.CombatRoutine.Tests/bin/x64/Release/AEAssist4.CombatRoutine.Tests.dll -class AEAssist4.CombatRoutine.Tests.Content.ContentPackResolutionTests -noColor
dotnet test/AEAssist4.CombatRoutine.Tests/bin/x64/Release/AEAssist4.CombatRoutine.Tests.dll -class AEAssist4.CombatRoutine.Tests.Content.ContentPackLifecycleTests -noColor
dotnet Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll validate-pack --pack data/packs/_official
dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll validate --level=all --pack data/packs/_official
```
