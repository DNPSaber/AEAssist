# combat-routine-combat-snapshot Specification

## Purpose


定义 CombatRoutine 使用方共享的、每次 Update 一份且不可变的战斗快照契约。要划定的是快照里有哪些分区、某个分区什么时候可以是"不可用"、以及为什么同一帧里的所有使用方必须看到同一份。
## Requirements

### Requirement: CombatFrame 是当前 Update 的只读不可变环境快照
宿主 SHALL 在每次 Update 构建并校验完整只读 `CombatFrame`，并将同一帧值直接传给该 Update 内的 resolver、Plan、lifecycle、execution-event 与作者决策 callback。frame 及其集合仅在当前 callback 内有效且期间 SHALL NOT 变化；package 需要历史数据时 SHALL 只复制所需标量。公共 API SHALL NOT 暴露宿主对象、能力对象或可变集合，也 SHALL NOT 提供 augmenter、lease、version 或运行时过期检查。

#### Scenario: callback 读取当前 frame
- **WHEN** 宿主调用任一接收 `CombatFrame` 的 package callback
- **THEN** callback 在返回前可读取完整一致的当前帧数据，返回后不得保留 frame 或集合引用

### Requirement: 分区不可用不等于空集合
frame 的每个分区 SHALL 能区分"该帧为空"与"来源不支持/读不到"。实体、小队、状态等必需分区读不到时宿主 SHALL 不发布该帧；可选分区（敌对列表、视线拒绝记忆）SHALL 用显式可用性标记，未标记为可用时使用方 SHALL NOT 把空内容当作"确实没有"。

#### Scenario: 来源不支持敌对列表
- **WHEN** 帧来源不实现敌对列表读取
- **THEN** 帧里该分区标记为不可用，使用方据此退化为不依赖列表的规则，而不是认为"没有敌人"

#### Scenario: 支持但读取失败
- **WHEN** 帧来源声明支持敌对列表而本帧读取失败
- **THEN** 宿主跳过本帧，不发布一份列表为空却标记为可用的帧

### Requirement: 稳定容量后的正常 Update 为零托管分配
预热和容量稳定后，正常 Update 的 frame 发布与读取 SHALL 产生 `0 B/update` 托管 GC allocation。严格只读语义 SHALL 通过 callback 生命周期及宿主固定容量存储保证，不得为此引入公共关联标识、lease、version 或运行时过期检查。

**按 key 的帧查询也在这条之内**：`FrameQuery` 的 frame 参数 SHALL 是 `in TFrame` 泛型（`where TFrame : ICombatFrame`），使调用方握着具体 `CombatFrame` 结构体时不发生按值装箱——把整个帧装箱（八百多字节）再调用，会让几十次查询变成每帧几十 KB，与"零分配"直接冲突。作者侧传接口变量 SHALL 照常工作。

**回调边界同样在这条之内**：宿主 SHALL NOT 每派发一个 package 回调就把 `CombatFrame` 结构体转成 `ICombatFrame`（那是一次整帧装箱，resolver 每帧几十次就是几十 KB）。宿主 SHALL 持有可复用的 `ICombatFrame` 视图并在每帧就地改写它，所有包侧回调共用同一个实例。借出的实例 SHALL 只在当前 callback 内有效；作者越界保留它读到的是新一帧的数据——与持有一个装箱帧读到旧数据一样，都不属于可依赖的行为。宿主 SHALL NOT 在稳态帧里每次调用都新建委托（方法组转换会分配）：交给 ledger、事件批等处的回调 SHALL 缓存成字段。

#### Scenario: 稳态 allocation profile
- **WHEN** benchmark 在预热和容量稳定后测量正常 Update 的发布与读取
- **THEN** 每次 Update 的托管 GC allocation 为 `0 B`

#### Scenario: 逐 key 查询不分配
- **WHEN** benchmark 对已发布的帧逐条查询动作表（catalog 规模）与状态表（跨越多个战斗对象、每帧数十次查询，含沿同键链走到底的自身状态查询）
- **THEN** 查询侧每次 Update 的托管 GC allocation 为 `0 B`，且不随表长增长

#### Scenario: 宿主握着具体帧查询
- **WHEN** 宿主内部（timeline 条件求值、attempt 结算、提交前冻结）用具体的 `CombatFrame` 调 `FrameQuery`
- **THEN** 不产生装箱分配；与作者经 `ICombatFrame` 调用得到同一结果

#### Scenario: 一个有几十条 resolver 的 rotation 跑稳态帧
- **WHEN** benchmark 跑完整 resolver 链且全部返回 NoDecision
- **THEN** 该 profile 的托管分配与什么都不做的 idle profile 相同（都是 0），差值不随 resolver 数量增长

#### Scenario: 回调看到的帧与宿主算的一致
- **WHEN** 宿主在一帧内依次派发 lifecycle、resolver 链、plan 步进与执行事件回调
- **THEN** 每个回调读到的都是本帧的同一份数据（窗口与两份历史含在内），与直接把该帧结构体交给它一样

### Requirement: 公共 DTO、单位和缺失语义明确
公共 schema SHALL 以只读纯值 DTO 定义 header、player、current target、entity、enemy、party、source-aware status、versioned job gauge、action state、encounter、event、bounded submitted/confirmed execution history 与 target memory。player/entity SHALL 包含可获得的运行时身份、job/level、有限位置/朝向/hitbox、HP/MP、cast（含**读条剩余毫秒**，用于打断窗口判断）、combat/death/targetability 与训练假人事实；encounter SHALL 明确提供 combat、countdown milliseconds、territory、duty、weather 和各自 availability。每个 collection partition 和 event/history batch SHALL 使用 host profile 的非零固定 capacity；event batch 超量时 SHALL 保留已收到的事件、在其 `EventLoss` 里报告 `EventLossKind` 的 `Partial` 取值并附原因标识（如 `"CapacityExceeded"`），collection partition 超量时宿主 SHALL 跳过整帧、SHALL NOT 发布被截断的分区。`Partial` 是 `EventLossKind` 的取值，SHALL NOT 被当作 `Availability` 的取值。action state SHALL 只为 candidate prepare 时 catalog 声明且去重的 action IDs 建表，声明数超过 profile capacity SHALL 拒绝整目录 candidate。坐标使用有限 yalms、角度使用有限 radians、duration/countdown/cooldown 使用单调或明确时基的 `Ms`；单字段缺失使用 nullable，整个来源不可用才使用封闭 `Availability`。任何不可用事实 SHALL NOT 伪装为零、`true`、`false` 或空集合。

**角色与队友几何 SHALL 由帧给出，不由 ACR 从 job id 反推**：player 与每个 party member SHALL 带 `JobRole`（1 tank / 2 melee dps / 3 ranged dps / 4 healer / 5 magic dps），party member SHALL 另带有限位置、有限朝向、hitbox 半径、读条状态（含读条剩余毫秒）与 targetability。游戏的 `ClassJob.Role` 把远程物理与法系都记为 3，宿主 SHALL 以职业身份（含基础职业）消歧，发布法系为 `magic dps`、物理远程为 `ranged dps`；职业未知时才回退到表值，表值越界报 null。契约 SHALL NOT 向 ACR 提供 job id → 角色的映射表：那张表是内容知识，会随新职业静默失效。**帧给数据、ACR 给策略**——"哪些角色优先照顾"是 ACR 自己的顺序判断。

**帧上的每个字段 SHALL 有可信来源**：宿主 SHALL 只发布能采样到的事实，读不到的字段 SHALL 报 null 而不是占位值。契约 SHALL 在字段上写明该事实的来源，或写明"当前来源不提供、恒 null"，使作者不必靠试来发现某个字段永远是空的。具体地，player 的 `IsMoving`、encounter 的战斗已持续毫秒/等级同步/同步后等级、action state 的 recast group、execution history 的目标位置 SHALL 按各自来源填上；逐实体的移动在游戏侧没有可信读法，SHALL 保持 null 并在注释中声明这一点。角色实体的自身战斗状态 SHALL 读取游戏的 `StatusFlags.InCombat`，未置位为 false，非角色对象或来源不支持为 null。战斗已持续毫秒 SHALL 由宿主按玩家"进入战斗"的上升沿记账，使依赖它的 plan 激活策略与 timeline condition 在生产来源下可用；当前目标进战不改写玩家或遭遇的原始战斗状态。

frame SHALL 另外携带两张 keyed 查询索引：动作表按 catalog key、状态表按 `(挂载者 ObjectId, StatusId)`。索引 SHALL 是自包含的帧内数据，SHALL NOT 携带公共关联标识、lease 或 version，SHALL NOT 让调用方改写集合内容。**索引为空 SHALL 表示"这一帧没有索引"，调用方 SHALL 回退逐条扫描，SHALL NOT 把它当成"查不到"**——所以手工构造的帧与尚未装载 catalog 的帧行为不变。状态表的同一对 `(挂载者, StatusId)` 允许出现多条（施加者不同），索引 SHALL 使这些条目全部可达，且取"槽位最小"的那条与逐条扫描取首个匹配等价。已发布帧的动作表 SHALL 按 catalog key 的 ordinal 序有序且 key 唯一，这条 SHALL 同时是 sampler 回填槽位的顺序；宿主 SHALL 在换 generation 后的第一帧核对一次，不符时按采样故障整帧跳过而不是发布一张索引与表对不上的帧。

#### Scenario: 动作不可用的原因可区分
- **WHEN** 作者需要判断"等一拍再放"还是"换个动作"
- **THEN** action state 除复合的可用性外，还给出冷却是否转好（含滑步窗口）与资源是否够两个独立事实，且作者可经 `FrameQuery.ActionBlockedBy` 得到首要原因，不需要自己反推

#### Scenario: 多充能动作的冷却是"还要多久能用"而不是"攒满所有层"
- **WHEN** 一个两层充能的动作刚用掉一层
- **THEN** `CooldownRemainingMs` 为 0（现在就能按），`NextChargeRemainingMs` 报的是再攒一层的时间，`CooldownDurationMs` 报的是**单层**复唱时长；三者不得都退回同一个"组总时长减已过时间"的值

#### Scenario: 没在读条
- **WHEN** 玩家或实体当前不在读条
- **THEN** 读条剩余报 null（没有这件事），而不是 0（会被读成"读条刚好走到头"）

#### Scenario: 职业 gauge 来源不可用
- **WHEN** 宿主无法读取当前职业 gauge
- **THEN** gauge 分区报告 unavailable 且无 payload，其他已采样分区仍正常发布

#### Scenario: 动作状态可用于决策
- **WHEN** resolver 判断一个动作当前是否可提交
- **THEN** 当前 frame 提供该目录动作的 resolved identity、冷却、充能、解锁、可用性和执行相关事实，而无需 package 查询宿主服务

#### Scenario: 当前目标不存在
- **WHEN** 来源可读、且玩家当前没有目标
- **THEN** 当前目标的可用性报为可用但不带目标身份，与目标来源不可用是两种情形

#### Scenario: encounter 来源不可用
- **WHEN** duty 或 countdown 事实采样不到
- **THEN** 这些事实报不可用，不表示成 duty ID 为零或 countdown 为零

#### Scenario: 声明动作超过容量
- **WHEN** package 去重后的 action-state action IDs 超过 profile capacity
- **THEN** 整个 package-directory candidate 准备失败且 production snapshot 不变

#### Scenario: 逐条扫描与索引给出同一答案
- **WHEN** 同一批动作/状态数据分别放进一张带索引的帧与一张不带索引的帧，逐 key 逐对比较两条路径
- **THEN** 每对查询的命中与返回值完全一致，包括未命中、同键多条时的首条选择、以及"玩家施加的那条排在别人之后"的情形

#### Scenario: 索引与集合来自不同帧
- **WHEN** 调用方把 A 帧的索引配 B 帧的集合来查询
- **THEN** 查询按"查不中"处理，不返回另一帧里那条动作的数据、不抛越界

#### Scenario: 来源没有按声明顺序回填
- **WHEN** sampler 返回的条目顺序与冻结的声明顺序不一致
- **THEN** 宿主在换 generation 后的第一帧核对出来并整帧跳过、计入采样故障，而不是发布一张查询会静默落空的帧

#### Scenario: 队友的角色与几何不需要 ACR 自己查表
- **WHEN** 一条规则要挑"最该保护的队友"，条件是角色次序加血量比例，并要判断该队友是否在某个范围形状内
- **THEN** 它从 party member 快照上直接读到角色、位置、hitbox 半径与读条事实，不需要拿 `ObjectId` 回实体表反查、也不需要为角色维护手写职业表；"哪个角色优先"仍由 ACR 自己决定

#### Scenario: 没有来源的事实不伪装
- **WHEN** 作者读一个当前来源不提供的事实（如某个实体的自身战斗状态）
- **THEN** 该字段为 null，且契约在该字段上写明"来源不提供"，作者不会写出一个永远进不去的分支

#### Scenario: 战斗已持续毫秒可用于起手判断
- **WHEN** 玩家进入战斗且过了若干帧
- **THEN** encounter 战斗已持续毫秒给出从进入战斗起算的单调毫秒值，依赖它的 plan 激活策略与 timeline condition 能真正命中；不在战斗中时为 null

#### Scenario: 等级同步按副本同步等级推导
- **WHEN** 玩家在当前副本内且等级高于该副本的同步等级
- **THEN** encounter 报"已同步"并给出同步后等级；不在副本内或读不到同步信息时报 null，不得猜

### Requirement: ObjectId 与 DataId 分别表示运行时和模板身份
所有可执行运行时实体引用 SHALL 使用 `ObjectId`，模板身份 SHALL 使用 `DataId`。系统 SHALL 依赖游戏运行时在当前相关 runtime session 内保证 `ObjectId` 唯一。相同 `ObjectId` 的单位暂时消失后重现 SHALL 视为同一单位；转阶段产生不同 `ObjectId` SHALL 视为新单位。territory 或相关 runtime session 切换 SHALL 使此前保存的全部 `ObjectId` 引用失效。

#### Scenario: Boss 消失后重现
- **WHEN** Boss 暂时从对象表消失并以相同 `ObjectId` 重现
- **THEN** 它仍解析为同一运行时单位

#### Scenario: 转阶段产生新单位
- **WHEN** 转阶段后的单位具有不同 `ObjectId`，即使 `DataId` 相同
- **THEN** 旧 `ObjectId` 不解析到新单位

### Requirement: 每帧只有一个 CombatEventBatch
每帧 SHALL 内嵌唯一 `CombatEventBatch { WindowStartMs, WindowEndMs, Loss, Events }`，并 SHALL 提供从该 batch 和 host attempts 构造的同帧有界 submitted/confirmed history。窗口 SHALL 从上次 Update 的窗口终点连续覆盖至该帧采样截止点；事件按 `(ObservedAtMs, SourceOrdinal, SourceSequence)` 稳定排序，除来源身份完全相同的传输副本外不得去重。batch SHALL 包含用于动作关联的请求、效果、取消、拒绝及可获得的施法或状态事件，并以完整、部分丢失或整体不可用描述来源质量。history SHALL 保留 action/item identity、actor、可用 target、attempt/request identity、submitted/confirmed time 和证据类型，不得把 submitted 推断为 confirmed。ACR、execution 与 timeline SHALL 消费同一 batch，系统 SHALL NOT 提供旁路 package 事件泵。

#### Scenario: 玩家动作序号推进
- **WHEN** 游戏为玩家动作维护的序号在一个窗口内推进
- **THEN** batch 产出一条 `RequestAccepted` 事件，携带该次动作的 id 与序号作为 `SourceSequence`；序号未推进的窗口报空批且 `Loss` 为 `Complete`

#### Scenario: 序号推进但认不出动作
- **WHEN** 序号推进了，但复唱组反查不出是哪个动作
- **THEN** 该窗口不产出事件（宁少报不错报），相关 attempt 照旧由超时结算，不得用猜测的 id 造事件

#### Scenario: 动作来源不可用
- **WHEN** 动作来源整体读不到
- **THEN** `Loss` 报 `Unavailable`，而不是把"读不到"当成"这帧没有动作"

#### Scenario: 事件所在的帧被跳过
- **WHEN** 已经观测到一条动作事件，但该帧因采样不连贯被整帧跳过
- **THEN** 该事件 SHALL 在后续帧重发直到确实投递过一次（`CopyEvents` 在跳帧判定之前就会被调用，来源不得在那时就把它消费掉）；重发同序号事件在 ledger 里按 `(SourceOrdinal, SourceSequence)` 去重，不产生第二次迁移

#### Scenario: 同一动作有多个事件来源
- **WHEN** 请求回执和效果事件在相邻 Update 间到达
- **THEN** 两者均按稳定顺序出现在同一事件批次中并可供 attempt correlation 使用

#### Scenario: 最近一次使用需要确认
- **WHEN** 一个动作已提交，但不存在与之兼容的效果事件或确认事件
- **THEN** 它只出现在 submitted history 里，基于确认的诗人规则把它当作未确认

#### Scenario: 来源报告序号缺口
- **WHEN** 一个事件来源缺失部分 sequence
- **THEN** batch 保留已收到事件并报告部分丢失，不伪造缺失事件

#### Scenario: 单位在两帧之间创建后消失
- **WHEN** 一个 `ObjectId` 在同一事件窗口中先创建后消失
- **THEN** batch 不产出对象创建或销毁事件——`CombatEventKind` 只有 `RequestAccepted`、`ActionEffect`、`CastStarted`、`CastCancelled`、`ActionRejected`、`StatusApplied`、`StatusRemoved` 七个日志侧种类，那两帧的对象表里都没有这个单位，它只经 `StatusApplied`/`StatusRemoved` 这类按 `ObjectId` 记录的事件留下痕迹

#### Scenario: 相同事件类型连续发生
- **WHEN** 同一对象产生两条类型相同但 source sequence 不同的事件
- **THEN** batch 保留两条事件，不按对象和事件类型合并

### Requirement: 采样防止撕裂
每个可变来源 SHALL 使用原子批量读取、generation 校验或有界重试。重试耗尽 SHALL 使该整体分区不可用，SHALL NOT 发布混合 generation。

查询索引 SHALL 随它描述的集合同生同死：动作索引与冻结的采样配置 SHALL 作为一个整体发布（分两次读会读到"表换了、索引还是旧的"）；动作索引的表 SHALL 在每次换 generation 时新分配，SHALL NOT 原地重建——宿主会跨帧持有旧帧，原地重建会让旧帧的索引指向新表。状态索引 SHALL 与状态集合同缓冲，在同一帧内一起被覆盖。

#### Scenario: 复制期间来源变化
- **WHEN** generation 在复制前后不同且重试耗尽
- **THEN** 对应分区不可用且不含混合值

#### Scenario: 跨帧持有旧帧
- **WHEN** 宿主留着一帧、期间宿主又发布了若干帧
- **THEN** 用旧帧的索引查旧帧的集合仍得到该帧当时的结果

### Requirement: 战斗快照提供零分配只读世界提示
`ICombatFrame` 与 `CombatFrame` SHALL 以零堆分配的只读值类型公开 `WorldHints` 分区，在不破坏既有 ABI 主构造器签名与稳态帧 `0 B/update` 约束的前提下，向包侧回调透传外部世界机制摘要（包括 `MaxCastTimeMs`、`NextDowntimeInMs`、`NextVulnerableInMs`、`ImminentSpecialMode`、`ForbiddenDirectionsActive` 及位移/站位安全标记）。当外部机制来源未加载、当前处于 PvP 或来源不提供提示时，`WorldHints` SHALL 报告为不可用（缺失/默认安全值），不得伪造有限倒计时或虚假禁令。

#### Scenario: 外部机制来源可用时透传世界提示
- **WHEN** 当前处于进行中的 PvE 副本帧且外部机制插件已加载并提供读条时限与停手倒计时
- **THEN** 包侧回调在 `ICombatFrame.WorldHints` 上读取到与宿主当前帧一致的 `MaxCastTimeMs` 与 `NextDowntimeInMs` 等标量，且读取过程产生 `0 B` 托管堆分配

#### Scenario: 外部机制来源不可用时安全降级
- **WHEN** 外部机制插件未安装、未启用或当前不在支持提示的副本环境中
- **THEN** `ICombatFrame.WorldHints` 标记为不可用且各倒计时/时限字段保持 `null` 或非阻断默认值，ACR 照常按本地规则运行

### Requirement: 副本通关状态如实标记为 Complete
宿主采集 `EncounterSnapshot.DutyState` 时 SHALL 基于客户端实时副本完成状态（如 `IDutyState.IsDutyCompleted`）判定通关，使副本（含四人本尾王、讨伐歼灭战及大型任务）在结算完成瞬间即使玩家尚未离开副本区域，帧快照中的 `Encounter.DutyState` 也如实报告为 `DutyState.Complete`。

#### Scenario: 副本尾王击杀通关但玩家仍在副本内
- **WHEN** 玩家在四人迷宫或讨伐副本中击败最终首领、客户端已触发副本完成标志，但玩家尚未退出副本地图（`TerritoryId != 0`）
- **THEN** 当前帧的 `Encounter.DutyState` 报告为 `DutyState.Complete`，脱战准备分支（如 `Pull`）据此立即停用

### Requirement: 可选协作视图遵守当前回调的只读边界
预报与动作限制 SHALL 是当前决策回调借用的只读数据，不改变旧帧构造、解构和旧包读取语义。内容修订仅表示预测内容变化，不是帧版本、续租凭据或跨回调访问权。预热稳定后读取和投影 SHALL 不产生托管分配。

#### Scenario: 旧包不读取预报
- **WHEN** 按旧契约编译的包只读取既有世界提示、近战反馈与移动计划
- **THEN** 已有字段和不可用标记仍按原语义提供，不要求实现新接口或保留新视图

#### Scenario: 内置来源接管
- **WHEN** 外部提示已在本次选敌前读取，随后内置求解在选后接管
- **THEN** 不再轮询外部来源，后续回调读取本次内置结果和仍有效的时间轴事实，不将旧来源的允许值套用到新目标

#### Scenario: 预测内容不变
- **WHEN** 连续回调的预报内容相同但剩余时间不同
- **THEN** 作者可复用复制出的标量判断，不得保留上一回调的帧、视图或集合；剩余时间按当前采样重新解释
