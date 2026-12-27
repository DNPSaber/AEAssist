## ADDED Requirements

### Requirement: 官方内容包是时间轴候选与依赖绑定的唯一来源
宿主 SHALL 只从官方内容包 `Packs/_official/timeline/`（源码布局 `data/packs/_official/timeline/`，索引 `pack.json`）提供时间轴内容。候选 SHALL 来自 `pack.json` 的 `jobAxis` 条目（按 `acrId` 与 `territoryId` 过滤）以及未被这些职业轴覆盖的独立 `encounterAxis` 条目（encounter-only，按 `territoryId`）；候选 `Name` SHALL 为文件 stem，内部 `RepositoryId` SHALL 为 `_baseline`。职业轴声明的 `encounterId` SHALL 只从同一官方包的 `encounterAxis` 条目解析；不得回退到第三方仓库、`Timelines/` 旧根、`_baseline` 旧目录或 `timelines/default/` 扁平布局。`Timelines/<repo>/`、`timeline-repo.json` 安装清单与 v1 仓库安装器已退役；旧根不再扫描且不保留兼容。当前候选 SHALL 仅由本会话的临时选择改变，安装、更新或授权不得在当前战斗中途自动切换选择。

#### Scenario: 官方包内同副本有多份职业轴候选
- **WHEN** 官方包 `pack.json` 中同一 `territoryId` 与当前 `acrId` 有多个 `jobAxis` 条目
- **THEN** 全部条目按候选 `Name`（文件 stem）列为候选，默认取排序最前的一份；临时选中另一份只在本会话内生效，重启或换 rotation 后不持久化

#### Scenario: 职业轴引用的副本轴哈希不匹配
- **WHEN** 一个职业轴条目引用的 `encounterId` 对应的官方包 `encounterAxis` 内容哈希与该 `.job.json` 的 `encounterHash` 不一致
- **THEN** 拒绝该候选并记录来源与诊断，不用其他来源或旧根同名文件替换；其余合法候选不受影响

#### Scenario: 残留旧根或第三方仓库不参与候选
- **WHEN** 运行根或仓库中仍残留 `Timelines/<repo>/`、`_baseline/` 或第三方时间轴目录
- **THEN** 宿主不扫描、不列出、不加载其中任何候选；仅官方包 `Packs/_official` 的索引条目生效，不保留旧根兼容

### Requirement: 阶段与 HP 预报同步生效
宿主 SHALL 在本次选敌与空间规划读取前提供同一次阶段访问和 HP 样本推导的预报。预推进与后续监听共享这次观测，不能重复消费事件。无可信斜率、目标或有效退场边时 SHALL 返回未知。

#### Scenario: 进入新的停手预测区间
- **WHEN** 持续运行的解释器在本次血量采样后首次满足可信退场预报条件
- **THEN** 选敌、机制与后续职业决策本次即可看到相同的预测起点，不依赖手填预报或下一帧

#### Scenario: 旧阶段有预测而新阶段没有
- **WHEN** 当前事件使阶段转移，原阶段有预测而新阶段尚无有效样本
- **THEN** 新阶段与未知预报一起可见，不把上一阶段的预测解释为当前立即停手

### Requirement: 可选预报注解独立于 v4 阶段图
宿主 SHALL 保持现有 v4 副本轴、职业轴和阶段图指纹语义。独立预报 v1 仅在副本身份、轴身份、内容哈希、阶段与适用对象匹配时提供计划需求；它不得作为独立轴候选或可执行脚本，不得静默重写原轴哈希。

#### Scenario: 注解损坏或过期
- **WHEN** 已有合法 v4 轴，其伴随预报引用已删除阶段或不匹配的哈希
- **THEN** 诊断并隔离整份注解，原轴与职业确认仍可运行，不保留旧预报

#### Scenario: 只改职业移动需求
- **WHEN** 维护者仅更新了某槽位的合法规划窗口
- **THEN** 仅相应预报内容变化，原 v4 轴哈希和其他职业绑定不变
