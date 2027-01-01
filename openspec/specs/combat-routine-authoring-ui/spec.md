# combat-routine-authoring-ui Specification

## Purpose

规定宿主提供给 ACR 作者的那一整套界面能力。分三块：作者怎么**声明**（共享的封闭组件 schema、强类型控件定义、设置快照），宿主怎么**校验与发布**（事务性、快照按帧绑定、按稳定身份对齐、随会话存活），以及作者自己的**自由 tab**（接口、渲染位置、生命周期）。三块合在一份规格里，是因为它们描述的是同一个界面的三个面——作者面、宿主校验面、自由面——拆成三份会让"一次声明的完整校验边界"被切成三段，读者要跨三份文件才能拼回那条边界。

## Requirements

### Requirement: 自绘机制控制复用宿主配置应用路径
宿主 SHALL 为自定义页签与内嵌或弹出的独立面板提供当前 Draw 与会话限定的机制配置读取、运行状态读取及 JSON 补丁入口。面板与官方机制 IPC SHALL 共用配置校验、归一化、冲突保护和保存逻辑，SHALL NOT 向 ACR 开放任意宿主服务或保留通道访问。

#### Scenario: 补丁包含不支持的配置
- **WHEN** 面板提交包含未知键或非法值的机制补丁
- **THEN** 整个补丁被拒绝，不部分保存其中的合法字段

#### Scenario: 修改视觉细项
- **WHEN** 面板修改后续路线、击退箭头、穿越引导或首领判定圈
- **THEN** 相应显示配置经共用路径生效，不隐式开启控制移动

#### Scenario: 冲突插件阻止机制开启
- **WHEN** 冲突保护生效且面板请求开启受保护的机制能力
- **THEN** 请求被拒绝，运行状态查询反映冲突，面板无法绕过保护

### Requirement: 作者面复用共享的封闭宿主组件 schema

Standard 作者面 SHALL 使用与宿主其他作者面共用的那一套封闭 UI 组件 schema。宿主 SHALL 先渲染通用页面，再渲染作者声明的组件；定义与已发布的值都 SHALL 是宿主深拷贝出来的纯值，SHALL NOT 保存 renderer、predicate 或 package 的委托。

#### Scenario: 事务里含无效组件
- **WHEN** 任一组件键、值、绑定或权限无效
- **THEN** 整个事务被拒绝

### Requirement: 元数据与资源都是宿主发的值

action、本地化、输入与图标 SHALL 使用封闭的 DTO 与宿主签发的句柄。图标 MAY 额外用一个 `Resources/` 目录下的**相对路径**（`RotationHotkey.IconFile`）声明，宿主负责校验与拼接；除此之外，公开契约 SHALL NOT 接受路径、URI、字节数组、流、原生或 GPU 句柄、窗口过程、剪贴板、服务提供者，也 SHALL NOT 接受通用的"提交能力"。

#### Scenario: 包提交外部图标
- **WHEN** 组件里带了绝对路径、`..` 越界路径、URI 或字节内容
- **THEN** 事务被拒绝

#### Scenario: 包提交 Resources 相对路径
- **WHEN** 一个热键的 `IconFile` 是 `Resources/` 下的相对路径（如 `Spells/Potion.png`）
- **THEN** 声明被接受；`Spells/Potion.png`、`Spells/LB.png`、`Spells/Sprint.png` 映射为游戏图标，其他路径只在宿主的可选资源目录里解析

### Requirement: Standard 面渲染 rotation 的控制项、设置与热键

Standard 面 SHALL 渲染由 `UiControl`、设置与热键组成的封闭 `RotationUi` schema。宿主 SHALL 深拷贝值，SHALL NOT 在界面声明里保留 package 的 predicate、renderer 或委托。

#### Scenario: 流式声明发布
- **WHEN** 候选包链上一个合法的 `RotationUi`
- **THEN** 宿主用共享的 Standard 组件渲染出它的控制项与设置

### Requirement: 说明性文字走悬停提示，键位走角标

Standard 面上由 `UiControl.DescriptionKey`、热键与窗格产生的**说明性文字** SHALL 以悬停提示呈现，SHALL NOT 常驻占据版面。键位 SHALL 以**角标**呈现，角标内 SHALL 用缩写形态（`Ctrl+B` 显示为 `C+B`）；全称与操作提示 SHALL 出现在悬停提示里。

角标与 `hotkey gate:` 诊断日志 SHALL 用同一个缩写规则，使界面上读到的键位字符串与日志里的完全一致。

控制项所在行 MAY 在该行末尾贴出它的键位角标；热键页 MAY 以图标格子为主、以角标标出键位，使同一页上的多条热键能靠图标而不是靠文字标签区分。

#### Scenario: 控件声明了说明文字
- **WHEN** 一个 `UiControl` 带 `DescriptionKey`
- **THEN** 那段文字只在鼠标悬停该控件时出现，版面高度不因它增加

#### Scenario: 热键页显示键位
- **WHEN** 用户打开热键页，一条热键的当前键位是 `Ctrl+Shift+B`
- **THEN** 界面上该格子底部显示角标 `C+S+B`，悬停提示里写全称 `Ctrl+Shift+B`

### Requirement: 控件定义是强类型的封闭定义

每个控件定义 SHALL 以 `(PackageId, RotationId)` 与它自己声明的控件键标识，并使用与设置、作者页共用的一整套封闭宿主 UI 组件 schema。Toggle、Select、Slider、有序唯列表、有界结构化列表 SHALL 使用强类型不可变值；Button SHALL 没有值，并 SHALL 绑定当前发布版本里的一个 `Binding`（`BindingKind.Command` 或 `BindingKind.Mutation`）。定义 MAY 对其他强类型设置键声明稳定的可见性与可用性依赖，也 MAY 声明具名的流程变更（用于整表或整体顺序替换）。定义 SHALL NOT 携带任意 ImGui 调用、predicate、renderer 或变更回调，SHALL NOT 存在第三条派发路径。

#### Scenario: Button 被持续按住
- **WHEN** 用户跨帧一直按住 Button
- **THEN** 宿主只为按下那一次边沿准备一次 Command 或 Mutation 调用，且不保存 button 的值

#### Scenario: 诗人歌序变化
- **WHEN** 一次具名流程提交了一份合法且不重复的有序歌曲列表
- **THEN** 下一份设置快照给出完整不可变的替换顺序，界面上不会出现改了一半的列表

#### Scenario: 被依赖的 QT 被关掉
- **WHEN** 某个父 QT 的取值让子项阈值不适用
- **THEN** 宿主按声明的依赖确定性地求值，同时保留子项已持久化的强类型值

### Requirement: 控件改动在框架主线程上事务性发布

活跃的 rotation 会话 SHALL 只在框架主线程接受完整候选事务。重复键、非法的默认值/排版/依赖、依赖成环、非法的 Select 选项、非有限或倒置的 Slider 上下界、默认值超界、有序列表项重复或指向未声明项、结构化列表的 schema 或容量错误、组件身份重复、无法解析的 NamedCommand/Mutation、以及值种类不兼容，SHALL 拒绝整个事务。界面改动与具名流程变更 SHALL 只写出一份待定的不可变候选，SHALL NOT 修改当前帧的设置快照。

#### Scenario: Slider 默认值超出范围
- **WHEN** schema 里 Slider 的默认值小于下界或大于上界
- **THEN** 整套 schema 事务被拒绝，最后一份有效发布保持不变

#### Scenario: 自定义起手超出容量
- **WHEN** 诗人的自定义起手变更里步骤数超过宿主声明的上界
- **THEN** 整个变更被拒绝，之前那份起手仍处于已发布状态

#### Scenario: QT 依赖成环
- **WHEN** 两条控件定义互相依赖
- **THEN** 候选准备阶段拒绝整个控件发布

#### Scenario: Button 引用了未知的命名命令
- **WHEN** schema 提交时无法在同一次 rotation 发布里解析 Button 绑定的 Command 或 Mutation
- **THEN** 事务被拒绝，不创建任何不可执行的控件

### Requirement: 控件值快照是按帧绑定的不可变强类型值

宿主 SHALL 在每个 Update 边界自动发布一份不可变的作者界面快照（`RotationUiSnapshot`，由控件与设定两部分 `SettingSnapshot` 组成），其中只含 `(PackageId, RotationId)`、发布版本号与完整的封闭强类型值，并 SHALL 把它作为当前作者发布的一部分提供给 resolver、Plan、NamedCommand、生命周期回调与执行事件回调。读取结果 SHALL 只有 `Found`、`UnknownKey`、`WrongKind(expected, actual)` 三种，SHALL NOT 做类型强转、SHALL NOT 回退、SHALL NOT 去读可变的注册表。

#### Scenario: resolver 读到刚发布的作者值
- **WHEN** 第 N+1 帧开始，且第 N 帧的变更已提交
- **THEN** 第 N+1 帧的 resolver 从回调那份发布里读到新的强类型值

#### Scenario: resolver 用错值种类
- **WHEN** resolver 把一个 Select 键当 Bool 读
- **THEN** 返回 `WrongKind`，快照与已持久化的值都不变

### Requirement: 控件值与排版按稳定身份对齐

宿主 SHALL 通过共享的原子 JSON 存储保存 Toggle、Select、Slider 的值与排版。可兼容的值 SHALL 保留，新增或非法的键 SHALL 取默认值，schema 不兼容 SHALL 经纯函数迁移或复位。ImGui 的 ID SHALL 由稳定的归属键与控件键派生。

#### Scenario: 同名 RotationId 出现在不同包里
- **WHEN** 两个包声明了相同的 RotationId 与控件键
- **THEN** 两者的值、排版与界面 ID 完全隔离

### Requirement: 设置快照用明确的运行时术语

控制面板 SHALL 按发布版本发布一份不可变的强类型设置视图（每次发布一份 `IReadOnlyDictionary<string, SettingValue>`），并在读取时区分"找到了"、"未知键"与"值种类不对"三种结果，SHALL NOT 做类型强转。界面改动 SHALL NOT 早于下一个 Update 边界可见。

#### Scenario: 设置被改动
- **WHEN** 用户在某个回调帧内改动了一个已声明的界面控件
- **THEN** 当前设置快照保持不变，被接受的值出现在之后某一份快照里

### Requirement: 控件注册表随 rotation 会话的生命周期

宿主 SHALL 让控件值、界面与在途请求只随当前活跃会话存活：会话关闭后 SHALL 拒绝新的变更与调用，撤销并排空在途工作，清空注册表与运行期定义，并按替换后的发布版本判定请求（拿旧快照发起的调用一律被拒绝）。宿主 SHALL NOT 保留 package 的委托、外部对象或对 package 程序集的引用，以便旧 ALC 可回收。

#### Scenario: 重载后拿旧快照调命令或读值
- **WHEN** 调用方拿着旧加载的快照调 Command 或 Mutation，或者读控件值
- **THEN** 请求被拒绝，不调用旧 package，且旧 ALC 可回收

### Requirement: 自由 tab 的 context 只提供取文案

契约 SHALL 定义 `ICustomUiTab` 接口，含 `string TabNameKey { get; }`（词条键，由宿主本地化成显示名）与 `void Draw(ICustomUiTabContext context)`（ACR 在这里直接调 ImGui 绘制）。接口 SHALL NOT 引用 ImGui 类型。`ICustomUiTabContext` SHALL 只提供文本解析：按文本 id 取当前语言的显示字符串，含带参数的形式（占位符写在词条值里，如 `"歌曲：{0}"`），词条不存在时原样返回 id、不抛异常。它 SHALL NOT 暴露 renderer、宿主服务、`CombatFrame`、动作提交面，也 SHALL NOT 携带任何会话标识。**这是作者能拿到的唯一宿主能力**：形参之所以放开，是因为作者引用不到宿主承载翻译的门面，界面文案否则只能硬编码英文；「接口 SHALL NOT 接收宿主 context 参数」与这条冲突，以这条为准。`Draw()` 的有效期是单次渲染帧，ACR SHALL NOT 在 `Draw()` 返回后保留任何界面资源引用（popup ID、clipper 等），也 SHALL NOT 跨帧保留传进来的 context。

#### Scenario: ACR 声明一个调试 tab
- **WHEN** ACR 提供一个实现 `ICustomUiTab` 的类，在 `Draw(context)` 里调用 `ImGui.Text(context.Resolve("acr.bardai.debug.song", BardMechanics.SongOf(in state)))`
- **THEN** 宿主在 rotation 界面窗口里渲染该 tab，按当前语言显示该词条与数值，界面上不出现英文标识符

#### Scenario: context 不提供文案以外的能力
- **WHEN** 复核者用反射检查 `ICustomUiTabContext` 的公开成员
- **THEN** 只有按文本 id 取字符串的两条 `Resolve` 重载，没有 renderer、宿主服务、帧或动作提交入口（`ContractsAbiPhaseOneTests.CustomUiTabContextExposesTextResolutionOnly`）

#### Scenario: TabNameKey 被本地化
- **WHEN** ACR 声明 `TabNameKey = "acr.bardai.tab.debug"`
- **THEN** 宿主经 `App.Loc("acr.bardai.tab.debug")` 取本地化显示名，作为 tab 标签

### Requirement: 宿主在 Standard 页签之后渲染每个自由 tab

宿主 SHALL 在 rotation 界面窗口里、Standard 的控制面板/设置/热键页签之后，为每个已声明的 `ICustomUiTab` 渲染一个独立页签。页签标题 SHALL 经 `App.Loc(tab.TabNameKey)` 本地化。界面窗口不可见或会话已关闭时，宿主 SHALL 跳过全部自由 tab 的渲染。宿主 SHALL 只用当前发布快照里的 rotation 与界面声明绘制；重载或关闭之后 SHALL NOT 再用旧快照里的 package 对象（含自由 tab）绘制，作废 SHALL 在触发它的那一帧立即生效。

#### Scenario: 自由 tab 与 Standard 页面并存
- **WHEN** rotation 同时声明了 Standard 界面与一个自定义调试 tab
- **THEN** 宿主先渲染 Standard 的控制面板页签，再渲染那个自定义 tab，用户可以自由切换

#### Scenario: 没有声明任何自由 tab
- **WHEN** rotation 没有声明任何 `ICustomUiTab`
- **THEN** 宿主只渲染 Standard 页面，行为与不声明自由 tab 的既有 rotation 完全一致

#### Scenario: 点完重载按钮后本帧不再绘制作者面
- **WHEN** 用户在当前帧点了「重载全部 ACR」或「重载指定 ACR」按钮（内部会同步关闭会话并卸载）
- **THEN** 方法立刻返回、本帧不再绘制作者面，`ICustomUiTab.Draw` SHALL NOT 在已卸载的 ALC 上执行；选择器之后重新取一份快照

### Requirement: 自由 tab 的生命周期受宿主管控

宿主 SHALL 只在 rotation 会话活跃且界面窗口可见时调用 `Draw(context)`。会话关闭、重载或窗口隐藏时 SHALL NOT 调用。宿主 SHALL 用 try-catch 包住 `Draw(context)`，异常 SHALL 记日志但 SHALL NOT 传播到渲染循环之外。连续异常时宿主 MAY 禁用该 tab 并在界面上给出错误提示。

#### Scenario: Draw 抛异常
- **WHEN** ACR 的 `Draw(context)` 抛出 `InvalidOperationException`
- **THEN** 宿主接住异常、记日志、继续渲染其余 tab，当前帧的界面状态不被破坏

#### Scenario: 会话关闭后不再调用 Draw
- **WHEN** rotation 会话因重载或卸载而关闭
- **THEN** 宿主不再对已关闭会话调用任何 `ICustomUiTab.Draw(context)`

### Requirement: 生产验收是跨层端到端

验收 SHALL 覆盖无时间轴基线、时间轴叠加、Standard 交互、schema 故障、重载、以及 rotation 与时间轴的独立卸载；发布门禁 SHALL 跑严格校验、Release 构建与仓库测试，任一失败即停止。

#### Scenario: 最终验收
- **WHEN** 跑发布门禁
- **THEN** 只有当前构建与全部已配置的端到端测试都成功才通过

### Requirement: ALC 循环次数由 profile 配置

rotation、Standard 与时间轴各自的重载与回收端到端测试 SHALL 从 profile 读循环次数，并 SHALL 验证旧 ALC 的弱引用可回收、宿主计数回到基线。

#### Scenario: profile 提供循环次数
- **WHEN** profile 里的循环次数合法
- **THEN** 运行器使用并报告该次数
