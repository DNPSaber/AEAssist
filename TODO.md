# AEAssist4 后续 TODO：overworld 激活与用户受管内容包

> 来源：全量内容迁移与旧根退役收尾（2026-12-28，`a84ec191e`）时**有意保留、尚未接线**的两块能力边界。
> 现状与行为契约：[content-packs.md](docs/content-packs.md) §3.2 / §4 / §8、[content-pack-layout spec](openspec/specs/content-pack-layout/spec.md)、[encounter-timeline spec](openspec/specs/combat-routine-encounter-timeline/spec.md)。
> 基线验收（合并上游后）：`verify all` 9551 用例 0 failed、FullGate 18/18、`build-release.bat full` 44.9s；见 [combat-routine-release-baseline.md](docs/combat-routine-release-baseline.md)。
> GitHub 跟踪：https://github.com/AEAssistDev/AEAssist/issues/316

这两项**不是官方内容回归**：当前正常战斗只读官方 `Packs/_official`，官方副本、时间轴、机制与 23 个内置 ACR 不受影响。它们分别决定“野外遭遇脚本能否生效”和“第三方/本地内容包能否在游戏内安装、授权并生效”。

---

## 工作流 A：overworld 野外遭遇激活

### 现状

- 资产位于 [data/packs/_official/duties/overworld](data/packs/_official/duties/overworld)：`overworld.json`（**194 条登记**）+ `overworld/scripts/<entryKey>/`（**194 个 `.cs`**）= **195 文件**。
- 194 条分类：`quest_*` 111、`hunt_*` 66、`fate_*` 9、`removed_*` 7、`goldsaucer_*` 1；成熟度：`Verified` 101、`Contributed` 89、`WIP` 4；**全部 `territoryId=0`**。
- 不在 `pack.json` 索引中；`ContentPackValidator` 对 overworld 键/路径直接拒绝（`OVERWORLD_NOT_INDEXABLE`）；`ContentPackResolver` 对 overworld 键恒返回 `NotFound("overworld-legacy-only")`。
- [DutyDataCatalog.cs](src/AEAssist4.Mechanics/Declarative/DutyDataCatalog.cs) 仍会读取可选的 `overworld/overworld.json`，`TryGetOverworldByDataId` 可查登记元数据；但 [EncounterHost.cs](src/AEAssist4/Modules/Mechanics/EncounterHost.cs) 的常规切换入口只按 `frame.Encounter.TerritoryId` 切换（野外恒为 0，不会进入脚本组），默认辅助三步查找拿 `entryKey` 回查主 manifest 的 `dutyKey` 也 **0/194 命中**。
- [ContentActivationParityTests.cs](test/AEAssist4.CombatRoutine.Tests/Content/ContentActivationParityTests.cs) 当前正向断言的是“194 条全部不激活”（常规入口、ContentId、DataId 辅助查找、离场均无残留），即**当前没有可用的野外激活正例**。

### 目标

让明确选定的一部分野外遭遇（优先 `Verified` 的 hunt / fate / quest 代表）走通：**真实输入 → 选中所属遭遇 → 解析脚本组 → 实例化脚本 → 代表事件可观测响应 → 离场释放**，并保持未启用内容不误激活。

### 任务清单

- [ ] **A1 身份与登记模型**：确定 `entryKey` ↔ 主 manifest/`dutyKey`/脚本组的关系；给 overworld 定义可校验的索引/登记方式（专用角色或独立 registry），避免靠前缀/文件名猜测。
- [ ] **A2 真实激活入口**：接入常规战斗入口之外的野外路径（敌对 DataId 扫描、狩猎/FATE、任务战状态）；明确 TerritoryId=0 时如何判定、如何避免与既有副本/狩猎机制模块重复触发。
- [ ] **A3 脚本生命周期**：让 `EncounterHost` 能按选中的 overworld 脚本组编译/实例化/更新/释放，并保留离线仿真与缓存/熔断边界。
- [ ] **A4 索引与校验**：`DutyDataGen index` / `validate-pack` / `--pack` 对 overworld 有明确规则；索引两次生成字节一致、校验 0 error。
- [ ] **A5 成熟度与开关**：确定 `Verified` / `Contributed` / `WIP` 的启用策略与用户配置开关；默认保守（至少不静默启用 WIP/未验证项），支持失败回退。
- [ ] **A6 验收测试**：新增“DataId/任务状态输入 → 脚本激活 → 事件响应 → 离场释放”的正例；负例覆盖无关 DataId、WIP 未启用、常规副本不误入、离场无脚本残留；更新当前“全部不激活”的 parity 断言为目标行为。
- [ ] **A7 工具与文档**：同步 `DutyDataGen`/`Timeline.Validator`/`CombatReplay`/Studio 的 overworld 可见性、校验与文档；消除“overworld 激活未验证”边界（或缩小到明确未覆盖项）。

### 验收标准

- [ ] 至少 1 个 `fate_`、1 个 `hunt_`、1 个 `quest_` 的 `Verified` 条目端到端正例通过；代表事件产生预期机制输出，离场后释放。
- [ ] 194 条登记与 194 个脚本保持可对账；未启用成熟度/无关 DataId/常规副本不激活。
- [ ] `ContentPack validate-pack`、`Timeline pack validate`、相关完整测试与 FullGate 全绿；`pack.json` 重建后仍确定性。
- [ ] 文档与测试不再把“全部 194 条必须不激活”当作最终目标行为。

### 风险与依赖

- 依赖真实可靠的数据源（DataId/任务状态/狩猎目标）与野外场景几何；仅编译脚本不能证明激活。
- `Contributed`/`WIP` 内容质量参差；启用策略与用户预期需要先定。
- 与上游狩猎机制模块的职责边界需明确，避免双重响应。

---

## 工作流 B：用户受管包、本地稿授权与生命周期 UI

### 现状

- 旧 v1 时间轴仓库安装器与外部 ACR v1 仓库安装器已退役；替代方向是统一的 bundle 内容包 `<packsRoot>/<packId>/{pack.json, duties/, timeline/}`。
- [ContentPackLifecycleService.cs](src/AEAssist4/Modules/ContentPacks/ContentPackLifecycleService.cs) 已实现可测试核心（[ContentPackLifecycleTests.cs](test/AEAssist4.CombatRoutine.Tests/Content/ContentPackLifecycleTests.cs) 6 例）：
  - 受管包安装/更新原子替换与回滚、卸载保留本地稿、`_official` 只读；
  - 显式角色授权（绑定 `version + pack.json SHA-256 + roles[]`，升级/内容变化失效，撤权即时失效）；
  - 本地稿独立写、绑定基包版本/哈希、基包变化禁用保稿、禁止静默 rebase；
  - 会话级临时回放覆写（不落包/草稿/授权，新实例不可见）。
- **未接**：`ContentPackLifecycleService` 目前仅测试调用，生产无调用方；运行时只读官方 `_official`，`EncounterTimelineLoader` / `EncounterHost` / `DutyFlow*` / `CombatReplay` 不会调用 `TryResolveAuthorized`。
- **未接 UI**：没有受管包/授权/草稿/回放管理界面；没有远端下载/更新器。
- **Studio 语义未打通**：Studio `deploy` 写入 `<packsDir>/local/...`（编辑器工作区，不生成 `pack.json`，不走安装/授权）；运行时不会自动加载；`ContentPackLifecycleService` 的 `local/<draftId>/` 草稿目录也未被 Studio 保存路径使用。
- **保留的显式覆盖**：`Mechanics.CustomDutiesDirectory`、`CustomFlowsDirectory` / 用户 `config/Duties/flows` 仍可用，但它们不是受管包/授权体系，也不覆盖时间轴。

### 目标

在**默认仍只读官方 `_official`** 的前提下，提供用户显式启用的“受管包 + 本地稿”完整链路：安装/更新 → 按角色授权 → 运行时安全解析与切换 → 撤销/卸载/升级回退 → 可视化管理。

### 任务清单

- [ ] **B1 运行时多来源解析**：让 `ContentPackResolver` 及消费点（`EncounterTimelineLoader` / `EncounterHost` / `DutyFlow*` / `CombatReplay`）支持“官方 + 已授权受管包/本地稿/临时回放”的解析与选择；明确来源优先级、冲突/歧义处理、会话内切换、热重载与旧代排空、失效/撤权回退官方。
- [ ] **B2 生产接线**：把 `ContentPackLifecycleService` 注册进 DI/启动流程；接安装/更新/卸载/授权/草稿保存/临时回放；保持重启持久化与失败回滚；确保未授权内容不编译、不派发、不预热。
- [ ] **B3 管理 UI**：内容包管理页（已装包、版本/来源/哈希、角色授权勾选、撤销、卸载、更新）、草稿状态（Active/Disabled 原因、冲突提示、显式 rebase）、临时回放开关与提示；补充中英文文案与 UI 文案门禁。
- [ ] **B4 远端安装/更新器**：从 URL/仓库下载、完整性校验、暂存/验证、升级失效与回滚；与本地安装共用生命周期服务；补齐网络失败/中断/篡改负例。
- [ ] **B5 Studio / local 语义统一**：让 Studio 部署产物成为合法包（生成或更新 `pack.json`、走草稿/安装流程），或清楚区分“编辑工作区”与“运行时生效包”；避免两套 `local` 目录语义冲突。
- [ ] **B6 角色隔离与授权执行**：确保脚本/预报仅在对应角色授权且内容哈希匹配时加载；撤权停止新派发并卸载；官方包按只读位置/保留 id 信任，不采信包自报。
- [ ] **B7 验收测试与门禁**：运行时端到端覆盖安装→授权→激活→升级失效→重新授权→撤权停止→卸载保稿→回退官方；覆盖来源冲突、临时回放不落盘、重启恢复、离线/缺失/损坏包；纳入 `verify all`/FullGate 与必要的性能门禁。
- [ ] **B8 文档与发布说明**：更新内容包作者/用户文档，说明旧的 v1 仓库入口已被何种流程替代；发布说明明确“默认只读官方，用户显式启用受管包”。

### 验收标准

- [ ] 用户可从 UI 安装一个合法的第三方/本地 bundle 包，逐角色显式授权后，在游戏内按选择生效；撤销/卸载/升级失效立即停止使用并回退官方（或明确无可用内容），不崩溃、不半激活。
- [ ] 未授权包不会编译脚本或派发；不采信包清单自报的官方/授权标志。
- [ ] 本地稿编辑不原地改基包；基包升级/卸载时草稿保留但停用并提示，不静默 rebase/覆盖。
- [ ] Studio 的编辑/部署与运行时生效链路有明确、可验证的契约；不再出现“Studio 已保存但游戏内不生效且无提示”。
- [ ] 默认配置下仍只加载官方 `_official`；全部现有测试与门禁保持全绿，新增功能有正反例与性能读数。

### 风险与依赖

- 安全边界：第三方脚本编译/执行必须绑角色授权与内容哈希；撤权/卸载需排空回调，不能留下旧代脚本。
- 多来源冲突/优先级、与官方同身份内容的关系、升级原子性与回滚、跨平台路径安全都需先定契约。
- 需要同时设计 UI/文案与远端下载；可按“先运行时+本地安装管理，后远端下载”分阶段交付。

---

## 相关但不在本 TODO 范围

- 真实 `*.forecast.json` 资产与 forecast L1–L5 全量：当前 `forecast=0`，仅夹具/`--pack` 形状验证。
- `--pack` 不编译 1576 份职业脚本、不跑 job L4/L5；全量迁移后未重跑全部 443 份脚本的严格 `DutyDataGen validate --data`。
- Linux/CI 实际运行、真实游戏/Dalamud/Studio 浏览器冒烟、`sync-timeline-i18n-dict.mjs --check` 联网实跑。
- `TimelineRepositoryLayout` 目前仅作为已退役 public 类型保留以维持 Contracts ABI；未来若彻底移除，需按契约做 major 变更登记。
