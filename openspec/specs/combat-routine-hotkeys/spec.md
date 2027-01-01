# combat-routine-hotkeys Specification

## Purpose


规定由宿主拥有的 rotation 热键：它们只派发已发布的命名流程，从不直接施放动作。键位、启用条件、冲突提示与各道门控分别归谁管，也在这里划定。
## Requirements

### Requirement: 自绘面板编辑当前会话的热键绑定
宿主 SHALL 向有效 Draw 作用域的自绘面板开放当前循环热键快照及设置、清除、恢复声明默认值入口。它们 SHALL 复用原生绑定、持久化与派发机制，拒绝未知键、非法组合键和过期会话；冲突提示 SHALL NOT 改变既有派发优先级。

#### Scenario: 自绘修改与原生界面回读
- **WHEN** 面板成功修改当前循环已登记热键的绑定
- **THEN** 原生作者界面读取同一份修改，重载后通过既有持久化路径恢复

#### Scenario: 录制复用宿主采集
- **WHEN** 面板请求录制当前循环热键
- **THEN** 宿主共享录制器采集组合键，录制期间不派发技能，修饰键不作为主键，Esc 取消而退格清除绑定

#### Scenario: 录制面板失效
- **WHEN** 面板不再维持录制或所属会话已被替换
- **THEN** 面板拥有的录制被释放，且不得取消其他入口随后取得的录制

### Requirement: 热键绑定已声明的命名流程
定义 SHALL 以 `(PackageId, RotationId, hotkeyKey)` 标识，并引用当前发布版本的 `Binding`。`BindingKind` SHALL 封闭为三种：`Command`（代码决定，名称命中已声明的 `Command`）、`Mutation`（声明式偏好，名称命中已声明的 `NamedSettingMutation.Key`，派发即应用该 mutation）、`PriorityRequest`（声明式动作，名称命中已声明的模板 source key）。热键声明本身 SHALL 是纯值：SHALL NOT 携带回调、predicate、直接动作、目标或意图。每个热键的 `Binding.Name` SHALL 在 rotation 冻结时命中对应宣告集合；未命中 SHALL 在加载期以 `InvalidDefinition` 拒绝整候选，而不是在运行期静默不分派。**不存在指向 plan 的绑定种类**：热键不得请求 plan，外部影响 plan 激活的唯一途径是 `Mutation`。

#### Scenario: 注册回调上下文
- **WHEN** 定义携带 predicate 或上下文回调
- **THEN** 完整事务被拒绝

#### Scenario: 热键绑定的名称命中不到任何已声明的目标
- **WHEN** 一个热键声明的 `Binding`，其 `Name` 为 `"start.unknown"`，且不存在同名的 `Command`、`Mutation` 或 PriorityRequestTemplate
- **THEN** rotation 冻结在发布之前拒掉整个候选，而不是让该热键静默地永不触发

#### Scenario: 热键试图绑定 plan
- **WHEN** 一个热键声明指向某个 plan key 的绑定
- **THEN** 该绑定不落到任何已宣告集合，冻结拒绝整个候选

#### Scenario: 热键绑定到 mutation
- **WHEN** 一个热键绑定到已声明的 mutation key，用户按下该键位
- **THEN** 宿主应用该 mutation，设置值在下一次设置快照生效，热键不提交任何动作

### Requirement: 热键上下文由宿主状态判断
宿主 SHALL 使用当前输入、焦点、正在输入、运行时已启用/已暂停/已停止、战斗、职业、区域与目标类别判断绑定是否可用。声明 SHALL 只包含宿主实际执行的封闭上下文条件；包回调、实时查询及宿主无法兑现的条件字段 SHALL NOT 存在。

每个热键 SHALL 声明 `CombatOnly`（默认 `true`）。`CombatOnly=true` 时，仅运行时已启用、未暂停、未停止且处于战斗中时可分派。`CombatOnly=false` 时在战斗外也可分派，但该热键的绑定 SHALL 为 `Command` 或 `Mutation`——绑定 `PriorityRequest` 的热键声明 `CombatOnly=false` SHALL 在冻结期被拒绝，因此战斗外永远不会提交游戏动作。被抑制期间按下的键 SHALL 加入抑制集合，恢复后可分派前必须松开后再次按下。

#### Scenario: 离开战斗
- **WHEN** combat-only 键位产生按下边沿但当前不在战斗
- **THEN** 宿主不分派，且该边沿不在进入战斗后重放

#### Scenario: 战斗外按测试热键
- **WHEN** 一个绑到 `Command` 的 `CombatOnly=false` 热键在战斗外收到按下边沿
- **THEN** 宿主调用该 command 的回调，回调返回 `Completed` 时该次按键被消费，且不产生任何动作请求

#### Scenario: 非战斗热键试图绑动作
- **WHEN** 一个热键声明 `CombatOnly=false`，却绑到 `PriorityRequest`
- **THEN** 冻结拒绝整个候选

### Requirement: 优先级、消费和预算由宿主限制
优先级、请求 TTL、重复延迟/间隔、每帧求值、命名调用和优先级请求数量 SHALL 由 profile 的封闭范围校验或钳制。冲突全序 SHALL 为：优先级降序；满足条件数降序；键位修饰键数降序；键位按键数降序；`PackageId`、`RotationId`、`hotkeyKey` 按 ordinal 升序；最后注册序号升序。消费方式只有 `ConsumeOnDispatch|ConsumeOnAccepted`；在 `ConsumeOnAccepted` 下结果为 Rejected 或 Unavailable 的候选 SHALL 继续尝试下一个候选，且同一次生成的边沿/重复 SHALL 让每个绑定最多派发一次。

宿主 SHALL 对同一热键施加不小于 1000ms 的最小派发间隔（backstop）：距上一次**成功派发**不足该间隔时，按下边沿与长按重复 SHALL NOT 分派。被抑制的按下边沿 SHALL 丢弃且 SHALL NOT 排队重放——未声明重复的热键因此必须松开后重新按下。作者声明的 `RepeatDelayMs`/`RepeatIntervalMs` SHALL 只能把这个间隔拉长，SHALL NOT 缩短它。

#### Scenario: 首个 ConsumeOnAccepted 候选被拒绝
- **WHEN** 排序第一的候选返回 Rejected
- **THEN** 宿主继续尝试下一候选，直到 Accepted 或预算耗尽

#### Scenario: 调度器接受一个优先级请求
- **WHEN** 一个 `ConsumeOnAccepted` 的动作热键从请求调度器收到 `Accepted`
- **THEN** 该输入被消费，即使真正的动作提交可能发生在后续某个符合条件的执行窗口里

#### Scenario: 两个候选完全冲突
- **WHEN** 优先级与 specificity 相同
- **THEN** 稳定注册序的首个候选先执行，结果不受集合迭代顺序影响

#### Scenario: 连按同一热键
- **WHEN** 用户在 1 秒内对同一热键连续产生两次按下边沿
- **THEN** 只有第一次被派发，第二次被丢弃；用户必须在该间隔之外松开后重新按下

### Requirement: 热键重复按边沿触发且有界
不允许重复的绑定 SHALL 只在按下边沿分派。允许重复的绑定 SHALL 在初始边沿获准派发后等待宿主限制的延迟，再按宿主限制的间隔产生重复；按住不放的一帧 SHALL NOT 被当成新的边沿。松开、焦点丢失、捕获、正在输入时的捕获、暂停、停止、禁用、重载、会话/epoch 变化或上下文失效 SHALL 清除按住/重复状态，恢复时不得合成边沿或重放错过的重复。每一次生成的重复 SHALL 重新走一遍上下文、目标、请求替换与调度器校验。

#### Scenario: 暂停时按键持续按住
- **WHEN** 键位在暂停前按下并保持到恢复
- **THEN** 恢复不分派边沿或重复，必须松开后再次按下

#### Scenario: 重复的上下文失效
- **WHEN** 一个 combat-only 的诗人热键在按住期间战斗结束
- **THEN** 按住/重复状态被清除，重新进入战斗后也要等到新的按下边沿才派发

### Requirement: 热键覆盖设置稳定持久化
`rotation-hotkeys.json` SHALL 通过共享 `AtomicJsonStore` 保存已启用状态、键位覆盖与自定义热键，并按稳定的 owner/key 做核对。覆盖文件 SHALL 位于每个 rotation 独立设置目录（由稳定 `(PackageId, RotationId)` 标识），不同 ACR 的键位记忆彼此隔离，切换 ACR 或重启后各自恢复。捕获 SHALL 抑制派发；重载时按住的键位不得合成按下边沿。

#### Scenario: 重载时键位仍按下
- **WHEN** 替换后的会话启动
- **THEN** 松开后再次按下才分派

#### Scenario: 两个 ACR 各自记住热键
- **WHEN** 用户分别修改两个 rotation 的热键覆盖，然后来回切换 ACR 或重启
- **THEN** 每个 rotation 从自己的 `rotation-hotkeys.json` 恢复各自的启用状态与键位，不互相覆盖

### Requirement: Command 让热键行为可编程
绑到 `Command` 的热键使作者能用代码决定行为。command 回调 SHALL 接收当前 `ICombatFrame` 与回调上下文，并 SHALL 只返回 `Completed`、`Rejected`、`RequestPlan(PlanRequest)` 或 `Execute(ActionIntent)`：

- `Execute` 允许作者读帧自算目标（如按角色顺序挑出带指定状态的队友），提交一个由 catalog 支撑的意图；
- `Completed` 表示"已处理但故意不产生动作"（打日志、发 IPC、写命名事实），该次按键 SHALL 被消费；
- `Rejected` 表示当前不该处理，该次按键 SHALL NOT 被消费，宿主 SHALL 继续尝试同键的下一候选；
- `RequestPlan` 让 ACR 自己的代码按自己的 plan key 请求自己的序列。

宿主 SHALL 在**热键求值所在的同一次调用**内、对当前已发布的帧调用该回调，SHALL NOT 为其引入新的每帧回调或第二条提交路径。回调 SHALL 复用 resolver/plan/command 同一套调用租约与错误口径（抛异常 SHALL 以稳定原因拒绝该次派发，SHALL NOT 打断宿主）。`Execute` 携带的意图按 priority-requests 的"代码路径 intent 包装"要求进入调度。

#### Scenario: 读帧选目标的热键
- **WHEN** 一个绑到 `Command` 的热键在按下时返回 `Execute`，其意图的目标由回调从帧里算出的对象 id 给出
- **THEN** 宿主用该意图提交一次请求，目标解析、窗口检查与实时校验与声明式模板完全相同

#### Scenario: 只打日志的热键
- **WHEN** 回调输出一条日志并返回 `Completed`
- **THEN** 该次按键被消费、不产生任何请求，且不因"没有动作"被视为失败

#### Scenario: 回调抛异常
- **WHEN** command 回调抛出异常
- **THEN** 该次派发被拒绝并记录稳定原因，宿主与当前帧不受影响

#### Scenario: 自定义热键拦下按键但选择不处理
- **WHEN** 回调返回 `Rejected`
- **THEN** 该按键不被消费，同键的下一候选仍有机会被派发

### Requirement: 热键图标只是展示层标识
`RotationHotkey` SHALL 携带 `IconId`（`uint`，0 表示作者未指定）、具名 `init` 属性 `IconActionId`（`uint`，游戏动作 id，0 表示作者未指定）与具名 `init` 属性 `IconFile`（宿主 `Resources/` 目录下的相对路径，null 或空串表示作者未指定）。

宿主 SHALL 按以下顺序解析图标：`IconFile` → `IconId` → `IconActionId` → 绑定所指向的动作条目的 `CanonicalId`（仅 `PriorityRequest` 可得，用该动作 id 查游戏技能图标）。四者都取不到时宿主 SHALL 把该热键画成文本（标签 + 键位角标），SHALL NOT 画占位图标。

浮层热键图标的不可用样式 SHALL 由该热键解析出的动作状态推导：动作未解锁、等级不足、使用条件不满足或处于独立冷却时压暗；该样式 SHALL 只影响显示，不改变派发、消费与点击门控。没有解析出动作的纯文字与物品图标不参与动作可用性判定。

自身目标类动作 SHALL 以本地玩家自身为目标检查原生使用条件；友方、倒地队友与地面目标类动作由命令自行选择目标或落点，其图标可用性 SHALL 只按解锁、等级、资源与独立冷却判定，SHALL NOT 引入当前目标相关的原生判定结果。自定义热键按释放对象区分：释放给自己时按自身目标检查，释放给目标的目标/焦点/鼠标悬停/上次敌对或队友/最低血量队友/指定小队槽位时按不依赖当前目标的判定，默认与当前目标沿用动作目录的目标兼容类别。其余动作沿用原生使用条件判定（忽略复唱与读条/动画锁）。

`IconActionId` 存在的原因是绑 `Mutation` / `Command` 的热键没有 `PriorityRequest` 可以反查：不给它一条自己的路径，这类热键在图标界面上就永远只能是文字。

`IconFile` SHALL 是相对路径：绝对路径、URI 或含 `..` 的路径 SHALL 在 `CreateSession` 的声明校验中被拒绝，宿主解析时只在自己的 `Resources/` 目录下拼接。

`RotationHotkey` SHALL NOT 携带纹理或宿主图形对象——图标以标识/相对路径声明，纹理由宿主解析。

图标 SHALL 只是展示层事实：加载校验、冻结、派发与消费判定 SHALL NOT 因图标取不到、`IconId` 未知、`IconActionId` 无对应技能、`IconFile` 不存在或在非渲染线程无法解析而失败。

#### Scenario: 作者用游戏技能图标
- **WHEN** 一个热键声明的 `IconId` 等于某个游戏动作的图标 id
- **THEN** 宿主把它解析为该图标纹理供面板显示，解析失败只影响显示

#### Scenario: 绑 mutation 的热键用动作 id 取图
- **WHEN** 一个热键绑定 `BindingKind.Mutation`（没有 `PriorityRequest` 可反查），并声明 `IconActionId = 101`
- **THEN** 宿主用 101 查 Action 表拿到图标并显示，不要求作者填 `IconId`

#### Scenario: 未指定图标
- **WHEN** 一个热键声明 `IconId = 0`、`IconActionId = 0` 且没有 `IconFile`，并绑定到已声明的优先级请求模板
- **THEN** 宿主用该模板动作的规范 id 推出技能图标，不要求作者填任何图标字段

#### Scenario: 复杂动作使用内置图标别名
- **WHEN** 一个热键声明 `IconFile = "Spells/Potion.png"`（起手序列、药水这类没有单一技能 id 的热键）
- **THEN** 宿主将该内置路径映射到游戏药水图标，不依赖本地 PNG；图标不可用时继续后续解析，最终退回文本，派发行为不变

#### Scenario: 图标路径越界
- **WHEN** 一个热键的 `IconFile` 是绝对路径、URI 或含 `..`
- **THEN** `CreateSession` 拒绝整份声明，不创建会话
