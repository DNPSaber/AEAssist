## MODIFIED Requirements

### Requirement: 包声明只校验稳定身份
包通过程序集级 `[CombatRoutinePackage]` 声明 package id。宿主 SHALL 校验其与入口 `IRoutinePackage.PackageId` 一致。版本不参与稳定身份；加载资格独立校验声明的契约版本，协作版宿主支持 1 至 3（含端点）。超范围 SHALL 以 `IncompatibleContractVersion` 拒绝；仅版本为 3 且显式注册能力的包启用对应新回调。

#### Scenario: 声明的 package id 与入口不一致
- **WHEN** attribute 声明的 package id 与 `IRoutinePackage.PackageId` 不同
- **THEN** 整个目录候选以 `InvalidDefinition` 拒绝

#### Scenario: 不存在版本协商
- **WHEN** 加载声明版本为 1、2、3 或超出范围的候选
- **THEN** 只按声明与支持区间判定，不把高版本包降成旧版本调用；版本不改变已有身份偏好

#### Scenario: 旧特性未显式指定版本
- **WHEN** 包声明了稳定身份但未指定契约版本命名参数
- **THEN** 按版本 1 检查，不因宿主版本提高自动获得新能力

### Requirement: 契约演化只做加法
`AEAssist4.CombatRoutine.Contracts` 由宿主 ALC 按 simple name 共享唯一类型身份，已编译包绑定宿主当前契约。支持区间内 SHALL 只允许加法演化：新增类型、枚举值、静态方法与重载；给作者只消费的接口提供有兼容默认值的成员；给作者只读的形状添加具名 `init` 属性。版本检查 SHALL NOT 代替二进制兼容。

契约 SHALL NOT 删除或修改既有公开成员签名、delegate 的 `Invoke`、既有枚举值、作者会构造的值的主构造器或 `Deconstruct`，也不得给 `IRoutinePackage`、`ICombatRoutinePackageHost`、`ICustomUiTab` 等作者实现的接口增加抽象成员。旧通道仍可读取和发布，未注册新能力不改变旧路径。

仓库 SHALL 用可执行表面快照测试反射公开成员，包括 record 生成的 `Deconstruct`、`Equals`、`PrintMembers` 和相等运算符，逐行对比基线。删除或改签名使测试失败，增加表面须显式更新基线。另以不重编的旧包验证实际装载和热重载。

#### Scenario: 加法改动后旧包照常加载
- **WHEN** 新宿主分别加载未重编的 v1、v2 包以及没有声明候选能力的 v3 包
- **THEN** 原回调和已有通道可用，切包、卸载、重载后没有旧会话计划或回调泄漏

#### Scenario: 破坏性改动被表面快照阻断
- **WHEN** 删除公开成员、改变签名或把具名属性挪为主构造参数
- **THEN** 快照测试指出包括 `Deconstruct` 在内的变化，不能仅凭提高当前版本放行

#### Scenario: 给作者实现的接口加成员被判定为破坏
- **WHEN** 给 `IRoutinePackage` 等由 ACR 实现的接口增加抽象成员
- **THEN** 判为不允许的破坏性演化，需另行 major 变更并在变更说明登记，不得在本次支持范围内发布
