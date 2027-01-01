# content-pack-layout Specification

## Purpose

让玩家和作者在官方内容包 `Packs/_official` 为唯一默认回退根的布局下，识别实际生效的内容与来源、保留本地修改与离线作者资产，并定义受管包/本地稿运行时快照、按 64 位 `ContentId` 隔离授权、沙箱隔离与撤销契约。

## Requirements

### Requirement: 稳定身份与别名不随物理位置改变
新包 SHALL 以来源、副本、角色和变体区分内容。同一来源内完整身份唯一，副本键、区域、CFC、轴身份、职业、流程脚本与步骤的关联必须可追溯。分类只作展示；用户提供的内容不得指向许可根外，不能冒用官方或保留身份。未解析的别名 SHALL NOT 按名称相似度或单一重复数值自动绑定。

#### Scenario: 多键别名保留
- **WHEN** 机制使用 `dsw2`，副本轴使用 `dsr`，二者经核实对应区域 968、CFC 788
- **THEN** 通过显式别名关联并保留两个原始标识；若映射多解则报告歧义，不擅自改名

#### Scenario: 同副本多角色多实例共存
- **WHEN** 同一个副本拥有机制脚本、副本轴、多个职业的多套对策与多个攻略预设
- **THEN** 可分别选择对应实例，机制代码不替代副本轴，同一职业的另一套对策不会被去重

#### Scenario: 非法条目
- **WHEN** 同一来源内出现重复身份、未知角色、保留名称、越界路径或不合法的步骤引用
- **THEN** 拒绝错误绑定并记录来源，不从别的包搜寻同名文件补齐

### Requirement: 不同来源并存且按角色显式选择
安装、授权和选用 SHALL 是独立操作；运行时通过 `IContentPackRuntime` 暴露严格懒加载的不可变 `ContentPackRuntimeSnapshot`（零启动读盘/线程，官方包 `_official` 保持 Pack v2 `IndexOnly` 惰性分片加载，热路径 `Volatile.Read` 零分配查询），裁决优先级为：显式旧目录覆盖（`CustomDutiesDirectory`/`CustomFlowsDirectory`）> 会话临时 `replay-override` > 当前角色已授权且 Active 的本地稿 > 当前角色已授权受管包（显式 `sourceId`/`packId` 优先；≥2 个已授权来源竞争同一键且未显式选择时记录 `AmbiguousSources` 并安全回退 `_official`，严禁按字母序接管）> 受信任 `_official`。新包 SHALL NOT 通过来源层级、优先级、文件名或哈希自动接管现有内容。新机制及流程按用户选定的完整角色组生效，攻略和标点可并存。生效来源、版本、角色、依赖与拒绝原因 SHALL 可查询。

#### Scenario: 安装高优先级包
- **WHEN** 在生命周期核心或管理界面中新安装并授权的包也提供当前副本的职业轴、机制代码和标点，且自报最高优先级
- **THEN** 当前选轴、机制和标点均不改变；未显式选中该来源时官方 `_official` 内容仍生效；用户只选择其中的标点时不执行该包的代码

#### Scenario: 同一来源被包索引与包根校验同时覆盖
- **WHEN** 包索引 `pack.json` 与包根文件枚举发现同一安装代次、身份和内容
- **THEN** 只展示一次；同源同代内容不一致则拒绝整包与切换并报告；不再有旧目录发现入口，不同来源同哈希候选按角色显式选择并隔离，不自动接管

#### Scenario: 两份互斥修改针对同一基项
- **WHEN** 用户已激活一份本地修改，又试图同时启用同一基项的另一份冲突修改
- **THEN** 拒绝新激活事务，保留原有效选择与两份文件，不按名称排序裁决

### Requirement: 可选预报随已选副本轴绑定
副本轴 v4 仍是阶段、事件和触发器的权威。独立预报 SHALL 绑定官方包中当前实际选中的副本轴（来源、`dutyKey`、`encounterId`、`encounterHash`、阶段及适用攻略）。只允许声明计划移动、脱离与驻留；覆盖区间不证明几何安全。预报不得作为独立轴候选，也不能据此改写原时间轴或职业轴指纹。

#### Scenario: 无预报或仅修改预报
- **WHEN** 原来合法的 v4 职业轴与副本轴没有预报，或只修改了伴随预报
- **THEN** 原轴仍能按已有指纹加载，缺失部分报告未知，预报的内容修订独立变化

#### Scenario: 多源歧义与不适用
- **WHEN** 官方包内与选定副本轴关联的预报存在歧义、字段非法、阶段不存在、过期或与当前攻略不符
- **THEN** 不使用错误预报，记录原因并清除失效旧值；不从其他来源或旧根挑选相似预报，不影响原本合法的轴

### Requirement: 官方、远端托管与本地稿读写隔离
宿主和编辑器 SHALL 保持官方原件只读，缓存落在可写区（时间轴/流程脚本缓存写用户 `Packs/.cache`）。独立编辑器（`AEAssist4.Studio` 与 `Timeline Studio`）及默认实采录制器的日常 WIP 写入 SHALL 落在独立可写工作区 `{DataRoot}/StudioWorkspace/`（由 `runtime-paths.json` schemaVersion=3 的 `studioWorkspaceDir` 传递，兼容读取 v2），不得直写 `Packs/_official` 或占用保留名 `local`；只有用户显式发布本地稿（`Packs/local/<draftId>/draft.json`，绑定基包版本与哈希且不自动授权）或导出受管内容包（校验通过并生成确定性 Pack v2 `pack.json` 或 `.zip`，拒绝 `_official` 与 `local`）时才进入内容包域。旧版 `Packs/local/{duties,timeline}` 自由目录 SHALL 经 `LegacyLocalPacksMigration` 非破坏迁移至 `StudioWorkspace/migrated-local/`，绝不误伤含 `draft.json` 的合法本地稿，也不再由运行时自动叠加加载。编辑官方或托管资源默认产生独立本地稿，记录基包身份、版本及内容哈希。受管包更新（本地 `.zip`/目录导入与 HTTPS-only 远程 `aeassist4-pack-index-v1` 安装/更新，由 `ContentPackInstallService` 与独立 `sources.json` 提供）只替换托管原件，绑定失效的本地稿 SHALL 保留并停用，直至用户显式 `RebaseLocalDraft` 并重新授权（rebase 清空该稿在所有角色上的旧授权）。显式自定义流程目录继续完全代替默认流程来源。

#### Scenario: 用户编辑后升级或卸载
- **WHEN** 用户编辑远端托管资源并保存，随后更新或卸载该包
- **THEN** 编辑未改变原件，更新或卸载不删除草稿；基包已变时不将旧稿静默附到新版本

#### Scenario: 官方原件保护
- **WHEN** 用户或核心尝试通过安装、卸载、缓存或自动保存改写官方文件
- **THEN** 不改写 `Packs/_official` 官方文件，允许用户通过 `系统与数据 → 内容包` 管理界面或 `IContentPackRuntime` 显式选择已授权的独立来源（持久化于 `source-selections.json`）

#### Scenario: 自定义流程目录覆盖默认来源
- **WHEN** 用户指定自定义流程目录并保存已校验的流程
- **THEN** 录制器、编辑器与运行时重启后仍使用该目录，不混入默认目录独有的流程，录制样本不成为可执行候选

### Requirement: 代码按角色隔离且授权不可自报
新包中的脚本 SHALL 受其角色对应的编译和访问策略约束（含时间轴脚本 `ScriptSafetyPolicy.CreateTimelinePolicy()`），不得混编机制、流程和时间轴代码或由内容包加载 ACR 二进制。非官方新包的脚本与预报须按 64 位 `ContentId`（`authorizations.json` `schemaVersion=2`，键 `cid:{contentId:x16}`，不自动迁移 v1 全局授权，登出/`ContentId=0` 或损坏 JSON 一律 fail-closed 并备份 `.corrupt-*.bak`）显式授权，授权绑定角色 `ContentId`、来源、角色权限及内容版本和哈希；非官方包 `jobAxis.files[]` 折叠阶段 C# 脚本须显式附加 `jobAxisScripts` 授权作用域，仅授权 `jobAxis` 数据角色不得放行脚本编译；清单自报的可信标志及用户可写 `Packs/_official` 一律无效（`_official` 仅经 `OfficialPackTrustAnchor` 信任只读安装目录）。撤权或切换角色 SHALL 停止新派发、取消在途编译、排空已有调用并卸载可回收 ALC，不重用旧授权缓存。`Packs/local/duties/scripts/` 与 `Packs/local/duties/flow-scripts/` 下未经授权的 C# 脚本严禁自动加载；本地稿 `RebaseLocalDraft` 必须校验目标文件存在并清空该稿在所有角色上的旧授权。

#### Scenario: 未授权或内容已变
- **WHEN** 一个非官方包自称官方、仅完成下载，或先前授权对应的内容已经改变
- **THEN** 未获新授权不得为验证而编译运行其脚本，也不启用它的预报

#### Scenario: 角色混用
- **WHEN** 流程脚本被列入机制编译组，或职业脚本依赖跨包拼接
- **THEN** 拒绝该组并保留诊断，不能通过切换到限制更少的角色重试

#### Scenario: 撤权时仍有回调
- **WHEN** 用户撤销正在执行的时间轴脚本授权
- **THEN** 不再派发新回调，撤回该组引导和预报，排空后释放旧代，不重用旧授权缓存

### Requirement: 远端清单与更新不混用来源
受管包和亲信仓库 SHALL 共享受限下载、跳转鉴权、归档路径检查和来源裁决。保留既有清单格式与已安装数据。受管包更新 SHALL 按跟踪的索引 URL 和来源标识匹配，并在提交前核对包标识与版本。

#### Scenario: 同名包来自两个仓库
- **WHEN** 同名包在另一仓库出现较新版本
- **THEN** 只显示和安装已跟踪来源的更新，不因另一仓库先返回而改写归属
- **AND** 另一仓库行不提供已有安装的授权、启停或卸载操作

#### Scenario: 刷新与检查更新同时进行
- **WHEN** 已配置索引正在刷新，用户又发起更新检查
- **THEN** 两处共用本次请求，仓库行和已安装包显示一致的版本

#### Scenario: 移除后重新添加亲信仓库
- **WHEN** 旧请求在同地址的新仓库完成刷新后才返回
- **THEN** 保留新仓库的清单、状态和名称

#### Scenario: 旧配置共用仓库地址
- **WHEN** 普通索引和亲信仓库使用同一地址
- **THEN** 内容包页的同址行优先操作普通索引，副本流程页只操作亲信仓库，移除一方保留另一方

#### Scenario: 跨源下载
- **WHEN** 仓库跳转到另一主机获取文件
- **THEN** 重新检查目标地址，不向新来源转发原来源的凭据，校验失败保留旧安装

### Requirement: 整组更新与来源撤销可恢复
新包 SHALL 先暂存校验完整性，在授权后验证待激活角色及完整依赖，再一次切换。发布前失败恢复上一合法版本，不留下半组内容。禁用只撤销生效状态，卸载只移除指定来源和订阅，不删除用户稿或官方内容。旧 v1 时间轴仓库与外部 ACR 仓库安装器已退役，不保留旧根兼容或 `timeline-repo.json` 安装语义；受管包本地/远程安装更新与浮岛管理界面已通过 `ContentPackInstallService` 与 `系统与数据 → 内容包` 接入（游戏内交互冒烟待补充）。

#### Scenario: 发布前失败或中断重启
- **WHEN** 暂存清单、条目、授权后编译或绑定校验失败，或替换期间中断
- **THEN** 恢复最后一次完整提交的合法版本，旧版本已撤权时保持停用，禁止混用新轴和旧脚本

#### Scenario: 卸载当前来源
- **WHEN** 用户在 `系统与数据 → 内容包` 管理界面或生命周期核心中卸载或禁用此前明确选用的来源
- **THEN** 撤销其控制和预报，按该角色原合法来源或官方内容包 `_official` 恢复，无合法来源则停用该项并提示，不自动启用未经选择的用户包脚本

### Requirement: 迁移保留实际行为与离线作者资产
最终全量迁移后，运行时资产统一位于官方内容包 `data/packs/_official/{duties,global}/`（运行时 `Packs/_official/`，唯一根别名 `bundle`，Pack v2 三层索引 1,065 条逻辑条目全部 `root=bundle`）；旧 `data/duties/`、`acr/config/timelines/_baseline/` 已删除，无旧根回退。迁移 SHALL 保留每项资源的来源、身份、去向与启用状态；离线作者资产（`guides/`、`plans/`、`reports/`、`fights.*`、`_bmr_drafts/`、`tools/`）保留在 `acr/config/timelines/`，不随运行时包发布。未知分类与未挂载预设不得被丢弃或擅自激活。官方包 `_official` SHALL 以 L0 `static:overworld/registry`（`global/overworld/overworld.json`）与专用 L1 分桶 `index/duties/bucket-overworld.index.json`（`bucketId: "duties/bucket-overworld"`, `expansion: "overworld"`, 194 条 `overworldScript`, `path: "global/overworld/scripts/<entryKey>"`, 附 `dataId`/`overworldCategory`/`maturity`）索引野外遭遇；第三方包禁止包含 `bucket-overworld`、`overworldScript` 或 `global/overworld/` 路径。运行时激活须服从 `manifest` 副本优先、`HuntEncounterModule` 默认优先（`PreferBuiltInHunts`）、`EnableOverworldEncounters` 开关与 `OverworldMaturity`（默认 `VerifiedOnly`）；`removed_*` 条目在任何策略下永不激活。用户受管包/本地稿已通过 `IContentPackRuntime`、`ContentPackLifecycleService`、`ContentPackInstallService` 与 `系统与数据 → 内容包` 浮岛管理界面接入运行时快照、按角色授权隔离与显式选择（官方 `_official` 仍为默认回退并保持 Pack v2 `IndexOnly` 懒加载；游戏内交互冒烟待补充）。作者规划源和工具须能继续审计、复现；运行时激活等价须由真实加载入口证明，不能只凭编译和计数。

#### Scenario: 野外遭遇按官方索引与策略激活
- **WHEN** 玩家处于未命中 `manifest` 的开放区域且 `EnableOverworldEncounters = true`
- **THEN** 仅当敌对目标命中官方 `overworldScript`（通过成熟度门控且非 `removed_*`）时按需加载 `bucket-overworld` 并激活对应脚本，按 5s 滞回/切图/离开 FATE 卸载；`PreferBuiltInHunts = true` 时恶名精英由内置 `HuntEncounterModule` 独占处理（零双触发）；非官方包或错误角色的 overworld 查询仍被拒绝；`removed_*` 恒返回 `overworld-removed`

#### Scenario: 受管包与本地稿接入运行时与管理界面
- **WHEN** 检查运行时内容加载与用户界面
- **THEN** 官方 `Packs/_official` 作为默认回退保持 Pack v2 `IndexOnly` 懒加载；受管包/本地稿的安装、按角色 `ContentId` 授权、显式来源选择、rebase 与临时回放清理已接入 `IContentPackRuntime` 与 `系统与数据 → 内容包` 界面（游戏内交互冒烟待补充）

#### Scenario: 离线资产不随包发布
- **WHEN** 从安装包排除位置规划主表、证据和生成工具
- **THEN** 从受版本控制的源仍可解析职业轴证据、执行位置矩阵审计并生成等价输入

#### Scenario: 1062 机关步骤
- **WHEN** 载入对应 `d26snowcloak` 的区域 1062 流程
- **THEN** `1062_snowcloak` 的三个脚本步骤顺序、超时与失败分支不变，未知步骤不得跳过

#### Scenario: M10S 队位减伤
- **WHEN** 在原来的各职业轴中触发 D1 牵制和对应个人减伤
- **THEN** 提前量、队位、重试、确认动作与超时不变，未分配的成员不因合并而新增施放

#### Scenario: FRU 分支等价
- **WHEN** 正常、快速、慢速和扰动路径分别触发直达或过渡阶段
- **THEN** 阶段序列、转移优先级、进入偏移、有效脚本与角色决策和原来源一致

### Requirement: 发布前 pack 边界校验与回读
宿主、工具与发布流程 SHALL 只把官方内容包 `Packs/_official` 作为运行时内容根，不兼容没有 `pack.json` 的旧内容：旧根已删除，唯一 `bundle` 包根 + `pack.json` 是契约；缺失、错误绑定、哈希失配或出现旧根条目 SHALL 硬失败（`validate-pack` 与 `validate --level=all --pack` 或发布回读非零退出并指向条目），不得回退旧根。迁移验证 SHALL 覆盖纯数据变更（`data/packs/**` 触发宿主侧 `validate-pack` 与 ACR 侧 `validate --level=all --pack`）、编辑器重开、开发与发布加载结果，并分别验证宿主资产和职业绑定；未执行或未匹配内容的检查不能计为通过。

#### Scenario: 仅修改预报、索引或规划源
- **WHEN** 变更不含产品代码，但修改了 `data/packs/_official/**`（索引、轴、脚本、词典、预报）或作者规划源 `acr/config/timelines/{tools,plans}`
- **THEN** 对应平台触发 pack 校验（`validate-pack` + `validate --level=all --pack`）或作者规划源检查；错误绑定、缺失文件或旧根条目阻止发布，不能当作无关改动跳过

#### Scenario: 发布缺基准样本或少一侧报告
- **WHEN** 发布打包缺少 `Packs/_official/{pack.json,duties,timeline}`、内容包回读条目不匹配，或仅一侧 pack 校验通过
- **THEN** 不宣称通过，不回读或发布该内容包

#### Scenario: 编辑器重开和安装后回读
- **WHEN** 保存用户包本地文件、重启 Studio 并在隔离安装中读取发布内容
- **THEN** 已保存文件与作者草稿可复现；发布内容只来自 `Packs/_official`（ZIP 无 `Duties/`、`Timelines/` 旧条目，readback 全部 `root=bundle`），不依赖源码目录或旧根
