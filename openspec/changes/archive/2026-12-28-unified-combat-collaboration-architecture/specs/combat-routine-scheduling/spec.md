## MODIFIED Requirements

### Requirement: 每帧按固定全序运行一次完整决策管线
战斗循环 SHALL 只有一个逐帧决策入口。每次 Update 先处理作者交互输入，发布帧与事件，推进阶段和预报，执行选前策略、选敌和机制约束，再派发本帧到期的原时间轴绑定。普通决策 SHALL 按结算既有 attempt、推导执行窗口、生命周期、选择意图和提交的顺序至多运行一次。跳帧仍消费输入。

NamedCommand、Plan、resolver 与宿主 utility 仍须通过对应窗口闸。时间轴 SHALL NOT 自行提交或启动平行管线。重入逐帧入口 SHALL 直接返回，不开启新配额。

#### Scenario: 帧开始时已暂停
- **WHEN** 帧头观察到暂停
- **THEN** 本帧不运行普通职业决策或包回调，仍处理作者输入、帧发布、宿主观察和既有 attempt 关联；只保留满足独立授权条件的机制动作

#### Scenario: 同帧控制可见
- **WHEN** 时间轴激活项在第 N 帧的 swap 中发布 Damage Hold
- **THEN** 第 N 帧后续的 Plan/resolver 阶段读取同一快照版本，且不存在平行的时间轴路径

#### Scenario: 替换改变授权义务
- **WHEN** 替换把候选换成更敏感的实际动作
- **THEN** 最终闸口按替换后的当前控制与当前执行窗口重新判定，拒绝时不回退到先前候选，也不创建 `ActionAttempt`

#### Scenario: 新提交不消费当前事件
- **WHEN** 激活项或命令在第 N 帧产生新的执行候选
- **THEN** 它不能消费第 N 帧已冻结批次中用于既有 attempt 关联的事件

### Requirement: 执行窗口关闭时跳过新的动作决策
宿主 SHALL 根据动画锁、GCD 排队窗口、读条、已提交动作的预留、延迟、安全余量与插槽容量计算 `CanSubmitGcd` 和 `CanSubmitOgcd`。两者均为 false 时 SHALL 跳过普通 Plan Execute、Always/GCD/oGCD resolver、动作目标解析与新提交。独立选敌感知、只读运动前瞻、帧事件、已提交关联、时间轴观察、控制与诊断仍可推进；前瞻不得产生动作。关窗是等待而非错误，不产生警告，不因动画锁暂停整个循环。

#### Scenario: 动画锁期间没有开放执行窗口
- **WHEN** 当前 `CanSubmitGcd` 和 `CanSubmitOgcd` 均为 false
- **THEN** 该次 Update 不调用动作决策回调，但仍发布帧/事件并处理 `Submitted` 确认

#### Scenario: GCD 排队窗口在动画锁结束前开放
- **WHEN** `CanSubmitGcd` 为 true 且 `CanSubmitOgcd` 为 false
- **THEN** 系统只运行可产生 GCD 的决策路径，不运行 oGCD 路径

#### Scenario: 时间推导容量耗尽
- **WHEN** 短 GCD 窗口的物理可容纳插数已被确认插满（或窗口剩余时间容不下新插的锁预算）
- **THEN** `CanSubmitOgcd` 为 false，oGCD 决策路径跳过，且 GCD 排队段与 oGCD lane 不存在重叠的开放区间

### Requirement: 每帧最多提交一个动作
Plan、优先请求、resolver、宿主 utility、Sprint/Potion/Item 及允许的暂停或无 ACR 机制直发 SHALL 共享每次 Update 最多一次游戏动作请求的配额。正式提交前 SHALL 实时校验锁定目标、射程、视线、动作状态、授权和对应窗口。在正式解析、校验或请求失败后 SHALL 给出固定失败原因，终止本帧新动作，不回退、重试或创建 attempt。请求调用前即占用配额，即使返回 false 或抛错也不返还。

#### Scenario: 最终实时校验失败
- **WHEN** resolver 的候选在回调后目标已不可用
- **THEN** 本帧以固定错误码终止且不提交、不重选目标、不创建 attempt

#### Scenario: Plan 已提交动作
- **WHEN** 活动中的 Plan 在本帧成功调用游戏动作请求
- **THEN** 本帧 resolver 和 utility 不得再提交第二个请求

#### Scenario: 暂停时两项机制请求同时到期
- **WHEN** 暂停时必要疾跑和机关技都已授权且可用，硬截止相同
- **THEN** 只请求机关技；硬截止不同时优先更早者，任何返回结果均不允许本次再发另一项

#### Scenario: 同毫秒连续更新
- **WHEN** 两次独立 Update 的采样时刻相同，第一轮请求被游戏拒绝
- **THEN** 第一轮不补发；第二轮根据新帧与新窗口重新决定，不继承上轮尝试或重试工作

### Requirement: 生命周期事件与执行事件恰好投递一次
普通调度请求返回 true 后，宿主 SHALL 创建唯一 attempt，投递 `Submitted`，随后仅可恰好一次进入 `Confirmed`、`Rejected`、`TimedOut` 或 `Cancelled`。接受不等于确认。活动会话按执行顺序接收适用的 attempt 转换、Plan 终态、具名请求终态及生命周期事件。暂停或无包时的独立机制直发 SHALL 单独记结果，不虚构包侧 attempt 或补发包回调。停止、会话替换或持有者关闭取消尚未终结的 attempt；同类 GCD 接管、玩家或机制断条、死亡或跨区导致无法成立时提前静默取消，不产生超时告警。晚到事件 SHALL NOT 改写终态。

#### Scenario: 动作在下一帧被确认
- **WHEN** 第 N 帧提交且第 N+1 帧收到确认
- **THEN** 同一 attempt 先产生 `Submitted`，再产生 `Confirmed`

#### Scenario: 已提交的 attempt 超时
- **WHEN** 截止时刻到达且没有兼容的终态事件
- **THEN** attempt 恰好一次进入 `TimedOut` 并向当前会话投递该事件

#### Scenario: 在途排队 GCD 被新动作接管或因断条作废
- **WHEN** 一条尚未确认的 `Submitted` GCD attempt 因读条被打断、被新的 GCD 提交接管，或玩家在未确认前发生死亡/跨区读图
- **THEN** 宿主提前将该 attempt 恰好一次转移为 `Cancelled` 终态并释放预留状态，不产生 `TimedOut` 告警日志，且后续晚到事件不得改写其终态

### Requirement: 单管线切换是原子的
新旧契约 SHALL 共用一个执行管线和一次请求配额。按能力选择的只读适配和影子观测 MAY 同时存在，但 SHALL NOT 引入能独立提交的兼容队列、旧 Slot 执行器、并行动作写入或替代 pump。

#### Scenario: 检查遗留 API
- **WHEN** 同一宿主依次选择旧单候选包和新协作包
- **THEN** 两种包都只经同一调度器选择和提交，优先请求及 utility 不能绕过配额

## ADDED Requirements

### Requirement: 纯站立、滑步与锁向限制分别裁决
宿主 SHALL 只对可滑步读条计一次滑步信用，扣除预计真实起手等待，位置锁与引导不享受滑步。安全起步优先于输出偏好。凝视放行 SHALL 按候选可能造成的实际朝向与全部有效禁弧判断，不得解除其他强制锁向或停手限制。

#### Scenario: 读条刚好能完成
- **WHEN** 已停稳、可站 1000ms、起手等待 100ms、读条 1300ms、有效滑步 400ms 且无其他限制
- **THEN** 该项静止预算恰好足够；若多等 1ms，或另有 1200ms 位置锁，则不够

#### Scenario: 不同目标位于同一禁弧
- **WHEN** 当前敌人不是凝视源，但动作可能自动转向凝视禁弧内
- **THEN** 不因目标 ID 不同而放行；即使所有凝视弧均安全也不能解除薄冰、强制移动或全局停手

### Requirement: 同一凝视的多种表示不能制造额外禁令
宿主 SHALL 按来源和本次判定区分同一观测与不同威胁。重叠表示只计算一次阻断机会，但必须保留每个时刻所有有效禁弧的并集。关联不明时 SHALL NOT 擅自删除禁弧，无法证实自动转向安全时不得新增放行。

#### Scenario: 同一观测的窄弧比宽弧更早生效
- **WHEN** 同一施法的同心 45° 半角弧先进入有效窗，随后 72° 半角弧生效，目标相对中心为 60°，没有其他角度余量或限制
- **THEN** 只在宽弧有效期间由该角度限制目标，重叠段只统计一次该观测；宽弧失效后不继续用 72°

#### Scenario: 同一动作由两只眼同时发动
- **WHEN** 两个不同来源使用同一动作，或同一来源存在不同判定序号、正反向限制
- **THEN** 分别保留每个限制，不能只按动作编号、角度或时间合并；不存在安全交集时不报告安全

#### Scenario: 近距离相对移动
- **WHEN** 预览时朝向合法，但目标或玩家在动作到判定之间的可能位置使朝向跨入禁弧
- **THEN** 不因初始方向合法放行动作，冻结目标后仍按最新证据复核

### Requirement: 轨迹刷新独立于职业偏好更新
安全轨迹 SHALL 按输入新鲜度与现场偏差复核；职业偏好不变不得阻止必要的周期刷新，微小倒计时变化不得独自触发连续抢占。后台过期 SHALL 回退现场保护，不等待后台，不修改旧采样时刻续命。

#### Scenario: 无职业事件的连续撤离
- **WHEN** 撤离持续两秒且未跨 GCD，后台正常按预算产出有效结果
- **THEN** 不因缺少职业事件使普通轨迹过期；若后台随后停顿且活动普通轨迹输入年龄超过 150ms，则进入安全回退
