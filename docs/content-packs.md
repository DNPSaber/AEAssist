# 内容包（`Packs/_official`）与数据分发

`data/packs/_official/` 是 AEAssist4 唯一的运行时内容真源：副本轴、职业轴、脚本、流程、策略、标点、静态表与野外脚本全部物理位于官方内容包内，仓库源码路径为 `data/packs/_official/{pack.json,duties/,timeline/}`，运行时只读位置为 `Packs/_official/`（开发 `Output/<Config>/Packs/_official/`；生产 `<installDir>/Packs/_official/` 或数据根 `Packs/_official/`）。旧的 `data/duties/`、`acr/config/timelines/_baseline/` 运行时根已删除，不再存在旧根回退、`LegacyFallback` 或旧 `duties`/`timeline` 根别名。

离线作者资产（`guides/`、`plans/`、`reports/`、`fights.json`/`fights.tsv`、`_bmr_drafts/`、`tools/` 与 `BASELINE-README.md`）保留在 `acr/config/timelines/`，不参与运行时读取；构建只 staging 官方 `Packs/_official`，发布包只带 `Packs/_official/`。

## 1. 包布局与索引 `pack.json`

### 1.1 目录布局

```text
data/packs/
  AGENTS.md
  _official/
    pack.json                     # 轻量根索引（73,635 B：177 条根条目 + 14 条 shards[] 路由描述符）
    shards/
      duties/encounter-scripts.shard.json  # 420 条 encounterScript（240,144 B）
      timeline/<dutyKey>.shard.json        # 13 份高难时间轴分片（jobAxis/jobScript/forecast，39–112 KB/份）
    duties/
      manifest.json  metadata/  overworld/{overworld.json, scripts/*.cs}  deepdungeon/  quest-battles/
      strategies/*.strategies.json  waymarks/*.waymarks.json
      flows/*.flow.json  scripts/<key>/*EncounterScript.cs  flow-scripts/<scriptKey>.cs
    timeline/
      timeline-repo.json          # 仅版本/展示元数据（非 v1 仓库安装清单）
      encounters/<savage|extreme|ultimate>/<slug>.encounter.json
      jobs/<savage|extreme|ultimate>/<acrId>/<slug>.job.json
      jobs/<savage|extreme|ultimate>/<acrId>/scripts/<slug>/P*.cs
      i18n/game-dict.json
```

- 文件规模：`duties/` 795 文件、`timeline/` 1864 文件。`duties/overworld/` 195 文件（`overworld.json` + 194 个野外 `.cs`）已物理迁移，但 **overworld 不入索引**（见 §3.2）。
- 其他内容包位于用户可写 `Packs/<packId>/`（远端受管包/本地稿；`ContentPackLifecycleService` 可测试核心，运行时与 UI 尚未接入，见 §4/§7）。官方包 `_official` 只读，`packId` 保留 `_official`/`local` 等名称。
- 作者资产不随包发布：`acr/config/timelines/{guides,plans,reports,fights.json,fights.tsv,_bmr_drafts,tools}` 与 `acr/config/timelines/BASELINE-README.md`；`_bmr_drafts` 仍在 `acr/config/timelines/_bmr_drafts`（不进入索引/发布包），旧 `_baseline` 目录已删除。

### 1.2 顶层字段与条目

| 字段 | 当前值与语义 |
|---|---|
| `schema` / `schemaVersion` | `aeassist4-content-pack-v1` / `1`；其他版本拒绝 |
| `packId` | `_official`；`_official` 仅官方保留且只读（唯一允许下划线开头），`local` 等为保留/用户包 id |
| `origin` | `official`；`managed`/`local` 为受管包与本地稿保留来源 |
| `sourceId` | `_official`；条目也带 `sourceId`，跨来源身份包含来源，来源不是优先级 |
| `version` / `priority` | `1.0.0`（`index` 读取 `timeline/timeline-repo.json` 版本）/ `0`；`priority` 仅同来源展示提示 |
| `shards[]` | 14 条分片路由描述符（可选数组；官方包固定产出）：含 `id`、`path`（`shards/...`）、`sha256`、`entryCount`、`roles[]`，以及可选路由键 `dutyKeys[]`、`territoryIds[]`、`encounterIds[]`、`acrIds[]`；对应分片文件 schema 为 `aeassist4-content-pack-shard-v1` / `1` |
| `entries[]` | 根索引 177 条轻量启动/路由条目（`static`/`encounterAxis`/`flow`/`flowScript`/`strategy`/`waymark`）；连同 14 个分片共 **2446** 条，**全部 `root=bundle`**，`path` 为相对包根的 `duties/...` 或 `timeline/...`；按 `(dutyKey, role, variant, root, path)` 序数排序 |

条目唯一键是 `(dutyKey, role, variant)`（同一来源内），跨仓库身份另含 `sourceId`。公共字段：`dutyKey`、`role`、`variant`、`root`（唯一允许 `bundle`）、`path`、`sha256`、`sourceId`；角色关联键按需携带：

| `role` | 数量 | `variant` | 关联键/载体（均在包根下） |
|---|---:|---|---|
| `encounterAxis` | 13 | `encounterId`（`dsr` 的规范 `dutyKey` 为 `dsw2`，`variant`/`encounterId` 保留 `dsr`） | `territoryId`、`cfcId`、`encounterId`、`phaseIds`、`branchTargets`；`timeline/encounters/.../*.encounter.json` |
| `encounterScript` | 420 | 脚本组（如 `main`） | `scriptDirectory`、`files[]`（多文件编译组逐文件路径/哈希 + 聚合 `sha256`）；`duties/scripts/...` |
| `jobAxis` | 273 | `acrId` | `encounterId`、`acrId`、`territoryId`、`axisId`、`encounterHash`、`scripts[]`；`timeline/jobs/.../*.job.json` |
| `jobScript` | 1576 | `acrId/脚本组` | `acrId`、`phaseIds`、`scripts[]`/`scriptNodes[]`（含超时）；`timeline/jobs/.../scripts/...` |
| `flow` | 76 | 流程键 `default` | `territoryId`、`cfcId`、`scriptSteps[]`/脚本节点；`duties/flows/*.flow.json` |
| `flowScript` | 2 | `scriptKey`（`1062_snowcloak`/`1036_sastasha`） | `territoryId`、`scriptSteps[]`、`unknownStepResult`；`duties/flow-scripts/*.cs` |
| `strategy` / `waymark` | 39 / 39 | `strategyId`/预设 id | `strategyId`/`mapId`；13 绑定副本 × 3 预设；`duties/strategies|waymarks/*.json` |
| `static` | 8 | 表 id | `@global`：`duties/manifest`、`duties/metadata`、深宫表（`deepdungeon/*`）、`quest-battles/*`、`timeline/i18n/game-dict.json` |
| `forecast` | 0 | `encounterId` | `encounterId` + `encounterHash`；可选 `<slug>.forecast.json`（当前基线无真实文件） |

- 规范身份与别名：`dsw2` 轴/21 职业轴/脚本在索引中 `dutyKey=dsw2`，保留 `encounterId=dsr`；用原键 `dsr` 查询不命中包。1062 流程 `flow` 含三个 `Script` 节点（`key1_and_door`/`gauntlet_room`/`key2_and_door`，60/120/45 秒），`flowScript` `1062_snowcloak` 的 `scriptSteps` 与之一一闭合，`unknownStepResult=fail`。M10S 21 轴共享 `encounterHash=af7f216a96e396d6`、82 份职业脚本；`ai.bard`/`ai.mch` 的 `P03_p3_p4` 解析为 `p3,p4`。FRU 21 轴共享 `encounterHash=508e4171ceb50a9f`、105 份职业脚本，`phaseEnd` 常量解析为尾部阶段。
- 有意排除：`overworld/**`（物理位于 `duties/overworld/` 但不入索引）、`_bmr_drafts/`（作者离线草稿，仍在 `acr/config/timelines/_bmr_drafts/`）、`plans/`/`guides/`/`reports/`/`fights.*`/`tools/` 等作者资产、旧 `data/drafts/`、`job-profiles/`。
- 确定性：固定字段顺序、2 空格缩进、LF、结尾换行、UTF-8 无 BOM；条目按 `(dutyKey, role, variant, root, path)`、`files[]` 按文件名序数排序；先写临时目录自检（含全部分片），再逐个 `WriteTextAtomic` 并清理过期分片，最后原子更新 `pack.json`；两次生成字节一致。当前 `data/packs/_official/pack.json` 为 **73,635 bytes / SHA-256 `3c81376fb0f919ce541f3e6897a271f84d842e461073616f273535b6f2f62743`**（177 条根条目 + 14 个分片共 1,109,903 bytes，总计 2446 条全部 `root=bundle`）。
- `@global` 只给静态表，不能作为真实副本候选；`bundle` 是唯一允许的条目根别名（`duties`/`timeline` 仅为包内物理子目录名，不再作为条目根别名，也不再有旧根回退）。

## 2. 工具链

### 2.1 `DutyDataGen index`

```powershell
dotnet Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll index --pack data/packs/_official
```

`--pack` 指向完整 bundle 包目录（其下须存在 `duties/` 与 `timeline/`），从包目录枚举并登记全部条目（全部 `root=bundle`、`path=duties|timeline/...`），`overworld` 与作者资产不入索引；可选 `--pack-id`、`--origin`、`--source-id`、`--version`、`--priority`。输出确定性 `pack.json`；先写暂存包自检（`ContentPackPackValidator`）再 `WriteTextAtomic`；不搬运/删除文件。当前 2446 条全部 `root=bundle`（旧样本阶段的 `duties=571`/`timeline=1759` 根计数已不存在）。

### 2.2 `DutyDataGen validate-pack`

```powershell
dotnet Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll validate-pack --pack data/packs/_official
```

独立整包校验，退出码 `0`（通过）/`1`（校验失败）/`2`（参数或输入错误）；错误形如 `ERR: entries[i] (packId=..., dutyKey=..., role=..., variant=..., path=...): CODE: message`。覆盖：schema/字段/保留 id、角色关联键、唯一根别名 `bundle`、包内相对路径安全（`..`/绝对/设备名/ADS/符号链接逃逸拒绝）、文件存在与逐文件/聚合哈希、重复键与同源冲突（`DUPLICATE_KEY`/`SAME_SOURCE_CONFLICT`）、overworld 拒绝、交叉引用（flow ↔ flowScript、`jobAxis.scripts[]` ↔ `jobScript`、21 轴同 `encounterHash`、`jobScript.phaseIds` 命中绑定 `encounterAxis`、forecast 绑定）。旧 `validate --data <duties 根>` 仍可用于细粒度资产校验（`--data data/packs/_official/duties`；不再纳入 verify 自动路由）。

### 2.3 `Timeline.Validator validate --pack`

```powershell
dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll validate --level=all --pack data/packs/_official
```

`--pack` 与旧 `--encounter/--job/--file` 互斥（同时传入报错，退出码 2）；旧逐轴路径仍用于单轴 L1–L5。分层：

- **PACK/L1**：索引 schema/字段/角色键/唯一根别名 `bundle`/包内路径安全/重解析点/存在性与 SHA-256/多文件编译组/重复键与同源冲突/overworld 拒绝。
- **PACK/L2**：flow ↔ flowScript 步骤与超时/失败语义、`jobScript.phaseIds` ⊆ 绑定 `encounterAxis` 阶段图、forecast v1 `phaseId`/槽位/时间/哈希绑定、副本轴 L1/L2（含同目录 `<slug>.forecast.json` 的 L1 伴随校验）。
- **PACK/L3**：`jobAxis` ↔ 实际 `encounterAxis`/`encounterHash`（`TimelineScheduleHash.Of`）、`jobScript` ↔ `jobAxis.scripts[]` 闭合、flow ↔ flowScript、forecast 条目/注解/实际哈希三方一致、strategy/waymark 与 `duties` manifest、static 表（含 `timeline/i18n/game-dict.json`）。
- **jobAxis**：每个轴跑 `TimelineValidatorRunner.Run(L1)`（结构/脚本引用/哈希）。**不在 pack 模式编译 1576 份职业脚本，也不跑 job L2/L3/L4/L5**；完整 L1–L5 仍用逐轴 `validate --level=all --encounter ... --job ...`（L5 由 `TimelineL5Simulator` 在临时目录 staging 官方 bundle 包）。
- 错误格式 `ERR [Lx/CODE] entries[i] (dutyKey=..., role=..., variant=..., path=...): ...`；`--json <report>` 写 `ValidationReport`；退出码 `0/1/2`。
- 当前索引实测：`DutyDataGen validate-pack` → `Entries 2446 / Errors 0`（exit 0）；`validate --level=all --pack` → `PACK PASS ... entries=2446 ... levels=[L1,L2,L3] errors=0 warnings=0`（exit 0）。

## 3. 宿主解析与运行期读取

`src/AEAssist4/Modules/ContentPacks/`（命名空间 `AEAssist4.ContentPacks`，目录名不入命名空间）：

| 文件/类型 | 职责 |
|---|---|
| `ContentPackRoots` | 唯一根别名 `bundle` → `BundleRoot`（包目录）；`ContentPackRoots.FromRepository(repoRoot)`=`data/packs/_official`；`DutiesRoot`/`TimelineRoot` 仅为包内物理子目录；`ContentPackSource` 每来源即一个包目录 + `Priority` |
| `ContentPackModels` / `ContentPackPathPolicy` | 条目/来源/校验/校验模式（`ContentPackValidationMode.Full`/`IndexOnly`）/解析/`ContentPackResolutionKind`（仅 `Pack`/`NotFound`）模型与包内路径安全规则（含纯词法 `TryResolveWithinRootLexical`；单 `bundle` 根；`bundle` 下路径以 `duties/` 或 `timeline/` 开头；覆盖 overworld 逻辑路径；`_official` 仅官方保留） |
| `ContentPackValidator` | 与工具侧同口径的整包校验：`Full`（默认）覆盖角色键、路径、存在性/哈希、重复/同源冲突、交叉引用、overworld 拒绝；`IndexOnly` 跳过启动期全量磁盘文件扫盘与哈希，保留词法边界、声明聚合哈希与交叉引用校验 |
| `ContentPackResolver` | `LoadOfficial(repositoryRoot, packDirectory?, validationMode?)`/`Load(sources, validationMode?)`（默认 `Full`）、分片状态（`DeclaredShardCount`/`LoadedShardCount`/`Shards`/`EnsureAllShardsLoaded`）、O(1) 内存索引查询（`GetEntriesByRole`/`GetEntriesByDutyAndRole`/`GetEncounterAxes`/`GetJobAxes`/`TryResolveJobScriptByRelativePath`）及 `TryResolve*`/`ResolveAll`/`TryResolveEncounterAxis`/`TryResolveJobAxis`/`TryResolveFlowScript`/`TryResolveEntryFiles`；`IndexOnly` 下启动 0 分片加载，按 `territoryId`/`dutyKey`/`encounterId`/`acrId`/`role` 惰性校验 SHA-256 并加载匹配分片；整包原子、多来源 `ambiguous-sources`、查询时复核 `bundle` 路径/哈希；**无旧根回退**；`NotFound` 原因为 `not-found`/`pack-entry-invalid:*`/`ambiguous-sources`/`overworld-legacy-only` |
| `ContentPackLocator` | 运行期以 `ContentPackValidationMode.IndexOnly` 加载并缓存 `pack.json`（命中条目时按需校验磁盘文件与哈希，离线工具/安装生命周期仍走 `Full`）；提供 `TryCreate`、`TryResolvePackDirectory`、`TryResolveDutiesRootFromPack`（static `duties/manifest`+`duties/metadata` 同根 → `<packDir>/duties`）；仅按 `pack.json` 实际存在解析，不扫描旧根、不从仓库祖先自动探测、失败返回 false（无旧根回退） |
| `ContentPackLifecycleModels` / `ContentPackLifecycleService` | 受管包安装/更新/卸载原子替换与回滚、显式角色授权（版本+`pack.json` 哈希）、本地稿（独立写/基包变更禁用保稿/禁止静默 rebase）、会话级临时回放覆写；package/bundle 根=受管包目录；**可测试核心，尚未接入运行时加载、UI 或远端安装器** |

`ContentPackResolver` 语义：

- 整包原子：一个包有任何校验问题即整包拒绝，不部分放行；重复 `packId`（`DUPLICATE_PACK`）或同 `sourceId` 跨包重复键/冲突（`SAME_SOURCE_CONFLICT`）整组排除；不同 `sourceId` 同名同哈希条目并存、不折叠；`priority` 仅展示提示。
- 多来源且未指定 `sourceId`：多于一个命中返回 `ambiguous-sources`（不暗中择一）；用 `ResolveAll` 或 `sourceId` 精确选择。
- 条目失效（bundle 文件缺失/篡改/路径逃逸）：`TryResolve` 返回 `NotFound`（`pack-entry-invalid:*`），无旧根回退；整包校验失败时 `Load` 返回空条目/仅记录 `LoadIssues`，调用方无可用内容（不静默回退旧根）。
- **overworld**：`IsOverworldDutyKey`（`duties/overworld/overworld.json` 登记的 194 键 + `fate_`/`hunt_`/`goldsaucer_`/`removed_`/`quest_` 前缀）恒 `NotFound("overworld-legacy-only")`；overworld 物理文件在 `duties/overworld/` 但**不经包条目解析/激活**（`resolver` 无 `LegacyRoots`，`LegacyFallback` 已移除）。

### 3.1 运行期路径（`RuntimePathLayout`）

`RuntimePathLayout` 仅保留 Packs 布局：`PacksDirectory`（用户可写 `Packs/`）、`BundledPacksDirectory`（内置只读 `Packs/`，开发布局可为 null）、`OfficialPackDirectory`（优先内置 `Packs/_official`（存在 `pack.json`），否则用户 `Packs/_official`；开发布局为 `Output/<Config>/Packs/_official`）、`OfficialDutiesDirectory`（`OfficialPackDirectory/duties`）、`OfficialTimelineDirectory`（`OfficialPackDirectory/timeline`）。旧的 `DutiesDirectory`/`BundledDutiesDirectory`/`TimelinesDirectory`/`BundledTimelinesDirectory` 字段与旧 `Duties/`/`Timelines/` 根已删除；`Packs`/官方包目录/内容目录在开发布局、生产只读安装目录与用户数据根下统一为上述五字段。

### 3.2 运行时消费点与回退边界

| 消费点 | 当前行为 |
|---|---|
| `EncounterTimelineLoader` | **只从官方内容包**发现候选/引用：`jobAxis` 条目（按 `acrId`/`territoryId` 过滤）经 `TryResolveJobAxis` 返回 `Packs/_official/timeline/jobs/...`；另列出未被职业轴覆盖的独立 `encounterAxis` 条目（encounter-only，按 `territoryId`，经 `TryResolveEncounterAxis`）；候选名=文件 stem、标题取自文件、内部来源 `_baseline`；无旧 `Timelines/`、第三方仓库或旧 encounter-only 扫描回退；jobScript 经 `TryResolve` 解析并写入用户可写 `Packs/.cache` 下编译缓存；`EffectiveTimelinesDirectory=OfficialTimelineDirectory`、`EffectiveBundledTimelinesDirectory=null`，`SetTimelinesDirectory` 保留签名但不再改变生效根；无官方包/文件缺失 => 候选为空/加载失败（不退回旧根） |
| `EncounterHost` | 内容根为 `OfficialDutiesDirectory`（`Packs/_official/duties`；显式 `Mechanics.CustomDutiesDirectory` 作为完全替代仍保留）；`DutyDataCatalog` 从该根加载 `manifest.json`/`metadata/duties.json` 与可选 `overworld/overworld.json`；机制脚本组优先包条目（`TryResolve`+`TryResolveEntryFiles`）并在缺失时回退该根下的 `.cs` 目录扫描；策略/标点缺省由包 `strategy`/`waymark` 条目补全；static `duties/manifest`+`metadata` 同根时 catalog 根为 `<pack>/duties`。旧 `Duties/`/`bundled` 根已不存在；不再有跨包/旧根回退 |
| `DutyFlowService` | `Mechanics.CustomDutiesDirectory` 非空时完全替代；否则经内容包索引解析出真实物理文件路径列表后直接交由 `DutyFlowCatalog` 合并加载（零临时目录复制），物理 `duties/flows` 补齐、用户目录覆盖优先；异常时回退目录扫描（无旧根回退） |
| `DutyFlowScriptHost` | `_scriptsDirectoryOverride` > 用户 `Duties/flow-scripts` 同名覆盖 > 官方包 `flowScript` 条目（`Packs/_official/duties/flow-scripts/...`）> `bundled` 根（现即官方包）；`CustomDutiesDirectory` 非空时仅查自定义目录；安全策略/缓存/负缓存不变；缓存写用户 `Packs/.cache/flow-scripts` |
| `CombatReplay` | 显式包目录经 `TryResolveDutiesRootFromPack` 解析为 `<pack>/duties`；默认探测仍接受 `Packs` 布局/官方包目录；不再有 `Duties/` 旧默认回退（见源码 `ReplayActionGeometryFactory`/`ReplayOverrideStaging`） |
| `DutyDataCatalog` / Studio / `CombatReplay` | `DutyDataCatalog` 实现未改，由 `EncounterHost` 传入官方 duties 根；Studio（Timeline Studio 与 `AEAssist4.Studio`）使用独立 Packs 布局（§5）；`CombatReplay` 其余直接 `LoadFromDirectory` 调用按传入根（官方包 duties 或默认探测） |

- **overworld**：195 个文件（`overworld.json` + 194 个 `.cs`）物理位于 `Packs/_official/duties/overworld/`，但不入 `pack.json`；`ContentPackResolver` 对 overworld 键恒 `NotFound("overworld-legacy-only")`；`DutyDataCatalog` 会读取官方 duties 根下可选 `overworld/overworld.json`，但 overworld 的真实激活链路（敌对 DataId 扫描/狩猎/任务战）未验证，不得视为已经由内容包索引激活。
- **用户包/本地稿**：运行时当前只加载 `_official` 官方包；`ContentPackLifecycleService` 可安装/授权/解析受管包与本地稿，但尚未接入 `EncounterTimelineLoader`/`EncounterHost`/UI；Studio `deploy` 写入的 `Packs/local/...` 也不会被运行时自动加载（用户 pack 授权加载/切换 UI 未接）。

## 4. 安装、授权、本地稿与临时回放（`ContentPackLifecycleService`）

`ContentPackLifecycleService(packsRoot, officialPackDirectory?)` 是**可测试核心**（当前仅测试使用，无生产调用方）；目录布局 `<packsRoot>/<packId>/{pack.json,duties/,timeline/}`（`bundle` 根=包目录）、`local/<draftId>/`、`authorizations.json`、`.staging/`、`.backups/`、`.trash/`。

- **安装/更新**：源包整包校验 → 复制到 `.staging/<packId>-<guid>` 再校验 → 旧目录移到 `.backups/<packId>-<guid>` → 可选 `beforeCommit` → 移入新目录；异常回滚旧包；成功才删备份；`_official` 只读拒绝安装/卸载。
- **卸载**：移入 `.trash` 删除、删除授权；**保留 `local/` 本地稿**（动态 `Disabled`）；拒绝 `_official`。
- **显式角色授权**：`AuthorizePack(packId, roles)` 记录 `packId + version + contentHash(pack.json SHA-256) + roles[]` 到 `authorizations.json`；升级/内容变更使旧授权失效需重新授权；`RevokeRole`/`RevokePack` 即时失效；`TryResolveAuthorized` 对未授权返回 `unauthorized`、不返回路径；官方包按只读位置/id 特殊判定。
- **本地稿**：`SaveLocalDraft(basePackId, draftId, rootAlias, relativePath, content)` 只允许基包索引中已有文件（`bundle` 根别名）；写 `local/<draftId>/files/<root>/<path>` + `draft.json`（`basePackId`/`baseVersion`/`baseHash`/`files[]`），不原地改写基包；基包哈希变化拒绝保存（禁止静默 rebase）；`GetDraftState` 在版本/哈希不符 → `Disabled(base-pack-changed)`、基包缺失/卸载 → `Disabled(base-pack-missing)` 并保留文件；`AuthorizeDraft` 绑定内容哈希，`TryResolveDraftFile` 要求 `Active` + 角色已授权；不自动启用。
- **重启/持久化**：授权、草稿、受管包落盘，新实例重算状态。
- **临时回放覆写**：`SetTemporaryReplayOverride` 写 `%TEMP%/ae4-replay-overlay-<guid>` 并存实例内存；`TryResolveAuthorized` 优先返回（`SourceId="replay-override"`）；不写包/草稿/授权；新实例不可见；`ClearTemporaryReplayOverrides`/`Dispose` 清理。
- 测试 `ContentPackLifecycleTests` 6 例仍通过；无 bundle 专用草稿/回放新专测（bundle 已是唯一根别名，草稿根校验现只接受 `bundle`）。

## 5. Studio 的 Packs 布局与旧 v1 安装器退役

### 5.1 Studio（Timeline Studio + `AEAssist4.Studio`）

- **运行路径指针**：`{DataRoot}/Tools/runtime-paths.json`，`schemaVersion=2`，字段 `installDir`、`dataRootDir`、`packsDir`（`PacksDirectory`）、`bundledPacksDir`（`BundledPacksDirectory`，可 null）、`bundledAcrDir`、`acrDir`、`logDir`；移除 `timelinesDir`/`bundledTimelinesDir`/`dutiesDir`/`bundledDutiesDir`；v1 指针被忽略并回退磁盘探测。指针由宿主 `StudioToolsService` 运行时写，打包脚本不写。
- **CLI**：`init --packs-dir`；`deploy --packs-dir <dir> --pack-id <id>`（缺省/空 → `local`；`_official` 只读拒绝；移除 `--repo`/`--allow-baseline`/`--timelines-dir`）；`studio --packs-dir --bundled-packs-dir`（移除 `--timelines-dir`/`--bundled-timelines-dir`）；独立 `AEAssist4.Studio`：`--packs-dir`、`--bundled-packs-dir`、`--pack-id`（默认 `local`；移除 `--duties-dir`/`--scripts-dir`/`--user-duties-dir`）。
- **发现与只读**：`StudioWorkspaceDiscovery` 只扫 `<packsRoot>/<packId>/timeline/{encounters,jobs}`（用户根优先，跳过隐藏目录）；不再扫 `<root>/encounters`/`_baseline`；`BundledPacksDir` 整体只读 + 用户根 `_official` 只读；原位保存只读文件返回 403 `STUDIO-READONLY-PACK`；部署默认写 `<packsDir>/local/timeline/...`。字典加载 `<root>/_official/timeline/i18n/game-dict.json` 与其他 `<root>/<pack>/timeline/i18n/...`。
- **DutyFlow 编辑器（独立 Studio）**：`StudioOptions.PacksDirectory`/`BundledPacksDirectory`/`PackId`（默认 `local`）；`OfficialDutiesDirectory` 优先 `<BundledPacks>/_official/duties` 否则 `<Packs>/_official/duties`；`UserDutiesDirectory=<Packs>/<PackId>/duties`（可写）；`WritableDutiesDirectory` 恒用户包；`OverridesDirectory` 默认 `<UserDuties>/overrides`；读取用户包优先回退官方包；`DutyFlowStudioLauncher`/`DutyFlowModule` 传 `--packs-dir layout.PacksDirectory --bundled-packs-dir layout.BundledPacksDirectory --pack-id local`。
- **旧 v1 仓库安装器退役**：`Modules/CombatRoutine/Repository/**`（`AcrRepositoryService`/`AcrPackageInstaller`/`TimelineRepositoryService`/`TimelineRepositoryInstaller`/URL 解析/模型等）已删除；`ExternalAcrSourceEntry`/`TimelineRepositorySourceEntry`、`CombatRoutineSettings.ExternalAcrSources`/`TimelineRepositorySources` 删除；Rotations 页签 4→3（概览/当前 ACR/开发者）；`TimelineRepositoryTests`/`ExternalAcrRepositoryTests`/`EncounterTimelineRepositoryTests` 删除；`tools/package-acr-repo.ps1` 删除；旧的 `_baseline`/`Timelines/<repo>`/`timeline-repo.json` 安装清单/受管仓库语义不再存在。保留 `ACR/` 目录加载、`templates/ExternalAcr`、`_bmr_drafts` 与离线工具；`TimelineRepositoryLayout` public 类型（Contracts）仅作为已退役契约类型保留以维持旧 v2 公开表面/二进制兼容，不再被 loader/validator/运行时生产路径使用，也不再具有仓库安装语义。详见 [contracts/timeline-repository-v1.md](contracts/timeline-repository-v1.md) 与 [contracts/external-acr-repo-v1.md](contracts/external-acr-repo-v1.md)（均为退役说明）。
- **边界**：Studio 仅做 HTTP 层测试与构建，无真机/浏览器 UI 冒烟；`package-studio-tools.ps1`/`package-timeline-skills.ps1` 的 Studio smoke 已改新参数并通过 HTTP 200；用户 pack 的授权/加载 UI 未接。

## 6. 构建、发布与门禁

### 6.1 开发输出 staging

- `tools/stage-dev-timelines.ps1`：只把 `data/packs/_official` 镜像到 `<Output>/<Config>/Packs/_official`（要求 `pack.json`、`duties/`、`timeline/`，索引条目 ≥1 且 encounterAxis/jobAxis 非 0）；不再 staging 旧 `Timelines/_baseline`/`Duties`，不读取 `timeline-repo.json` 作为安装清单；清理 build-owned 旧输出（`<Config>/Duties`、`<Config>/Timelines/_baseline`、空 `Timelines`），保留非 build-owned 目录。`-DestinationRoot <Config>/Timelines`（旧调用）→ 兄弟 `Packs`；`-DestinationRoot <Config>`/默认 → `<Config>/Packs`；输出仅 `Packs/_official` 摘要。
- `build-release.bat`（fast/release/full）：统一调用 `stage-dev-timelines.ps1`；不再有 `Timelines/_baseline`/`Duties` staging/检查/摘要；摘要只列 `packs Output\<Config>\Packs\_official\`。

### 6.2 发布 ZIP 与工具包

- `tools/package-dalamud-release.ps1`：必需产物为插件本体/ACR + `Packs/_official/pack.json`、`Packs/_official/duties`、`Packs/_official/timeline`（移除旧 `Timelines/_baseline/timeline-repo.json`/`Duties/manifest.json` 必需项）；只复制 `Packs/_official`；ZIP 自检硬拒绝 `Duties/`、`Timelines/` 前缀及 `TimelineSkills/`/草稿/缓存/job-profiles；**readback 全部 2446 条要求 `root="bundle"` 且 `path` 为 `duties/...`/`timeline/...`**，按 `Packs/_official/<path>` 校验存在 + SHA-256（`encounterScript` 逐 `files[]`），缺包/哈希错/旧 root 别名硬失败并指向条目。`-OutputDirectory`/`-OutZip`/`-OutPluginMaster`/`-IncludePdb`/`-Force` 保留。
- `tools/package-timeline-skills.ps1`：smoke 基准改为 `data/packs/_official/timeline/{encounters,jobs}/...`；仍跑 `parse-job` + 旧 v4 基准 L1–L5 + `validate --level=all --pack data/packs/_official` + `verify-acr` + studio（新 `--packs-dir/--bundled-packs-dir`）；索引/基准缺失硬失败。
- `tools/package-studio-tools.ps1`：移除 `$DutiesSrcDir`/`--duties-dir`；两个 Studio smoke 传 `--packs-dir <临时用户根> --bundled-packs-dir <Output/<Cfg>/Packs 或 repo data/packs>`；`tools-manifest.json` 保持 schemaVersion=1。
- `tools/sync-timeline-i18n-dict.mjs`：默认输出 `data/packs/_official/timeline/i18n/game-dict.json`，encounters 目录 `data/packs/_official/timeline/encounters`；pack 索引守卫要求 `root=bundle`、`path=timeline/i18n/game-dict.json`、variant `timeline/game-dict` 且哈希一致。未联网实跑 `--check`。
- Validator csproj 嵌入 `data/packs/_official/timeline/i18n/game-dict.json`（`job-profiles` 仍 `acr/config/job-profiles/*.json`）。

### 6.3 增量路由与门禁

- `verify.ps1`/`verify.mjs`：`data/packs/**`（含 `duties/**`、`timeline/**`、i18n、`pack.json`）→ `ContentPack validate-pack` + `Timeline pack validate --level=all`；`data/packs/_official/timeline/{encounters,jobs}/**` 为轴校验对象（`Timeline encounter axis L1,L2` / `Timeline job axis L1`）；`*.forecast.json` → `Timeline forecast companion L1`；作者规划源 `acr/config/timelines/{tools,plans}/**` → `Timeline tools unit tests`、`Timeline pos-plan audit (m10s)`；`test/AEAssist4.Simulation/Schedules/**` 触发 `--dir Schedules`。**已移除** `data/duties/**` 路由、`DutyDataGen validate --data` 自动调用、`_baseline` 路由/旧根必需路径与 `duty-data-only` 分支。`-ChangedFiles`/`--changed-files` 保留；输出 `verify: route pack=... forecast=N axis=N planning=N [schedules=N]`。新工具 DLL 缺失对 pack 检查硬失败；`test-verify-routes.mjs` 9 样本通过（ps/mjs 检查集合相等）。
- `tools/gate/gate-run.ps1`：`Resolve-AutoScope` 纯 `data/packs/**` → `content-pack-only`（`Subset=all`，两侧 pack 校验）；作者规划源 `acr/config/timelines/**` → `timeline-only`（ACR 套件+规划源审计+两侧 pack 校验）；移除 `data/duties` 分支与 `duty-data-only` 窄跑；`content-pack-only`/`timeline-only`/正常 `acr|all` 均执行 `ContentPack validate-pack` + `Timeline pack validate`；ACR 组保留 pos-plan audit/audit-legacy tests/sync checks。`-ChangedFiles` 探测保留。
- CI（静态修改，**未实际运行**）：`.github/workflows/gate.yml` host job `Content pack index validate`（`validate-pack --pack data/packs/_official` + 报告）；acr job `Timeline content pack validate`（`validate --level=all --pack data/packs/_official` + 报告）、`Timeline schema verify --dir Schedules`、planning 检查（`apply-sync-overrides --check`/`test_apply_sync_overrides`/`test_audit_legacy`/`audit_pos_matrix --slug m10s`）与报告上传。`.github/workflows/linux-headless.yml` 范围 `data/packs/*` → 两侧；`Content pack validate (host)`、`Timeline schema verify and ACR smoke`（`--dir Schedules` + `--pack`）、`Timeline planning verify`、报告上传。两条 CI 均未触发；跨侧报告绑定对账未实现。

## 7. 验证与测试读数

以下为当前仓库的定向/本地读数（最终统一 `verify all`/FullGate/`build-release.bat full` 见 [combat-routine-release-baseline.md](combat-routine-release-baseline.md)）：

| 命令/测试类 | 结果（实现记录/本机复核） |
|---|---|
| `verify.ps1 -Configuration Release -Scope all -AllTests`（合并上游后最终复验） | **exit 0，all green，371s；9551 用例 0 failed / 0 skipped**：host **4520**、native **86**、ACR **4279**、mechanics **452**、dutyflow **125**、dutydatagen **89**（日志 `artifacts/agent-logs/lead-merged-verify-all2.log` / `.exit.txt`） |
| `tools/gate/gate-run.ps1 -Tier full`（合并上游后最终复验） | **exit 0，18/18 步全部 exit 0**（Build host 25s、Build ACR 20s、Test ACR 220s、Test host 132s、**Benchmark gate 19s、40/40 档、24 个 `*decisions` 全部 0.00256**；日志 `artifacts/agent-logs/lead-merged-fullgate.log`、`artifacts/gate-run.log`、`artifacts/CombatRoutineBenchmarks/benchmark-results.json`） |
| `cmd /c build-release.bat full`（合并上游后最终复验） | **exit 0，44.9s**；`Output/Release` 仅 `Packs/_official`（2660 files = `pack.json` + 2659 内容文件），**无 `Duties/`、无 `Timelines/`**；`AEAssist4.zip` **2746 files / 14.28 MB**、仅 `Packs/_official/`（2660 条）、无旧 `Duties/`/`Timelines/` 条目；**readback 2446 entries verified**；Studio tools zip **25.87 MB/181 files**；TimelineSkills smoke L1–L5 PASS（warnings=2）+ `PACK PASS` 2446（日志 `artifacts/agent-logs/lead-merged-build-release-full.log` / `.exit.txt`） |
| `DutyDataGen index --pack data/packs/_official` | exit 0；2446 entries；全部 `root=bundle`；1,170,355 bytes / SHA `20ba61ae4fb8d3d6216e56be82a2a92c11f5365b110faec54fd9d5791e34a151`；两次生成一致 |
| `DutyDataGen validate-pack --pack data/packs/_official` | exit 0；Entries 2446；Errors 0；`duties/` 795 文件、`timeline/` 1864 文件 |
| `Timeline.Validator validate --level=all --pack data/packs/_official` | exit 0；`PACK PASS ... entries=2446 ... levels=[L1,L2,L3] errors=0 warnings=0` |
| `ContentPackResolutionTests` / `ContentPackDistributionTests` / `ContentPackLifecycleTests` / `ContentActivationParityTests` | 全 bundle 迁移后更新并通过（`ContentPackDistributionTests` 3/3：仅 Packs staging/打包、干净用户根解压回读 2446 条、缺包/哈希错/旧 root 拒绝；`ContentPackLifecycleTests` 6/6、`ContentActivationParityTests` 10/10 保持） |
| `ContentPackIncrementalRouteTests` | 2/2（撤权不混编；S2 静态路由守卫：verify/gate/CI/route probe/stage/两打包脚本/词典/Validator csproj/audit 工具；旧 `data/duties`、`_baseline`、`DutyDataGen validate (cached)`、`duty-data-only` 断言不存在） |
| `EncounterTimelineLoaderTests` / `RuntimePathLayoutTests` / `HostTimelineLocalizationTests` / `TimelineCliDxTests` / `TimelineStudioServerTests` / `TimelineTurretBridgeP0Tests` 等 | 迁移后定向通过（content/b14 handoff：Loader **26/26**（只读官方包候选、含 encounter-only 候选与候选名=文件 stem）、RuntimePathLayout **12/12**、HostTimelineLocalization **12/12**、TimelineCliDx **10/10**、TimelineStudioServer **9/9**、TimelineTurretBridgeP0 **7/7**；其余定向类计数以最终 verify 为准） |
| `node tools/gate/test-verify-routes.mjs` | 9 样本 PASS（verify.ps1/verify.mjs 实际检查集合相等） |
| L5 逐轴仿真（`uwu`，L1–L5） | `validate --level=all --encounter data/packs/_official/timeline/encounters/ultimate/uwu.encounter.json --job data/packs/_official/timeline/jobs/ultimate/ai.bard/uwu.job.json --capabilities Output/Release/TimelineSkills/capabilities --acr-dir Output/Release/ACR` → exit 0，`PASS levels=[L1,L2,L3,L4,L5] errors=0 warnings=2`（16.6s；2 warning 为既有 `L3-CD-CONFLICT`；`TimelineL5Simulator` 改为临时 `<tempConfigDir>/Packs/_official` bundle 包 staging，补 `jobScript` 闭合条目；日志 `artifacts/collaboration/s2/l5_uwu_validate_all.log`） |
| stage/package 脚本探测（实现记录） | stage 仅输出 `Packs/_official`（2446 entries，encounterAxis=13、jobAxis=273）；`package-dalamud-release` readback 2446 entries、ZIP 仅 `Packs/_official`；`package-timeline-skills` L1–L5 PASS + `PACK PASS` + verify-acr + studio；`package-studio-tools` HTTP 200 |
| 作者工具（实现记录） | `audit_pos_matrix.py --slug m10s` → jobs=21/21；`apply-sync-overrides.py --check` → Checked 13 encounter(s), updated 0；`test_apply_sync_overrides` 9 tests OK；`test_audit_legacy` 13 tests OK |

> 最终统一验收（Lead，2026-12-28，合并 `origin/main` 21 个上游提交后）：`verify all` exit 0/371s/9551 用例 0 failed（host 4520、native 86、ACR 4279、mechanics 452、dutyflow 125、dutydatagen 89）；FullGate 与 `build-release.bat full` 读数见 [combat-routine-release-baseline.md](combat-routine-release-baseline.md)「最终验收读数」。全量迁移期间修复：ACR 首次统一 verify 41 失败（AcrTests 迁移，全量单跑 4261/4261 通过）、host `FrameworkActionTests` 单失败、`ContentPackDistributionTests` 在 TEMP 重定向到仓库 `.tmp` 时的 repoRoot 断言误判（改为校验不引用源码内容根 `data/packs/_official`/`acr/config/timelines`，3/3 通过）；合并上游后新增测试中 6 处旧 `data/duties` 路径已改官方包路径，15 个上游修改的 duties 脚本落入 pack 并重建索引（2446 条，SHA-256 `20ba61ae…`），Contracts 表面基线按 ExactAction 新增表面刷新。首次统一 verify 日志 `lead-migration-verify-all.log` 仅作历史；此前 bundle 样本阶段的 9209/18-18 等数字不再代表当前状态。

## 8. 边界与未验证

- **overworld 激活未验证**：195 个 overworld 文件物理位于 `duties/overworld/`（`overworld.json` + 194 `.cs`），不入 `pack.json`；resolver 对 overworld 键恒 `overworld-legacy-only`；`DutyDataCatalog` 读取官方 duties 根的可选 `overworld/overworld.json`，但真实激活链路（敌对 DataId 扫描/狩猎/任务战）未验证。
- **用户包加载/授权 UI 未接**：`ContentPackLifecycleService` 仅测试核心，无生产调用方；运行时只读 `_official`；Studio deploy 写入的 `Packs/local/...` 不会被运行时自动加载；受管包/本地稿/临时回放的 UI、远端下载/安装、旧 v1 安装器均不存在。
- **Studio 无真机/浏览器冒烟**：仅构建、HTTP 测试与脚本 smoke（HTTP 200）；未在真实游戏/Dalamud 环境点击验证；指针 v2 的磁盘探测回退、独立 Studio 的浏览器交互未真机验证。
- **Linux/CI 未实际运行**：`verify.mjs` 仅在 Windows Node 上验证同构路由；两条 workflow 仅静态修改、未触发；YAML 未机器解析；跨侧报告绑定对账未实现。
- **真实 forecast 文件不存在**：基线无 `*.forecast.json`（`forecast=0`）；forecast L1–L3 以合成夹具与 `--pack` 形状验证；`sync-timeline-i18n-dict.mjs --check` 未联网运行。
- **`--pack` 校验范围**：L1–L3 微索引/manifest、encounter L1–L2、jobAxis L1；**不编译 1576 份职业脚本，不跑 job L2/L3/L4/L5**；完整 L1–L5 仍用逐轴 `validate --level=all --encounter ... --job ...`（L5 临时官方包 staging）；未做全量 273 轴前后 diff/全部真实回放。
- **bundle 全量内容的完整脚本编译/Roslyn 校验**：`validate-pack`/`--pack` 只做索引/哈希/引用绑定；`DutyDataGen validate --data data/packs/_official/duties` 可做细粒度资产/Roslyn 校验但不在 verify 自动路由内，全量迁移后未重跑全部 443 脚本的严格 `validate --data`（逐轴 L5 已抽测 `uwu` L1–L5 PASS、`AcrTests` 4279/4279 全绿；最终 verify all/FullGate 全绿）。
- **旧根彻底移除**：`data/duties/`、`acr/config/timelines/_baseline/` 已删除；没有旧根回退/`LegacyFallback`；任何旧根路径/旧 `duties`/`timeline` 条目根别名都会被拒绝。`data/packs/_official/timeline/timeline-repo.json` 仅保留版本/展示元数据；`TimelineRepositoryLayout` public 类型仅作 ABI 兼容保留，宿主/Validator 已无生产依赖。`EncounterTimelineLoader` 的旧布局扫描/旧身份私有辅助已全部删除，只保留官方包 bundle 的候选发现与加载路径；`SetTimelinesDirectory` 保留签名但不再改变生效根；`TriEngineReplayRunner` 自定义 encounter/job 临时 staging 候选不再被扫描（官方候选只来自包；自定义需改走包/显式包根）。
- **构建/发布最终状态**：全量迁移后最终 `verify all`/FullGate/`build-release.bat full` 全绿（见上表与 release-baseline「最终验收读数」）；此前 bundle 样本阶段/首次统一 verify 记录仅作历史；`package-studio-tools` 的 `tools-manifest.json` 保持 schemaVersion=1。
- **规格与任务已同步归档**：13 个 delta specs 已合并进 `openspec/specs`（39 个规格，`openspec validate --specs` 39/39 通过），`combat-routine-encounter-timeline` 等主规格已改为官方 pack 唯一来源口径；已完成变更归档到 `openspec/changes/archive/2026-12-28-unified-combat-collaboration-architecture/`（22/22）。`docs/contracts/timeline-repository-v1.md` 与 `external-acr-repo-v1.md` 保留为已退役历史契约。

## 9. 常用命令

```powershell
# 重建官方内容包索引（读取包内 duties/ + timeline/；全部 root=bundle）
dotnet Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll index --pack data/packs/_official

# 宿主侧索引完整性校验
dotnet Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll validate-pack --pack data/packs/_official

# ACR 侧 pack 校验（L1–L3 + forecast/轴绑定；不编译 1576 脚本）
dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll validate --level=all --pack data/packs/_official

# 细粒度数据资产校验（可选；不在 verify 自动路由）
dotnet Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll validate --data data/packs/_official/duties

# 逐轴 L1–L5（官方包 timeline 路径）
dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll validate --level=all --encounter data/packs/_official/timeline/encounters/savage/m10s.encounter.json --job data/packs/_official/timeline/jobs/savage/ai.sam/m10s.job.json --acr-dir Output/Release/ACR

# 开发 staging（只输出 Packs/_official；清理旧输出根）
powershell -NoProfile -ExecutionPolicy Bypass -File tools/stage-dev-timelines.ps1 -Configuration Release

# Studio 部署到用户内容包（默认 local；_official 只读）
dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll deploy --packs-dir <packsDir> --pack-id local --encounter <enc> --job <job>

# 定向测试
dotnet test/AEAssist4.CombatRoutine.Tests/bin/x64/Release/AEAssist4.CombatRoutine.Tests.dll -class AEAssist4.CombatRoutine.Tests.Content.ContentPackResolutionTests -noColor
node tools/gate/test-verify-routes.mjs
```
