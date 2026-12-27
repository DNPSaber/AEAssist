# combat-routine-blm-reliability Specification

## Purpose

规定黑魔法师战斗例程（ACR）在实战可靠性上的可验收行为契约，涵盖切态回包竞态宽限、灵极冰完备出口、失目标防抖、oGCD 读条前瞻、无属性与残血资源门控，以及对宿主世界提示的消费策略。

## Requirements

### Requirement: 星灵移位切态回包宽限期不抢发旧冰态 GCD
当黑魔法师在灵极冰 III 且满足离冰条件时通过 `Transpose` 切入星极火 I，在服务器回包尚未刷新客户端职业量谱的短暂宽限期内，例程 SHALL 将切态视作正在生效中，禁止在同一或紧随其后的帧里因量谱仍短暂显示灵极冰而抢发旧冰态 GCD（如 `HighFireII`、`Paradox` 或触发冰转火前的旧分支读条）。

#### Scenario: 群体星灵移位后次帧量谱尚未刷新
- **WHEN** 玩家处于灵极冰 III 且已满足 3 灵极心与满蓝条件，上一拍刚提交 `Transpose` 且冷却显示刚进入转好计时（处于切态宽限期内），当前帧量谱仍短暂报告 `InUmbralIce`
- **THEN** 例程在本帧的 GCD 决策不得回退选择 `HighFireII` 或 `FireIII` 等切态前冰阶段技能，而是等待火态量谱落地或仅在确需顺位时打出新火态目标动作

#### Scenario: 单体火苗星灵移位后次帧量谱尚未刷新
- **WHEN** 玩家持有 `Firestarter` 并在灵极冰 III 刚刚通过 `Transpose` 切态，宽限期内量谱尚未翻转为 `InAstralFire`
- **THEN** 例程不得在同一过渡窗口抢发 `Paradox` 或重新硬读 `FireIII`

### Requirement: 灵极冰阶段非满层具备完备出口
黑魔法师处于灵极冰阶段且尚未满足离冰完备条件时，若处于低层灵极冰（如 UI1 或 UI2，即 `UmbralIceStacks` 小于上限）却已提前拥有满灵极心与满魔力，例程 SHALL 提供明确的升层或常规冰系推进出口（例如补齐 `BlizzardIII` 或低级 `Blizzard`），不得在 58–100 级区间进入永久空决策死锁。

#### Scenario: UI1 或 UI2 状态持有满灵极心与满蓝
- **WHEN** 玩家等级处于 58–100 级，量谱处于灵极冰但 `UmbralIceStacks < 3`，同时已持有 3 灵极心且 MP 已满
- **THEN** 例程 SHALL 给出有效的升层或推进 GCD 决策（如 `BlizzardIII`），而不是连续返回 `NoDecision`

### Requirement: 战斗内失目标转冰具备持续防抖保护
在战斗进行中且当前帧暂时无法锁定合法攻击目标时，若玩家处于星极火阶段且仍持有高价值火阶段资源或处于星极火状态，例程 SHALL 要求连续失目标达到防抖阈值（默认不低于 1,500ms）后才通过 `Transpose` 转入灵极冰，不得因目标瞬时超距、短暂不可选中或单帧视线遮挡而立即炸毁星极火与星极魂层数。

#### Scenario: 目标短暂不可选中 1 帧
- **WHEN** 玩家处于战斗中星极火状态（如持有 4 层 `AstralSoulStacks`），某 1 帧内目标因机制短暂不可选中或瞬时超距导致无法选取攻击目标，随后在防抖阈值内恢复可选
- **THEN** 在防抖阈值到达前，例程不得提交 `Transpose` 切入灵极冰，星极火与星极魂层数得以保留

#### Scenario: 目标持续丢失超过防抖阈值
- **WHEN** 玩家处于战斗中星极火状态且连续失去可攻击目标超过 1,500ms（且不处于禁止转冰的满星极魂状态）
- **THEN** 例程允许提交 `Transpose` 切入灵极冰并随后衔接 `UmbralSoul` 维护资源

### Requirement: 瞬发转换能力技前瞻下一发真实 GCD
黑魔法师在 oGCD 窗口判定手里是否已有可用瞬发 GCD 时，SHALL 使用前瞻模式查询在当前 GCD 转好时刻即可用的瞬发技能（包含雷系 DoT、通晓、`Paradox`、100 级瞬发 `Despair`、AF1/2 火苗 `FireIII` 与小怪 `UmbralSoul`），避免仅因 GCD 正在复唱而误判无瞬发；同时在释放 `Swiftcast` 或 `Triplecast` 前，例程 SHALL 前瞻当前常规路径下一发真实要出的 GCD 是否确实需要读条（`CastTimeMs > 0`），不得在下一发本身为瞬发 GCD（如 `Paradox`、`Foul`、`Xenoglossy` 或可用雷系 DoT）前提前空交瞬发增益。

#### Scenario: 移动中 GCD 正在复唱且下发为悖论或通晓
- **WHEN** 玩家正在移动、处于 GCD 复唱期间（当前帧 `IsUsable` 为假但 GCD 转好时可用），且下一发可出的 GCD 为瞬发的 `Paradox` 或 `Xenoglossy`
- **THEN** 例程判定手里已有可用瞬发移动手段，不得在当前 oGCD 窗口抢交 `Swiftcast` 或 `Triplecast`

#### Scenario: 站定输出且下一发实际 GCD 为瞬发技能
- **WHEN** 玩家处于星极火站定输出且常规循环下一发实际决策的 GCD 无需读条（例如 `Paradox` 或 100 级瞬发 `Despair`）
- **THEN** 例程在本拍 oGCD 不得释放 `Swiftcast` 或 `Triplecast`

### Requirement: 无属性与低资源场景的开怪和战复门控
在无属性状态下：
1. 移动中接战且尚未进属性时，例程 SHALL 优先使用可用的 `Swiftcast`（次选 `Triplecast`）配合 `FireIII` 或群体 `HighFireII` 切入星极火，不得无脑连续抢发低威力 `Scathe`；同时接战预战斗分支的群体满冰切火决策 SHALL 与战斗内常规群体循环保持一致（支持 `Transpose` 切火接 `Flare`）。
2. 刚被战复起身后无属性且低魔力（如低于进火硬读 `FireIII` 并足以支撑后续火系循环的魔力门控）时，例程 SHALL 直接走 `BlizzardIII` 转 `BlizzardIV` 补蓝流程，禁止硬读 `FireIII` 后立刻空蓝切冰。

#### Scenario: 无属性移动中跟随坦克开怪
- **WHEN** 玩家无属性并在移动中接战且 `Swiftcast` 可用
- **THEN** 例程优先交出 `Swiftcast` 并接续 `FireIII`（群体场景为 `HighFireII`）进火，而不是连续打出 `Scathe`

#### Scenario: 战复起身低蓝无属性
- **WHEN** 玩家在战斗中刚被复活起身，处于无属性状态且当前 MP 为 2,000（低于无属性起火安全阈值）
- **THEN** 例程选择 `BlizzardIII` 进入灵极冰回蓝流程，而不是强行读条 `FireIII`

### Requirement: 冰态补雷上限与极残血长冷却保留
在灵极冰移动兜底路径中，仅当目标身上黑魔自身施加的雷系 DoT 剩余时间低于或等于 `12,000ms` 时才允许消耗 `Thunderhead` 补雷，禁止在 DoT 仍高余量时浪费触发；在无副本时间轴的 4 人迷宫 Boss 战中，当 Boss 生命值处于极残血收尾阈值（如 `<= 5%`）时，例程 SHALL 保留 `LeyLines` 与 `Triplecast` 等长冷却爆发资源。

#### Scenario: 冰态移动时目标雷 DoT 仍有 20 秒
- **WHEN** 玩家在灵极冰状态移动且持有 `Thunderhead`，但目标身上的雷系 DoT 剩余时间为 20,000ms（大于 12,000ms）
- **THEN** 移动兜底路径不消耗 `Thunderhead` 补雷，转而选择其他合法瞬发或 `UmbralSoul`

#### Scenario: 无时间轴 4 人本 Boss 极残血
- **WHEN** 玩家处于无时间轴的 4 人迷宫 Boss 战，Boss 当前血量降至 5% 及以下
- **THEN** 例程不交出 `LeyLines` 与爆发用途的 `Triplecast`

### Requirement: 优先消费宿主世界提示主动规避断条与提前倾泻
当 `ICombatFrame` 携带可用的只读 `WorldHints` 时：
1. 若当前帧 `MaxCastTimeMs` 存在有限上限且小于黑魔当前候选读条法术的咏唱时间，黑魔例程 SHALL 主动在自身决策层面改走可用瞬发 GCD 或在可用窗口提前织入 `Triplecast`/`Swiftcast`，而非被动等待提交门拦截导致整拍空转。
2. 在无自定义副本时间轴的遭遇中，若 `NextDowntimeInMs` 预示即将进入停手/不可选中阶段，黑魔例程 SHALL 将其作为停手倒计时依据，在临近停手前停止释放 `LeyLines` 并优先倾泻通晓与高威力瞬发/收尾资源。

#### Scenario: 世界提示限制最大读条时间
- **WHEN** `ICombatFrame.WorldHints` 有效且 `MaxCastTimeMs` 为 `800ms`，玩家需要输出而常规候选 `FireIV` 读条为 `2,000ms`
- **THEN** 黑魔在 oGCD 允许且无其他现成瞬发时提前织入瞬发增益，或在 GCD 决策中主动切换为不超时的瞬发技能，避免提交时被读条门拦停空转

#### Scenario: 无时间轴副本收到停手倒计时提示
- **WHEN** 当前遭遇没有加载外部时间轴，但 `ICombatFrame.WorldHints.NextDowntimeInMs` 报告将在 `4,000ms` 后进入机制停手阶段
- **THEN** 黑魔例程不新开 `LeyLines`，并在停手前优先倾泻已有的 `PolyglotStacks` 与高价值收尾技能

### Requirement: 停手与读条预算按单一来源解析
黑魔法师 SHALL 先排除已撤回、不同目标或不同阶段的提示，并区分单目标退场、全局停手和终战。对适用范围一致的时间轴下一停手与 `WorldHints.NextDowntimeInMs`，两者均有效时取较早者；仅一方有效时取该方；两者都未知时为未知。已知 `Timeline.FightEndMs` SHALL NOT 导致世界提示被忽略。储备、资源倾泻、读条上限和移动计划 SHALL 读取同一停手预算；未知不得被解释为立即停手。

#### Scenario: 仅终战时刻已知而世界提示给出停手
- **WHEN** 时间轴只声明了 `FightEndMs` 且未给出下一停手，`WorldHints` 报告 3,000ms 后进入停手
- **THEN** 黑魔把下一停手解析为 3,000ms，并在储备、倾泻与读条上限判断中使用同一值

#### Scenario: 时间轴与世界提示同时给出停手
- **WHEN** 时间轴报告 8,000ms 后停手，`WorldHints` 报告 3,000ms 后停手
- **THEN** 黑魔取 3,000ms 作为下一停手，不因两者来源不同而在不同分支得出不同结论

#### Scenario: 停手完全未知
- **WHEN** 时间轴与世界提示均未给出下一停手
- **THEN** 黑魔不因未知停手追加预留或倾泻，也不把未知当作 0ms 停手；仍按既有确定性规则与保守门控决策

### Requirement: 瞬发缺口门控与充分覆盖才放松保守
黑魔法师 SHALL 在假设消费本次瞬发后，按各截止点前可用资源判断缺口。覆盖充分且消费后仍满足有效储备才可放宽保守策略。终战、停手和三连防溢出例外只允许放宽自动储备，SHALL NOT 突破手动或脚本保留下限。未获得新证据时保持原有策略，不因缺少预报放宽。
储备需求 SHALL 合并短期移动计划与随机先验两份来源：计划覆盖 `MovementPlanIntent.HorizonMs`，随机先验覆盖 `StochasticWindowHorizonMs`；重叠区间取 `max` 而不相加；任一来源未覆盖的尾段按未知处理，不因另一来源较小而放松。只有来源覆盖充分且合并需求可被覆盖时才放松保守，不得只读第一来源。

#### Scenario: 覆盖充分且无瞬发缺口
- **WHEN** `HasStochasticPrior` 为真、来源覆盖完整、合并后的瞬发需求为 0（无脚本租约、非终战/停手）
- **THEN** 黑魔允许贪心释放进攻向 `Swiftcast` 或 `Triplecast`，不得仅因处于副本战斗或默认 `Conservative` 档而拒绝

#### Scenario: 储备求值要求保留瞬发
- **WHEN** 合并后的瞬发需求高于当前可用瞬发，或职业时间轴脚本要求至少保留 N 个瞬发
- **THEN** 黑魔阻断会造成缺口的贪心消费；若三连将溢出且不会突破显式下限，仍可按既有 `WillCap` 规则处理

#### Scenario: 恢复晚于需求
- **WHEN** 第 8 秒有一段必须用瞬发的移动，只有第 30 秒以后才有停手恢复
- **THEN** 后一窗口的恢复不能抵扣第 8 秒的资源缺口，同一份恢复不能重复计入多个窗口

#### Scenario: 短计划与随机先验出现缺口
- **WHEN** 短期移动计划只覆盖 15s，随机先验覆盖 20s 且其尾部需求高于计划，当前瞬发不足以覆盖二者合并后的需求
- **THEN** 合并需求取两者重叠部分的 `max` 并保留未覆盖尾段的未知；黑魔不得只读计划、不得把两者相加，也不得放松保守

#### Scenario: 覆盖不充分时不放松
- **WHEN** 只有随机先验但 `StochasticWindowHorizonMs` 未由来源填充，或只有不完整来源，且无脚本租约
- **THEN** 黑魔按未知处理该窗口，保持既有保守阻断，不以缺省 0 或无限窗口放宽

#### Scenario: 预报缺失时的回退
- **WHEN** `HasStochasticPrior` 为假且无有效移动计划或脚本租约
- **THEN** 黑魔保持既有保守阻断行为，不因预报字段缺省而放宽贪心消费

#### Scenario: 终战与停手例外
- **WHEN** 战斗进入终战收尾窗口或停手迫近，且没有冲突的显式下限
- **THEN** 黑魔按既有终战/停手例外放行瞬发消费，不因保留需求继续阻断；三连仍可按 `WillCap` 防溢出

### Requirement: 提交状态仅在获选且请求接受后更新，效果经观察确认
黑魔法师 SHALL 把决策求值、提交状态更新与效果确认分离：在 resolver、候选构建或纯前瞻回调内 SHALL NOT 仅凭自身返回 `Execute` 就写入切态宽限、回蓝/灵极心待生效状态、一次性请求清除或移动承诺。当前候选未获选前的下一发停步提示 SHALL 只由纯前瞻 `WithOutlook` 表达（每次有效决策至多一次、纯计划、首版最长 500ms、不是预测视野、不产生动作、不回写已完成求解；排队窗关闭时仍可更新该预告），已受理的既有承诺仍按原语义有效；候选若带后续计划，仅在该候选被受理时替代。只有游戏受理请求且已记账后，宿主才通知 `accepted` 一次并由职业建立待确认状态；职业 SHALL NOT 自行调用宿主受理函数。仅当执行历史或量谱/状态观测到 `Confirmed` 且证据为 `Cast`、`ActionEffect` 或对应状态变化时，才视为效果确认；`Rejected`、`TimedOut` 或 `Cancelled` 的尝试 SHALL 清除对应待生效状态，且不得在后续帧继续压制正常决策。多候选时 SHALL 满足：单个普通 Resolver、同 lane、一次纯回调最多 3 项；仅正式目标解析前的预检可跳过已知环境冲突（已知读条放不下、预览目标超距、将转入禁弧、路径/落点明确不安全）；候选预览不得切目标、消耗请求或推进职业状态；进入正式解析后失败即止，`AnimationLock`、`GcdNotReady`、`InsufficientResource`、用户禁令、关窗、待确认与时序等待不回退；只有获选且被受理的候选才更新提交状态。候选（`WithCandidates`）与纯前瞻（`WithOutlook`）属可选新能力：当前契约支持 `[1,2]`，协作版拟支持 `[1,3]`，仅显式声明能力的 v3 包启用；旧包保持原回调。

#### Scenario: 候选获选但请求被拒绝
- **WHEN** `Transpose` 被选为首候选，但最终校验或游戏请求拒绝该动作
- **THEN** 黑魔不写入切态宽限、不消费对应一次性请求；下一帧仍按未切态重新决策

#### Scenario: 已接受但量谱尚未刷新
- **WHEN** `Transpose` 被接受进入待确认，但当前帧量谱仍短暂显示旧属性
- **THEN** 黑魔将其视为“已接受待生效”而非“效果已确认”；待观测到 `ActionEffect` 或量谱变化后才确认

#### Scenario: 首候选被预检跳过
- **WHEN** 候选 #1 因已知环境冲突在预检阶段被跳过，候选 #2 获选并被接受
- **THEN** 仅候选 #2 更新提交状态；候选 #1 不产生任何状态副作用

#### Scenario: 获选后请求失败或超时不回退
- **WHEN** 候选 #1 已获选，但最终校验或游戏请求失败，或受理后进入 `TimedOut`
- **THEN** 黑魔结束本帧决策，不评估或提交候选 #2；未受理则不建立待生效状态，受理后超时则清理对应待生效状态

#### Scenario: 资源不足不触发候选回退
- **WHEN** 候选 #1 因 `InsufficientResource` 不可用
- **THEN** 黑魔不通过候选路径回退到候选 #2

#### Scenario: 未获选前只更新纯前瞻
- **WHEN** 当前帧仍处于普通候选选择阶段，下一发读条偏好已可计算
- **THEN** 黑魔只经 `WithOutlook` 输出纯计划供 P11 与下次 P5 预告停步，不写 tracker、租约、承诺或待生效状态；受理后才由 `accepted` 更新

### Requirement: 瞬发储备沿用 P95 距离与 CVaR-20%，超出已知视界不臆造
黑魔法师 SHALL 继续使用现有 `HasStochasticPrior`、`StochasticMoveDemandCvarGcds`（CVaR-20%）、`ExpectedInstantDemandMeanGcds` 与 `StochasticCvarAlpha` 的储备公式，并把 `StochasticMoveDistanceP95Yalms` 按同一移速与 GCD 口径换算后的瞬发需求与 CVaR/均值需求在重叠窗口取 `max`（不得把 P95 距离与 CVaR/均值相加）；结果受 `StochasticMaxReserveInstants` 与当前 `StochasticWindowHorizonMs` 约束。`StochasticWindowHorizonMs` 未由来源填充或无效时 SHALL 按未知处理（不得以 `long.MaxValue` 或 0 当作无限/零覆盖），仅当来源明确赋值并覆盖目标窗口后才可据此预留或放松。预报缺失、无效或超出视界时 SHALL 按未知处理，不额外预留，不臆造 5–60s 分布；现有 20s 驻留先验仅按其原语义用于黑魔纹与魔纹移步，30s 或更长的双点驻留/瞬发保证不得作为默认行为。显式脚本租约与保留命令 SHALL 保持本轴优先与下限约束。

#### Scenario: P95 距离高于 CVaR 需求
- **WHEN** 先验有效、P95 距离换算需要 2 个瞬发而 CVaR-20% 仅对应 1 个瞬发，且上限为 4
- **THEN** 储备取 2（取 `max` 而不相加），并在上限内使用

#### Scenario: 停手超出随机先验视界
- **WHEN** 下一次停手在 45s 后或未知，而 `StochasticWindowHorizonMs` 只覆盖 15s
- **THEN** 黑魔不因 45s 后的停手额外预留；只按 15s 内已知需求行动

#### Scenario: 随机窗口字段未由来源填充
- **WHEN** 生产路径未给 `StochasticWindowHorizonMs` 赋值（当前实现为 0），或读取方无法由来源证明覆盖窗口
- **THEN** 黑魔按未知处理，不把 0 或 `long.MaxValue` 当作零覆盖/无限覆盖，也不据此预留或放松保守；在来源补写该窗口前，自动预留与放松不得依赖该字段

#### Scenario: 显式职业轴租约优先
- **WHEN** 职业时间轴显式要求保留至少 3 个瞬发并暂缓黑魔纹 22s（如 FRU P1 脚本）
- **THEN** 预报与自动储备不得把保留量降到 3 以下，也不得提前释放被暂缓的黑魔纹

#### Scenario: 先验字段缺失或无效
- **WHEN** `HasStochasticPrior` 为假，或 P95 距离/CVaR-20%/均值不可用
- **THEN** 黑魔回退到既有确定性储备行为，不把缺省 0 当成“无需保留”来放宽约束

### Requirement: 普通窗口只做离线续演，终战例外不扩大
黑魔法师 SHALL 保持既有终战与停手搜索的触发范围，不在普通战斗窗口运行多分支搜索。普通窗口的首步比较 SHALL 仅在离线使用相同输入、相同后续优先级和共同结算时刻，评估窗口后的资源与回场代价。对照不完整、排序不稳或平局时保留原策略。双点驻留另行显式实验，不得突破安全或脚本下限。

#### Scenario: 实验默认关闭
- **WHEN** 实验开关未开启，且当前不在 `WindowRemainingMs <= EndgameSearchMaxGcds * GcdMs` 的终战/停手窗口内
- **THEN** 黑魔不触发新搜索，行为与基线一致

#### Scenario: 窗口内领先但后续缺瞬发
- **WHEN** 同一场景的甲首步在短窗口领先 150，随后因移动少打 300，乙的资源和团队任务均合法且延长一轮后仍领先
- **THEN** 离线比较判乙更好，不把短窗口末当成终战，也不自动改变线上行为

#### Scenario: 顺序和截断不能偏袒先评估的候选
- **WHEN** 调换候选枚举顺序，或任一分支在共同结算时刻前耗尽预算、缺少后续输入
- **THEN** 完整比较排序不因枚举顺序改变；缺少完整对照时不得选出先完成者，保留原规则并报告未验证

#### Scenario: 原有脚本仍负责团队任务
- **WHEN** FRU 黑魔脚本在切阶段后要求冰晶转火、以太步队友偏好、移纹窗口及队位减伤
- **THEN** 仅改变自动储备不会吞掉上述指令，不提前结束有效租约，也不重复派发减伤

#### Scenario: 双点评估缺少证据
- **WHEN** 显式开启双点驻留评估，但驻留概率或停手预报未知/不足
- **THEN** 黑魔不新开或延迟黑魔纹，退回现有门控

#### Scenario: 安全否决优先于实验
- **WHEN** 任一实验开启，而宿主给出 `MaxCastTimeMs` 不足、`HoldCasts` 或人工移动覆盖
- **THEN** 实验输出不得绕过该安全约束，仍按否决执行
