# debug-rpc

## Purpose

宿主自身的**只读取数端点**：在回环地址上开一个最小 HTTP 服务，按需把内存里的状态投影出来，供排障的人（或 AI）自己去看，而不是靠人坐在游戏里反复重试。它回答"**现在是多少**"与"**最近一次裁决是什么**"；"刚才那几秒发生了什么"仍然只能从日志文件回答。

## Requirements

### Requirement: 端点只在回环上监听，且默认关闭

服务 SHALL 只绑定回环地址，SHALL NOT 绑定任何外部接口。配置里的开关 SHALL 默认为关。

开关翻转 SHALL 当帧生效（起停服务），SHALL NOT 要求重启插件——这个端点最常见的用法是"出问题了才打开"，让它需要重启会把最常见的用法变成最麻烦的那一种。

绑定失败（端口被占、权限不足）SHALL 只降级：如实记下原因、端点不可用、其余功能照常。SHALL NOT 抛出，SHALL NOT 让插件加载失败。

启动 SHALL 每次生成一个新的随机令牌。

#### Scenario: 端口被占

- **WHEN** 配置的端口已被别的进程占用，插件启动时按配置去起这个端点
- **THEN** 插件照常加载并运行；状态里记下"未能监听"与原因；端点不可用；没有任何异常穿出插件引导路径

#### Scenario: 用户在设置里打开开关

- **WHEN** 用户勾上"调试接口"
- **THEN** 端点在当帧开始监听，设置被持久化；用户不需要重启插件

#### Scenario: 默认启动

- **WHEN** 用户从未碰过这个开关
- **THEN** 没有任何端口被打开

### Requirement: 端点契约

端点集合 SHALL 是封闭的四条：

- `GET /where` SHALL 返回当前可用的 section 名单（每项带一句话说明）以及端点自身的状态。它 SHALL NOT 读取任何被投影的状态——它回答的是"你能问什么"。
- `GET /snapshot` SHALL 返回当前全部可用 section。
- `GET /query?path=<点分路径>` SHALL 返回该路径的值。路径未命中时 SHALL 返回 404，**并给出最后成功解析到的那一层可用的键**——调用方因此不必先知道结构就能逐层往下问。
- `POST /loglevel` SHALL 是唯一的写端点：按请求体设置最低日志级别，返回**旧**级别。它 SHALL 与持久化的"详细日志"开关**双向**保持一致。

路径不存在 SHALL 返回 404；路径存在但方法不对 SHALL 返回 405——两者必须分得开。

#### Scenario: 不知道有哪些 section 可问

- **WHEN** 调用方打 `GET /where`
- **THEN** 拿到 section 名单与说明，以及端点自己的绑定状态

#### Scenario: 路径写错

- **WHEN** 调用方打 `GET /query?path=frame.player.nope`
- **THEN** 拿到 404，响应里带着 `frame.player` 这一层实际可用的键

#### Scenario: 打开详细日志

- **WHEN** 调用方 POST 一个级别名到 `/loglevel`
- **THEN** 日志级别当帧改变，响应里给出旧级别；"详细日志"这个持久化开关同步更新，重启之后仍然是新级别

### Requirement: 令牌与请求边界

令牌 SHALL 通过 `Authorization: Bearer` 或查询参数传入，SHALL 用定长时间比较，SHALL NOT 因为长度不同而走一条可区分的提前返回路径。

未带或带错令牌 SHALL 401。`Host` 头不是回环 SHALL 403——这条挡的是 DNS rebinding，浏览器里的恶意页面能把请求发到本机回环，但它的 `Host` 会是攻击者的域名。畸形请求 SHALL 400。并发超过上限 SHALL 429，且**不入队**——"太忙"必须是一个立刻可见的答案，与"框架线程卡住"分得开。框架线程在期限内没有推进 SHALL 503，SHALL NOT 让调用方无限等待。

请求解析 SHALL NOT 抛异常：任何输入都必须落进"还没收完 / 畸形 / 完成"三者之一。

#### Scenario: 浏览器里的恶意页面

- **WHEN** 一个外部网页把请求发到本机回环端口，`Host` 是攻击者的域名
- **THEN** 请求被 403 拒绝

#### Scenario: 帧循环卡住

- **WHEN** 框架线程长时间不推进（游戏卡住），而端点收到一个请求
- **THEN** 调用方在期限内拿到 503 与明确的原因，而不是一直挂着

#### Scenario: 同时来了很多请求

- **WHEN** 并发请求数超过上限
- **THEN** 超出的那些立刻拿到 429

### Requirement: 取数与投影

取值 SHALL 在框架线程上执行——它读的是帧、plan 与调度器状态。回复 SHALL NOT 要求框架线程，也 SHALL NOT 让框架线程等在发送上。

单个取数源的故障 SHALL 只让它自己的 section 降级成"不可用"，SHALL NOT 影响其他 section。投影 SHALL 有界（嵌套深度、单个集合的元素数、单个 section 的字节数、整份的字节数），且这个界 SHALL 与取数源怎么写无关。

一个 section 当前没有内容 SHALL 报"未发布"（不可用），SHALL NOT 报一个空对象——空对象会被读成"什么都没发生"。诊断门控关闭时，裁决寄存器 SHALL 整体报不可用，并且 SHALL 有一个可读的布尔让"空"能自解释成"根本没在记"。

#### Scenario: 一个取数源抛异常

- **WHEN** 某个 section 的取数源在投影时抛异常
- **THEN** 该 section 被标成取数源故障，其余 section 照常出现在同一份投影里

#### Scenario: 诊断门控关着

- **WHEN** 诊断门控关闭，调用方问裁决寄存器
- **THEN** 拿到"未发布"，而不是一个空对象；同时能在身份 section 里读到门控是关着的

#### Scenario: 取数源返回了超大的集合

- **WHEN** 某个 section 的内容超过单个集合或单个 section 的上限
- **THEN** 内容被截断并在**父对象**上留下标记；超过单 section 字节上限时整段替换成不可用占位，不截半个结构出去

### Requirement: 断条归因与停手抑制原因可观测
Debug RPC 状态投影与裁决寄存器（`verdicts`）SHALL 暴露最近一次读条被打断或取消的明确归因（区分因玩家移动打断、因目标死亡打断、因重复复活/主动取消打断以及因外部机制强断），并在调度状态日志与状态投影中明确输出当前帧的动作抑制标志（`ActionsSuppressed`），使排查者能够区分“外部机制或状态主动停手”与“窗口卡死”。

#### Scenario: 查询最近一次断条归因
- **WHEN** 玩家在战斗中因移动或目标死亡触发读条打断且诊断门控处于开启状态，调用方查询 Debug RPC 的 `verdicts` 投影
- **THEN** 响应中包含最近一次断条事件及其明确归因类别与发生时刻

#### Scenario: 外部机制触发停手时查询状态与日志
- **WHEN** 宿主因热病/特殊机制或禁咏唱状态激活了 `ActionsSuppressed`
- **THEN** 调度状态变更日志（`ACR state:`）与 Debug RPC 状态投影均如实反映 `suppressed=true`（`actionsSuppressed: true`），不会误判为未知卡死
