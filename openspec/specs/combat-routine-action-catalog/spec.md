# combat-routine-action-catalog Specification

## Purpose

规定有界的 rotation action catalog、它的采样器原子发布，以及暴露给战斗决策的实时动作状态事实。

## Requirements

### Requirement: rotation 声明有界且不可变的 action catalog
每条 rotation SHALL 把它可能发出的每一个 spell、item、potion 与 virtual 动作，声明为一份由 Contracts 拥有的纯值 `ActionCatalog`。每个条目 SHALL 带有一个在 rotation 内唯一的稳定 key（`ActionCatalogKey`）、canonical 动作身份、动作种类、目标兼容性，以及是否需要做替换解析。**`CanonicalId == 0` SHALL 只允许用于 `ActionKind.Potion`**，其含义是"物品 id 由宿主按用户的配置解析"；其他每一种动作种类 SHALL 仍然要求一个非零的 canonical 身份，因为这些 id 对作者是已知的，不随用户偏好变化。引用一个动作时，`ActionCatalogKey` SHALL 是唯一的凭据——resolver 的 intent、plan 的步骤动作、priority request 模板、动作状态查询与执行历史条目都只经它引用；裸的 `string` 动作标识 SHALL NOT 出现在 rotation 的作者代码里，唯一例外是作为 `static readonly ActionCatalogKey` 常量的构造参数。Key SHALL 唯一；catalog 规模 SHALL 受宿主 profile 限定；非法或超出容量的 catalog SHALL 拒绝整个 package-directory 候选。用来识别"同一个物理动作被声明两次"的同一 canonical 身份分组，SHALL 跳过 canonical 身份为零的条目。

#### Scenario: 诗人声明一个可替换的动作
- **WHEN** 诗人的 catalog 声明了一条基础动作，而它的游戏内实时动作可能被替换
- **THEN** 宿主接受一条稳定的 catalog 条目，同时采样它的 canonical 身份与当前 resolved 身份，且不改动那个稳定的 key

#### Scenario: catalog 超出 sampler 容量
- **WHEN** 去重后的 catalog 需要的动作状态条目数超过宿主 profile 允许的数量
- **THEN** 候选准备失败，当前的生产发布保持不变

#### Scenario: catalog key 以常量引用
- **WHEN** 一个 resolver 为诗人的 `Iron Jaws` 动作构造 intent
- **THEN** 它经 `BardActions.Of(BardAction.IronJaws).Key` 取到 `ActionCatalogKey`，intent 的构造点不出现裸的 `"iron-jaws"` 字面量

#### Scenario: 作者声明一瓶药但不点名物品
- **WHEN** rotation 声明了一条 `ActionKind.Potion` 条目，`CanonicalId == 0`，并带一个 catalog key
- **THEN** catalog 被接受，该 key 解析到的已采样动作状态，其 resolved 身份就是用户为当前职业配置的物品

#### Scenario: 非 potion 条目漏掉了它的动作 id
- **WHEN** rotation 声明的 GCD、oGCD 或 item 条目里 `CanonicalId == 0`
- **THEN** 候选准备拒绝整个 package-directory 候选

#### Scenario: 一份 catalog 里有两个由宿主解析的爆发药
- **WHEN** 一份 catalog 声明了多于一条 `CanonicalId == 0` 的 potion 条目
- **THEN** 它们不会被并进同一个"同一动作被声明两次"的分组，各自保留自己的 key

### Requirement: catalog 的发布与实时 sampler 配置是原子的
候选准备 SHALL 在发布之前校验并在内部编译好全部 rotation 的 catalog。成功完成 package 快照替换时 SHALL 原子地把选中 rotation 的 sampler 配置换成恰好它那份冻结的 catalog；失败时 SHALL 既不发布 callback，也不发布 catalog 改动。读取方 SHALL 要么看到完整的旧 catalog 与旧 sampler generation，要么看到完整的新 catalog 与新 sampler generation。

#### Scenario: 重载改变了诗人的 catalog
- **WHEN** 替换后的会话增删了动作并提交成功
- **THEN** 下一帧从完整的替换后 catalog 采样，且不含只有旧发布才请求过的状态

#### Scenario: catalog 编译失败
- **WHEN** 一个 package 里某个 rotation 有一条非法的 action 条目
- **THEN** 整个目录候选回滚，实时 sampler 继续使用旧的配置

### Requirement: 动作状态报告真实的可用性与替换事实
对每一条冻结的 catalog 条目，`CombatFrame` SHALL 报告来源可用性；在可用时，报告 canonical 与 resolved 的动作身份、解锁状态、当前是否可用、冷却时长与剩余时间（毫秒）、最大充能与当前充能、下一层充能的剩余时间、读条时间、复唱组、距离与目标兼容性（以游戏暴露这些事实为限）。缺失或读不到的事实 SHALL 取 nullable 或 `Unavailable`；宿主 SHALL NOT 用零、`true` 或空集合顶替。**对于声明 canonical 身份为零的 potion 条目，宿主 SHALL 在每次采样之前按用户为当前职业配置的物品解析出物品 id，并 SHALL 把声明的零报作 canonical 身份、把解析出的物品（或 `null`）报作 resolved 身份；宿主解析不出来的 potion SHALL 报 null 的 resolved 身份，而不是换一个物品顶替。**最近使用查询 SHALL 从有界的已提交与已确认历史推导，并 SHALL 说明用的是哪份证据。

#### Scenario: 动作状态的来源不可用
- **WHEN** 生产 sampler 读不到某个已声明的诗人动作的冷却状态
- **THEN** 该动作状态报为不可用，resolver 无法把它误当成已就绪

#### Scenario: 被替换的动作已就绪
- **WHEN** 游戏当前把某个已声明的基础动作替换成一个已解锁的升级动作
- **THEN** 帧保留 catalog key、报出 resolved 身份，且最终执行按这个 resolved 身份校验

#### Scenario: 确认延迟到达
- **WHEN** 某个请求刚提交不久，但还没有兼容的确认到达
- **THEN** 已提交历史报出该请求，而已确认历史不报任何已确认的使用

#### Scenario: 用户没有为当前职业的属性配置爆发药
- **WHEN** 宿主采样一条由宿主解析的 potion 条目，而用户没有为当前职业的主属性选物品
- **THEN** 该条目报 null 的 resolved 身份、作者侧可用性为 false，且不提交任何物品——失败落在"没有爆发药"上，绝不落到默认物品或错误物品上

#### Scenario: 用户在 rotation 运行期间换了配置的爆发药
- **WHEN** 用户在宿主设置里为某个属性换了另一件物品
- **THEN** 紧接着的那次采样就把新物品报作 resolved 身份，且不需要重载 rotation

### Requirement: 常规战斗技能可声明精确动作身份
目录条目 MAY 通过 `RequiresExactActionId` 声明精确身份，默认关闭。该标志 SHALL 仅用于敌方或自身目标的 GCD/oGCD，与允许升级或变形的 `RequiresReplacementResolution` 互斥。同一规范 ID 的不同条目 SHALL 声明一致的身份策略。

#### Scenario: 采样或提交时发现非预期替换
- **WHEN** 常规循环的精确身份动作解析到不同的实际 ID
- **THEN** 帧保留稳定键和规范 ID，暴露实际 ID，实际 ID 为 0 时报告不可用。当前与前瞻就绪判断均拒绝错配的候选。若在提交前才发现错配，宿主 SHALL 拦截请求，不触发热键反馈、不创建待确认的动作记录

#### Scenario: 模拟队列中的精确动作发生替换
- **WHEN** 精确动作已排队，释放前其实际 ID 发生变化
- **THEN** 队列读取 SHALL 在释放前正确报告排队动作和目标。到达释放时点后清除该槽并记录失败，不能按替代技能的冷却顺延或释放替代技能
