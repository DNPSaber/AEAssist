# 内容包迁移详细专题：逻辑索引、v4 阶段图与独立预报

> 本专题展开主设计 §7「试点与独立交付边界」中的内容路径部分，并遵循 §4.2 的 `forecast` v1 契约与 §8 的验收口径。**S2 全量迁移已完成**：设计期事实以 `5d4c7085` 为基线，路径相对仓库根；迁移后的现行布局与命令均已落地（`data/packs/_official/{duties,timeline}/`，`pack.json` 2446 条全部 `root=bundle`，运行时只读 `Packs/_official/`）。历史基线证据保留并标注；与最终状态矛盾的旧计划已按实现改写。

## 1. 决策摘要

1. **v4 阶段图保留**：`data/packs/_official/timeline/encounters/**/*.encounter.json`（运行时 `Packs/_official/timeline/...`）继续承载阶段图、触发器、同步点与退出阶段，不强制转 C#；13 份副本轴、273 份职业轴与 1,576 个职业脚本已全量迁入 pack 并按原语义加载。
2. **预报独立可选**：`<slug>.forecast.json` v1 只含 `coverage` 与 `windows` 两种结构，窗类型仅 `move`/`disengage`/`station`；以 `encounterHash` 绑定同一份 v4 `schedule`，不进入 schedule 哈希、不作为轴候选。增删预报不改 `encounterHash`，既有职业轴无需同步。
3. **逻辑索引与全量物理落位（已完成）**：`DutyDataGen index --pack data/packs/_official` 生成 `pack.json`（2446 条全部 `root=bundle`、`path=duties|timeline/...`；`bundle` 是唯一根别名）；运行时资产已全量迁入 `data/packs/_official/{duties,timeline}/`，运行时只读 `Packs/_official/`（开发 `Output/<Config>/Packs/_official/`）。旧 `data/duties/`、`acr/config/timelines/_baseline/` 已删除，不再保留旧根、旧 `duties`/`timeline` 根别名或回退；`pack.json` 的错误绑定/旧根条目会硬失败。
4. **操作规则**：官方只读，受管包与本地稿分域（受管包/本地稿的安装、授权、本地稿与临时回放仅由 `ContentPackLifecycleService` 可测试核心提供；运行时当前只加载 `_official`，用户包授权/生命周期 UI 未接）；本地稿默认独立写并绑定基包版本；按角色编译；非官方脚本/预报须用户显式授权（核心）；安装更新整组原子替换、失败整组回滚（核心）；授权不采信包自报。
5. **硬验收样本与结果**：1062 机关流程、M10S 队位减伤（含 D1 牵制确认）、FRU 分支等价、编辑器/Studio 重开与隔离安装回读（第 7 节）；最终 `verify all`/FullGate/`build-release.bat full` 读数见 [任务与门禁](tasks.md) 与本专题 §7。

## 2. 为什么不能直接搬：路径耦合审计

迁移前（基线 `5d4c7085`）内容横跨 `data/duties/`（422 条 manifest、420 条自定义脚本、441 个机制 `.cs`、76 份 flow、2 份 flow-script、37 份 strategies/waymarks）与 `acr/config/timelines/_baseline/`（13 份副本轴、273 份职业轴、1,576 个职业脚本）；S2 全量迁移后的现行布局为 `data/packs/_official/{duties,timeline}/`（`duties/` 795 文件、`timeline/` 1864 文件）。下表是设计期耦合审计（“基线证据”为迁移前事实），第三列给出**迁移后的最终处理**：

| 耦合点 | 基线证据（迁移前） | 迁移后的最终处理 |
|---|---|---|
| 校验器工程嵌入 | `acr/tools/AEAssist4.Timeline.Validator/AEAssist4.Timeline.Validator.csproj:74` 嵌入 `_baseline/i18n/game-dict.json`；`:78-82` 复制 `acr/config/job-profiles/*.json` | 已改嵌入 `data/packs/_official/timeline/i18n/game-dict.json`；`job-profiles` 仍 `acr/config/job-profiles/*.json` |
| 技能包打包 smoke | `tools/package-timeline-skills.ps1:220-223` 写死 `_baseline/encounters/ultimate/uwu`、`m10s` 与对应 job 路径；缺文件时仅告警跳过（`:247-248`） | 已改 `data/packs/_official/timeline/{encounters,jobs}/...`；索引/基准缺失硬失败；smoke 跑 L1–L5 PASS（warnings=2）+ `PACK PASS` + `verify-acr` + Studio |
| 词典同步脚本 | `tools/sync-timeline-i18n-dict.mjs:24-27` 写死 `_baseline/i18n`、`_baseline/encounters`、`acr/config/job-profiles` | 已改 `data/packs/_official/timeline/i18n`、`.../encounters`；`pack.json` 守卫 `root=bundle`、`path=timeline/i18n/game-dict.json`、variant `timeline/game-dict` 且哈希一致（未联网运行 `--check`） |
| Studio 运行路径指针 | `src/AEAssist4/Framework/Services/StudioToolsService.cs:190-202` 写 `BundledTimelinesDir`/`BundledDutiesDir`/`TimelinesDir`/`DutiesDir` | 已改 pointer `schemaVersion=2`：`installDir`/`dataRootDir`/`packsDir`/`bundledPacksDir`/`bundledAcrDir`/`acrDir`/`logDir`；v1 指针忽略并回退磁盘探测；`_official`/内置只读、部署默认 `local` |
| 流程目录与脚本解析 | `src/AEAssist4/Modules/DutyFlow/DutyFlowService.cs:1436-1446` 从 `<duties>/flows` 解析；`DutyFlowScriptHost.cs:199-235` 按 `scriptKey` 先用户后内置 | 官方包 `flow`/`flowScript` 条目 → 会话临时 overlay/脚本缓存；显式 `CustomDutiesDirectory`/`CustomFlowsDirectory` 完全替代、用户 `Duties/flow-scripts` 覆盖优先；1062 流程/脚本与索引一致 |
| 变更探测与门禁分类 | `.agents/scripts/verify.ps1:143-153` 只识别 `data/duties/**` 与 `acr/config/timelines/**`；`tools/gate/gate-run.ps1:205-233` 分别归 acr/host | 已改 `data/packs/**` → 两侧 pack 校验；作者规划源 `acr/config/timelines/{tools,plans}`；纯 `data/packs/**`→`content-pack-only`、纯规划源→`timeline-only`；旧 `data/duties`/`duty-data-only` 路由移除 |
| 回放覆写 staging | `tools/AEAssist4.CombatReplay/Engine/ReplayOverrideStaging.cs:91-107` 读 `manifest.json` 按 `dutyKey`/`territoryId` 匹配后临时覆盖 | `CombatReplay` 默认/`--packs` 经 `TryResolveDutiesRootFromPack` → `<pack>/duties`；无旧 `Duties/` 默认回退；自定义 staging 候选不再被扫描（需改走包/显式包根） |
| 开发 staging 与发布 | `build-release.bat:175-222`、`tools/stage-dev-timelines.ps1:28-34,61-74`、`tools/package-dalamud-release.ps1:23-24,42-43,254-258,409-410`、`tools/publish-release.ps1:8` 写死旧根与必需清单 | 只 staging/打包 `Packs/_official`；ZIP 仅 `Packs/_official`、硬拒 `Duties/`/`Timelines/` 前缀/旧条目；readback 2446 条全部 `root=bundle` + 哈希匹配；`build-release.bat full` 44.1s/ZIP 2746 files/14.24 MB |

不要以源码树代替发布清单：迁移前 `tools/stage-dev-timelines.ps1:49-73` 选择性同步清单、轴、词典和职业目录。S2 后 staging 只镜像 `data/packs/_official`，`tools/package-studio-tools.ps1` 的两个 Studio smoke 改传 `--packs-dir <临时用户根>` + `--bundled-packs-dir <Output/<Cfg>/Packs 或 data/packs>`；迁移验收同时检查源码、staging 和解包/隔离根的实际回读结果（见 §7 与 tasks.md）。

**自定义路径不是普通覆盖。** `src/AEAssist4/Modules/DutyFlow/DutyFlowService.cs:1436-1446` 在设置 `CustomFlowsDirectory` 后返回 `(null, custom)`。保持其完全替代默认流程目录的行为，不能再从官方根拼入缺失的流程。`src/AEAssist4/Modules/DutyFlow/DutyFlowRecorder.cs:620-645,668-677` 分别保存流程和录制样本；前者校验后原子保存，后者永不作为可执行流程。录制器、Studio、运行时共同遵循用户数据根覆盖及该例外，测试保存、重载、重启与取消自定义根。

### 2.1 迁移前必须对账，不能由主清单反推全部资产

以下数字来自 `5d4c7085` 的清单、目录和 Git 对象统计，是首轮对账基线，不是永远固定的业务限制。每项记录 `来源、稳定身份、角色、去向、激活状态、消费者、抽样证据`。按原文件逐项核销，允许多文件编译组，禁止同一源文件无说明地重复归属。去向为运行时、受版本控制的作者源、可再生成产物或隔离待确认；未分类不能发布迁移。

| 盘点结果 | 处置与必须证明的事 |
|---|---|
| 13 个副本轴中，`dsr` 对应宿主 `dsw2` | `data/packs/_official/timeline/encounters/ultimate/dsr.encounter.json:4-11` 与 `data/packs/_official/duties/manifest.json:33-40` 同指 Territory 968、CFC 788（文件已迁入 pack，内容与行号未变；基线路径为旧根）。保留两个原始键，显式映射到 `dsw2`；数值只作核对，冲突或多解拒绝自动归并 |
| 422 个条目中有 92 个 `bmrCategory` 不在原八类中，包含 48 个深层迷宫、9 个寻宝条目 | 分类只用于展示。未分类和新增分类保留原始值，不按文件夹猜身份，不因分类缺失而丢弃或改成普通副本 |
| 攻略、标点各 37 份，各有 21 个文件名键不在主清单 | 未同名不等于废弃，也不代表已启用。核对内部键、显式引用、攻略选项和标点绑定。未挂载脚手架留在版本控制，默认不激活；不得按近似名称自动挂载 |
| `jobs/` 1849 个文件的 Git blob 均不同；1576 份 C# 中 1269 份含 `OnMechanic(`，约 80.5% | 文本不同不等于行为不同，存在监听也不等于正确执行。共享前按事件、队位、提前量、条件、重试、确认和冷却对照静态计划，不能仅凭文件相似合并 |
| `acr/config/timelines/tools/` 有 58 个受控文件，位置规划源存在实际消费者 | `data/packs/_official/timeline/jobs/savage/ai.sam/m10s.job.json:29-35`（迁移前为 `acr/config/timelines/_baseline/...`）的证据引用及 `acr/config/timelines/tools/audit_pos_matrix.py:153` 都读取主计划。`plans/*.pos-plan.json`、人工证据、修正和生成工具保留在 `acr/config/timelines/` 的 Git 追踪；不随运行包发布不等于移到 `artifacts/`。仅可重复生成的临时报告和缓存进可丢弃目录 |

**野外内容单独验活（最终边界：未验证）。** 迁移前野外由 194 份 `overworld/scripts/` 与 194 条野外登记组成；S2 全量迁移后这 **195 个文件**（`overworld/overworld.json` + 194 个野外 `.cs`）物理位于 `data/packs/_official/duties/overworld/`（运行时 `Packs/_official/duties/overworld/`），但**不入 `pack.json`**、不经条目解析或激活：`ContentPackResolver` 对 overworld 键恒 `NotFound("overworld-legacy-only")`，无 `overworld` 条目角色；`DutyDataCatalog` 从官方 duties 根读取可选 `overworld/overworld.json`。真实激活链路（敌对 DataId 扫描/狩猎/任务战）**未验证**，不得视为已激活或已修好。基线分析：野外 `entryKey` 与主清单 `dutyKey` 忽略大小写直接匹配为 0；`src/AEAssist4/Modules/Mechanics/EncounterHost.cs` 的野外辅助查找曾需按键取 bundle 而常规切换按 Territory 查找，需核实生产入口。

对每个野外条目保留 `(entryKey, DataId, territoryId, 来源)`，不能凭 `TerritoryId=0` 或复用的 CFC 合并。以真实更新路径依次验证：区域/敌方 DataId 输入 → 选中逻辑身份 → 解析脚本组 → 实例激活 → 代表事件导致可观测输出 → 离场释放。仅调用辅助查找或编译成功不算通过。记录 `active / inactive / unresolved`；原未激活内容不得因迁移静默启用。旧根已删除，未验证组不再保留旧根读取；修复与迁移分开，激活验证仍为未完成边界。

## 3. 逻辑索引、身份与选择规则

**索引 `pack.json`**（自动生成、禁止手改，官方索引位于 `data/packs/_official/pack.json`）：`schema`、`schemaVersion`、`packId`、`origin`（`official`/`managed`/`local`）、`sourceId`、`version`、`priority`、`entries[]`。条目 = `dutyKey`（规范键）、`role`、`variant`（非空）、`root`（仅 `bundle`）、`path`（包内相对路径，`duties/...` 或 `timeline/...`）、`sha256`、`sourceId` 及角色所需关联键（`territoryId`/`cfcId`/`encounterId`/`acrId`/`scriptKey`/`scriptStep`/`strategyId`）；`jobAxis`/`forecast` 必须携带 `encounterId` + `encounterHash`。条目的唯一键是 **`(dutyKey, role, variant)`**，不是 `dutyKey+role`：

| 角色 `role` | 内容 / 载体 | `variant` 示例 | 关联键 |
|---|---|---|---|
| `encounterScript` | 机制脚本（C#，`duties/scripts/<dutyKey>/` 一组；源码 `data/packs/_official/duties/scripts/...`） | 脚本组，如 `main`/`d26snowcloak` | `scriptDirectory` |
| `encounterAxis` | 副本轴文件（`.encounter.json` v4） | `encounterId`，如 `m10s`/`fru` | `territoryId`/`cfcId` |
| `jobAxis` | 职业轴文件（`.job.json`） | `acrId`，如 `ai.blm`/`ai.sam` | `encounterId` + `encounterHash` |
| `jobScript` | 职业脚本（C#） | `acrId`/脚本组，如 `ai.blm/P01_P1` | `acrId`、阶段集合 |
| `forecast` | 可选预报（`<slug>.forecast.json`） | `encounterId`，如 `m10s` | `dutyKey` + `encounterId` + `encounterHash` |
| `flow` / `flowScript` | 流程 JSON / 流程脚本 C# | 流程键（如 `default`）/ `scriptKey`（`1062_snowcloak`） | `territoryId`、`scriptKey`、`scriptStep` |
| `strategy`/`waymark`/`static` | 纯 JSON 元数据与静态表 | `strategyId`/预设 id/表 id | 按角色声明 |

同一副本的多个职业轴不会撞键。表中职业变体为单轴简写；有多套对策时规范键还含职业轴自身的稳定 `id`，相应脚本按 `acrId/轴id/脚本组` 归属。保留现有用户选轴，不按文件名合并。多文件编译组列出有序 `files[]`（各含相对路径和哈希），内容比较覆盖组内全部文件和绑定，禁止把副本整目录递归当机制脚本；现有 `src/AEAssist4/Modules/Mechanics/EncounterHost.cs:728-759` 会递归收集 `.cs`。全局静态表使用保留作用域 `@global`，不能作为真实副本候选。

**唯一包根与 `bundle` 别名（S2 全量迁移后）**：官方索引只保存唯一受限根别名 `bundle`（=包自身物理根 `data/packs/_official/`），`path` 为包内相对路径（`duties/...` 或 `timeline/...`）；`duties`/`timeline` 只是物理子目录，不再是条目根别名。S0 设计的旧根别名 `duties`/`timeline`、旧根回退与跨包回退已随 S2 移除；`ContentPackRoots` 仅 `BundleRoot`，`ContentPackPathPolicy` 只接受 `bundle`，`ContentPackLocator` 只按 `pack.json` 实存解析（不从仓库祖先或旧根自动发现）。宿主工程和宿主工具不硬编码 ACR 源路径；根别名不能是用户提供的任意绝对路径，不把 `../` 写进清单。

- **别名与路径限定根**：`territoryId`/`cfcId`/`encounterId`/`acrId`/`scriptKey`/`scriptStep`/`strategyId` 只能在所属包清单或流程内声明并解析到本包条目；`jobAxis`/`forecast` 的 `encounterId` 只在**同一官方包**的 `encounterAxis` 条目解析（`TryResolveEncounterAxis`），无跨包或旧根回退。所有解析结果必须仍在包根内：`path` 为包内相对路径，拒绝 `..`、绝对路径、设备名、符号链接逃逸、ADS 等（`ContentPackPathPolicy` 与 `EncounterHost` 根内校验）；`scriptKey` 必须命中同包 `flowScript`（`DutyFlowScriptHost` 字符集校验），`scriptStep` 必须命中该流程的 `Script` 节点，`phaseId` 必须命中绑定 `encounterAxis` 的 `phaseGraph`。
- **标识与冲突**：`packId` 规则以 `ContentPackPathPolicy`/`ContentPackValidator` 现行实现为准：ASCII 字母或数字起始、`<=64`、仅 `[A-Za-z0-9._-]`、不占用保留名 `_baseline`/`encounters`/`jobs`/`default`/`tools`（`local` 为本地稿保留；`_official` 是唯一允许下划线开头的官方只读 id，仅官方包可用）。**不再引用 `TimelineRepositoryLayout` 作为 packId 规则来源**（该 public 类型仅因 ABI 兼容保留，已不参与内容包 id 规则、运行时扫描或校验）。`dutyKey` 大小写不敏感判重；同一包内重复 `(dutyKey, role, variant)` 拒绝；`origin`/`sourceId` 仅供展示/校验，官方身份只由只读位置与保留 id 判定。以 1062 为例：`dutyKey=d26snowcloak`（`data/packs/_official/duties/manifest.json:754-760`）、流程文件按 `territoryId=1062`（`data/packs/_official/duties/flows/1062.flow.json:3-5`）、步骤绑定 `scriptKey=1062_snowcloak`（`:137-138`）；索引无损表达该别名，不为“统一键”改名破坏既有引用。
- **来源不是优先级。** `(dutyKey,role,variant)` 仅在一个来源内唯一；跨包身份另含 `sourceId`（生命周期核心多来源时）。运行时只加载官方 `_official`，`sourceId=_official`；不存在第三方仓库候选。清单 `priority` 仅作展示提示，不参与生效裁决。不同 `sourceId` 同名同哈希条目在索引/核心中并存、不折叠；内容相同不是删除候选的依据。
- **本地稿（独立写、绑定基包、冲突禁用保稿；生命周期核心）**：对受管包的编辑默认写入独立本地稿（`<packsRoot>/local/<draftId>/`），记录 `basePackId`、`baseVersion`、`baseHash`（基包版本 + 内容哈希），不原地改写基包；基包更新导致绑定失效或与其他来源冲突时，草稿被禁用并保留在磁盘，不得删除、覆盖或自动套用到新基包，需用户显式 rebase/提升后才重新生效。受管包更新只替换托管包自身，不触碰本地稿（当前仅 `ContentPackLifecycleService` 核心；远端下载/UI 未接）。
- **读/写分区**：官方区只读（`RuntimePathLayout` 现仅 Packs 布局：`PacksDirectory`/`BundledPacksDirectory`/`OfficialPackDirectory`/`OfficialDutiesDirectory`/`OfficialTimelineDirectory`；旧 `Duties`/`Timelines` 字段已删除；`_official` 与内置 Packs 只读）。编译缓存写用户 `Packs/.cache`，草稿写 `Packs/local/<draftId>/`；受管包位于 `pluginConfigs/AEAssist4/Packs/<packId>/`（安装记录保存来源/版本/内容哈希），运行时当前不加载。离线资产 `acr/config/timelines/_bmr_drafts/`、`acr/config/job-profiles/` 不进入生效包；`data/drafts/` 不再存在。

| 来源 | 位置 | 信任 / 授权 | 更新与失败 |
|---|---|---|---|
| 官方 `_official` | 随包只读区（源码 `data/packs/_official/`，运行时 `Packs/_official/`） | 仅由发布链分发与只读位置判定，非清单自报 | 运行时唯一加载来源；只读，不可被安装/卸载/覆写 |
| 受管 `managed` | `Packs/<packId>/` + 安装记录 version/hash（本地源目录安装核心；远端下载/UI 未接） | 用户显式安装（核心），并由用户配置授权角色；原地编辑默认另存本地稿 | 仅原子替换自身；更新失败回滚；不触碰本地稿；运行时当前不加载 |
| 本地稿 `local` | `Packs/local/<draftId>/` | 用户显式保存/启用（核心）；不自带官方或授权标记 | 绑定基包版本；基包更新或冲突时禁用保稿；运行时未接 |
| 离线作者资产 | `acr/config/timelines/_bmr_drafts/`、`acr/config/job-profiles/`（`data/drafts/` 已不存在） | 不参与运行时，不进入 `pack.json` | 显式提升/发布后才转为本地稿（未接） |

### 3.1 安装、授权和选择是三件事

`docs/contracts/timeline-repository-v1.md` 与 `docs/contracts/external-acr-repo-v1.md` 已改为「已退役」历史文档：旧 v1 时间轴仓库/外部 ACR 仓库安装器、`Timelines/<repo>/`、`timeline-repo.json` 安装语义、界面仓库页签与下载/更新入口均已删除，不再继续工作、不保留兼容。运行时时间轴候选只来自官方包 `Packs/_official` 的 `pack.json`（`jobAxis` 按 `acrId`+`territoryId`，加未被覆盖的独立 `encounterAxis`）；候选 `Name`=文件 stem、内部 `RepositoryId=_baseline`、临时选择仅本会话。受管包/本地稿的授权与选择仅由 `ContentPackLifecycleService` 可测试核心提供，未接入运行时/UI；核心中授权只允许该版本参与选择，不替用户切换。

| 角色 | 谁决定生效 | 撤销、缺失或更新 |
|---|---|---|
| v4 副本轴、职业轴及其脚本 | 只来自官方包 `pack.json` 的 `jobAxis`/`encounterAxis` 条目；候选 `Name`=文件 stem、内部来源 `_baseline`；只有本会话临时选择，不持久化、不自动合并；无第三方仓库候选 | 候选消失则清临时选择；无合法轴继续无轴循环。不按同名换绑或回退旧根 |
| 职业轴依赖的副本轴 | 只在同一官方包 `encounterAxis` 解析（`TryResolveEncounterAxis`）；必须核实 `encounterId` 与 `encounterHash`；哈希错误即拒绝该职业轴 | 不从其他包或旧根补齐零散 C# 文件；无跨包/`_baseline` 旧目录/`timelines/default/` 回退 |
| 可选预报 | 只跟随官方包内实际绑定的副本轴来源、哈希和当前攻略，不独立按文件名抢占；不从其他来源或旧根挑选 | 切轴、切攻略或撤权先清旧预报；失配仅让相应预报不可用（`role=forecast` 运行时候选未接，未验证） |
| 机制/流程脚本 | 显式 `Mechanics.CustomDutiesDirectory`/`CustomFlowsDirectory` 完全替代官方根（用户 `Duties/flow-scripts`/`config/Duties/flows` 覆盖仍优先）；受管包角色组仅生命周期核心（未接运行时/UI），声明依赖必须在组内闭合 | 核心撤销后恢复原合法来源；不能在当前战斗半途把新旧状态机拼接；失败沿用可用旧组或禁用 |
| 攻略与标点 | 运行时来自官方包 `strategy`/`waymark` 条目（39/39）；受管包按来源与预设身份并列仅核心，核验地图、攻略与标点引用 | 切换不隐式切换职业轴或加载代码 |
| 本地稿 | 编辑不即生效（核心）；仅对用户选定的基包、版本和资源哈希启用指定修改；脚本修改须形成完整独立编译组；运行时/UI 未接 | 基包变化禁用保稿；同一基项同时启用两份互斥修改时拒绝新激活事务，保留原选择并列出冲突 |

**双读已不存在（S2 后唯一入口为 `pack.json` + 包根）。** 索引是唯一发现入口，不再从旧路径/旧目录发现或去重；同源同代内容不一致拒绝整包与切换。运行时只加载官方 `_official`；运行中不接管新安装的包，按原有下次进本/显式重载时点重新解析（核心语义），撤权则立即停止派发并排空（核心）。旧 v1 仓库的界面安装、更新、卸载、编辑器打开和作者技能生成 v4 的原路径均已退役；Studio 改为 Packs 布局（`<packsRoot>/<packId>/timeline/{encounters,jobs}`，`_official`/内置只读，部署默认 `local`）。

## 4. v4 阶段图与 `<slug>.forecast.json` v1

- **哈希口径**：`TimelineScheduleHash.Of` 只哈希运行期语义（段、目标、爆发窗、事件、身位锁、`phaseGraph` 的阶段/事件/转场/同步点），不含 `phase.Name`/`event.Name`/`*I18n`（`src/AEAssist4.CombatRoutine.Contracts/Timeline/TimelineScheduleHash.cs:7-134`）。改阶段图/事件/转场会变更 `encounterHash`，L1 报 `L1-ENCOUNTER-HASH-MISMATCH`（`acr/tools/AEAssist4.Timeline.Validator/Validation/TimelineL1Validator.cs:210-227`），运行时同样拒绝（`src/AEAssist4/Modules/CombatRoutine/Timeline/EncounterTimelineLoader.cs:679-691`）；增删预报不在 `schedule` 内，哈希与既有职业轴绑定不变。
- **文件契约（与主设计 §4.2 一致，不另设语义数组）**：与 `<slug>.encounter.json` 同目录放 `<slug>.forecast.json`，顶层仅 `schemaVersion: 1`、`dutyKey`、`encounterId`、`encounterHash`、`coverage[]`、`windows[]`（可选 `strategyId`）；不进入 schedule 哈希，也不作为轴候选。

| 结构 | 字段 | 校验与语义 |
|---|---|---|
| `coverage[]` | `phaseId`、`kind`、`slots`、`startMs`、`endMs` | `kind ∈ {move, disengage, station}`；只声明该阶段/槽位/时间段的**计划需求**已标注，不代表几何安全；未声明覆盖的单个有效窗口仍可提供正向需求，窗口外未知 |
| `windows[]` `move` | 公共 `id`/`phaseId`/`kind`/`slots`/`startMs`/`endMs` + `deadlineMs`、`distanceYalms`、`continuous` | `start < end`、`start ≤ deadline < end`、有限非负；表达最晚起步、距离与是否连续 |
| `windows[]` `disengage` | 公共字段 + `minRangeYalms`、`maxRangeYalms`、`targetKey` | 范围上下界有序，边界按目标碰撞圈边缘解释；目标不可解析则该项未知 |
| `windows[]` `station` | 公共字段 + `anchorKey` | 可停留区间为 `[startMs, endMs)`；锚点不可解析则该项未知 |

- **公共约束**：`id` 非空且同阶段唯一，`slots` 非空（`["*"]` 表示全员），未知版本/字段整份拒绝；`strategyId` 不匹配则不适用。控制、伤害、身位与停手直接投影现有来源，不得由伤害事件凭空生成个人走位；v1 不接受概率或联合分支字段，不设 `moveDemand`/`semantics` 等第二套结构。
- **发现与绑定**：官方包 `timeline/` 内与 `<slug>.encounter.json` 同目录同名的 `<slug>.forecast.json` 为伴随文件；`pack.json` 可登记 `role=forecast` 条目（当前基线无真实预报，索引 `forecast=0`）；`role=forecast` 的运行时 `manifestCandidates` 选择尚未接入（未验证）。运行时 `EncounterForecastLoader.LoadCompanion` 只读同目录伴随文件；实际绑定必须通过官方包来源、`dutyKey` 映射、`encounterId`、`encounterHash` 与阶段校验；若接入清单候选，清单角色与伴随指向同一文件/哈希则去重为一份，不同文件或多候选无法唯一绑定按歧义拒绝整份注解；不扫描旧目录/第三方仓库。
- **失败规则**：预报缺失按原 v4 轴运行；格式错误、哈希不符或歧义隔离整份注解并记录来源与原因，不让旧一代注解黏在新轴上；热替换在更新边界发布只读快照，注解变化有独立内容修订；生效解只降级为该切片未知，不阻塞 encounter/job 轴，不自动回写/同步 `encounterHash`。预报不改变 `TimelineScheduleHash` 与 `responses/*.json` 绑定。

## 5. 按角色编译、显式授权与整组回滚

| 角色 | 编译/校验入口（现状） | 约束 |
|---|---|---|
| 机制脚本 | `EncounterHost` 预编译，`EncounterScriptCompiler` + `ScriptSafetyPolicy.CreateTrustEcsPolicy()`（`src/AEAssist4/Modules/Mechanics/EncounterHost.cs:550-580,625,733`；`src/AEAssist4.Scripting/ScriptSafetyPolicy.cs:87-96`） | 禁 unsafe/`SetPos`/Core 引用；只写用户可写缓存；用户脚本先于内置 |
| 流程脚本 | `DutyFlowScriptHost` + `CreateDutyFlowPolicy()`（`src/AEAssist4/Modules/DutyFlow/DutyFlowScriptHost.cs:123,199-235`；`ScriptSafetyPolicy.cs:99-107`） | 仅按 `scriptKey`/`scriptStep` 驱动；缺失或失败走 `ScriptFailed`/`ScriptUnavailable`，不静默跳过 |
| 时间轴轴文件与脚本 | `TimelineScriptCompiler`/`TimelineScriptHost`，`WithAllowUnsafe(true)` + `TLSC`/`TLPL`/`TLEN` 静态提取（`src/AEAssist4.Scripting/TimelineScriptCompiler.cs:27-31`） | 仅活动 ACR 对应轴参与（`EncounterTimelineLoader.cs:396,469`）；引用须命中白名单 |
| ACR（外部依赖，不是内容包角色） | `PackageAssemblyLoadContext` + `CombatRoutinePackageAttribute` ABI 握手 | 只按职业能力绑定，不从内容包加载 ACR 二进制 |

- **按角色编译**：`role` 决定编译器与安全策略，跨角色声明直接拒绝（机制脚本不能当轴文件、流程脚本不能当机制脚本）；各角色编译结果与负缓存相互独立，单角色失败不波及其他角色与包；缓存键含源码哈希与策略版本（`ScriptSafetyPolicy.PolicyVersion`），换策略不命中旧缓存。
- **显式授权（不信包自报；生命周期核心）**：官方身份只由发布分发与只读安装位置/保留 id 判定；授权只由宿主用户配置与显式操作记录判定，并按包内容哈希/版本绑定，内容变更后不自动延续。包清单自报的 `origin`/授权角色/官方标记不作为放行依据，仅可作展示提示。`managed`/`local` 的脚本与预报未授权不编译、不生效；撤销授权立即卸载对应脚本并停用预报。**旧的外部 ACR/时间轴仓库地址安装、下载、更新与 `CombatRoutineSettings.ExternalAcrSources`/`TimelineRepositorySources` 已删除**；受管包仅由 `ContentPackLifecycleService` 本地源目录安装（测试核心），放置/安装不等于授权；草稿不会自动进入生效集；用户包授权/生命周期 UI 未接（未验证）。
- **整组原子与回滚（核心）**：`ContentPackLifecycleService` 已实现暂存（`.staging`）、备份（`.backups`）、原子替换、失败回滚与卸载（`.trash`），取代已删除的 `TimelineRepositoryInstaller`（Repository 安装器整体退役）。安装源目录先做静态完整性检查，用户授权后才编译目标角色（核心）。激活时一次校验所选组的依赖、身份与内容，失败不发布；卸载仅移除该来源，按 §3.1 重新解析（核心）。禁用不删除文件，不卸载 `_official` 官方包。

**区分三个失败时点。** 安装先写暂存区，未获授权不得为验证而执行脚本（核心）。激活前校验整组，失败继续旧版；已经生效的 v4 轴在运行中遇到可选伴随文件过期，仅失去该预报。切换时记录待发布代次，在更新边界原子替换内存索引，旧回调排空再释放其加载上下文。中断重启按最后一次提交记录恢复整组，禁止将新轴与旧脚本拼接；若旧版也已撤权，退到下一合法来源而非恢复它。运行时当前只读 `_official`，用户包不会在战斗中接管。

## 6. 校验、门禁与发布接入

- **分工**：宿主 `DutyDataGen validate-pack --pack data/packs/_official` 负责副本身份、别名、角色、根别名/路径、文件完整性、机制与流程、overworld 拒绝与交叉引用；ACR `Timeline.Validator validate --level=all --pack data/packs/_official` 负责索引/分层（L1–L3）、阶段图、职业能力/命令、指纹、forecast 绑定与 L5 临时包 staging。两侧各自运行并上传报告；**跨侧报告绑定对账尚未实现（未验证）**，不宣称已做；宿主工具不得读 ACR 实现，单侧通过不能代替另一侧。`index --pack data/packs/_official`、`validate-pack` 与 `validate --level=all --pack` 均已落地；逐轴 `validate --level=all --encounter ... --job ...` 仍保留。
- 时间轴 `validate --level=all` 增加预报校验（L1 结构/哈希/字段白名单、L2 阶段与 `phaseId` 引用、L3 索引关联）；`sync-encounter` 重算 `encounterHash` 后同步 job 轴，但不得自动改写 forecast，须显式重建并校验。
- 变更探测/门禁（`.agents/scripts/verify.ps1`、`tools/gate/gate-run.ps1`）已改为 `data/packs/**` → 两侧 pack 校验；作者规划源 `acr/config/timelines/{tools,plans}` → 规划源检查；纯 `data/packs/**`→`content-pack-only`、纯规划源→`timeline-only`；旧 `data/duties`/`_baseline` 轴路由与 `duty-data-only` 已移除。打包 smoke 的基准/索引缺失已改硬失败（`package-timeline-skills.ps1` 改新路径并跑 L1–L5 PASS / `PACK PASS` / verify-acr / studio）；`node tools/gate/test-verify-routes.mjs` 9 样本 PASS。
- 跨平台检查还包括 `.agents/scripts/verify.mjs`、`.github/workflows/linux-headless.yml`、`.github/workflows/gate.yml`。已用 9 个变更样本验证 `verify.ps1`/`verify.mjs` 路由同构（`test-verify-routes.mjs` PASS）；新根错误必须触发对应数据校验而不是只编译。四个时间轴技能与 AGENTS/README 已同步 Packs 路径、`--pack` 与 `--packs-dir/--pack-id`；旧 v4 作者产物仍可经 pack 选择与回读。两条 CI workflow 仅静态修改、未实际运行（Linux/CI 未跑）；跨侧报告绑定对账未实现。旧目录已随 S2 全量迁移下线（非另案），`data/duties/`、`acr/config/timelines/_baseline/` 与运行时旧根均删除。

现行验收命令（已在 S2 执行；最终读数见 [任务与门禁](tasks.md)）：

```powershell
dotnet Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll index --pack data/packs/_official
dotnet Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll validate-pack --pack data/packs/_official
dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll validate --level=all --pack data/packs/_official
powershell -NoProfile -ExecutionPolicy Bypass -File .agents/scripts/verify.ps1 -Scope all -AllTests
powershell -NoProfile -ExecutionPolicy Bypass -File tools/gate/gate-run.ps1 -Tier full
cmd /c build-release.bat full
```

## 7. 硬验收样本

1. **1062 机关流程（多键别名）**
   - 证据：`data/packs/_official/duties/flows/1062.flow.json` 共 16 节点，含 3 个 `Script` 节点 `script_key1_and_door`/`script_gauntlet_room`/`script_key2_and_door`（`:127,240,267`），绑定 `scriptKey=1062_snowcloak` 的 `key1_and_door`/`gauntlet_room`/`key2_and_door`（`:137-138,250-251,277-278`）；`data/packs/_official/duties/flow-scripts/1062_snowcloak.cs:34,49-55` 按 `StepKey` 分发、未知步骤 Fail；`data/packs/_official/duties/scripts/d26snowcloak/D26snowcloakEncounterScript.cs:12-13` 自报 `Key=d26snowcloak`/`TerritoryId=1062`（文件已迁入 pack，内容与行号未变）。
   - 验收：`pack.json` 无损解析 `territoryId=1062`↔`dutyKey=d26snowcloak`↔`scriptKey=1062_snowcloak`，三步骤绑定、顺序、失败分支与用户覆盖优先级（`DutyFlowService`/`DutyFlowScriptHost`）迁移后一致；`ContentActivationParityTests` 与 `ContentPackResolutionTests` 覆盖。
2. **M10S 队位减伤与 D1 牵制确认**
   - 证据：`data/packs/_official/duties/manifest.json:1528-1532` 定义 `dutyKey=m10s`（territory 1323、CFC 1071、strategies/waymarks 同名）；`data/packs/_official/duties/scripts/m10s/M10sEncounterScript.cs:14-15` 与 `data/packs/_official/duties/strategies/m10s.strategies.json:3` 同键；`data/packs/_official/timeline/encounters/savage/m10s.encounter.json:2,110-111` 为 schema v4 阶段图；`data/packs/_official/timeline/jobs/savage/` 下 21 份 `m10s.job.json` 全部 `encounterId=m10s`、`encounterHash=af7f216a96e396d6`（例 `ai.blm/m10s.job.json:13-18`），其中 19 份为 `P01`–`P04`，`ai.bard`/`ai.mch` 2 份合并为 `P01`,`P02`,`P03_p3_p4`（`ai.bard/scripts/m10s/P03_p3_p4.cs:12` 声明 `p3`,`p4`）。
   - D1 牵制链：近战职业在 P1 炽焰冲击 `p1_46518_1` 与 P3 炽焰冲击 `p3_46464_1` 上以 `ForPositions(PartyPosition.D1)` 绑定 `mit.party.feint` 并确认，如 `data/packs/_official/timeline/jobs/savage/ai.sam/scripts/m10s/P01_P1.cs:14-19`（`RetryUntilWindowEnd` + `Confirm("feint", timeoutMs: 4000, phaseBound: true)`）与 `ai.sam/scripts/m10s/P03_P3.cs:15-20`；各职业的提前量差异（如 `ai.nin/scripts/m10s/P01_P1.cs:14-19` 的 `leadMs: 12500`）与 `ForPositions`/命令/确认键均须保留。
   - 验收：21 条轴归入同一副本包、绑定同一哈希、脚本集合与阶段声明不变；D1 牵制链的槽位、命令、提前量、`Confirm` 键与超时不变，L2/L3 通过；无 forecast 与新增合法 forecast 两种情形均通过且哈希不变。
3. **FRU 分支等价**
   - 证据：`data/packs/_official/timeline/encounters/ultimate/fru.encounter.json` 为 7 阶段；`p3` 同时有 `p3→p3-end`（priority 3）与直达 `p3→p4`（priority 2/0/-10，`:1260,1279-1296`），`p4` 有 `p4→p4-end` 与 `p4→p5`（`:1925,1944-1952`）；21 份 `fru.job.json` 哈希全为 `508e4171ceb50a9f`（例 `data/packs/_official/timeline/jobs/ultimate/ai.blm/fru.job.json:13`），5 个脚本覆盖 7 阶段，`P03` 声明 `p3`,`p3-end`（`ai.bard/scripts/fru/P03_P3.cs:9`；`ai.blm/.../P03_P3.cs:7-8,45` 用常量）、`P04` 声明 `p4`,`p4-end`（`ai.bard/.../P04_P4.cs:9`；`ai.blm/.../P04_P4.cs:7-8,39`）。
   - 验收：L5 已生成 `normal`/`fast-kill`/`slow-kill`/`perturb±300ms` 与 `branch-<phase>-opt*`（`acr/tools/AEAssist4.Timeline.Validator/Validation/TimelineL5Simulator.cs:1024-1057`），且投影把 `p4-end`/`p5-end` 等过渡阶段计入典型路径（`src/AEAssist4.Scripting/TimelineScriptPlanExtractor.cs:915-917`）；迁移前后分支边/优先级/进入偏移、21 轴哈希与 `plan.Phases` 集合一致，L5 轨迹结果等价。
4. **Studio/编辑器重开与隔离安装回读**
   - 证据：Studio 改为 Packs 布局（指针 `schemaVersion=2`：`packsDir`/`bundledPacksDir`/`bundledAcrDir`/`acrDir`/`logDir`；`StudioWorkspaceDiscovery` 扫 `<packsRoot>/<packId>/timeline/{encounters,jobs}`；`_official`/内置只读，部署默认 `local`；v1 指针忽略并回退磁盘探测）；受管包暂存/备份/原子替换/回滚由 `ContentPackLifecycleService` 核心提供；发布由 `build-release.bat`、`tools/stage-dev-timelines.ps1`、`tools/package-dalamud-release.ps1` 仅 staging/打包 `Packs/_official`。
   - 验收（S2 最终，2026-12-28）：`verify all` exit 0/316s/9152 用例 0 failed；FullGate 18/18 步 exit 0（Benchmark gate 40/40、24 个 `*decisions` 0.00256）；`build-release.bat full` exit 0/44.1s，`Output/Release` 仅 `Packs/_official`（2660 files）、无 `Duties/`/`Timelines/`，ZIP 2746 files/14.24 MB、仅 `Packs/_official` 2660 条、readback 2446 条全部 `root=bundle` 且哈希匹配，Studio tools zip 25.82 MB/181 files；隔离/解包根在无旧根、无源码目录下回读 2446 条与 M10S/FRU/1062 试点通过；`validate --level=all --pack` 2446 条 `PACK PASS`；`uwu` 逐轴 L1–L5 PASS（warnings=2）。详见 [任务与门禁](tasks.md)。

## 8. 落地顺序（已完成；历史计划与最终状态对照）

- **S0 逻辑索引**：先做来源与资产对账，再定义角色、变体、别名、根内路径、用户选择与本地稿绑定规则；两个校验器分工验证；消费者走索引。**最终状态**：S0 的双根/旧根回退未保留，S2 按用户确认改为全量迁移；最终 `pack.json` 2446 条全部 `root=bundle`，旧 `data/duties/`、`acr/config/timelines/_baseline/` 与旧根别名/回退均已删除。
- **S1 预报与角色授权**：按 §4.2 落地 `forecast` v1（`coverage`+三种窗）校验与运行时降级；按角色编译、宿主侧显式授权与卸载、本地稿独立写与冲突禁用保稿；整组回滚覆盖索引与全部角色。**最终状态**：forecast 校验与降级已落地（当前基线无真实预报，`forecast=0`）；按角色编译/授权/本地稿/整组回滚由 `ContentPackLifecycleService` 可测试核心提供，用户包授权/生命周期 UI 未接、运行时当前只加载 `_official`（未验证）。
- **S2 全量物理迁移**：原计划为“可选物理落位、保留旧路径只读回退”；**用户确认不考虑旧版本兼容后改为全量迁移**：运行时资产全部迁入 `data/packs/_official/{duties,timeline}/`，删除旧 `data/duties/`、`acr/config/timelines/_baseline/`、运行时/发布/组装布局中的 `Duties/`、`Timelines/` 以及旧 v1 时间轴/外部 ACR 仓库安装器；Studio 改 Packs 布局。**最终验收**：`verify all` exit 0/316s/9152 用例 0 failed（host 4307/native 80/ACR 4261/mechanics 335/dutyflow 114/dutydatagen 55）；FullGate 18/18 步 exit 0；`build-release.bat full` exit 0/44.1s、ZIP 2746 files/14.24 MB、readback 2446 条全 `root=bundle`。**保留边界**：overworld 195 文件物理迁入但不入索引、激活未验证；用户 pack 授权/生命周期 UI 未接；Linux/CI/真机未跑；Studio 无浏览器/真机冒烟；`openspec/specs` 中本变更相关规格已按最终 pack-only 口径同步。
