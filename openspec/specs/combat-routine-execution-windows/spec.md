# combat-routine-execution-windows Specification

## Purpose


规定执行窗口、已提交的动作 attempt、事件关联、预留与最终校验。它要回答的是一次提交从被选中到被确认（或超时）之间经过哪些状态、每一步由谁负责、以及"没等到确认"最后落在哪一个确定的结局上。
## Requirements

### Requirement: 执行消费 `CombatEventBatch`
系统 SHALL 仅消费帧契约提供的不可变 `CombatEventBatch`，并逐条处理其中的动作事件，且 SHALL NOT 定义第二套 action envelope。MemApi producer 线程 SHALL NOT 调用包代码；新提交的 attempt SHALL NOT 消费提交前已冻结的 batch。

#### Scenario: 采样期间收到动作事件
- **WHEN** producer 在 frame N 的采样期间收到事件
- **THEN** 事件按 `CombatEventBatch` 契约冻结，并由执行线程消费

### Requirement: Submitted attempt 按确定规则关联
事件 SHALL 仅在 epoch、提交边界、actor、实际的 action/item 标识兼容，且双方存在的 target 相同时完成 Submitted attempt。一个事件 SHALL 最多完成一个 attempt；兼容的 attempt SHALL 按提交顺序匹配；重复消费同一 batch 中的事件 SHALL 不产生第二次转换。未匹配的事件 SHALL NOT 完成 attempt 或 Plan。

#### Scenario: 两个 attempt 使用同一 action
- **WHEN** 一个兼容的确认到达
- **THEN** 仅最早提交的兼容 attempt 进入 Confirmed

### Requirement: `ActionAttempt` 只表示已提交的动作
`ActionAttempt` SHALL 仅在宿主请求返回 true 后创建，状态只有 `Submitted`、`Confirmed`、`Rejected`、`TimedOut`、`Cancelled`。提交前失败和请求返回 false SHALL NOT 创建 attempt。终态转换 SHALL 恰好一次且不可逆。

#### Scenario: 提交前验证失败
- **WHEN** 执行窗口闸先开放并产生意图，但最终提交校验发现窗口已经关闭
- **THEN** 返回错误并停止当前 Update，且不创建 attempt

### Requirement: 提交与确认是两件事
宿主请求成功 SHALL 创建 Submitted attempt；请求返回 false SHALL 返回 `ActionExecutionResult.Error("RequestNotAccepted")`、记录警告且不创建 attempt；Confirmed SHALL 只来自兼容的 `CombatEventBatch` 事件；缺少证据 SHALL 进入 TimedOut。

#### Scenario: 已接受的请求没有确认事件
- **WHEN** Submitted attempt 到达截止时间
- **THEN** 它恰好一次进入 TimedOut

### Requirement: 插预算为已提交的工作预留
提交的 oGCD SHALL 立即占用插预算，直到观察到 attempt 进入终态或对应的重置。后续 resolver SHALL 观察这笔预留，且不得因确认延迟多产生一次插。已确认的插 SHALL 只统计属于当前 GCD cycle 的 attempt；`ActionAttempt` SHALL 携带提交时所在的 GCD cycle 身份。计数 SHALL NOT 跨 GCD cycle 累积：上一 cycle 的已确认/终态 attempt SHALL NOT 扣减当前 cycle 的预算，也不改变插槽资格。

#### Scenario: 第一发 oGCD 尚未确认
- **WHEN** 同一 GCD cycle 评估另一发 oGCD
- **THEN** 可用预算已扣除第一发的那笔预留

#### Scenario: 上一周期的插已确认
- **WHEN** 新的 GCD cycle 中评估 oGCD，而上一 cycle 有 2 个已确认的插
- **THEN** 已确认计数只反映当前 cycle，预算不被上一 cycle 扣减，oGCD lane 照常开放

### Requirement: `ExecutionWindow` 把 GCD 与 oGCD 的可用性分开
`ExecutionWindow` SHALL 提供 `CanSubmitGcd`、oGCD 队列事实（`OgcdQueueOpen`）与受策略上限约束的 `CanSubmitOgcd`、当前真实的 GCD cycle 身份、GCD 剩余时间/时长/排队开放毫秒、动画锁剩余毫秒、延迟与安全余量、每插锁预算（`WeaveLockBudgetMs`）、按时间推导的物理容量（`WeavesThatFit`）、受策略上限约束的 `AllowedWeaves`、已确认与已提交的插数、精确的剩余插预算（`RemainingWeaveCapacity`）、后半段相位（`SecondHalfOpen`）以及周期关闸（`ClosedForCycle`）。插槽时机 SHALL 是一个封闭的双值枚举 `WeaveTiming`（`Asap` 有位置就放 / `SecondHalf` 等后半段）；它 SHALL NOT 改动宿主的插计数器，也不把已关闭的窗口强行打开。宿主 SHALL 使用当前动画锁、GCD 排队窗口、读条、Submitted 预留、延迟、安全余量与时间推导容量计算这些值。尚未获得足够确认信息的 Submitted 动作 SHALL 保留预留，并关闭可能冲突的 lane，直到事件、动画锁观测或终态允许重新计算。同窗口多插的顺序 SHALL 由单帧单提交与预留保证，SHALL NOT 由序数式的 first/second 插资格表达。容量、三插资格与跨周期关闸 SHALL NOT 与时机混在同一个值里。

#### Scenario: Submitted 动作尚未确认
- **WHEN** 请求已成功，但尚无足够事件或动画锁观测确定下一窗口
- **THEN** 冲突 lane 保持关闭，基础 Update 与确认关联继续运行

#### Scenario: 诗人只请求后半段的一插
- **WHEN** 后半段窗口尚未开启，但延迟与锁仍为一次插留出安全时间
- **THEN** `SecondHalf` 意图仍然不具备资格，且不提交任何动作

#### Scenario: 常规意图需要第三插而宿主策略只给两插
- **WHEN** 本 cycle 已确认两插，且在 `AllowTripleWeave` 关闭时提交一条常规意图（resolver / 优先级请求 / utility）
- **THEN** 该意图被拒绝且不创建 attempt；把这条策略打开后才放行它

#### Scenario: plan 步骤不受宿主策略开关封顶
- **WHEN** plan 步骤提交一个 oGCD，此时本 cycle 已被占掉两插、窗口物理上容得下第三插，而宿主策略只给两插
- **THEN** 该意图被放行，因为 plan 自己的步骤布局已经声明了第三插，SHALL NOT 再受宿主策略开关约束

### Requirement: GCD cycle 身份跟随真实 GCD 边界
宿主 SHALL 通过 GCD 剩余时间推算结束点（`now + remaining`）的绕回推进 `GcdCycle`，SHALL NOT 使用墙钟除以 GCD 时长合成周期号。排队裁剪与采样抖动（推算结束点小幅前移）SHALL NOT 推进周期；战斗外 GCD 归零后重新开始 SHALL 恰好推进一次。plan 步骤的 GCD 周期关闸 SHALL 使用该周期身份。

#### Scenario: GCD 被排队裁剪
- **WHEN** 下一 GCD 经排队提前约 100ms 开始（推算结束点小幅前移）
- **THEN** `GcdCycle` 不变

#### Scenario: 战斗外归零后再起
- **WHEN** GCD 剩余归零（战斗结束/停手）后玩家重新进入战斗
- **THEN** `GcdCycle` 恰好 +1

### Requirement: 插容量由 GCD 时间轴推导
宿主 SHALL 以每插动画锁预算 `WeaveLockBudgetMs` 从 GCD 时间轴推导物理可容纳插数：`WeavesThatFit = max(0, ⌊(GcdRemaining − AnimationLock − Latency − SafetyMargin) / WeaveLockBudget⌋)`（动画锁期间插槽窗口尚未开始；最后一插须为自身锁、延迟与余量留出 GCD 结束前的空间）。`AllowedWeaves = min(WeavesThatFit, 策略上限)`，其中宿主策略上限（`MaxWeaves` 与 `AllowTripleWeave` 开关）SHALL 只作为策略上限；`RemainingWeaveCapacity = max(0, AllowedWeaves − 已确认 − 已提交)`。`OgcdQueueOpen` SHALL 只表达队列事实（未停止、未读条、动画锁已清零、本帧未提交 oGCD）；`CanSubmitOgcd = OgcdQueueOpen && RemainingWeaveCapacity > 0` 并取代独立的 late-safety 布尔。因此 oGCD lane 与 GCD 排队窗口 SHALL NOT 重叠开放。提交门 SHALL 按意图来源判定容量上限：常规决策（resolver/priority request/utility）按 `AllowedWeaves` 封顶，plan 步骤按 `min(WeavesThatFit, 3)`——plan 的步骤序列布局本身就是它的容量声明，SHALL NOT 要求在意图上重复声明第三插资格（`ActionIntent` 上没有这类字段）。可容纳插数 SHALL 随 GCD 时长变化（约 1.5s 窗口 1 插、2.0s 2 插、3.0s 3 插），SHALL NOT 是固定配置值。

#### Scenario: 不同 GCD 时长的容量
- **WHEN** GCD 总时长分别为 1.5 / 2.0 / 2.5 / 3.0 秒，动画锁清零后评估首个插槽
- **THEN** `WeavesThatFit` 按时间推导给出约 1 / 2 / 2~3 / 3，而非固定配置值

#### Scenario: GCD 排队段内不再开放 oGCD
- **WHEN** `GcdRemaining` 落在 GCD 排队窗口（≤ queue-open ms）与每插锁预算迟边界之间
- **THEN** `CanSubmitOgcd` 为 false，oGCD 不顶迟已排队的下一 GCD

#### Scenario: 策略上限低于物理容量
- **WHEN** 宿主策略上限为 2 而长 GCD 窗口物理可容纳 3 插
- **THEN** `AllowedWeaves` 与 `RemainingWeaveCapacity` 以策略上限封顶，常规意图的第三插不可用

### Requirement: 后半段的插以 GCD 后半段为闸
`WeaveTiming` SHALL 只有 `Asap`（默认）与 `SecondHalf` 两个值。意图 SHALL 仅在 `OgcdQueueOpen`、容量足够且（`Weave == Asap` 或 `SecondHalfOpen`）时放行，其中 `SecondHalfOpen` 为 `GcdRemaining ≤ (GcdDuration − GCD 后摇估计) / 2`。后半段 SHALL 被定义为本 GCD 插槽序列的分界点：相位开启后本周期剩余插槽都按 `Asap` 处理，因此只有段首动作需要标 `SecondHalf`。窗口未到 SHALL 是正常等待：不产生 `ErrorCode`、不创建 attempt、不跨帧保留意图（resolver 下一帧重新决策）。第三插与跨周期等待 SHALL NOT 由时机枚举表达。

#### Scenario: 爆发 buff 在窗口前半段
- **WHEN** 2.5s GCD 剩余 1.4s 时提交 `SecondHalf` 意图
- **THEN** 意图被拒绝且不创建 attempt；剩余 ≤ 1.0s（`(2.5 − 0.5)/2`）时同一规则重新提交成功

#### Scenario: 段首之后的动作不必标后半段
- **WHEN** 两个连续 oGCD 都标了 `SecondHalf`，且相位在第二个之前已经开启
- **THEN** 第二个照常放行，行为与标 `Asap` 一致

### Requirement: plan 的 GCD 步骤关住本 GCD cycle 的其余部分
plan 步骤的意图携带 `HoldGcdCycle` SHALL 让宿主把当前 `GcdCycle` 整段关闸：`ClosedForCycle` 为 true 时 `CanSubmitGcd`、`OgcdQueueOpen` 与 `CanSubmitOgcd` 全为 false，resolver、优先级请求与宿主 utility 的提交 SHALL 一并被提交门拒绝。关闸 SHALL 在 GCD 转好（`GcdRemaining ≤ queue-open ms`）或 `GcdCycle` 翻页时自动释放。每个步骤 SHALL 只关闸一次（重复声明不得无限延长等待）。关闸 SHALL 只在该次 plan 激活仍然进行时生效；plan 结束、被打断或换包后 SHALL 立即失效，不得空等一个周期。

#### Scenario: plan 的 GCD 步骤先关本周期
- **WHEN** plan 步骤提交带 `HoldGcdCycle` 的意图，宿主当前 GCD 还剩 2.0s
- **THEN** 本帧不提交任何动作、`ClosedForCycle` 为 true，本周期后续帧里 resolver 的意图同样被拒绝

#### Scenario: 同周期内 GCD 转好即放行
- **WHEN** 关闸仍然生效，且 `GcdRemaining` 进入排队窗口
- **THEN** 关闸释放，同一步骤的意图当帧可提交，不必等整周期翻页

#### Scenario: plan 在关闸期间结束
- **WHEN** 关闸已设置，随后 plan 完成、被取消或被打断
- **THEN** 关闸立即失效，重置后的决策管线当帧起可正常提交

### Requirement: 最终校验使用当前宿主状态
提交前宿主 SHALL 重新校验 session/execution epoch、catalog 与已解析的动作标识、当前对象表中同一 `ObjectId` 的锁定目标是否存在且可用、动作与目标的兼容性、按 hitbox 判定的距离/直线/几何、是否解锁、冷却/充能、capability、动作可用性、窗口偏好/预算以及截止时间。Potion/Item SHALL 使用各自 item 的实时校验。目标解析或校验失败 SHALL 返回固定的 `ErrorCode`，记录一条包含 rotation 与会话、动作、锁定目标、窗口、blocker 代码等宿主值的警告，并停止当前 Update 的动作执行。系统 SHALL NOT 重新解析动态目标、选择兜底、提交替代动作或跨 Update 自动重试；Plan/request owner MAY 只在后续的新帧上、按自己声明的策略重新求值。

#### Scenario: 已选定的目标消失
- **WHEN** 提交前当前对象表中不存在同 `ObjectId` 的可用目标
- **THEN** 不提交且不改选目标

#### Scenario: 目标移出按 hitbox 判定的距离范围
- **WHEN** 锁定目标仍然存在，但当前 hitbox 几何过不了该动作的距离校验
- **THEN** 最终校验返回稳定的距离 blocker，且不调用游戏动作 API

#### Scenario: 药水变得不可用
- **WHEN** plan 里的药水在最终校验之前失去可用充能
- **THEN** item 校验拦下提交，且不创建 `ActionAttempt`

### Requirement: 候选预检不改变最终校验的失败语义
宿主 SHALL 在唯一的正式目标解析之前完成可选的只读候选筛选。预检不冻结目标、不消耗插槽、不建立 attempt、不更新视线拒绝记忆。已选定的动作仍须按当前宿主状态执行全部最终校验；进入正式解析后 SHALL NOT 重新解析动态目标、改选替代动作或跨更新自动重试。

#### Scenario: 预览超距而第二项可达
- **WHEN** 当前帧已有证据表明首选超距，同一组的第二项可达且窗口允许
- **THEN** 仅第二项进入正式目标解析，第一项不产生提交失败、射程纠正或尝试记录

#### Scenario: 预检之后窗口改变
- **WHEN** 预检通过后充能耗尽、目标消失或窗口关闭
- **THEN** 按原最终校验规则结束本帧新动作，不因尚有第三项而再次尝试

### Requirement: 最迟起步以可行路径及不可重叠等待为准
宿主 SHALL 从同一采样点计算最早的硬截止，扣除实际可行路径耗时、不可重叠的必要等待和一次有效退出余量。已扣成本不得重复扣除。纯驻留、可滑步读条和不可移动引导 SHALL 分别判断，旧包不能因新增滑步信用获得额外位置锁许可。

#### Scenario: 非炮台职业尚未起读
- **WHEN** 距到达死线 3000ms，净行程 1500ms，必等 250ms，退出余量 450ms，脚下无更早限制
- **THEN** 纯驻留只有 800ms，即使该动作可滑步 400ms，也不能开始 1300ms 读条

#### Scenario: 快照缓冲主导
- **WHEN** 终点停步采用 450ms 快照缓冲，网络及停步预算从 70ms 变为 200ms，其他输入相同
- **THEN** 两次均只扣 450ms，不将网络预算重复相加，不因 RTT 改变宣称该项起步时间改善

#### Scenario: 定身与读条使用不同预算
- **WHEN** 实测已停稳、纯驻留 2900ms、该读条允许滑步 400ms，且无其他限制
- **THEN** 可以选择 3200ms 的可滑步读条，但不可据此批准 3200ms 的天地人定身；旧包同样不得放宽

### Requirement: 起步锁存有界且可提前解除
连续读条阻止合法接敌时，宿主 MAY 为同一次起步保留最长 800ms 的防饥饿期。重复观察同一请求 SHALL NOT 重置期限；实际到达且驱动释放、请求撤销、目标失效、手动接管或换代时 SHALL 清除对应锁存。此限制不阻止合法瞬发，不覆盖硬危险，也不替代实测速度与读条前停步保护。

#### Scenario: 请求仍在但更新反复执行
- **WHEN** 同一次起步在 0、400、799ms 连续被观察，未出现新的饥饿边沿
- **THEN** 800ms 到期时重新判断，不延长到 1599ms；若人物仍在移动，仍按实测限制读条

#### Scenario: 提前到达或请求撤销
- **WHEN** 起步后第 180ms 已到达且驱动释放，或本次接敌已撤销
- **THEN** 立即清除该锁存，无需等待剩余 620ms；其他限制单独复核

#### Scenario: 刚获得起步机会
- **WHEN** 持续读条造成接敌饥饿，当前确实需要移动但本次运动仲裁尚未执行
- **THEN** 不因上一帧静止而立即取消起步机会；手操或紧急避险仍能接管
