# 内容包（`Packs/_official`）与数据分发（Pack v2）

`data/packs/_official/` 是 AEAssist4 官方运行时内容真源：全局静态表、野外资产、副本机制脚本、3D 流程、流程脚本、策略、标点以及副本/职业时间轴全部物理位于官方内容包内。仓库源码路径为 `data/packs/_official/{pack.json,index/,global/,duties/}`，运行时只读位置为 `Packs/_official/`（开发布局 `Output/<Config>/Packs/_official/`；生产布局 `<installDir>/Packs/_official/` 或数据根 `Packs/_official/`）。

离线作者资产（`guides/`、`plans/`、`reports/`、`fights.json`/`fights.tsv`、`_bmr_drafts/`、`tools/` 与 `BASELINE-README.md`）位于 `acr/config/timelines/`，不参与运行时读取；构建只 staging 官方 `Packs/_official/`，发布包只携带 `Packs/_official/`。

## 1. 物理布局与三层 Merkle 索引

### 1.1 目录布局

```text
data/packs/
  AGENTS.md
  _official/                                   # 运行时 Packs/_official/；用户包同结构 Packs/<packId>/
    pack.json                                  # L0 轻量 Merkle 根（static=9, dutyIndexes=13, dutyBuckets=8）
    index/                                     # 确定性生成的三层索引树（由 DutyDataGen index 维护，294 文件）
      duties/
        <dutyKey>.index.json                   # L1 高难副本索引（13 份）
        bucket-<exp>.index.json                # L1 常规副本大版本桶（7 份：arr/hw/sb/shb/ew/dt/global）+ 官方专用 bucket-overworld
      timeline/
        <dutyKey>/<acrId>.shard.json           # L2 职业轴分片（273 份 = 13×21，折叠 1,576 份职业脚本）
    global/                                    # 全局静态表 + 官方野外资产（203 文件）
      i18n/game-dict.json                      # static: variant="timeline/game-dict", tableId="game-dict"
      duties/
        manifest.json                          # static: variant="duties/manifest", tableId="manifest"（430 条，包根相对路径）
        metadata.json                          # static: variant="duties/metadata", tableId="metadata"（430 副本五语元数据）
      deepdungeon/{floors,traps,trash-casts}.json
      quest-battles/{quest-flows,roleplay-ids}.json
      overworld/                               # 官方包专属索引资产（195 文件）
        overworld.json                         # static: variant="overworld/registry"（194 条野外/FATE/狩猎/任务/移除幻巧记录）
        scripts/<entryKey>/*.cs                # 194 组野外脚本（bucket-overworld）
    duties/                                    # 副本中心化资产目录（428 个目录，2,871 文件）
      <dutyKey>/                               # 与 global/duties/manifest.json 规范小写键一致
        scripts/*EncounterScript.cs            # 428 组（449 份 .cs）
        flow.json                              # 可选：76 份 3D 流程（DawnContent 76/76）
        flow-script.cs                         # 可选：2 份隔离流程脚本（d01sastasha, d26snowcloak）
        strategies.json                        # 可选：27 份 manifest 绑定攻略（每份 3 预设 = 81 条）
        waymarks.json                          # 可选：27 份 manifest 绑定标点（每份 3 预设 = 81 条）
        timeline/                              # 428 份预报，13 个高难副本另有时间轴
          encounter.json                       # schema v4 副本轴（id == dutyKey）
          forecast.json                        # forecast v1 预报（428 份，含 415 份纯脚本预报）
          jobs/<acrId>/                        # 每高难 21 个 ACR
            <dutyKey>.job.json                 # schema v4 职业轴（encounterId == dutyKey，平铺 scripts: ["P*.cs"]）
            P*.cs                              # 平铺阶段脚本（共 1,576 文件，零重名）
```

- **内容规模**：物理内容共 **3,074** 文件（`global/` 203 + `duties/` 2,871），全部纳入官方索引。2 条深宫末层无专属脚本条目（`deepdungeon_607` `T607/C218`、`deepdungeon_785` `T785/C549`）登记在 `global/duties/manifest.json` 与 `metadata.json`（各 430 条），磁盘无 `duties/<dutyKey>/` 目录。
- **规范命名**：全包满足 `dutyKey == encounterId == 目录名 == job 文件 stem`（如绝龙诗规范键为 `dsw2`）。
- **`global/duties/manifest.json` 路径口径**：全部使用**相对包根（bundle-relative）路径**且禁止 `..` 穿越——`dutiesFile: "global/duties/metadata.json"`、`strategiesFile: "duties/<dutyKey>/strategies.json"`、`waymarksFile: "duties/<dutyKey>/waymarks.json"`、`GetEffectiveScriptDirectory()` 返回 `duties/<dutyKey>/scripts`，与索引条目 `path` 字节一致。`DutyDataCatalog.LoadFromDirectory(packRoot)` 直接接收 `<packRoot>` 并在其下校验边界。`pack.json` 的 `version` 取值顺序为 `--version` > `global/duties/manifest.json` `dataVersion` > `"1.0.0"`。

### 1.2 三层 Merkle 索引结构与 10 种角色

索引树共 **295** 份生成文件（L0 `pack.json` + 294 份 `index/**`），覆盖 **1,585** 条逻辑条目，全部 `root = "bundle"`；职业阶段脚本折叠在 `jobAxis.files[{path,sha256,phaseIds}]` 中；`overworldScript` 角色与 `bucket-overworld` 仅限官方包 `_official`：

| 层级 | Schema / 版本 | 路径与 `_official` 规模 | 职责与 Merkle 承诺 |
|---|---|---|---|
| **L0 根** | `aeassist4-content-pack-v2` / `2` | `pack.json` | 顶层 `packId`/`origin`/`sourceId`/`version`/`priority` + `static[9]` + `dutyIndexes[13]` + `dutyBuckets[8]`；承载全部 L1 路径、SHA-256 与路由键，是整包的密码学根承诺 |
| **L1 高难副本索引** | `aeassist4-content-pack-duty-v2` / `2` | `index/duties/<dutyKey>.index.json`（13 份） | 13 个带时间轴高难副本（`dmad`/`dsw2`/`ex74`/`ex75`/`fru`/`m9s`–`m12s`/`tea`/`top`/`ucob`/`uwu`）：直属非 `jobAxis` 条目 `entries[]` + 21 个 L2 `jobShards[]` 描述符（含 L2 SHA-256） |
| **L1 分桶** | `aeassist4-content-pack-bucket-v2` / `2` | `index/duties/bucket-<exp>.index.json`（8 份） | 其余 415 个常规副本按 `metadata.json` `expansion` 确定性分桶（`arr`/`hw`/`sb`/`shb`/`ew`/`dt`/`global`）；外加官方专用 `overworld` 桶（194 条 `overworldScript`） |
| **L2 职业轴分片** | `aeassist4-content-pack-job-shard-v2` / `2` | `index/timeline/<dutyKey>/<acrId>.shard.json`（273 份） | 单 `(dutyKey, acrId)` 下的 `jobAxis` 条目，折叠 `files[{path,sha256,phaseIds}]` 共 1,576 份 `.cs` 脚本 |

同来源内唯一条目身份键为 `(dutyKey, role, variant)`，跨来源另含 `sourceId`。唯一允许的根别名为 `bundle`（包自身物理根）；`static` 路径须以 `global/` 开头（`global/overworld/overworld.json` 仅官方包），`overworldScript` 仅官方包允许且限 `global/overworld/scripts/<entryKey>`，其余 8 角色须以 `duties/<dutyKey>/` 开头：

| `role` | 逻辑条目数 | 物理文件数 | `dutyKey` | `variant` | 载体路径（`root = "bundle"`）与关联键 |
|---|---:|---:|---|---|---|
| `static` | 9 | 9 | `@global` | 表变体（含 `overworld/registry`） | `global/.../*.json`；携带 `tableId` |
| `encounterAxis` | 13 | 13 | `<dutyKey>` | `<encounterId>`（`_official` 中恒等于 `dutyKey`） | `duties/<dutyKey>/timeline/encounter.json`；`territoryId`/`cfcId`/`encounterId`/`phaseIds`/`branchTargets` |
| `encounterScript` | 428 | 449（`files[]`） | `<dutyKey>` | `"main"` | `duties/<dutyKey>/scripts`（目录）；`scriptDirectory`/`files[{path,sha256}]` + 聚合 `sha256` |
| `overworldScript` | 194 | 194（`files[]`） | `<entryKey>` | `"main"` | `global/overworld/scripts/<entryKey>`（目录，仅官方包 `bucket-overworld`）；`scriptDirectory`/`dataId`/`overworldCategory`/`maturity`/`files[{path,sha256}]` + 聚合 `sha256` |
| `jobAxis` | 273 | 273 + 1,576（`files[]`） | `<dutyKey>` | `<acrId>` | `duties/<dutyKey>/timeline/jobs/<acrId>/<dutyKey>.job.json`；`territoryId`/`encounterId`/`acrId`/`axisId`/`encounterHash`/`files[{path,sha256,phaseIds}]` |
| `forecast` | 428 | 428 | `<dutyKey>` | `<encounterId>` | `duties/<dutyKey>/timeline/forecast.json`；`encounterId`/`encounterHash` |
| `flow` | 76 | 76 | `<dutyKey>` | `"default"` | `duties/<dutyKey>/flow.json`；`territoryId`/`cfcId`/`scriptKey`/`scriptNodes[]` |
| `flowScript` | 2 | 2 | `<dutyKey>` | `<scriptKey>`（`1036_sastasha` / `1062_snowcloak`） | `duties/<dutyKey>/flow-script.cs`；`territoryId`/`scriptKey`/`scriptSteps[]`/`unknownStepResult` |
| `strategy` | 81 | 27（共享文件） | `<dutyKey>` | `<strategyId>` | `duties/<dutyKey>/strategies.json`；27 绑定副本 × 3 预设；`strategyId` |
| `waymark` | 81 | 27（共享文件） | `<dutyKey>` | `<strategyId>` | `duties/<dutyKey>/waymarks.json`；27 绑定副本 × 3 预设；`strategyId`/`mapId` |
| **合计** | **1,585** | **3,074** 索引文件 | | | 含官方 `global/overworld/` 195 文件 |

- **三分支哈希语义**（宿主/工具/打包/脚本统一口径）：
  1. `encounterScript` / `overworldScript`：`path` 为目录，`sha256` 为 `ComputeScriptGroupHash(files)`（按 `path` 序数排序后 `"{path}\0{sha256}\n"` 的 UTF-8 SHA-256），同时逐文件核验 `files[].sha256`。
  2. `jobAxis`：`path` 为 `.job.json` 文件，`sha256` 为该 `.job.json` **单文件字节 SHA-256**，同时逐文件核验折叠 `files[{path,sha256,phaseIds}]` 且其集合须与 `.job.json` `scripts[]` 严格闭合（零缺失、零孤儿 `.cs`）。
  3. 其余 7 个角色：`sha256` 为单文件字节 SHA-256，`files[]` 为空。
- **确定性序列化**：UTF-8 无 BOM、LF、2 空格缩进、结尾换行、固定字段顺序、序数排序、零时间戳/本机路径；先写临时目录全量自检，再原子替换并清理过期 `index/` 文件，最后原子更新 `pack.json`。连续运行 `index --pack` 产出字节完全一致。

## 2. 工具链与校验命令

### 2.1 `DutyDataGen`（索引生成、整包校验与资产校验）

```powershell
# 先从同一版本的副本轴与 ECS 脚本生成预报
dotnet Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll derive-forecasts --pack data/packs/_official

# 1. 重建 Pack v2 三层索引（枚举 global/ + duties/；全部 root=bundle；--if-stale 仅在内容/索引漂移或缺失时重写）
dotnet Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll index --pack data/packs/_official --if-stale

# 2. 宿主侧整包 Merkle 索引与交叉引用校验（L0 -> L1 -> L2 -> 全部叶文件）
dotnet Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll validate-pack --pack data/packs/_official

# 3. 细粒度数据资产与 Roslyn 脚本安全/实例化校验（规范参数为包根；传入 <packRoot>/duties 自动归一到包根）
dotnet Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll validate --data data/packs/_official
```

- `index --pack`：`flow-script.cs` 的 `scriptKey` 从源码 `ScriptKey` 属性解析并与同目录 `flow.json` 的 `Script` 节点交叉核验；官方包 `_official` 将 `global/overworld/` 以 `static:overworld/registry` + 专用分桶 `bucket-overworld` 纳入索引，第三方包禁止索引 `global/overworld/`，离线作者资产不入索引；可选 `--if-stale`（仅在缺失 `pack.json`/`index/` 或与磁盘内容生成的确定性索引不一致时原子重写，否则零写入保留 mtime）、`--pack-id`、`--origin`、`--source-id`、`--version`、`--priority`。
- `validate-pack --pack`：退出码 `0`（通过）/`1`（校验失败）/`2`（参数或输入错误）；校验 schema v2、唯一根别名 `bundle`、路径前缀与符号链接/重解析点/Windows 设备名/ADS 逃逸、L0→L1→L2 Merkle 哈希与描述符一致性、三分支内容哈希、重复键/同源冲突、flow ↔ flowScript 闭合、jobAxis ↔ encounterAxis `encounterHash` 与 `files[].phaseIds` ⊆ `encounterAxis.phaseIds`、forecast 绑定及非官方包 overworld 拒绝（`OVERWORLD_NOT_INDEXABLE`）。
- 零 `.NET` 独立哈希检查：`node tools/check-pack-hashes.mjs` 独立遍历 L0 → L1 → L2 并按三分支哈希规则核验全部叶文件；对构建前尚未生成索引的源目录可传 `--allow-unindexed-source`（仅在 `pack.json` 缺失且 `duties/`/`global/` 存在时跳过，`pack.json` 存在时仍严格校验）。

`derive-forecasts` 读取 `scripts/*.cs` 与同目录树的 `timeline/encounter.json`。`--check` 只读检查缺失、陈旧及失去脚本来源的派生文件。删除最后一份脚本时需要同时处理原派生文件。工具保留没有 `liveCasts` 的手写注解。生成后运行 `index` 更新叶文件与上层索引，再运行 `validate-pack`。

有副本轴的 13 份预报绑定 `TimelineScheduleHash.Of`。其余 415 份绑定 `ecs-<dutyKey>` 和 `liveCasts.contentHash` 前 16 位，`coverage`、`windows` 为空。两类派生文件都用 `liveCasts.contentHash` 记录四个分类集合（`cast`/`area`/`damage`/`knockback`）的规范 SHA-256。读条分类与降级规则见 [预报契约](contracts/fight-schedule.md)。

### 2.2 `Timeline.Validator validate --pack`

```powershell
dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll validate --level=all --pack data/packs/_official
```

`--pack` 与 `--encounter`/`--job`/`--file` 互斥（同时传入返回退出码 2）。分层校验范围：

- **PACK/L1**：Pack v2 L0/L1/L2 结构、Merkle 哈希、角色键、唯一根别名 `bundle`、路径安全与重解析点、三分支哈希、重复/同源冲突与非官方 overworld 拒绝。
- **PACK/L2**：flow ↔ flowScript 步骤与超时/失败语义、`jobAxis.files[].phaseIds` ⊆ 绑定 `encounterAxis` 阶段图、forecast v1 绑定、副本轴 L1/L2（含同目录 `forecast.json` 伴随校验）。
- **PACK/L3**：`jobAxis` ↔ 实际 `encounterAxis`/`encounterHash`（`TimelineScheduleHash.Of`）、`jobAxis.files[]` ↔ `.job.json` `scripts[]` 闭合、flow ↔ flowScript、forecast 三方一致、strategy/waymark 与 `global/duties/manifest.json`、static 表（含 `global/i18n/game-dict.json`）。
- **边界**：`--pack` 对每个 `jobAxis` 跑 L1 结构/脚本引用/哈希检查，不编译 1,576 份职业脚本、不跑 job L2/L3/L4/L5；完整 L1–L5 使用逐轴 `validate --level=all --encounter duties/<dutyKey>/timeline/encounter.json --job duties/<dutyKey>/timeline/jobs/<acrId>/<dutyKey>.job.json`（L5 由 `TimelineL5Simulator` 在临时目录 staging 完整 Pack v2 临时包）。

## 3. 宿主解析与三层惰性加载

`src/AEAssist4.ContentPacks/` 提供零 Dalamud 依赖的 Pack v2 模型、路径、解析与校验。宿主、DutyDataGen、CombatReplay、Studio 和 Timeline.Validator 引用同一程序集。宿主的 `src/AEAssist4/Modules/ContentPacks/` 处理定位、安装、授权、来源选择和界面。两处共用 `AEAssist4.ContentPacks` 命名空间。

发布工具通过 `ContentPackValidator.ValidateForDistribution` 校验预报。有副本轴时，同一来源、同一副本内的 `encounterId`、实际时间轴摘要及引用的阶段都必须匹配。纯脚本预报只绑定脚本组。宿主仍支持单独安装的手写预报，在选择对应轴时核对绑定。职业轴 JSON 的根节点必须是对象。

| 文件/类型 | 职责 |
|---|---|
| `ContentPackRoots` | 唯一根别名 `bundle` → `BundleRoot`（包根）；提供 `IndexRoot`/`GlobalRoot`/`DutiesRoot`/`OverworldRegistryPath` 物理路径辅助；`FromRepository(repoRoot)` → `data/packs/_official` |
| `ContentPackModels` | 10 角色常量 `ContentPackRoles`、条目 `ContentPackEntry`、折叠文件 `ContentPackFile(Path, Sha256, PhaseIds?)`、三层描述符 `ContentPackDutyIndexDescriptor` / `ContentPackBucketDescriptor` / `ContentPackJobShardDescriptor`、`ContentPackValidationMode`（`Full`/`IndexOnly`）与 `ContentPackResolutionKind`（仅 `Pack`/`NotFound`） |
| `ContentPackPathPolicy` | 路径前缀策略（`static` 限 `global/`，仅官方包允许 `global/overworld/overworld.json`；`overworldScript` 仅官方包允许且限 `global/overworld/scripts/<entryKey>`；其余角色限 `duties/<dutyKey>/`；拒绝 `index/`、`pack.json`、`shards/`、`timeline/`）、词法与符号链接边界检查、三分支哈希辅助与保留 `packId` 校验 |
| `ContentPackValidator` | 宿主与工具共用 L0/L1/L2 校验：`Full`（默认）校验整树与全量磁盘文件哈希；`IndexOnly` 仅校验 L0 `pack.json` 词法边界与静态表声明，0 个 L1/L2 读盘 |
| `ContentPackResolver` | 三层惰性解析器与观测计数器：`DeclaredDutyIndexCount`/`LoadedDutyIndexCount`、`DeclaredBucketCount`/`LoadedBucketCount`、`DeclaredJobShardCount`/`LoadedJobShardCount` 及汇总 `DeclaredShardCount`/`LoadedShardCount`；查询时按需验证并加载命中 L1/L2，同时复核磁盘路径与 SHA-256；整包原子、多来源 `ambiguous-sources`、`removed_*` 恒 `NotFound("overworld-removed")`、错误角色/非官方野外键恒 `NotFound("overworld-legacy-only")` |
| `ContentPackLocator` | 运行期以 `IndexOnly` 缓存 `pack.json`；`TryCreate(packPath)` / `TryCreate(primary, secondary)` 接受包目录、`Packs` 根、运行时根或 `global/`/`duties/`/`index/` 任意子目录（按 `pack.json` 存在判定）；`TryResolvePackRootFromPack`（及兼容别名 `TryResolveDutiesRootFromPack`）核验 static `duties/manifest` + `duties/metadata` 同根有效并返回 `<packRoot>` |
| `ContentPackLifecycleModels` / `ContentPackLifecycleService` | 受管包安装/更新/卸载原子替换与回滚、按 64 位 `ContentId` 显式角色授权（`schemaVersion=2`，绑定 `packId + version + SHA256(pack.json) + roles[]`，`jobAxisScripts` 与 `jobAxis` 独立授权）、本地稿（含显式 `RebaseLocalDraft` 与 `DeleteLocalDraft`）、会话级临时回放覆写 |
| `ContentPackRuntimeService` / `CharacterIdentityService` | `IContentPackRuntime` 统一懒加载运行时服务与不可变快照（`source-selections.json` 持久化显式来源选择、损坏 fail-closed 备份；非框架线程 `StateChanged` 经 `FrameworkDispatcher.Post` 切回框架线程）；`CharacterIdentityService`（`UpdatePriorities.ContentPackCharacterSync = 13`）零分配同步登录态与 `ContentId` |
| `ContentPackArchiveExtractor` | ZIP 安全解压器（条目 ≤8192、单文件 ≤16 MB、总 ≤256 MB、逐条目路径校验、拒绝符号链接 `0xA000` 与大小写重名、验证 Pack v2 `aeassist4-content-pack-v2` 根 `pack.json`） |
| `ContentPackRemoteModels` / `IContentPackInstallService` / `ContentPackInstallService` | 本地 `.zip`/目录导入与 HTTPS-only 远程 `aeassist4-pack-index-v1` 索引/归档安装更新器（首跳与重定向 SSRF 防护、流式 SHA-256、独立 `sources.json` 追踪、有界 2s 关闭排空） |
| `UI/ContentPacksViewModel` / `UI/ContentPacksPanel` | 内容包管理纯逻辑视图模型与浮岛面板（嵌入 `系统与数据 → 内容包` / `SystemDataModule.TabContentPacks`） |

`ContentPackInstallService` 同时识别 `pack-index.json` 与 [亲信仓库清单](contracts/trust-repository-v1.md)。`TrustRepositoryManifestAdapter` 保留 v1 解析和流程语义。下载、重定向、请求鉴权与受限解压复用 `RepositoryTransport`、`ContentPackArchiveExtractor`。`RepositorySourceArbiter` 按自定义目录、已授权内容包、已启用亲信仓库、官方包的顺序解析流程与脚本，脚本键限定到副本。

同一已配置索引的刷新和更新检查共用进行中的请求。移除仓库不卸载已安装的包，仍可通过已记录的索引检查更新。只有匹配原索引地址与来源标识的仓库行能更新、管理授权和卸载。搜索隐藏包时一并关闭它的授权面板，来源核对仍使用全部安装记录。

旧配置中若普通索引和亲信仓库共用地址，内容包页优先显示普通索引，移除它后再显示亲信仓库。副本流程页始终只操作亲信仓库。新配置拒绝重复地址。

### 3.1 `ContentPackResolver` 惰性加载契约与核心 API

在运行期 `IndexOnly` 模式下：
- **启动**：仅解析 L0 `pack.json`，`LoadedDutyIndexCount = 0`、`LoadedBucketCount = 0`、`LoadedJobShardCount = 0`。
- **高难单本开打**（如 M10S + `ai.bard`）：L0 命中 `dutyIndexes[m10s]` 加载 1 份 L1 → `TryResolveJobAxis("m10s", "ai.bard")` / `GetJobAxes("ai.bard", 1323)` 加载 1 份 L2，其余高难与职业分片不读取。
- **常规副本进本**（如 Sastasha `territoryId=1036`）：`TryResolveFlowByTerritory(1036)` 仅按 L0 `dutyBuckets[]` 命中 `bucket-arr`（1 份 L1，0 份 L2）；进入主城/非流程区时 0 份 L1 加载。

核心公开 API：
- `TryResolve(dutyKey, role, variant, out resolution)`（含 2 参与 `sourceId` 重载；L0 过滤最多加载 1 份 L1，仅 `role == jobAxis` 额外加载 1 份 L2）
- `TryResolveEncounterAxis(encounterId, out resolution, sourceId?)` / `GetEncounterAxes(territoryId)`
- `TryResolveJobAxis(encounterId, acrId, out resolution, sourceId?)` / `GetJobAxes(acrId, territoryId)`
- `TryResolveJobScriptByRelativePath(relativePath, out resolution)`（从折叠 `jobAxis.files[]` 解析并复核 `.cs` 存在与 SHA-256，按路径提示最多加载 1 L1 + 1 L2）
- `TryResolveFlowByTerritory(uint territoryId, out resolution, sourceId?)` / `TryResolveFlowByConditionId(uint cfcId, out resolution, sourceId?)`
- `TryResolveFlowScript(string scriptKey, out resolution, sourceId?)` 与 `TryResolveFlowScript(string scriptKey, string? dutyKey, uint territoryId, out resolution, sourceId?)`
- `GetEntriesByRole(string role)`（仅实例化声明了该 `role` 的 L1 索引/分桶；例如 `GetEntriesByRole("flow")` 加载 0 份 L2 分片并跳过 `bucket-global`/`bucket-overworld`）
- `TryResolveEntryFiles` / `ResolveAll` / `EnsureAllShardsLoaded`

### 3.2 运行期路径（`RuntimePathLayout`）

`RuntimePathLayout` 统一解析 Packs 布局：`PacksDirectory`（用户可写 `Packs/`）、`BundledPacksDirectory`（只读内置 `Packs/`，开发布局可为 `null`）、`OfficialPackDirectory`（优先内置 `Packs/_official` 且存在 `pack.json`，否则用户 `Packs/_official`）、`LocalPackDirectory`（`Packs/local`）、`OfficialGlobalDirectory`（`<OfficialPackDirectory>/global`）、`OfficialDutiesDirectory`（`<OfficialPackDirectory>/duties`）、`LocalDutiesDirectory`（`Packs/local/duties`）。

### 3.3 运行时消费点与边界

| 消费点 | Pack v2 当前行为 |
|---|---|
| `EncounterTimelineLoader` | 经 `IContentPackRuntime` 解析官方内容包 `Packs/_official` 及当前角色已授权的受管包/本地稿（`duties/<dutyKey>/timeline/`）：按 `acrId`/`territoryId` 查询 `jobAxis` 候选与未被职业轴覆盖的独立 `encounterAxis` 候选；标题取自文档、兼容内部来源键 `_baseline`；折叠脚本经 `jobAxisScripts` 授权与路径哈希校验后编译缓存于用户 `Packs/.cache`。`TimelineSessionCoordinator.EffectiveTimelinesDirectory = OfficialPackDirectory`、`EffectiveBundledTimelinesDirectory = null` |
| `EncounterHost` | 经 `IContentPackRuntime` 解析官方包与已授权叠加包；`Mechanics.CustomDutiesDirectory` 非空时完全替代。`DutyDataCatalog.LoadFromDirectory(packRoot)` 从包根读取 `global/duties/manifest.json`、`global/duties/metadata.json` 与 `global/overworld/overworld.json`；机制脚本、策略、标点与深宫表经条目解析并复核哈希；`overworldScript` 仅从受信任官方包解析 |
| `DutyFlowService` | **单图惰性加载**：按四层优先级解析（自定义目录 > `IContentPackRuntime` 已授权内容包叠加层 > `DutyFlowRepos/` 已启用第三方配置包 > 官方包 `Packs/_official`）；官方侧仅调用 `TryResolveFlowByTerritory` / `TryResolveFlowByConditionId` / `TryResolve(dutyKey, "flow", "default")` 读取单份 `flow.json`（≤1 份 L1 分桶、0 份 L2 分片）；`AutoByLevel` 或刷新全目录时按需 `EnsureFullCatalogForAutoLevel()`（经 `GetEntriesByRole("flow")` 加载 0 份 L2） |
| `DutyFlowScriptHost` | 按 `_scriptsDirectoryOverride` > `IContentPackRuntime` 已授权叠加层 > `DutyFlowRepos/` 第三方配置包 > 官方包 `TryResolveFlowScript` 解析；`CustomDutiesDirectory` 非空时仅查自定义目录；缓存写 `Packs/.cache/flow-scripts` |
| `DutyFlowRecorder` | 支持经 `DutyFlowValidator.Validate` 原子落盘至 `StudioWorkspace/recordings/duties/flows/` 或指定目录，亦支持 Pack v2 路径 `Packs/local/duties/<dutyKey>/flow.json` 与 `recording.json` |
| `CombatReplay` | 显式包目录经 `TryResolvePackRootFromPack` 解析 `<packRoot>` 并读取 `global/duties/manifest.json`；`WaymarkLibrary` 扫描 `<packRoot>/duties/*/waymarks.json`（CLI 兼容 `dsr` → `dsw2` 别名） |

- **overworld 边界**：195 份野外文件物理位于 `Packs/_official/global/overworld/`，以官方专属 `static:overworld/registry` 与 `index/duties/bucket-overworld.index.json`（194 条 `overworldScript`）索引；`ContentPackResolver` 按需加载 `bucket-overworld`，对 `removed_*` 恒返回 `NotFound("overworld-removed")`，对错误角色/非官方包恒拒绝。运行时由 `EncounterHost` 按 `EnableOverworldEncounters`、`PreferBuiltInHunts`（内置 `HuntEncounterModule` 默认优先）与 `OverworldMaturity`（默认 `VerifiedOnly`）门控激活并支持 5s 滞回卸载。
- **用户包边界**：运行时经 `IContentPackRuntime` 加载 `_official` 官方包及当前角色（`ContentId`）显式授权的受管包/Active 本地稿（显式来源选择持久化于 `source-selections.json`），并提供 `系统与数据 → 内容包` 管理界面与 `ContentPackInstallService`。`TimelineDeployer` 写入的 `Packs/local/duties/<dutyKey>/timeline/` 未经角色显式授权时不会自动加载。

## 4. 受管包生命周期、安装更新器与管理界面

`ContentPackLifecycleService(packsRoot, officialPackDirectory?)` 与 `ContentPackInstallService` 目录布局 `<packsRoot>/<packId>/{pack.json,index/,global/,duties/}`、`local/<draftId>/`、`authorizations.json`、`source-selections.json`、`sources.json`、`.staging/`、`.backups/`、`.trash/`、`.downloads/`：

- **安装/更新/卸载**：本地 `.zip`/目录导入前由 `ContentPackArchiveExtractor` 安全解压并核验 `aeassist4-content-pack-v2` 根 `pack.json`（失败时先释放流再清理目标目录）；安装前在 `.staging/` 跑 `ContentPackValidationMode.Full` 全树验证（L0→L1→L2→叶文件），原子替换并支持失败回滚；卸载保留 `local/` 本地稿（状态降为 `Disabled`）；`_official` 只读拒绝安装/卸载。
- **远程安装与更新（`ContentPackInstallService`）**：支持 `aeassist4-pack-index-v1` 远程索引与 HTTPS-only 归档下载（手动重定向最多 5 跳；首跳与重定向均拒绝 HTTP 降级、`localhost`/回环/私网/链路本地/ULA/IPv4-mapped IPv6，流式校验 SHA-256，并核对索引与归档的包名和版本）。更新按仓库 URL 和 `sourceId` 匹配已安装来源，拒绝同一索引内重复标识。独立 `sources.json` 追踪 ETag 与 `LastCheckedUtc`，仅在有对应索引缓存时使用条件请求。关闭时最多等待 2 秒。
- **显式角色授权**：`AuthorizePack(packId, roles, characterContentId)` 绑定 `characterContentId + packId + version + SHA256(pack.json) + roles[]`（`authorizations.json` `schemaVersion=2`，登出或损坏 fail-closed）；Pack v2 中 `jobAxis.files[]` 的折叠阶段 C# 脚本须额外显式授权 `ContentPackAuthorizationScopes.JobAxisScripts`（`jobAxisScripts`），与 `jobAxis` JSON 数据授权相互独立；`overworldScript` 仅限官方包 `_official`，不作为第三方授权项。因 L0 `pack.json` 是 Merkle 根，包内任意文件或索引变动均自动使旧授权失效。
- **本地稿、显式 Rebase 与临时回放覆写**：`SaveLocalDraft(basePackId, draftId, "bundle", relativePath, content)` 仅接受基包已索引的 `global/...` 或 `duties/...` 路径（拒绝 `index/`、`pack.json`、`global/overworld/`），基包变化拒绝保存且不静默 rebase；支持显式 `RebaseLocalDraft`（校验目标文件存在并清空该稿在所有角色上的旧授权）与 `DeleteLocalDraft`；`SetTemporaryReplayOverride` 仅存实例内存与 `%TEMP%`，`Dispose` 清理。
- **浮岛管理界面（`系统与数据 → 内容包`）**：`SystemDataModule.TabContentPacks = 2` 内嵌 `ContentPacksPanel`（纯逻辑 `ContentPacksViewModel` 驱动），支持已安装包/本地稿/冲突与生效来源三子页签、官方只读置顶且不触发 L1/L2 全量读盘、登出禁用授权开关、脚本角色警示与 `jobAxisScripts` 独立提示、显式冲突来源选择（`source-selections.json`）与临时回放覆写横幅；机制避险与副本流程页提供快捷跳转入口。

## 5. Studio 与 Deployer（Pack v2 布局）

- **运行路径指针**：`{DataRoot}/Tools/runtime-paths.json`（`schemaVersion=2`）包含 `installDir`、`dataRootDir`、`packsDir`、`bundledPacksDir`、`bundledAcrDir`、`acrDir`、`logDir`（由宿主 `StudioToolsService` 运行时写入）。
- **`TimelineDeployer`**（`deploy --packs-dir <dir> --pack-id <id>`，默认 `local`，`_official` 只读拒绝）：
  - 副本轴：`<packsDir>/<packId>/duties/<dutyKey>/timeline/encounter.json`
  - 职业轴：`<packsDir>/<packId>/duties/<dutyKey>/timeline/jobs/<acrId>/<dutyKey>.job.json`
  - 阶段脚本：平铺写入 `<packsDir>/<packId>/duties/<dutyKey>/timeline/jobs/<acrId>/<fileName>.cs`（覆盖前 `.bak.<timestamp>` 备份）。
- **Timeline Studio**（`AEAssist4.Timeline.Validator/Studio/`，`studio --packs-dir <dir> --bundled-packs-dir <dir>`）：
  - `StudioPackLayout` 发现 `<packsRoot>/<packId>/duties/*/timeline/encounter.json` 与 `duties/*/timeline/jobs/*/*.job.json`；
  - 词典读取 `<packsRoot>/_official/global/i18n/game-dict.json`（及用户包同路径、内嵌回退）；
  - `StudioWorkspaceDiscovery` 从 `global/duties/metadata.json` 推导难度分类并按 `<jobDir>/../../encounter.json` 自动配对；`StudioPathGuard` 允许 `encounter.json` 及 `jobDir` 下平铺 `*.cs`；`BundledPacksDir` 与 `_official` 只读（原位保存返回 403 `STUDIO-READONLY-PACK`）。
- **DutyFlow / Mechanics Studio**（`tools/AEAssist4.Studio/`，`--packs-dir`、`--bundled-packs-dir`、`--pack-id` 默认 `local`）：
  - `StudioWorkspace` 从 `(OfficialPackDirectory, UserPackDirectory)` 加载 `DutyDataCatalog`（`global/duties/{manifest,metadata}.json`），从 `duties/*/flow.json` 加载 `DutyFlowCatalog`；
  - 保存写 `<Packs>/<PackId>/duties/<dutyKey>/flow.json`，`OverridesDirectory` 位于 `<UserPackDirectory>/overrides`。

## 6. 构建、发布、增量路由与门禁

### 6.1 开发 staging 与发布打包

- **`tools/stage-dev-timelines.ps1`**（`build-release.bat` 统一调用，确保先构建 `AEAssist4.DutyDataGen` 并传 `-GenerateIndex`）：将 `data/packs/_official/`（仅强要求源目录存在 `duties/` 与 `global/`）镜像到 `Output/<Config>/Packs/_official/`；当传入 `-GenerateIndex` 或源目录缺少 `pack.json` 时，自动对 staging 目录运行 `DutyDataGen index --pack <PackDestination> --if-stale`（优先使用 `Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll`，缺失时回退 `dotnet run`），最后遍历校验 L0→L1→L2 索引。
  - 当源目录缺少 `pack.json` 时，镜像会保留目标端已生成的 `pack.json` 与 `index/`，以便内容未变时 `--if-stale` 直接命中零写入并保留 mtime。
  - 优先使用 `robocopy`。在缺少该命令的环境中，脚本使用 .NET 复制整个官方包，跳过 `.cache/` 和 `*.tmp-*` 文件，复制完成后替换旧包，其他内容包保持不变。
  - 工作区和临时目录可经过符号链接或目录联接；脚本解析实际路径后校验源目录与目标目录不重叠。
- **`tools/package-dalamud-release.ps1`**：要求 `Packs/_official/{pack.json,index,global,duties}` 存在，打包前先调用 `node tools/check-pack-hashes.mjs --pack <PacksOfficialSrcDir>` 校验已 staging 的 Merkle 索引，打包扁平 `AEAssist4.zip` 仅含 `Packs/_official/`（拒绝草稿、缓存与非法前缀），并对 ZIP 执行完整 L0→L1→L2 readback（核验全部逻辑条目、三分支哈希与全部折叠职业脚本）。
- **`tools/package-timeline-skills.ps1` / `tools/package-studio-tools.ps1`**：smoke 基准路径为 `data/packs/_official/duties/{uwu,m10s}/timeline/{encounter.json,jobs/<acrId>/<dutyKey>.job.json}`，执行 `parse-job` + 逐轴 L1–L5 + `validate --level=all --pack data/packs/_official` + `verify-acr` + 两个 Studio 的 HTTP 200 自检（`--packs-dir` + `--bundled-packs-dir`）。
- **`tools/sync-timeline-i18n-dict.mjs`**：输出 `data/packs/_official/global/i18n/game-dict.json`，扫描 `data/packs/_official/duties/*/timeline/encounter.json`，核对 `pack.json` `static[]` 中 `timeline/game-dict` 条目；Validator `.csproj` 同步内嵌该路径。

### 6.2 增量路由与 CI

`linux-headless.yml` 根据 PR 路径运行整包校验。官方包、生成器、预报和场地解析等相关变动还会检查派生文件是否最新、路点静态体检及场地变化覆盖。

`NavigationAndTopologyAuditTests` 按严重程度、副本、区域和具体节点或脚本组件，对照 `test/AEAssist4.DutyDataGen.Tests/Fixtures/navigation-findings.txt`。新增异常会令检查失败。修复后同步删除对应记录，避免原问题再次出现。原有零容忍规则和总量上限仍然生效。

`check-mapeffects` 对比 `test/AEAssist4.DutyDataGen.Tests/Fixtures/map-effect-coverage.json` 中各副本、阶段与场地编号的缺口，新增缺口会使检查失败。只有动态处理、无法静态确认编号的阶段标为 `UnverifiedCoverage`，已有记录允许保留。失去已明确覆盖的编号或删除原有动态处理也会失败。客户端数据更新后，用本机 `audit-mapeffects --coverage-out <新文件>` 重新提取范围，逐项核对后更新夹具。

- **`verify.ps1` / `verify.mjs`**：
  - `data/packs/**` 触发 `DutyDataGen validate-pack --pack data/packs/_official` 与 `Timeline.Validator validate --level=all --pack data/packs/_official`；
  - `global/duties/**` 或 `duties/<dutyKey>/**`（排除 `duties/<dutyKey>/timeline/**`）触发 `DutyDataGen validate --data data/packs/_official`（按受影响 `--duty` 或全量过滤）；
  - `duties/<dutyKey>/timeline/encounter.json`、`jobs/<acrId>/<dutyKey>.job.json` 与 `forecast.json` 触发逐文件 L1/L2 与伴随校验；
  - `acr/config/timelines/{tools,plans}/**` 触发工具单测、sync-overrides 与 `audit_pos_matrix --slug m10s`；`test-verify-routes.mjs` 校验双脚本路由同构。
- **`tools/gate/gate-run.ps1` 与 CI**：`content-pack-only` / `timeline-only` / `acr|all` 均执行 `DutyDataGen validate-pack --pack data/packs/_official`、`DutyDataGen validate --data data/packs/_official --strict-warnings` 与 `Timeline.Validator validate --level=all --pack data/packs/_official`（构建/staging 期索引由 `stage-dev-timelines.ps1 -GenerateIndex` / `DutyDataGen index --pack <dir> --if-stale` 增量维护，源码未提交 `pack.json` 时可用 `check-pack-hashes.mjs --allow-unindexed-source`）；`.github/workflows/linux-headless.yml` 另在 .NET 构建前先跑零 `.NET` 依赖的 `node tools/check-pack-hashes.mjs`。

## 7. 常用命令

```powershell
# 重建 Pack v2 三层 Merkle 索引（读取 global/ + duties/；全部 root=bundle；--if-stale 仅在漂移或缺失时重写）
dotnet Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll index --pack data/packs/_official --if-stale

# 宿主侧整包 Merkle 索引校验 & 零 .NET 哈希校验（未索引源目录可加 --allow-unindexed-source）
dotnet Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll validate-pack --pack data/packs/_official
node tools/check-pack-hashes.mjs

# 细粒度副本资产与 Roslyn 脚本校验（规范参数为包根）
dotnet Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll validate --data data/packs/_official

# ACR 侧 pack 分层校验（L1–L3 + forecast/轴绑定；不编译 1,576 份职业脚本）
dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll validate --level=all --pack data/packs/_official

# 逐轴完整 L1–L5（Pack v2 路径）
dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll validate --level=all --encounter data/packs/_official/duties/m10s/timeline/encounter.json --job data/packs/_official/duties/m10s/timeline/jobs/ai.sam/m10s.job.json --acr-dir Output/Release/ACR

# 开发 staging（仅输出 Packs/_official；-GenerateIndex 触发 --if-stale 构建期索引生成）
powershell -NoProfile -ExecutionPolicy Bypass -File tools/stage-dev-timelines.ps1 -Configuration Release -GenerateIndex

# Linux (PowerShell 7)
pwsh -NoProfile -File tools/stage-dev-timelines.ps1 -Configuration Release

# Studio 部署到用户内容包（写入 <packsDir>/<packId>/duties/<dutyKey>/timeline/...；_official 只读）
dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll deploy --packs-dir <packsDir> --pack-id local --encounter <enc> --job <job>
```
