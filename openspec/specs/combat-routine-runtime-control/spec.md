# combat-routine-runtime-control Specification

## Purpose

规定 CombatRoutine 的运行期控制、可观测状态，以及通过 UI 与服务状态暴露出来的 rotation 选择行为。

## Requirements

### Requirement: 自绘面板使用受控宿主运行入口
自定义页签与内嵌或弹出的独立面板 SHALL 能在当前 Draw 作用域中读取并分别设置总启用、暂停和停止状态。写入 SHALL 复用原生状态转换，检查当前会话，返回明确结果，并对同次绘制的同项反向写入限流。默认未接入实现 SHALL 返回不可用。

#### Scenario: 自绘面板恢复暂停
- **WHEN** 当前会话的面板请求恢复暂停，且宿主仍受外部禁施法约束
- **THEN** 暂停偏好被更新，但该操作不额外移除外部约束，也不隐式解除停止或启用禁用中的宿主

#### Scenario: 停用或停止期间操作面板
- **WHEN** 当前会话仍存在且处于有效 Draw 作用域，循环已停用或停止
- **THEN** 面板仍可读取运行状态并使用与原生入口一致的状态转换

#### Scenario: 面板保留了失效的能力
- **WHEN** 绘制已结束或当前 ACR 会话已被替换，旧调用方请求修改运行状态
- **THEN** 写入被拒绝，当前会话的状态不变

### Requirement: CombatRoutine UI 暴露运行期控制
系统 SHALL 暴露以下运行期控制：启用、暂停、停止、清除、重载 ACR、选择当前 rotation，以及编辑已持久化的轻量 CombatRoutine 设置。UI、配置和公共 DTO SHALL NOT 暴露或保存 auto-target。

#### Scenario: 用户选择一个已加载的 rotation
- **WHEN** 多个 rotation 已加载，用户在 CombatRoutine UI 里选中其中一个
- **THEN** 选中的那个成为当前 rotation，旧的先退出、新的再进入，且选中的 rotation key 被保存

#### Scenario: 检查运行期控制
- **WHEN** 检查 UI、配置和公共 DTO
- **THEN** 不存在 auto-target 或隐式替换目标的控制

#### Scenario: 用户重载全部 ACR
- **WHEN** 用户在 CombatRoutine UI 里点重载全部 ACR
- **THEN** UI 展示已加载、已跳过或失败的记录，并在包可用时展示对应轮转（如 `ai.bard`）

#### Scenario: 用户改变启用状态
- **WHEN** 用户在 CombatRoutine UI 里改变启用状态
- **THEN** 该值被保存，并在下次启动时恢复

### Requirement: 运行期控制恢复已持久化的状态
CombatRoutine 运行期 SHALL 在用户交互之前的初始化阶段应用已持久化的宿主级设置。

#### Scenario: 保存的当前 rotation 存在
- **WHEN** ACR 重载完成，且保存的 rotation key 出现在已加载的 rotation 里
- **THEN** 运行期自动选中该 rotation

#### Scenario: 保存的当前 rotation 缺失
- **WHEN** ACR 重载完成，而保存的 rotation key 不在其中
- **THEN** 运行期保持稳定，记录一条诊断，且不会随便挑一个缺失的 rotation

### Requirement: 运行期停止与暂停是显式的
回调与运行期的投递矩阵 SHALL 为：`Running` 允许 `Enter`（仅选择时）、`Update`、`NamedCommand`、`PlanStep`、resolver 与执行事件；`Paused` 只继续宿主的帧/时间轴观测与 attempt 关联，不调用任何包回调，期间产生的执行事件永久丢弃；`Disabled` 不保持激活中的 rotation，也不调用回调，禁用时先撤销、取消它拥有的工作、`Exit`，启用后重新选择并 `Enter`；`Stopped` 保持已发布的版本但无激活中的执行回调，停止时先撤销、取消它拥有的工作，并投递撤销之前已取得租约、可安全接收的 `Cancelled`，然后 `Exit`，重启时创建新 epoch 并 `Enter`。关闭/替换使用撤销、排空、取消/清理、`Exit`、释放、卸载的顺序；每个生命周期回调在每个 transition 至多一次。

**生命周期只有 `Enter` / `Exit` / `Update` 三个时机**：`Reset` SHALL NOT 作为独立时机投递（它在收掉之前也永远紧跟 `Exit` 出现在同一个调用点上，作者无法区分两者）。生命周期回调按时机各自独立注册，所以"某个时机的回调没被声明"与"该时机被投递但无人接收"是同一件事，宿主 SHALL NOT 为此报错或补位。

#### Scenario: 暂停时收到确认
- **WHEN** 暂停状态下 `Submitted` attempt 收到兼容确认
- **THEN** attempt 进入 `Confirmed`，但暂停期间不调用包的执行事件回调，且恢复后不补发

#### Scenario: 禁用后重新启用
- **WHEN** 运行期从禁用变为启用，且当前已发布的版本仍存在
- **THEN** 宿主按正常选择语义调用新的 `Enter`，不复用禁用前的回调状态

#### Scenario: 停止后重启
- **WHEN** 已停止的运行期重新启动
- **THEN** 创建新 epoch 并重新 `Enter`，旧租约、attempt、plan、activation 与事件均不可见

#### Scenario: 停止只投一次退出通知
- **WHEN** 宿主对激活中的 rotation 执行停止（或禁用、关闭）
- **THEN** 该 rotation 收到恰好一次 `Exit`，SHALL NOT 先收到一次 `Reset`

### Requirement: Combat、Encounter、Phase 三种标识彼此独立
Combat 标识 SHALL 表示连续的战斗周期。Encounter 标识仅由当前时间轴里显式的 AST 定义转换而来，并 MAY 跨 Combat；Phase 标识 SHALL 含父 Encounter 标识，且只能在其内单调推进。转换 SHALL 在新标识的触发求值之前完成旧子作用域的清理；目标丢失、不可选中、普通离战都不得隐式推进 Encounter/Phase。

#### Scenario: 同 encounter 二次进入战斗
- **WHEN** Combat 标识更新，而显式的 encounter 条件未转换
- **THEN** Encounter/Phase 标识保持，Combat 作用域的工作关闭

### Requirement: CombatRoutine UI 暴露作者面
除运行期控制之外，CombatRoutine UI SHALL 还暴露选中 rotation 的作者面控制与诊断。

#### Scenario: 选中的 rotation 声明了 QT 开关
- **WHEN** 选中的 rotation 注册了 QT 开关
- **THEN** CombatRoutine UI 在选中 rotation 的区块里画出可编辑的开关控件

#### Scenario: 选中的 rotation 声明了热键槽位
- **WHEN** 选中的 rotation 注册了热键槽位
- **THEN** CombatRoutine UI 画出它们的启用状态、绑定、来源名与最近一次激活状态

#### Scenario: 选中的 rotation 有诊断
- **WHEN** 选中的 rotation 有可用的诊断
- **THEN** CombatRoutine UI 画出开发者诊断区块，不依赖外部浮层

### Requirement: 运行期快照暴露宿主状态
宿主 SHALL 暴露一份不可变的运行期快照（`CombatRoutineSnapshot`），只含宿主状态：`Version`、`IsEnabled`/`IsPaused`/`IsStopped`、`Epoch`、`CurrentRotationKey`、`Window`、`Attempts`、`PlanState`、`LastResult` 与 `Diagnostics`。快照 SHALL 只含纯值：SHALL NOT 携带回调、租约、帧/批次、会话或包对象，也 SHALL NOT 因此新增 UI。

#### Scenario: 已提交的 attempt 等待确认
- **WHEN** 请求已被接受但还没收到终态事件
- **THEN** 快照里对应 `ActionAttempt` 的 `State` 是 `Submitted`，并带 `Id`、`ActualId`、`TargetObjectId` 与 `DeadlineMs`

#### Scenario: 快照不携带宿主内部对象
- **WHEN** 调用方读取快照
- **THEN** 每个字段都是纯值或 Contracts 类型，取不到回调、租约或包对象
