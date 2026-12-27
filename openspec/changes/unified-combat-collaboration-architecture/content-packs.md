# 内容包迁移详细专题：逻辑索引、v4 阶段图与独立预报

> 本专题展开主设计 §7「试点与独立交付边界」中的内容路径部分，并遵循 §4.2 的 `forecast` v1 契约与 §8 的验收口径。当前 HEAD 为事实基线，路径均相对仓库根；新增格式与参数均为待实施建议，不是现行 API。

## 1. 决策摘要

1. **v4 阶段图保留**：`acr/config/timelines/_baseline/encounters/**/*.encounter.json` 继续承载阶段图、触发器、同步点与退出阶段，不强制转 C#；现有 13 份副本轴、273 份职业轴与 1,576 个职业脚本按原语义加载。
2. **预报独立可选**：`<slug>.forecast.json` v1 只含 `coverage` 与 `windows` 两种结构，窗类型仅 `move`/`disengage`/`station`；以 `encounterHash` 绑定同一份 v4 `schedule`，不进入 schedule 哈希、不作为轴候选。增删预报不改 `encounterHash`，既有职业轴无需同步。
3. **逻辑索引先行**：工具生成 `pack.json`，把现有 `data/duties/` 与 `acr/config/timelines/_baseline/` 映射为统一逻辑包；宿主、Studio、校验器与门禁先切索引解析，本阶段不移动任何现有文件。`data/packs/_official/`（源码）与 `Output/<Config>/Packs/_official/`（运行时）是确认行为等价后的可选物理落位。
4. **操作规则**：官方只读、远端托管、本地稿分域；本地稿默认独立写并绑定基包版本；按角色编译；非官方脚本/预报须用户显式授权；安装更新整组原子替换、失败整组回滚；授权不采信包自报。
5. **硬验收样本**：1062 机关流程、M10S 队位减伤（含 D1 牵制确认）、FRU 分支等价、编辑器重开与安装包等价（第 7 节）。

## 2. 为什么不能直接搬：路径耦合审计

当前内容横跨 `data/duties/`（422 条 manifest、420 条自定义脚本、441 个机制 `.cs`、76 份 flow、2 份 flow-script、37 份 strategies/waymarks）与 `acr/config/timelines/_baseline/`（13 份副本轴、273 份职业轴、1,576 个职业脚本）。以下耦合点决定物理搬迁必须与逻辑索引解耦：

| 耦合点 | 现状证据 | 对迁移的约束 |
|---|---|---|
| 校验器工程嵌入 | `acr/tools/AEAssist4.Timeline.Validator/AEAssist4.Timeline.Validator.csproj:74` 嵌入 `_baseline/i18n/game-dict.json`；`:78-82` 复制 `acr/config/job-profiles/*.json` | 搬 `_baseline` 必须同步 csproj，否则 L1–L5/Studio 丢字典与职业档案 |
| 技能包打包 smoke | `tools/package-timeline-skills.ps1:220-223` 写死 `_baseline/encounters/ultimate/uwu`、`m10s` 与对应 job 路径；缺文件时仅告警跳过（`:247-248`） | 搬目录若不更新路径，CLI smoke 会静默跳过而非失败；须同步路径或改为硬失败 |
| 词典同步脚本 | `tools/sync-timeline-i18n-dict.mjs:24-27` 写死 `_baseline/i18n`、`_baseline/encounters`、`acr/config/job-profiles` | 否则词典生成/检查脱链 |
| Studio 运行路径指针 | `src/AEAssist4/Framework/Services/StudioToolsService.cs:190-202` 写 `BundledTimelinesDir`/`BundledDutiesDir`/`TimelinesDir`/`DutiesDir` | 新增包根必须扩展 pointer schema 并保持旧字段可读 |
| 流程目录与脚本解析 | `src/AEAssist4/Modules/DutyFlow/DutyFlowService.cs:1436-1446` 从 `<duties>/flows` 解析；`DutyFlowScriptHost.cs:199-235` 按 `scriptKey` 先用户后内置 | 1062 流程/脚本必须与索引一致；用户覆盖仍优先 |
| 变更探测与门禁分类 | `.agents/scripts/verify.ps1:143-153` 只识别 `data/duties/**` 与 `acr/config/timelines/**`；`tools/gate/gate-run.ps1:205-233` 分别归 acr/host | 新内容根不接入会被当作无关改动跳过数据校验 |
| 回放覆写 staging | `tools/AEAssist4.CombatReplay/Engine/ReplayOverrideStaging.cs:91-107` 读 `manifest.json` 按 `dutyKey`/`territoryId` 匹配后临时覆盖 | 索引必须保留该匹配语义，且用户覆写只在临时 overlay |
| 开发 staging 与发布 | `build-release.bat:175-222`、`tools/stage-dev-timelines.ps1:28-34,61-74`、`tools/package-dalamud-release.ps1:23-24,42-43,254-258,409-410`、`tools/publish-release.ps1:8` 写死旧根与必需清单 | 新布局须同时更新 staging、zip 打包与必需文件校验 |

不要以源码树代替发布清单：`tools/stage-dev-timelines.ps1:49-73` 选择性同步清单、轴、词典和职业目录，不能仅凭源目录有攻略就认定 ZIP 带攻略。`tools/package-studio-tools.ps1:280-281` 还用旧清单决定是否传入流程目录。迁移要同时检查源码、staging 和解包后的实际加载结果。

**自定义路径不是普通覆盖。** `src/AEAssist4/Modules/DutyFlow/DutyFlowService.cs:1436-1446` 在设置 `CustomFlowsDirectory` 后返回 `(null, custom)`。保持其完全替代默认流程目录的行为，不能再从官方根拼入缺失的流程。`src/AEAssist4/Modules/DutyFlow/DutyFlowRecorder.cs:620-645,668-677` 分别保存流程和录制样本；前者校验后原子保存，后者永不作为可执行流程。录制器、Studio、运行时共同遵循用户数据根覆盖及该例外，测试保存、重载、重启与取消自定义根。

### 2.1 迁移前必须对账，不能由主清单反推全部资产

以下数字来自 `5d4c7085` 的清单、目录和 Git 对象统计，是首轮对账基线，不是永远固定的业务限制。每项记录 `来源、稳定身份、角色、去向、激活状态、消费者、抽样证据`。按原文件逐项核销，允许多文件编译组，禁止同一源文件无说明地重复归属。去向为运行时、受版本控制的作者源、可再生成产物或隔离待确认；未分类不能发布迁移。

| 盘点结果 | 处置与必须证明的事 |
|---|---|
| 13 个副本轴中，`dsr` 对应宿主 `dsw2` | `acr/config/timelines/_baseline/encounters/ultimate/dsr.encounter.json:4-11` 与 `data/duties/manifest.json:33-40` 同指 Territory 968、CFC 788。保留两个原始键，显式映射到 `dsw2`；数值只作核对，冲突或多解拒绝自动归并 |
| 422 个条目中有 92 个 `bmrCategory` 不在原八类中，包含 48 个深层迷宫、9 个寻宝条目 | 分类只用于展示。未分类和新增分类保留原始值，不按文件夹猜身份，不因分类缺失而丢弃或改成普通副本 |
| 攻略、标点各 37 份，各有 21 个文件名键不在主清单 | 未同名不等于废弃，也不代表已启用。核对内部键、显式引用、攻略选项和标点绑定。未挂载脚手架留在版本控制，默认不激活；不得按近似名称自动挂载 |
| `jobs/` 1849 个文件的 Git blob 均不同；1576 份 C# 中 1269 份含 `OnMechanic(`，约 80.5% | 文本不同不等于行为不同，存在监听也不等于正确执行。共享前按事件、队位、提前量、条件、重试、确认和冷却对照静态计划，不能仅凭文件相似合并 |
| `acr/config/timelines/tools/` 有 58 个受控文件，位置规划源存在实际消费者 | `acr/config/timelines/_baseline/jobs/savage/ai.sam/m10s.job.json:29-35` 的证据引用及 `acr/config/timelines/tools/audit_pos_matrix.py:153` 都读取主计划。`plans/*.pos-plan.json`、人工证据、修正和生成工具保留 Git 追踪；不随运行包发布不等于移到 `artifacts/`。仅可重复生成的临时报告和缓存进可丢弃目录 |

**野外内容单独验活。** 194 份 `overworld/scripts/` 与 194 条野外登记不能直接算作 194 个已运行脚本。当前野外 `entryKey` 与主清单 `dutyKey` 忽略大小写直接匹配为 0。`src/AEAssist4/Modules/Mechanics/EncounterHost.cs:114-125,454-503,845-865` 的野外辅助查找还要按键取 bundle，而常规切换按 Territory 查找。这说明需核实生产入口，并非已经证明全部加载失败。

对每个野外条目保留 `(entryKey, DataId, territoryId, 来源)`，不能凭 `TerritoryId=0` 或复用的 CFC 合并。以真实更新路径依次验证：区域/敌方 DataId 输入 → 选中逻辑身份 → 解析脚本组 → 实例激活 → 代表事件导致可观测输出 → 离场释放。仅调用辅助查找或编译成功不算通过。记录 `active / inactive / unresolved`，迁移前后按条目比较；原本未激活的内容不得因迁移静默启用。若确认原链路不可达，将修复与迁移拆开，未验证组留旧根。

## 3. 逻辑索引、身份与选择规则

**索引 `pack.json`**（自动生成、禁止手改，逻辑索引位于 `data/packs/_official/pack.json`）：`schema`、`packId`、`origin`（`official`/`managed`/`local`）、`version`、`sourceUrl`（可选）、`priority`、`entries[]`。条目 = `dutyKey`（规范键）、`role`、`variant`（非空）、`path`、`sha256` 及角色所需关联键（`territoryId`/`cfcId`/`encounterId`/`acrId`/`scriptKey`/`scriptStep`/`strategyId`）；`jobAxis`/`forecast` 必须携带 `encounterId` + `encounterHash`。条目的唯一键是 **`(dutyKey, role, variant)`**，不是 `dutyKey+role`：

| 角色 `role` | 内容 / 载体 | `variant` 示例 | 关联键 |
|---|---|---|---|
| `encounterScript` | 机制脚本（C#，`data/duties/scripts/<dutyKey>/` 一组） | 脚本组，如 `main`/`d26snowcloak` | `scriptDirectory` |
| `encounterAxis` | 副本轴文件（`.encounter.json` v4） | `encounterId`，如 `m10s`/`fru` | `territoryId`/`cfcId` |
| `jobAxis` | 职业轴文件（`.job.json`） | `acrId`，如 `ai.blm`/`ai.sam` | `encounterId` + `encounterHash` |
| `jobScript` | 职业脚本（C#） | `acrId`/脚本组，如 `ai.blm/P01_P1` | `acrId`、阶段集合 |
| `forecast` | 可选预报（`<slug>.forecast.json`） | `encounterId`，如 `m10s` | `dutyKey` + `encounterId` + `encounterHash` |
| `flow` / `flowScript` | 流程 JSON / 流程脚本 C# | 流程键（如 `default`）/ `scriptKey`（`1062_snowcloak`） | `territoryId`、`scriptKey`、`scriptStep` |
| `strategy`/`waymark`/`static` | 纯 JSON 元数据与静态表 | `strategyId`/预设 id/表 id | 按角色声明 |

同一副本的多个职业轴不会撞键。表中职业变体为单轴简写；有多套对策时规范键还含职业轴自身的稳定 `id`，相应脚本按 `acrId/轴id/脚本组` 归属。保留现有用户选轴，不按文件名合并。多文件编译组列出有序 `files[]`（各含相对路径和哈希），内容比较覆盖组内全部文件和绑定，禁止把副本整目录递归当机制脚本；现有 `src/AEAssist4/Modules/Mechanics/EncounterHost.cs:728-759` 会递归收集 `.cs`。全局静态表使用保留作用域 `@global`，不能作为真实副本候选。

**S0 的双根如何不越界？** 官方逻辑索引只保存受限根别名 `duties` 或 `timeline` 加根内 `path`。由仓库顶层构建编排分别注入 `data/duties/`、`acr/config/timelines/_baseline/`，运行时则注入只读 `Duties/`、`Timelines/_baseline/`。宿主工程和宿主工具不硬编码 ACR 源路径，索引器接收各侧导出的中立条目。S2 的已搬迁组改用 `bundle`，指向该包物理根。第三方只能用自身 `bundle`；根别名不能是用户提供的任意绝对路径。跨根按身份和内容绑定，不把 `../` 写进清单。

- **别名与路径限定根**：`territoryId`/`cfcId`/`encounterId`/`acrId`/`scriptKey`/`scriptStep`/`strategyId` 只能在所属包清单或流程内声明并解析到本包条目；唯一允许的跨包回退是 `jobAxis`/`forecast` 按 `encounterId`+`encounterHash` 回退官方基线的 encounterAxis。所有解析结果必须仍在各自包根内：`path` 为包内相对路径，拒绝 `..`、绝对路径、设备名与符号链接逃逸（沿用 `src/AEAssist4/Modules/Mechanics/EncounterHost.cs:733-748` 的根内校验）；`scriptKey` 必须命中同包 `flowScript`（字符集校验见 `src/AEAssist4/Modules/DutyFlow/DutyFlowScriptHost.cs:237-255`），`scriptStep` 必须命中该流程的 `Script` 节点，`phaseId` 必须命中绑定 `encounterAxis` 的 `phaseGraph`。
- **标识与冲突**：`packId` 沿用时间轴仓库 id 规则（ASCII 字母数字起始、`<=64`、保留 `_baseline`/`encounters`/`jobs`/`default`/`tools`，见 `src/AEAssist4.CombatRoutine.Contracts/Timeline/TimelineRepositoryLayout.cs:15-37`），并新增保留 `_official`/`local`；`dutyKey` 大小写不敏感判重；同一包内重复 `(dutyKey, role, variant)` 拒绝；`_official` 仅限官方包。以 1062 为例：`dutyKey=d26snowcloak`（`data/duties/manifest.json:754-760`）、流程文件按 `territoryId=1062`（`data/duties/flows/1062.flow.json:3-5`）、步骤绑定 `scriptKey=1062_snowcloak`（`:137-138`）；索引无损表达该别名，不为“统一键”改名破坏既有引用。
- **来源不是优先级。** `(dutyKey,role,variant)` 仅在一个来源内唯一。跨仓库身份另含 `sourceId`；更新代次独立于稳定身份。清单 `priority` 仅作同来源展示提示，不参与生效裁决。内容相同也不是跨仓库删除候选的依据。
- **本地稿（独立写、绑定基包、冲突禁用保稿）**：对官方或远端托管包的编辑默认写入独立本地稿（`Packs/local/<draftId>/`），记录 `basePackId`、`baseVersion`、`baseHash`（基包版本 + 内容哈希），不原地改写基包；基包更新导致绑定失效或与其他来源冲突时，草稿被禁用并保留在磁盘，不得删除、覆盖或自动套用到新基包，需用户显式 rebase/提升后才重新生效。远端更新只替换托管包自身，不触碰本地稿。
- **读/写分区**：官方区只读（`RuntimePathLayout` 的 `Bundled*` 与持久化区分离，`src/AEAssist4/Framework/RuntimePathLayout.cs:93-126`）；编译缓存、索引快照与草稿只写用户可写区。远端托管包位于 `pluginConfigs/AEAssist4/Packs/<packId>/`，来源/版本/内容哈希由安装记录保存；仓库内 `_bmr_drafts/`、`data/drafts/`、`job-profiles/` 继续是离线资产，不进入生效包。

| 来源 | 位置 | 信任 / 授权 | 更新与失败 |
|---|---|---|---|
| 官方 `_official` | 随包只读区（源码 `data/packs/_official/`，运行时 `Packs/_official/`） | 仅由发布链分发与只读位置判定，非清单自报 | 可被逻辑覆盖，不可改写或卸载官方文件 |
| 远端托管 `managed` | `Packs/<packId>/` + 安装记录 `sourceUrl`/version/hash | 用户显式安装，并由用户配置授权角色；原地编辑默认另存本地稿 | 仅原子替换自身；更新失败回滚；不触碰本地稿 |
| 本地稿 `local` | `Packs/local/<draftId>/` | 用户显式保存/启用；不自带官方或授权标记 | 绑定基包版本；基包更新或冲突时禁用保稿 |
| 仓库离线草稿 | `_bmr_drafts/`、`data/drafts/`、`job-profiles/` | 不参与运行时，不进入 `pack.json` | 显式提升/发布后才转为本地稿 |

### 3.1 安装、授权和选择是三件事

`docs/contracts/timeline-repository-v1.md:63-87` 已规定候选并存、官方优先排序、临时选轴及更新生效时点。旧仓库按原清单、原安装器和原目录继续工作，读取时生成**内存索引**，不要求远端发布者立刻提供新清单，不回写远端根。仅显式迁入新包的内容使用新授权记录，不能以迁移为由把未选用的仓库变成默认策略。新包的授权只允许该版本参与选择，不替用户切换。

| 角色 | 谁决定生效 | 撤销、缺失或更新 |
|---|---|---|
| v4 副本轴、职业轴及其脚本 | 按场景和 ACR 过滤，官方优先展示；同名第三方保留 `名称@仓库id`，即使哈希相同也并列。保留原会话临时选择，不持久化，不自动合并 | 保持既有合法候选默认顺序。原选择消失则清临时选择并提示；不按同名换绑其他仓库。无合法轴继续无轴循环 |
| 职业轴依赖的副本轴 | 同仓优先，缺失才按现行官方及兼容扁平回退解析；必须核实 `encounterId` 与 `encounterHash`。同仓找到但哈希错误即拒绝该职业轴 | 不从另一包补齐零散 C# 文件；作为回退的副本轴仍使用自身完整编译单元 |
| 可选预报 | 只跟随实际绑定的副本轴来源、哈希和当前攻略，不独立按文件名抢占。跨来源预报引用官方轴时须显式选择该关联，不得因恰好同哈希生效 | 切轴、切攻略或撤权先清旧预报；失配仅让相应预报不可用 |
| 机制/流程脚本 | 原有用户根与自定义根规则保持；新包以用户明确指定的完整角色组替代，声明依赖必须在组内闭合 | 撤销后恢复原合法来源。不能在当前战斗半途把新旧状态机拼接；失败沿用可用旧组或禁用 |
| 攻略与标点 | 按来源和预设身份并列，用户选择，核验地图、攻略与标点引用 | 切换不隐式切换职业轴或加载代码 |
| 本地稿 | 编辑不即生效。仅对用户选定的基包、版本和资源哈希启用指定修改；脚本修改须形成完整独立编译组 | 基包变化禁用保稿。同一基项同时启用两份互斥修改时拒绝新激活事务，保留原选择并列出冲突 |

**双读去重的单位是同一安装的两个入口。** 同一来源同一代、同一逻辑身份、同一内容从索引和旧路径发现两次才折叠；同源同代内容不一致拒绝切换。不同仓库之间不得据此折叠。运行中不接管新安装的仓库，按原有下次进本/显式重载时点重新解析，撤权则立即停止派发并排空。迁移期保留 v1 仓库的界面安装、更新、卸载、编辑器打开和作者技能生成 v4 的原路径。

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
- **发现与绑定**：优先按清单 `role=forecast` 发现；逻辑索引阶段旧目录下只读同目录同名伴随文件。实际绑定必须通过仓库、`dutyKey` 映射、`encounterId`、`encounterHash` 与阶段校验；清单角色与旧伴随若指向同一文件/同一哈希则去重为一份，指向不同文件或存在多份候选无法唯一绑定时按歧义拒绝整份注解。
- **失败规则**：预报缺失按旧轴运行；格式错误、哈希不符或歧义隔离整份注解并记录来源与原因，不让旧一代注解黏在新轴上；热替换在更新边界发布只读快照，注解变化有独立内容修订；生效解只降级为该切片未知，不阻塞 encounter/job 轴，不自动回写/同步 `encounterHash`。预报不改变 `TimelineScheduleHash` 与 `responses/*.json` 绑定。

## 5. 按角色编译、显式授权与整组回滚

| 角色 | 编译/校验入口（现状） | 约束 |
|---|---|---|
| 机制脚本 | `EncounterHost` 预编译，`EncounterScriptCompiler` + `ScriptSafetyPolicy.CreateTrustEcsPolicy()`（`src/AEAssist4/Modules/Mechanics/EncounterHost.cs:550-580,625,733`；`src/AEAssist4.Scripting/ScriptSafetyPolicy.cs:87-96`） | 禁 unsafe/`SetPos`/Core 引用；只写用户可写缓存；用户脚本先于内置 |
| 流程脚本 | `DutyFlowScriptHost` + `CreateDutyFlowPolicy()`（`src/AEAssist4/Modules/DutyFlow/DutyFlowScriptHost.cs:123,199-235`；`ScriptSafetyPolicy.cs:99-107`） | 仅按 `scriptKey`/`scriptStep` 驱动；缺失或失败走 `ScriptFailed`/`ScriptUnavailable`，不静默跳过 |
| 时间轴轴文件与脚本 | `TimelineScriptCompiler`/`TimelineScriptHost`，`WithAllowUnsafe(true)` + `TLSC`/`TLPL`/`TLEN` 静态提取（`src/AEAssist4.Scripting/TimelineScriptCompiler.cs:27-31`） | 仅活动 ACR 对应轴参与（`EncounterTimelineLoader.cs:396,469`）；引用须命中白名单 |
| ACR（外部依赖，不是内容包角色） | `PackageAssemblyLoadContext` + `CombatRoutinePackageAttribute` ABI 握手 | 只按职业能力绑定，不从内容包加载 ACR 二进制 |

- **按角色编译**：`role` 决定编译器与安全策略，跨角色声明直接拒绝（机制脚本不能当轴文件、流程脚本不能当机制脚本）；各角色编译结果与负缓存相互独立，单角色失败不波及其他角色与包；缓存键含源码哈希与策略版本（`ScriptSafetyPolicy.PolicyVersion`），换策略不命中旧缓存。
- **显式授权（不信包自报）**：官方身份只由发布分发与只读安装位置/保留 id 判定；授权只由宿主用户配置与显式操作记录判定，并按包内容哈希/版本绑定，内容变更后不自动延续。包清单自报的 `origin`/授权角色/官方标记不作为放行依据，仅可作展示提示。`managed`/`local` 的脚本与预报未授权不编译、不生效；撤销授权立即卸载对应脚本并停用预报。远端安装仍须用户发起地址安装（配置面见 `src/AEAssist4/Config/CombatRoutineSettings.cs:136-139`），下载/放置不等于授权；草稿不会自动进入生效集。
- **整组原子与回滚**：新包借鉴 `src/AEAssist4/Modules/CombatRoutine/Repository/TimelineRepositoryInstaller.cs:113-150` 的暂存、备份、替换与恢复。下载后只做静态完整性检查，用户授权后才编译目标角色。激活时一次校验所选组的依赖、身份与内容，失败不发布；卸载仅移除该来源，按 §3.1 重新解析。禁用不删除文件，不卸载官方包。

**区分三个失败时点。** 下载只写暂存区，未获授权不得为验证而执行脚本。激活前校验整组，失败继续旧版；已经生效的 v4 轴在运行中遇到可选伴随文件过期，仅失去该预报。切换时记录待发布代次，在更新边界原子替换内存索引，旧回调排空再释放其加载上下文。中断重启按最后一次提交记录恢复整组，禁止将新轴与旧脚本拼接；若旧版也已撤权，退到下一合法来源而非恢复它。

## 6. 校验、门禁与发布接入

- **分工**：宿主 `DutyDataGen` 负责副本身份、别名、角色、相对路径、文件完整性、机制与流程；ACR `Timeline.Validator` 负责阶段图、职业能力/命令、指纹和 L1–L5。仓库顶层编排传入两侧中立清单并对比绑定；缺任一报告、输入版本不同或条目无法对账均失败。宿主工具不得读 ACR 实现，单侧通过不能代替另一侧。`index` 与 `--pack` 均为拟新增入口，现有轴验收用 `validate --encounter ... --job ... --level=all`。
- 时间轴 `validate --level=all` 增加预报校验（L1 结构/哈希/字段白名单、L2 阶段与 `phaseId` 引用、L3 索引关联）；`sync-encounter` 重算 `encounterHash` 后同步 job 轴，但不得自动改写 forecast，须显式重建并校验。
- 变更探测/门禁（`.agents/scripts/verify.ps1:143-153`、`tools/gate/gate-run.ps1:205-233`）识别索引与预报变更；打包 smoke 在基准文件缺失时当前仅告警跳过（`tools/package-timeline-skills.ps1:247-248`），须改为硬失败或明确记为未验证，不能误判通过。
- 跨平台检查还包括 `.agents/scripts/verify.mjs:326-338,503-552`、`.github/workflows/linux-headless.yml:99,187-197`、`.github/workflows/gate.yml:265-276`。分别用仅改索引、预报、规划源、旧根和新根的变更样本验证路由；新根错误必须触发对应数据校验而不是只编译。同步四个时间轴技能的发现/部署示例，验证旧 v4 作者产物仍能选择与回读。旧目录下线另案。

实施阶段验收命令（本次只改文档，不执行、不构建；`--pack` 为拟新增参数）：

```powershell
dotnet Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll validate --data data/duties
dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll validate --level=all --pack data/packs/_official
powershell -NoProfile -ExecutionPolicy Bypass -File .agents/scripts/verify.ps1 -Scope host
powershell -NoProfile -ExecutionPolicy Bypass -File tools/gate/gate-run.ps1
```

## 7. 硬验收样本

1. **1062 机关流程（多键别名）**
   - 证据：`data/duties/flows/1062.flow.json` 共 16 节点，含 3 个 `Script` 节点 `script_key1_and_door`/`script_gauntlet_room`/`script_key2_and_door`（`:127,240,267`），绑定 `scriptKey=1062_snowcloak` 的 `key1_and_door`/`gauntlet_room`/`key2_and_door`（`:137-138,250-251,277-278`）；`data/duties/flow-scripts/1062_snowcloak.cs:34,49-55` 按 `StepKey` 分发、未知步骤 Fail；`data/duties/scripts/d26snowcloak/D26snowcloakEncounterScript.cs:12-13` 自报 `Key=d26snowcloak`/`TerritoryId=1062`。
   - 验收：索引无损解析 `territoryId=1062`↔`dutyKey=d26snowcloak`↔`scriptKey=1062_snowcloak`，三步骤绑定、顺序、失败分支与用户覆盖优先级（`DutyFlowService.cs:1436-1446`、`DutyFlowScriptHost.cs:199-235`）迁移前后一致。
2. **M10S 队位减伤与 D1 牵制确认**
   - 证据：`data/duties/manifest.json:1528-1532` 定义 `dutyKey=m10s`（territory 1323、CFC 1071、strategies/waymarks 同名）；`data/duties/scripts/m10s/M10sEncounterScript.cs:14-15` 与 `data/duties/strategies/m10s.strategies.json:3` 同键；`acr/config/timelines/_baseline/encounters/savage/m10s.encounter.json:2,110-111` 为 schema v4 阶段图；`acr/config/timelines/_baseline/jobs/savage/` 下 21 份 `m10s.job.json` 全部 `encounterId=m10s`、`encounterHash=af7f216a96e396d6`（例 `ai.blm/m10s.job.json:13-18`），其中 19 份为 `P01`–`P04`，`ai.bard`/`ai.mch` 2 份合并为 `P01`,`P02`,`P03_p3_p4`（`ai.bard/scripts/m10s/P03_p3_p4.cs:12` 声明 `p3`,`p4`）。
   - D1 牵制链：近战职业在 P1 炽焰冲击 `p1_46518_1` 与 P3 炽焰冲击 `p3_46464_1` 上以 `ForPositions(PartyPosition.D1)` 绑定 `mit.party.feint` 并确认，如 `acr/config/timelines/_baseline/jobs/savage/ai.sam/scripts/m10s/P01_P1.cs:14-19`（`RetryUntilWindowEnd` + `Confirm("feint", timeoutMs: 4000, phaseBound: true)`）与 `ai.sam/scripts/m10s/P03_P3.cs:15-20`；各职业的提前量差异（如 `ai.nin/scripts/m10s/P01_P1.cs:14-19` 的 `leadMs: 12500`）与 `ForPositions`/命令/确认键均须保留。
   - 验收：21 条轴归入同一副本包、绑定同一哈希、脚本集合与阶段声明不变；D1 牵制链的槽位、命令、提前量、`Confirm` 键与超时不变，L2/L3 通过；无 forecast 与新增合法 forecast 两种情形均通过且哈希不变。
3. **FRU 分支等价**
   - 证据：`acr/config/timelines/_baseline/encounters/ultimate/fru.encounter.json` 为 7 阶段；`p3` 同时有 `p3→p3-end`（priority 3）与直达 `p3→p4`（priority 2/0/-10，`:1260,1279-1296`），`p4` 有 `p4→p4-end` 与 `p4→p5`（`:1925,1944-1952`）；21 份 `fru.job.json` 哈希全为 `508e4171ceb50a9f`（例 `acr/config/timelines/_baseline/jobs/ultimate/ai.blm/fru.job.json:13`），5 个脚本覆盖 7 阶段，`P03` 声明 `p3`,`p3-end`（`ai.bard/scripts/fru/P03_P3.cs:9`；`ai.blm/.../P03_P3.cs:7-8,45` 用常量）、`P04` 声明 `p4`,`p4-end`（`ai.bard/.../P04_P4.cs:9`；`ai.blm/.../P04_P4.cs:7-8,39`）。
   - 验收：L5 已生成 `normal`/`fast-kill`/`slow-kill`/`perturb±300ms` 与 `branch-<phase>-opt*`（`acr/tools/AEAssist4.Timeline.Validator/Validation/TimelineL5Simulator.cs:1024-1057`），且投影把 `p4-end`/`p5-end` 等过渡阶段计入典型路径（`src/AEAssist4.Scripting/TimelineScriptPlanExtractor.cs:915-917`）；迁移前后分支边/优先级/进入偏移、21 轴哈希与 `plan.Phases` 集合一致，L5 轨迹结果等价。
4. **编辑器重开与安装包等价**
   - 证据：Studio 读取运行路径指针与只读/托管仓库标记（`src/AEAssist4/Framework/Services/StudioToolsService.cs:190-202`、`acr/tools/AEAssist4.Timeline.Validator/Studio/StudioWorkspaceDiscovery.cs:586-616`）；安装更新走整组原子替换（`TimelineRepositoryInstaller.cs:113-150`）；发布由 `build-release.bat:175-222`、`tools/stage-dev-timelines.ps1:28-34,61-74`、`tools/package-dalamud-release.ps1:23-24,42-43,254-258,409-410` 打包。
   - 验收：索引/落位后重新打开编辑器，候选列表、只读/托管标记、阶段与职业轴内容、资源路径与重开前一致，草稿仍绑定原基包版本；开发 staging 与发布 zip 携带同一组条目与哈希，解包安装后加载结果等价，更新失败可恢复旧版，打包 smoke 不再因缺文件静默跳过。

## 8. 落地顺序（本变更为文档变更，不构建、不生成产物）

- **S0 逻辑索引**：先做来源与资产对账，再定义角色、变体、别名、根内路径、用户选择与本地稿绑定规则；两个校验器分工验证；消费者走索引并保留旧路径回退。
- **S1 预报与角色授权**：按 §4.2 落地 `forecast` v1（`coverage`+三种窗）校验与运行时降级；按角色编译、宿主侧显式授权与卸载、本地稿独立写与冲突禁用保稿；整组回滚覆盖索引与全部角色。
- **S2 可选物理落位**：更新第 2 节耦合点后再迁 `Packs/_official/`，保留旧路径只读回退；以 `verify.ps1`、`gate-run.ps1`、`package-dalamud-release.ps1` 与第 7 节全部硬验收样本回归通过为收口。
