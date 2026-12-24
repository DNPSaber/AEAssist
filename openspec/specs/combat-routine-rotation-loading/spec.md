# combat-routine-rotation-loading Specification

## Purpose


规定 CombatRoutine 如何发现、加载、卸载、诊断与选择外部 ACR rotation。它要回答的是"一次加载在什么条件下整目录回滚、重载为什么必须先把旧会话关完、以及没加载起来这件事怎么留下痕迹"。
## Requirements

### Requirement: 本地 ACR 使用固定 DLL 约定加载
宿主 SHALL 只将 ACR 根目录下名称有效的一级子目录作为候选，并只加载其 `{folderName}.dll`；目录名 SHALL 是单一文件名，不得为空、含路径分隔符、导航段或指向根目录外。宿主 SHALL 不要求 manifest、hash、依赖声明、签名或安全授权。候选程序集中 SHALL 恰好有一个可实例化的 `IRoutinePackage`；候选任一环节失败时，宿主 SHALL 撤掉该候选产生的全部东西（ALC、翻译表、命令/IPC handler、注册表单元、UI 会话），SHALL NOT 留下任何半成品；该目录在该帧快照中不存在。宿主 SHALL NOT 保留该目录的旧加载。

#### Scenario: 候选目录试图越界
- **WHEN** 候选名称包含导航段或其入口 DLL 解析到 ACR 根目录外
- **THEN** 宿主拒绝该候选且不加载任何程序集

#### Scenario: 合法本地 DLL 没有 manifest
- **WHEN** 目录和 DLL 命名符合固定约定且 DLL 不包含 manifest
- **THEN** 宿主仍按入口与定义校验准备候选

### Requirement: ACR 加载按目录隔离
每个被接受的包 SHALL 恰好有一个包入口、一个从不向作者暴露的宿主内部加载序号（目录名 + 单调递增序号）以及一个可回收 ALC。entry MAY 在一次事务里声明多个 rotation 定义；稳定身份 SHALL 是 `PackageId + RotationId`。任一定义失败 SHALL 回滚整个候选，不留下部分发布。宿主 SHALL 用内部加载序号区分同一目录的重复加载；Contracts SHALL NOT 暴露任何会话标识。

#### Scenario: 一个 DLL 发布多个 rotation
- **WHEN** entry 声明了多个 ID 唯一的合法定义
- **THEN** 宿主经同一个会话、同一次不可分割的发布把它们发布出去

### Requirement: rotation 元数据可读取
每个已发布的定义 SHALL 以与稳定 `(PackageId, RotationId)` 关联的不可变宿主值形式提供元数据。元数据 SHALL NOT 暴露实现类型、入口、委托或 ALC。

#### Scenario: 展示多个定义
- **WHEN** 一个包发布多个 rotation
- **THEN** 宿主可以按稳定身份分别显示各自的元数据

### Requirement: 按职业恢复手动选择的 ACR
宿主 SHALL 为每个职业分别记住最后一次成功手选的循环，切换职业或重新加载配置后按稳定身份恢复。职业未知、选择被拒绝、进入失败和自动回退均 SHALL NOT 改写偏好。未手选过的职业沿用默认选择规则，旧配置中的全局选择仅在兼容当前职业时作为恢复候选。

#### Scenario: 两个职业使用不同循环
- **WHEN** 机工士手选支持机工士与钐镰客的自定义循环，钐镰客手选官方循环，随后在两个职业之间切换或重启
- **THEN** 机工士使用自定义循环，钐镰客使用官方循环，即使切职前的循环也支持新职业

#### Scenario: 偏好包缺失后恢复
- **WHEN** 全量加载时偏好包缺失，宿主临时启用同职业的其他循环，随后偏好包成功重载
- **THEN** 宿主优先恢复该职业的偏好循环，重载无关包不打断当前循环

#### Scenario: 确认当前备用循环
- **WHEN** 用户手动选择已经自动启用的备用循环
- **THEN** 宿主只更新当前职业的偏好，无需重新进入循环；旧包恢复后继续使用用户确认的循环

### Requirement: 重载清理当前 rotation 状态
包目录 SHALL 是唯一事务边界；目录内全部 rotation 定义、回调与发布 SHALL 原子 commit，任一失败 SHALL 整目录回滚。`ReloadAll` SHALL 先把被扫描目录的旧加载整体关掉（一次性把会话字典摘空，再逐个关闭），再从磁盘逐个目录读新候选，最后一次性写入新快照；准备失败的目录在这一轮快照里就是缺席，SHALL NOT 保留该目录的旧加载。宿主 SHALL 只执行一次原子快照换入，读者不得观察逐目录中间状态。快照语义 SHALL 是三分：读者可能看到完整旧快照、空、或完整新快照；中间的空窗口是严格 break-before-make 的必然代价（这段时间没有当前 ACR），SHALL 视为预期行为而不是缺陷。`Reload(folderName)` SHALL 只认被点的那个目录：那个目录重载失败就是「没有当前 ACR」，SHALL NOT 跨目录兜底到别的 rotation。

#### Scenario: 全量重载包含失败候选
- **WHEN** 一个包准备失败而另一个包准备成功
- **THEN** 成功的包出现在新快照里，失败的包这轮缺席（不保留旧发布），二者互不污染

#### Scenario: ReloadAll 提交期间读取
- **WHEN** 多个目录先后准备完成且读者与 commit 并发
- **THEN** 读者只观察完整旧快照、空快照或完整新快照，不会看到逐目录拼出来的中间状态

#### Scenario: 包目录不存在
- **WHEN** 全量扫描不再发现当前已发布包的目录
- **THEN** 新快照不含该包，且其会话按统一关闭顺序释放

### Requirement: 严格先关后建的重载
`ReloadFolder`/`ReloadAll` SHALL 先把被替换目录的旧加载彻底关闭（拒新回调 → drain → 投递 Exit → 移出注册表 → 注销翻译表与聊天指令 → 释放 package root → `ALC.Unload`），再从磁盘读新 DLL；这两条边界的顺序 SHALL NOT 交换。重载过程中「该目录暂无可用 ACR」的窗口 SHALL 视为预期。理由：旧版先建后关下，新候选会在旧会话还活着时就 `RegisterTranslations(folderName, ...)` 和装聊天指令，而旧会话关闭时是按**名字**反注册的——`UnregisterTranslations(folderName)` 会把新包刚注册的翻译整片删掉，`RemoveHandler` 会把新会话刚装上的同名聊天指令一起摘掉。先关后建让这个冲突从根上不存在。

#### Scenario: 重载期间该目录没有当前 rotation
- **WHEN** 用户重载某个目录而新候选准备失败
- **THEN** 新快照里该目录不存在、没有当前 rotation，宿主不会悄悄跳到别的目录选一个 rotation 顶上

#### Scenario: 旧会话关闭不误删新会话按名字注册的翻译和命令
- **WHEN** 一个目录被重载，新候选注册了与旧包同名的翻译与聊天指令
- **THEN** 新会话启动时旧会话已经关闭并反注册完毕，新注册的翻译和同名聊天指令仍然有效

#### Scenario: 准备阶段中途抛异常的候选
- **WHEN** 候选在 `Start()` 之后、注册完成之前抛异常
- **THEN** 清理走完整 Close 协议（`Stop`/`Dispose`/反注册翻译/已建 uiSession/已 Freeze 的委托全部释放），SHALL NOT 只做 `ALC.Unload`

### Requirement: 加载诊断会被保留
宿主 SHALL 保留有界的纯值记录，覆盖候选、发布、调用、关闭与卸载的结果。记录 SHALL 使用稳定身份、阶段、原因和计数，且 SHALL NOT 保留异常、委托、反射对象、程序集或 ALC。

#### Scenario: 重载失败
- **WHEN** 一个候选在重载期间失败
- **THEN** 诊断记下该候选的原因，以及失败目录在新快照里没有发布

### Requirement: rotation 加载会绑定作者服务
全部包回调 SHALL 注册在宿主独有的那一份注册表里。调用前，宿主 SHALL 按回调 ID、种类、宿主内部的包会话 key（`PackageSessionKey`）、阶段、capability 与撤销状态获取一份 `InvocationLease`，并 SHALL 在 `finally` 里归还。租约 SHALL NOT 租借、校验或管控 `CombatFrame`；回调 SHALL 直接收到当前帧，并在返回前读完。scheduler drain、FIFO 顺序与队列归属不在本能力范围内。

#### Scenario: 获取回调租约
- **WHEN** 宿主调用一个包回调
- **THEN** 注册表校验会话归属与撤销状态，并在调用结束后归还租约

#### Scenario: 回调抛出异常
- **WHEN** 一个回调抛出包自己定义的异常
- **THEN** 边界返回一份纯宿主值的失败，既不留住该异常，也不留包的值

### Requirement: ALC 解析私有依赖并只共享稳定边界
每个候选 SHALL 使用独立 collectible ALC。`Load` 对 `AEAssist4.CombatRoutine.Contracts` 与 `AEAssist4.Jobs` 的精确简单名称 SHALL 复用宿主程序集；对 `System.*`、`Microsoft.*`、`netstandard` 和 `mscorlib` SHALL 返回 `null`；不得从包目录加载这些 BCL/runtime 名称。包内程序集若声明 `AEAssist4`、`AEAssist4.*`、`Dalamud`、`Dalamud.*` 或伪装成 Contracts SHALL 被显式拒绝且不得 resolver fallback。其余 managed/native 私有依赖才 SHALL 由 `AssemblyDependencyResolver` 从该目录解析。

#### Scenario: ACR 使用私有依赖
- **WHEN** 本地 ACR DLL 引用了包目录中的私有 dependency
- **THEN** collectible ALC 能解析该 dependency，且包重载关闭后旧 ALC 仍可回收

#### Scenario: ACR 引用 Core
- **WHEN** 候选依赖 `AEAssist4` Core 程序集
- **THEN** 依赖解析失败且候选不影响其它包的发布

#### Scenario: 两个包使用不同私有依赖版本
- **WHEN** 两个候选目录各自包含同名依赖的不同版本
- **THEN** 每个 ALC 从自身目录解析版本且不会共享具体实现类型身份

#### Scenario: 请求 BCL 程序集
- **WHEN** ALC 收到 `System.Collections` 加载请求
- **THEN** `Load` 返回 null，由运行时解析 Default BCL 类型身份

#### Scenario: 包内 DLL 使用宿主名称
- **WHEN** 包目录包含并引用简单名称 `Dalamud` 或 `AEAssist4.Helper`
- **THEN** 候选以 ForbiddenAssemblyName 失败且不影响其它包的发布

### Requirement: 包发布是事务性且原子的
一个候选事务 SHALL 私下持有全部定义、元数据、回调注册、冻结的 action catalog、采样配置、作者声明、Plan、热键与 timeline 绑定。它 SHALL 校验必需的类型身份、必需声明与重复声明、catalog 有效性与配置的容量。任何类型、catalog、容量、回调形状或声明的校验失败 SHALL 回滚整个包目录候选；提交成功 SHALL 原子发布一份完整不可变快照与 sampler generation，同时保持其他包不变。ACR SHALL 被视为受信任的内部 DLL；它单独的程序集与 Contracts 依赖 SHALL 是可维护性与可测试性的边界，而不是沙箱或对抗性的包安全边界。

#### Scenario: 一个定义准备失败
- **WHEN** 多定义的包里有一个定义不合法
- **THEN** 候选的全部条目被回滚，其它包的发布不受影响

#### Scenario: 必需的声明重复
- **WHEN** 一个候选对同一个必需 capability 发布了不止一份声明
- **THEN** 整个目录候选被拒绝，回调与 sampler 配置都还没有变得可见

### Requirement: 稳定身份不依赖会话
`PackageId` 与 `RotationId` SHALL 构成稳定身份；一个宿主内部、不对外暴露的加载序号（目录名 + 自增序号）SHALL 标识一次加载。目录、程序集名称、类型名、显示名、版本、排序与加载序号 SHALL NOT 构成稳定身份的一部分。

#### Scenario: 重载同一个包
- **WHEN** 一个新会话发布了同一个稳定身份
- **THEN** rotation 身份保持不变，旧会话的租约被撤销

### Requirement: 全部包回调共用一份宿主调用注册表
唯一的那份注册表 SHALL 拥有每一个包回调单元与租约状态。Close SHALL 立即拒绝新租约；在回调内部请求的关闭 SHALL 把清理推迟到该会话最外层的租约返回之后。任何旁路回调注册表 SHALL 不存在。

#### Scenario: 回调关闭自己的会话
- **WHEN** 一个回调重入宿主并请求关闭
- **THEN** 新租约被拒绝，清理在最外层调用返回之后只跑一次

### Requirement: Close 在卸载之前释放 package root
Close SHALL 幂等地撤销新的调用、等待已有租约返回、释放回调单元、entry 引用与发布引用，然后请求可回收 ALC 卸载。同步回调 SHALL NOT 被强制抢占。从 `Unload` 返回 SHALL NOT 意味着回收已经同步完成。

#### Scenario: 回调尚未返回
- **WHEN** 关闭发生在还有租约活跃的时候
- **THEN** 该会话保持在 closing 状态，资源在调用返回之前一直有效

### Requirement: 可回收卸载的验证不依赖固定的产品计数
自动化测试 SHALL 用弱引用与宿主基线计数来验证失败的候选与被替换的会话可回收。GC/finalizer 重试次数 SHALL 来自测试配置，SHALL NOT 成为产品契约。

#### Scenario: 旧会话被替换
- **WHEN** 新发布已经换上去，且旧的全部调用都返回了
- **THEN** 测试最终观察到宿主不再强引用旧的 ALC、entry、会话与回调单元

### Requirement: 生产包会话只有一个所有者
宿主 SHALL 用同一个生产所有者处理候选准备、回调注册、catalog 采样器发布、原子替换、选择、关闭与可回收卸载。旧发布被替换或删除时，所有者 SHALL 先阻止它产生新工作，再清理 resolver 缓存、具名注册、活跃的 dynamic plan、待处理的 priority/utility 请求、attempt、strategy/timeline 绑定、作者发布、热键按住/重复状态和 renderer 单元，最后释放 package root。关闭 SHALL 幂等，且旧会话的请求、身份或锁定目标 SHALL NOT 迁移到替换后的会话。

#### Scenario: 已选包被替换
- **WHEN** 新候选成功替换当前 selected rotation
- **THEN** 旧会话不再持有 scheduler、timeline、authoring、sampler 或 UI 回调根，且关闭后可回收

### Requirement: ACR 回调错误不会打断宿主
宿主 SHALL 在 resolver、dynamic Plan step、NamedCommand、Enter、Exit、Update 与 execution-event 边界捕获异常并映射为有限诊断。每次调用 SHALL 收到当前回调上下文，其中含当前稳定 rotation 身份、宿主内部的包会话 key（`PackageSessionKey`）、回调种类/key、适用时的 activation/step 身份，以及 execution epoch。resolver 故障 SHALL 按其声明策略继续或禁用且不得产生部分 intent；Plan step 故障 SHALL 以 `CallbackFault` Abort 当前 activation；NamedCommand 故障 SHALL 返回 Rejected；Enter 故障 SHALL 使 selection 失败并尝试一次 Exit；Exit 故障 SHALL 继续 stop/close；**Update 故障 SHALL 跳过本帧并只记诊断，每帧继续尝试——SHALL NOT 因它禁用该回调或停用该 rotation**（唯一会停用 rotation 的例外是设置读取出错，见"设置读取出错停用该 rotation"）；execution-event 故障 SHALL 丢弃该次通知并继续 attempt 状态机。异常 SHALL NOT 离开 Update，且故障 SHALL NOT 发布部分回调结果。

#### Scenario: Exit 抛出异常
- **WHEN** 重载关闭旧 selected rotation 且其 Exit 回调抛出
- **THEN** 宿主记录封闭原因、继续关闭顺序，下一帧主循环仍运行

#### Scenario: resolver 回调在构造出决策之后抛出异常
- **WHEN** 一个 resolver 在返回自己的决策之前抛出异常
- **THEN** 宿主按声明的故障策略处理，不发布部分 intent

#### Scenario: Update 连续抛出两次
- **WHEN** Update 回调在两帧里各抛一次
- **THEN** 宿主记两条诊断，且第三帧仍然调用该回调（不因异常停用），rotation 保持选中

### Requirement: 设置读取出错停用该 rotation
`SettingAccessException`（key 没声明过，或 reader 与控件类型对不上）SHALL 归类为 `PackageResultReason.SettingFault`。宿主 SHALL 把异常原文记进诊断，且 SHALL NOT 让异常穿出 invocation 注册表——租约必须在 `finally` 归还，异常穿出会打乱 `TryAcquire`/`Release` 语义；其余异常仍走原来的 `CallbackFailed` 加异常隔离。该 rotation SHALL 被标为 faulted，此后它的每个回调入口 SHALL 先判 faulted 直接短路。宿主 SHALL 提示用户（本地化 key `combat.acr_setting_fault`，参数是 rotation key 和详情）并退出到「没有当前 rotation」，且 SHALL NOT 覆盖持久化的选择偏好（按职业保存的记录及其旧全局键镜像，跟切职退出保持一致）；`SelectRotation` SHALL 拒绝已 faulted 的 rotation。粒度是**该 rotation**：同包其他 rotation 不受影响，会话和包都还在；恢复只能靠重载。

#### Scenario: 作者读了没声明过的 key
- **WHEN** 某个 rotation 的回调调用 `ReadBool("nope")` 而该 key 从未在 `RotationUi` 里声明
- **THEN** 注册表返回 `SettingFault` 并把异常原文记进诊断，该 rotation 被标为 faulted，之后每个回调入口直接短路，宿主提示用户并退出到无当前 rotation

#### Scenario: 同包其他 rotation 不受影响
- **WHEN** 一个 rotation 因设置读取出错被停用
- **THEN** 同包其他 rotation、它的会话和包仍然可用，恢复该 rotation 需要重载

### Requirement: 生命周期和热路径代码可直接审查
包加载/关闭、回调租约、每帧调度、frame 双缓冲、attempt/plan 状态和持久化恢复的实现 SHALL 按阶段组织。状态检查、状态写入、诊断记录和资源释放不得压缩在难以审查的单行表达式中。实现 SHALL 为状态转换、异常隔离、释放顺序、buffer 有效期和 recovery fallback 提供简体中文注释；简单赋值和显而易见的 getter 不要求注释。

#### Scenario: 评审者阅读会话关闭代码
- **WHEN** 评审者查看包会话的关闭与 ALC 卸载实现
- **THEN** 可以从具名阶段和简体中文说明直接确认“拒绝新回调、等待已开始回调、释放 package root、请求卸载”的顺序

### Requirement: Loader 消费冻结过的 fluent rotation
loader SHALL 只接受由 Contracts 拥有、经无参 `Rotation.Create()` delegate-first builder 构造出来的 fluent `Rotation`，用候选 ALC 校验非静态回调目标，并且只注册在它那份冻结视图里存在的回调。每个已声明的 resolver key、命令名与 plan key SHALL 在 freeze 时就有绑定的 handler；声明缺 handler 的任何候选，loader SHALL 拒绝。包会话关闭 SHALL 撤销并排空回调、投递可选的 Exit、移除回调单元、清空全部委托根、跑清理，并卸载候选 ALC。

#### Scenario: 只注册 resolver
- **WHEN** 一个候选只发布它必需的那个 resolver
- **THEN** 注册表里没有该 rotation 的 Plan、命令、生命周期或事件回调

#### Scenario: fluent 包卸载
- **WHEN** 一个组合出来的 rotation 被替换或删除
- **THEN** 全部 fluent 与冻结过的委托根都被清空，它的可回收 ALC 能被回收

### Requirement: 包声明只校验稳定身份
包通过程序集级的 `[CombatRoutinePackage]` attribute 声明 package id。宿主 SHALL 校验它与入口 `IRoutinePackage.PackageId` 一致；SHALL NOT 引入 ABI/契约版本号，也 SHALL NOT 据此拒绝加载。契约兼容性由宿主共享的唯一 Contracts 类型身份、共享源码、编译期与表面快照测试保证。

#### Scenario: 声明的 package id 与入口不一致
- **WHEN** attribute 声明的 package id 与 `IRoutinePackage.PackageId` 不同
- **THEN** 整个目录候选以 `InvalidDefinition` 拒绝

#### Scenario: 不存在版本协商
- **WHEN** 任意候选被加载
- **THEN** 宿主不读取、不比较任何 ABI/契约版本号，也不产生版本诊断

### Requirement: 重载只由主工程响应用户操作驱动
作者在 ACR 代码里请求重载的通道 SHALL NOT 存在；重载 SHALL 只能由主工程响应用户操作驱动，即游戏内 ImGui 的「重载全部 ACR」/「重载指定 ACR」按钮。启动时 SHALL NOT 自动加载。

#### Scenario: 作者想自己触发重载
- **WHEN** ACR 代码尝试请求宿主重载自己
- **THEN** 没有这样的 API 可用，重载只能在游戏内 UI 上由用户点击触发

#### Scenario: 启动时不自动加载
- **WHEN** 插件启动
- **THEN** 不会自动加载任何 ACR，要等用户点重载按钮

### Requirement: 入口程序集以流方式加载
入口 DLL SHALL 用 `File.OpenRead(path)` + `ALC.LoadFromStream(stream)` 读入，SHALL NOT 让包目录下的 DLL 文件在会话存活期间保持被映射/锁定。理由：`LoadFromAssemblyPath` 会把 DLL 文件映射住，句柄留到 ALC 被回收，Windows 下作者在插件运行期间没法覆盖或删除自己刚编译出来的 ACR DLL（IOException / UnauthorizedAccessException），「改代码 → 重载」的流程走不通。依赖解析不受影响：ALC 构造时的 `AssemblyDependencyResolver` 仍按入口程序集路径探测包目录，私有依赖仍走 `LoadFromAssemblyPath`。

同目录同名的 `.pdb` SHALL 在存在时一并读入（`ALC.LoadFromStream(assemblyStream, symbolStream)`），好让包内代码抛出的异常栈帧带行号。符号 SHALL NOT 占用文件句柄（与 DLL 同为流式读取），作者重编译后覆盖 pdb、点重载即可读到新的。

符号 SHALL NOT 成为加载的前提。pdb 缺失、打不开、或与 DLL 不匹配（`LoadFromStream(asm, pdb)` 抛 `BadImageFormatException`）时，加载 SHALL 退回无符号模式并记一条 Warning，而不是让候选失败——一个附属文件不匹配不能让整个包加载挂掉，且这时报出的错与「作者到底哪里写错了」无关。退回的代价只是该包的异常堆栈没有行号。

#### Scenario: 作者在插件运行期间重编译 ACR
- **WHEN** 作者重新 build 了 ACR DLL，文件还在被上一次加载的会话引用着
- **THEN** 覆盖或删除该 DLL 不会失败，之后点重载即可加载新版本

#### Scenario: 包内代码抛异常
- **WHEN** 包目录里的 `.pdb` 与 `.dll` 匹配，包内代码抛出异常
- **THEN** 属于该包程序集的栈帧带得出源码行号

#### Scenario: pdb 与 dll 不匹配
- **WHEN** 包目录里的 `.pdb` 与 `.dll` 对不上（例如上次编译失败留下的旧 pdb）
- **THEN** 该次加载退回无符号模式并记一条 Warning，包本身照常加载可用，只是该包的异常堆栈没有行号

### Requirement: rotation freeze 校验交叉引用
`Rotation.Freeze()` SHALL 在任一已声明的引用解析不到已声明的集合时拒绝整个候选：每个 `RotationHotkey.Binding.Name` SHALL 引用一个已声明的、与它的 `Binding.Kind` 匹配的 Command、Mutation 或 PriorityRequestTemplate；每个 `UiControl.Binding`（Button）SHALL 同样如此；每个 mutation SHALL 引用一个已声明且值类型兼容的 setting key。不存在 plan 名这一类引用——plan 只能由 ACR 代码按自己的 plan key 请求，因此 freeze 期没有"外部名字 → plan"的校验项。交叉引用失败 SHALL 抛 `InvalidOperationException`，由 loader 映射成 `PackageResultReason.InvalidDefinition` 并整目录回滚。

外部 timeline 的 action 目标引用 SHALL NOT 在 freeze 期校验——`NamedCommandInvocationAction`、`SettingMutationAction`、`TimelineVariableMutationAction` 与 `HotkeyInvocationAction` 的目标在 timeline 从磁盘加载时对照当前 rotation 声明的声明名单校验，任一未命中使该次加载被拒绝且不发布该 timeline。

#### Scenario: 热键引用了未声明的绑定
- **WHEN** 一个 rotation 声明的热键其 `Binding.Name` 是 `"hotkey.unknown"`，但没有任何同名 Command、Mutation 或 PriorityRequestTemplate
- **THEN** freeze 抛异常且候选回滚，而不是那个热键在运行期静默地永不派发

#### Scenario: Hotkey 的绑定种类与目标集合不匹配
- **WHEN** 一个 hotkey 声明 `BindingKind.Mutation`，但同名键只在 PriorityRequestTemplate 集合里存在
- **THEN** freeze 拒绝整候选，不把它当作命中

#### Scenario: 非战斗热键绑定动作类目标
- **WHEN** 一个 hotkey 声明 `CombatOnly=false` 且绑定 `PriorityRequest`
- **THEN** freeze 拒绝整候选

#### Scenario: Timeline 引用了未声明的 mutation
- **WHEN** 外部 timeline JSON 的 `SettingMutationAction` 用了未声明的 mutation key
- **THEN** 该 timeline 在加载期被拒绝且不发布，rotation 本身照常运行

### Requirement: 契约演化只做加法
`AEAssist4.CombatRoutine.Contracts` 由宿主 ALC 按 simple name 共享**唯一类型身份**，因此已编译的 ACR DLL 在运行期绑定到的就是宿主的当前契约；契约没有 ABI 版本号，也没有版本门禁或版本协商。契约 SHALL 因此只允许**加法**演化：新增类型、新增枚举值、新增静态方法与重载、给宿主实现而作者只消费的接口（`ICombatFrame` / `ICombatRoutineHostAbilities` / `ICallbackContext` 等）加成员、给作者只读的形状加具名 `init` 属性，SHALL NOT 要求 ACR 状态类实现新的接口成员。

契约 SHALL NOT：删除或修改任何既有公开成员的签名；改动 delegate 的 `Invoke` 签名；给作者实现的接口（`IRoutinePackage` / `ICombatRoutinePackageHost` / `ICustomUiTab`）增加抽象成员；改动作者会构造的值的**主构造器**；改动既有枚举成员的值。给作者只读的形状补字段 SHALL 用不进主构造器的具名 `init` 属性，使旧的构造函数与生成的 `Deconstruct` 签名保持不变。

仓库 SHALL 用一条可执行的表面快照测试守住这条规则：它反射契约程序集的公开成员（含 record 生成的 `Deconstruct`、`Equals`、`PrintMembers`、相等运算符）并与入库的基线逐行比对。删除、改签名或改动主构造器 SHALL 使该测试失败；纯加法 SHALL 要求显式更新基线，使"扩大了 ABI 面"这件事在 diff 里可见。

#### Scenario: 加法改动后旧包照常加载
- **WHEN** 宿主把新契约（新增类型、枚举值与作者只读形状上的具名 init 属性）与一份按旧契约编译的 ACR DLL 一起加载
- **THEN** 旧包照常完成加载与回调派发，其未引用的新成员不产生任何影响

#### Scenario: 破坏性改动被表面快照阻断
- **WHEN** 有人删除一个公开成员、改动签名，或把某个作者只读形状的具名 init 属性挪成主构造参数
- **THEN** 表面快照测试失败并指出具体缺了哪一行（含"主构造器变了所以 `Deconstruct` 跟着变"这种形态），改动必须在同一提交里被显式确认

#### Scenario: 给作者实现的接口加成员被判定为破坏
- **WHEN** 有人给 `IRoutinePackage` 这类由 ACR 实现的接口增加抽象成员
- **THEN** 该改动被视为破坏性演化，必须按 major 升版并在变更说明里登记，因为按旧契约编译的包会在宿主枚举类型时抛 `TypeLoadException` 并导致整目录加载失败

### Requirement: 快照的每个分区都原子发布

`RotationManager.Snapshot` SHALL 可被任意线程在无同步的前提下并发读取，且 SHALL NOT 抛出异常——读到哪一代是允许的（完整旧一代、空、或完整新一代），**读到一半被撕裂不允许**。

快照里的**每一个分区** SHALL 以同样的方式原子发布，SHALL NOT 只有会话字典是原子替换、其余分区是就地改的可变容器。判据是：该分区的更新 SHALL 是"构造一份新的、整体换上去"，SHALL NOT 是"在读者可能正在读的那一份上就地增删"。

只增的诊断记录一类的表 SHALL 同样如此。它们有容量上限、会被裁剪，但这不构成就地改的理由：`List<T>.ToArray()` 会在 `new T[_size]` 与 `Array.Copy(_items, array, _size)` 之间把 `_size` 读第二次，两个读之间只要发生一次写入，拷贝长度就会超过刚分配的数组并抛 `ArgumentException`。

#### Scenario: 并发读取快照的每个分区都不撕裂

- **WHEN** 一个线程在重载期间持续读取快照的每个分区（会话与 rotation 列表、当前 rotation、诊断记录）
- **THEN** 每一次读取都返回完整的一代且不抛异常

#### Scenario: 诊断记录在重载期间被追加

- **WHEN** 重载在读者持续读取快照的同时追加诊断记录
- **THEN** 读者看到的记录要么是追加前的那一份、要么是追加后的那一份，不会看到长度与实际内容不符的一份，也不会抛异常

### Requirement: ACR 选择器显示记忆与回退状态
ACR 选择器 SHALL 在当前职业按当前策略生效的记忆项处于激活状态时标出「已记住」；当前 rotation 与该记忆不一致（记忆项暂不可用而回退到其它循环）时，SHALL 显示回退提示且不改写记录。

#### Scenario: 选择器显示记忆与回退状态
- **WHEN** 当前职业记住的 rotation 正在使用，或记录项暂不可用而回退到了其它可用 rotation
- **THEN** 选择器分别标出「已记住」或显示回退提示，且玩家能看到原选择仍被保留
### Requirement: 日常与高难 ACR 首选偏向
ACR SHALL 可以通过 `RotationInfo.ContentKind` 声明适用内容类型（`Both` / `Normal` / `HighEnd` / `Pvp`，默认 `Both`），旧包不声明时行为不变。宿主 SHALL 按职业分别持久化 `PreferredNormalRotations` 与 `PreferredHighEndRotations`，并通过 `NormalAcrSelectionMode` 配置日常策略：`Preferred`（默认，日常首选优先）或 `LastUsed`（上次手选优先）；高难场景固定为高难首选优先、手选记忆其次。当前内容场景 SHALL 由 `DutyMode` 覆盖（强制高难/日常）或当前副本是否为高难决定。切换职业、进入/离开高难内容、登录恢复或更改强制副本模式时，宿主 SHALL 按当前策略排列的「场景首选 / 手选记忆」优先恢复，再保持重载前身份或旧全局键，最后回退到同职业兼容候选。当前 rotation 已处于当前最高优先级记忆项且兼容新场景时 SHALL 保持不动；显式首选与当前不同时 SHALL 即使当前为 `Both` 也切到首选。手选成功 SHALL 更新按职业手选记忆；日常 `Preferred` 或高难场景下 SHALL 同时更新当前场景首选，日常 `LastUsed` 下 SHALL NOT 改写已配置的日常首选。首选配置只 SHALL 提供与当前场景兼容的候选；切换日常策略时若当前在普通场景 SHALL 立即按新策略应用。

#### Scenario: 日常与高难各自首选
- **WHEN** 某职业的日常首选与高难首选分别设置为不同的 ACR，玩家切换内容场景
- **THEN** 进入日常使用日常首选，进入高难使用高难首选；重启后两侧记录都保留

#### Scenario: 通用 ACR 也遵循显式首选
- **WHEN** 当前激活的是 `Both` ACR，但目标场景已显式设置另一份首选
- **THEN** 场景切换时切到该场景首选

#### Scenario: 没有首选时保留兼容循环
- **WHEN** 场景切换后当前 rotation 兼容新场景，且该职业在该场景没有首选或手选记录
- **THEN** 保持当前 rotation；当前不兼容时回退到该职业首个兼容候选

#### Scenario: 手选更新当前场景首选
- **WHEN** 玩家在日常（`Preferred` 策略）或高难内容中手动选择一份兼容的 ACR
- **THEN** 当前职业的手选记录与该场景首选同时更新，之后在该场景恢复时优先选中它；日常 `LastUsed` 下只更新手选记录，不改写日常首选

#### Scenario: 日常策略在「上次使用」与「日常首选」之间切换
- **WHEN** 玩家在日常场景选择「上次使用」策略，或切回「日常首选」策略
- **THEN** 「上次使用」下优先恢复该职业上次手选的 ACR 且不覆盖已配置的日常首选；切回「日常首选」后立即改用日常首选（缺席时回退到手选记忆）

### Requirement: 基础职业替换

宿主 SHALL 按固定映射为基础职业匹配特职 ACR：剑术师 → 骑士、格斗家 → 武僧、斧术师 → 战士、枪术师 → 龙骑士、弓箭手 → 吟游诗人、幻术师 → 白魔法师、咒术师 → 黑魔法师、秘术师 → 召唤师、双剑士 → 忍者。有已加载且未故障的 rotation 显式支持当前基础职业时，宿主 SHALL 只匹配显式支持该职业的 rotation；首选与手选 SHALL 只读写基础职业键。无专用 rotation 时宿主 SHALL 才按映射匹配特职，并先按当前策略查找特职首选及手选记忆，再按同一顺序查找基础职业记录；手选映射的特职 ACR SHALL 使用特职键。

宿主发布的帧与队伍站位 SHALL 保留原始职业。基础职业映射 SHALL 只用于 ACR 候选匹配、首选与手选记忆，SHALL NOT 改写帧职业；宿主仅对游戏内原生具备量谱的基础职业（格斗家、咒术师、秘术师）读取真实量谱，SHALL NOT 为无量谱基础职业伪造量谱。基础职业帧 SHALL NOT 执行未显式声明该基础职业的 rotation 回调（resolver、减伤、AoE 选靶、命名命令、plan、Update 与执行事件）；显式声明基础职业的 rotation 照常执行。

#### Scenario: 没有格斗家专用 ACR 时匹配武僧 ACR
- **WHEN** 当前职业为格斗家，没有已加载且未故障的格斗家专用 rotation，且设有兼容的武僧场景首选
- **THEN** 宿主按当前策略恢复武僧 ACR 并显示为当前选择，宿主发布的帧仍显示格斗家

#### Scenario: 格斗家有专用 ACR
- **WHEN** 当前职业为格斗家，且宿主加载了可用的格斗家专用 rotation
- **THEN** 武僧 rotation 不进入候选，也不读取武僧的首选与手选记忆；格斗家专用 rotation 按格斗家首选或手选恢复，宿主帧保持原始职业与量谱

#### Scenario: 秘术师匹配特职 ACR
- **WHEN** 当前职业为秘术师，且同场景有只声明召唤师和只声明学者的两个 rotation
- **THEN** 召唤师 rotation 是兼容候选，学者 rotation 不进入候选
