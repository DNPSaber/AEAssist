# 统一战斗协作设计：谁知道什么，何时可以据此行动

**状态：已实现并归档（S2 全量迁移完成后，任务 22/22 完成；最终验收读数与证据见 [任务与门禁](tasks.md)）。** 本文基于 `5d4c7085cb59d2112c89dc5fe6d3f4d5b8762997` 重新审计，替代 `4f4ce804` 的初稿；文中 §2 及标注“现状/基线”的内容为设计期基线事实，§3 起其余为实现采纳的目标规则，不再作为未实施的提案。源码锚点相对仓库根；文中的合成算例不是副本实测值。需求见 [提案](proposal.md)，职业与内容包分别见 [职业试点](job-pilots.md)、[内容包迁移](content-packs.md)，执行顺序见 [任务与门禁](tasks.md)。

**本轮决策。** 先确认机制输入和决策分支被测到，再谈输出收益。优先修正纯驻留预算、起步锁存和同源凝视判定。黑魔普通窗口只做离线续演；武士优先使用已就绪的瞬发回返。内容索引只负责发现与绑定，不能替用户选轴；S2 全量迁移后索引只登记 `bundle` 包根条目，运行时候选仅来自官方包 `Packs/_official`。下文区分源码事实、待复现风险和目标规则，不能用规划通过替代实测。

## 1. 先确定要优化的选择

假设玩家还在走，下一发读条 1,300ms，距最迟出发还有 1,000ms。仅看读条长度会拒绝；直接加 400ms 滑步又可能误放，因为动作还要等排队生效，角色也未停稳。此时需分别回答三个问题：

1. **这一帧有权请求吗？** 手操、禁动、强制转向、窗口与真实速度由宿主裁决。不能拿未来走位方案证明现在已停下。
2. **本次选什么？** ACR 知道可替代技能和资源代价。宿主可以排除一个明确不适用的候选，但不能替作者重排技能或重跑有副作用的回调。
3. **接下来为谁让路？** 机制给出截止时刻与路径；职业给出预计起手和可推迟范围。路径变化可使职业意图失效，职业偏好不能使已知危险失效。

比较方案采用分层准则而非伤害统一打分：首先满足用户控制权、硬机制、目标合法性和唯一提交；其次保护已接受的排队/引导以及必须履行的团队任务，紧急逃生可打断；再比较预计损失的有效 GCD、资源与身位；最后在同等可行方案中减少行走、转向和既有路径变化。没有安全解时保留应急避险和不可避免诊断，不以空预报或高收益把无解改写成安全。

| 初稿主张 | 本版决策 | 可以推翻本决策的证据 |
|---|---|---|
| 把 P11 整体搬到 P5 提交后 | P5 只做当前约束判定，P11 保留最终执行 | 能证明 P10 战斗锚点、手操和异常释放不丢，且搬迁比只读预判更好 |
| 只在 GCD 等大事件重算 | 刷新与抢占分开，维持保鲜 | 新鲜度证明及连续运动回放通过，不靠伪造时间戳 |
| `ValidateLive` 拒绝后再换动作 | 正式解析前过滤，正式提交路径绝不重试 | 本变更不开放请求后回退 |
| 441 个脚本都给出精确 6 秒预报 | 6 秒、60 秒是查询上限，覆盖由来源逐段声明 | 有完整标注和独立回放能证明某段确实覆盖 |
| 一次换 ABI、编写 v5 后转 C# | 旧入口保留；v4 加可选注解；物理迁移已随 S2 全量完成（旧根删除、无回退） | 二进制、编辑、分发和行为等价均有证据后另议旧入口退场 |

## 2. 从生产路径反查，而不是按目录推断

### 2.1 一个 Update 的读写关系

| 顺序 | 当前生产行为及依据 | 设计含义 |
|---|---|---|
| P3 → P5 | `src/AEAssist4/Config/UpdatePriorities.cs:11-23`；`src/AEAssist4/Modules/CombatRoutine/Scheduling/CombatRoutineService.cs:993-1053`：先处理输入和 UI，再尝试发布；失败会撤销若干请求 | 不能只在成功采样后才处理热键或作废旧帧 |
| 阶段 → 预报读取 | `src/AEAssist4/Modules/CombatRoutine/Timeline/TimelineInterpreter.cs:468-526,627-656`；`src/AEAssist4/Modules/CombatRoutine/Scheduling/TimelineSessionCoordinator.cs:290-301,455-469`：预推进复用阶段，HP 观测与预报发布在后置 Tick | `CombatRoutineService.cs:1252-1274` 虽然提前读取预报，读到的不一定是本次 HP 样本。切阶段时可能出现新阶段配旧倒计时 |
| 感知 → 选敌 → 消费 | `src/AEAssist4/Modules/Mechanics/EncounterPerceptionPipeline.cs:304-354` 已按会话和采样时刻复用感知；`src/AEAssist4/Modules/CombatRoutine/Scheduling/CombatRoutineService.cs:1286-1405` 已有选前外部轮询、选后复用和本帧排队提示 | 不是全管线慢一帧。选前已知的禁打与优先目标不应再跑一遍脚本，选后才知道的射程不能反向改写已派发的指令 |
| 运动与轴 | `src/AEAssist4/Modules/CombatRoutine/Scheduling/CombatRoutineService.cs:1527-1532,1596-1616,2308-2354`：检查上次本地驱动、当帧 micro 及承诺，之后才 Tick；`src/AEAssist4/Modules/CombatRoutine/Scheduling/TimelineSessionCoordinator.cs:779-798` 此时才发布选敌覆写 | 策略晚于选敌和运动未实际停稳是两个问题。把 Tick 整体挪到选敌前会改变旧回调看到的目标 |
| 调度与结算 | `src/AEAssist4/Modules/CombatRoutine/Scheduling/CombatScheduler.cs:858-926,1947-1974`：结算、过期、窗口、生命周期、选择、提交；`src/AEAssist4/Modules/CombatRoutine/Scheduling/ResolverLaneRunner.cs:55-103` 已能略过禁用、读条受限的意图 | 缺的是同一职业规则内部备选和安全的纯预检，不是再加一条调度管线 |
| 请求后 → P10 → P11 | `src/AEAssist4/Modules/CombatRoutine/Scheduling/CombatRoutineService.cs:1733-1748` 发布引导和排队冻结；`src/AEAssist4/Modules/Movement/MovementService.cs:244-287,297-335` 还读取流程锚点、战斗接敌、射程反馈、Navex、转场和外部面向 | 执行晚于提交是必要的：最终运动必须知道刚刚接受的动作。P11 也不是只服务脱战场景 |

**反例与验证缺口。** `test/AEAssist4.CombatRoutine.Tests/TargetSelector/TargetPipelineFastSwitchTests.cs:532-639,832-941` 已约束感知顺序和单次轮询；`test/AEAssist4.CombatRoutine.Tests/Hosting/MovementClosedLoopPipelineTests.cs:516-555,1014-1025` 的 M7 证明给定预报能透传，不证明持久解释器在同帧算出新预报。必须用同一解释器逐帧注入血量、穿阈值、转阶段、回满和团灭；断言每个消费者看到的阶段代次和剩余时间。

### 2.2 现有能力与真正缺口

| 已有能力 | 未解决的问题 |
|---|---|
| `src/AEAssist4/Modules/Mechanics/CompositeWorldHintsProvider.cs:127-203` 优先内置独占，补齐停手窗，否则走外部；`src/AEAssist4/Modules/Mechanics/MechanicsWorldHintsChannel.cs:68-106,136-159` 发布提示并提供几何探针 | 没有探针时旧布尔接口可能放行；这不等同于获得允许新自动位移的肯定证据。不能把多源融合实现成再读一遍 BMR |
| `src/AEAssist4/Modules/CombatRoutine/Scheduling/IncomingDamageMitigation.cs:89-168,222-240,421-510` 已消费读条、全局/阶段事件并区分团伤和死刑 | 预报需要对作者提供一致的时间和受影响对象，不应另起减伤请求、覆盖职业轴已有的确认与重试 |
| `src/AEAssist4.Mechanics/Solver/HybridAvoidanceSolver.MultiBranch.cs:491-596` 对至多 8 个分支计算移动概率、P95 距离、最坏 20% 质量的瞬发需求均值；`src/AEAssist4/Modules/Mechanics/MechanicsSolverHintsAdapter.cs:308-373` 已把求解结果与可选外部先验合并 | 缺少跨时间窗的身份、覆盖与联合分布；不能由上下文某字段没填推断整条路径没算概率。`test/AEAssist4.CombatRoutine.Tests/Mechanics/IntentCommitmentP1BTests.cs:405-475` 已验证 FRU 短期先验 |
| `src/AEAssist4.Mechanics/Solver/HybridAvoidanceSolver.cs:315-355,949-1053` 已区分硬余量、额外余量与四态；有限死线下 R2 可能归零，无死线软移动则可为无穷 | 不是每次移动都多走 1 码。要记录路径耗时、硬截止、额外留白、读条和 `ImmediateMove`，只改变有可行读条解的分支 |
| `src/AEAssist4/Modules/Mechanics/CombatObjectiveBuilder.cs:683-699,741-754` 已调用最小转角并合并多种锁向；`src/AEAssist4/Modules/Mechanics/Actuation/WorldHintsAndEdgeLogSystem.cs:475-481` 下发总禁令 | 需要按原因和实际动作评估自动转向，不是把未调用的斜视函数接上就完成。解算与提交必须看同一个有效弧集 |
| `src/AEAssist4/Modules/CombatRoutine/Scheduling/CombatScheduler.cs:1996-2009,2348-2366` 记录预约位移与任意近期位移；`src/AEAssist4/Modules/Mechanics/TacticalActuationBridge.cs:375-409` 在追踪偏差**或**近期位移时压制输出型疾跑 | 修复偏差不意味着应解除疾跑去重。需要关联实际落点与动作，不是假设提交就已经到达 |

## 3. 目标时序：只允许已产生的事实向后传递

```text
P3 action events
  --> P5 update scope / sample / run reset
      --> phase + HP --> perception --> early policy --> target
      --> guard + current motion facts --> forecast + limits
      --> legacy timeline --> settle / window / lifecycle
      --> one selected source --> preview --> final gate --> request?
      --> accepted attempt / freeze / next preference
  --> P10 duty context + macro intent
  --> P11 manual / transit / safety / cast / approach / macro --> actuator
              |                                                    |
              +------- next sample observes actual motion <--------+
```

### 3.1 每份数据只有一个发布者

- **身份与时钟。** `src/AEAssist4.CombatRoutine.Contracts/CombatFrame/HeaderAndSnapshots.cs:5-13` 的 `SamplerGeneration` 是采样配置代次，`SampledAtMs` 是毫秒，两者都不是 Update 编号。由框架派发前分配内部 `UpdateSeq`，经同一更新作用域传给 P5/P10/P11；即便 P5 未执行，旧槽也不匹配。重入不再开配额。调度以宿主单调毫秒计，轴事件以阶段相对毫秒描述；几何秒只在边界转换，不把不同原点的数直接比较。
- **阶段同步。** 基于现有预推进缓存增加 UpdateSeq，先判断会话/开战/重置和暂停，再处理当前阶段感知器、转移及 HP 观测。一次发布 `(run, transitionCount, phaseId, forecast)`；后置 Tick 只消费已推进状态，禁止重复喂同批事件、重复执行入段监听或先把共享预报清空。阶段变化清旧作用域租约和旧请求，再允许新阶段 offset=0；没有图或失效时发布显式未知，不能沿用上一场。
- **早期策略不是任意脚本。** 新增可选的静态阶段策略声明，输入仅限阶段、时间窗、槽位、感知到的对象；输出仅限目标偏好、禁止自动选敌、可撤销预站位。装载期拒绝引用选后目标、职业事实、命令、热键、设置写入或任意运行期回调的早期声明。遇到手锁、禁打、不可选，策略让权。旧 `RequestTarget`、命令、减伤、`.Confirm` 保留旧时点，本次选敌已过就从下次有效选敌起作用，不启动第二轮。后置读到的事实以最近已发布值为准。
- **选前与选后。** 同帧感知发布禁打、硬锁向、优先目标；不把 `LatestOutput` 的上帧空间结果当作新目标的安全证明。外部非独占最多轮询一次；内置接管后改用本次内置结果，切换时清另一方残留。选后以新目标计算距离、身位和落点；有目标替换时作废不再适用的局部预测。
- **提交前。** 只读评估实测移动、上一轮实际驱动、微运动、强制位移、手动输入与有效承诺，不推进运动 FSM、不发 Navex、不重复求解。预计即将读条只是请求减速；正在移动按现有 StopFlush 保护，最早在可证实的合法窗口提交。提交后才把实际排队、引导和接受的职业偏好交给 P11。P11 不重选技能；新危险优先于冻结，并进入现有取消与结算路径。

**框架边界。** `src/AEAssist4/App.cs:118-154,210-213` 缓存有序服务，单个服务抛错也会继续派发。拟在这一次派发外层开闭更新作用域，入口先使发布槽无效，只有写完才标记有效；用 `finally` 封口。模拟环境走同一边界。不能只靠 P5 成功时自增，否则 P5 跳过而 P11 仍执行时读到旧请求。

**为什么不拆开执行同一个脚本回调？** `src/AEAssist4/Modules/CombatRoutine/Scheduling/TimelineSessionCoordinator.cs:426-436` 读取上次 OnUpdate 发布的事实；`src/AEAssist4/Modules/CombatRoutine/Scheduling/PriorityRequestFacade.cs:105-114` 在请求入队时冻结目标。`src/AEAssist4/Modules/CombatRoutine/Scheduling/CombatRoutineService.cs:1493-1507,1596-1606` 还要等机制抑制结果才能决定本次是否暂停。故同时读事实并发命令的旧回调整体留在原时点，不提取其部分副作用。反例：选前 A、选后 B，回调引用“当前目标”只能冻结 B；若本帧进入停手则不得排入该请求。阶段同步不等于提前派发。

### 3.2 权限与失败矩阵

| 状态 | P5 新请求 | 运动、清理和恢复 |
|---|---|---|
| 正常战斗、有 ACR | 保留现有抢占次序，只有普通 Resolver 可用新候选 | P11 合并 P10 与当前微运动，运动关闭时不接管 |
| 手动移动或手锁目标 | 不把自动建议当作手动授权，禁自动反向纠正；游戏原生手操不计插件请求 | 延续手动接管与迟滞，释放后按实测重算 |
| 暂停或无 ACR | 不运行普通职业候选；只保留现有门控明确允许的机关技、必要疾跑。先收集再决定，同到期先机关技再必要疾跑，硬截止更早者优先 | 不等于关闭避险。用当前禁动、热病、占用、读条和动画锁复核，不扩大直发资格 |
| 停止、已禁用、受禁令或禁用的 PvP | 不新增战斗请求，清未提交提议；继续允许的结算与诊断 | 不用旧职业偏好驱动；独立流程按自身开关和控制权运行，不能借流程恢复战斗提交 |
| 死亡、切区、占用、会话更换 | 禁发，撤销旧代计划、待落点关联及冻结；迟到事件不重开终态 | 释放本地驱动；新会话不得沿用旧目标或轨迹 |
| 采样失败或消费者异常 | 输入仍处理，未完成的发布不可见；已发请求不再发，不推测其失败 | 当前战斗微运动作废；脱战短缺帧沿用现有去跳跃/重算的短暂保留策略；下一帧从真实状态恢复 |

当前旁路见 `src/AEAssist4/Modules/Mechanics/Actuation/SprintReservationSystem.cs:103-107`、`src/AEAssist4/Modules/CombatRoutine/Scheduling/CombatRoutineService.Execution.cs:127-251`；缺帧行为见 `src/AEAssist4/Modules/DutyFlow/DutyFlowService.cs:857-878`。**配额范围**是 P5 战斗执行及上述旁路，不声称拦截玩家、其他插件或所有进程内调用。配额在原生请求前占用，失败、异常、回调重入也不返还；直发记独立结果，不伪造包侧 attempt。运动的“一次”指每 Update 一次最终仲裁，不是把走路、面向和释放硬合成一个原生调用。

**范围外仍有直接调用。** `src/AEAssist4/Modules/DutyFlow/DutyFlowService.cs:970-1018` 有明确排除战斗的宏观疾跑；`src/AEAssist4/Modules/DutyFlow/DutyFlowPortAdapters.cs:294-304` 有流程消耗品入口。它们不是候选，也不能被战斗回调间接调用。进退战边界另验同一更新中 P5 已尝试时 P10 延后冲突的疾跑/消耗品，返回等待而非伪造成功。这里只共享请求占用信息，不把 DutyFlow 决策塞进战斗循环。

## 4. 预报是有覆盖范围的查询，不是全局黑板

### 4.1 输入、时间和冲突

| 来源 | 可提供的证据 | 不能推出的结论 |
|---|---|---|
| 当前帧目标、状态、读条、场地与同步护栏 | 当下禁止条件，已知几何在有效段的安全或冲突 | 未来没有新危险 |
| 已接受的轨迹、未来波次、攻略站位 | 必须撤离的截止与步行代价；软预站位独立标记 | 软目标是必须出发的死线；旧计划仍适合已变更地形 |
| v4 阶段事件、停手段、HP 退场边 | 指定阶段的事实与短期外推；HP 受样本、目标和时间门约束 | 每次不可选中等同终战；取消 8 秒上限即可获得可信 60 秒 ETA |
| `forecast` v1、有联合定义的分支 | 特定位置/攻略/队伍槽位的中期需求，供保留与择机 | 可覆盖现场危险，或未点名成员必然同样移动 |
| 外部世界提示 | 遵守现有接管关系，对外部明确报告的分区提供限制 | 空提示代表肯定安全；不可获得的几何可自动放行新位移 |

复用 `src/AEAssist4/Modules/CombatRoutine/Timeline/TimelineDowntimeForecaster.cs:58-134,353-418` 的有效边、斜率与限幅。`combatAt - CombatElapsedMs`、`phaseAt - PhaseElapsedMs` 分别得到相对现在的偏移，再加本次 `SampledAtMs` 得到绝对宿主时刻。相对时间未建立则未知。所有区间为 `[start,end)`；已在窗中返回剩余到起点为 0，结束时退出；持续时间未知不得假设延续 60 秒。停手、目标无敌、全局行动锁、战斗结束保持不同语义。

事件键为 `(dutyKey, run, phaseVisit, eventId, occurrence, kind, affectedSubject)`。同一命中跨源优先显式事件绑定，其次仅在同目标、同一次施法、动作或别名与命中窗口唯一匹配时合并。多段按 hit 序号保留，不以 ActionId 去重；模糊关联保留独立证据并标未知相关性，不累计两份相同预算。实测取消撤销对应预测，不能删掉独立危险。冲突时现场禁令取并集，可行区间取交集；同一事实以新实测替换推断，长期偏好不能放宽硬限制。减伤沿用既有通道的接管与去重，预报只读，不负责提交。

**区分字段存在和数据可用。** `src/AEAssist4.CombatRoutine.Contracts/CombatFrame/CasterMobilityHints.cs:71-92` 声明了随机窗长度和 20 秒驻留概率；`src/AEAssist4/Modules/Mechanics/MechanicsSolverHintsAdapter.cs:347-373` 发布了概率但未填随机窗长度。`acr/src/AEAssist.ACR.BlackMageAI/BlackMageTracker.cs:989-1023` 在无移动计划且已知停手起止时，把非正视界当成无限，可能把远期停手的被动恢复提前抵扣近期需求。

例：需在第 8 秒使用瞬发，第 30–50 秒才停手，即使两者都在 60 秒总视野内，后者也不能为前者付费。B07 要从参与计算的分支有效区间求出共同可证视界，经异步结果和提示原样透传；无法证明则为未知。按需求截止逐段核算，只计截止前确实能恢复且未溢出的资源，同一段恢复只能计一次。20 秒字段的名称与注释不是实际连续 20 秒几何覆盖的证据。

### 4.2 可选注解与内部模型

保留 `.encounter.json` v4 及其 `TimelineScheduleHash`。独立 `<slug>.forecast.json` v1 不进入原 schedule 哈希，不作为轴候选。它位于官方内容包 `Packs/_official/timeline/` 内与副本轴同目录同名的伴随文件（索引可选 `role=forecast` 条目）；当前运行时只读同目录伴随文件，实际绑定必须通过官方包来源、`dutyKey` 映射、`encounterId`、`encounterHash` 和阶段校验，不扫描旧目录或第三方仓库。例为**合成夹具**，不表示某场战斗有这个事件：

```json
{
  "schemaVersion": 1, "dutyKey": "fixture", "encounterId": "fixture",
  "encounterHash": "0123456789abcdef",
  "coverage": [{"phaseId":"p1","kind":"move","slots":["D4"],"startMs":0,"endMs":24000}],
  "windows": [{"id":"cross","phaseId":"p1","kind":"move","slots":["D4"],
    "startMs":16000,"endMs":21000,"deadlineMs":19000,"distanceYalms":8,"continuous":true}]
}
```

- 装载时校验非空稳定 ID、同阶段唯一窗口 ID、已声明阶段/位置、有限非负数、`start < end`、`start ≤ deadline < end`，未知版本和字段拒绝。槽位不得为空，`["*"]` 代表全员；可选 `strategyId` 不匹配则不适用。`coverage` 只保证相应**计划需求**已标注，不代表几何安全。未声明覆盖的单个有效窗口仍能提供正向需求，窗口外未知。
- v1 只新增 `move`（最晚起步、距离、是否连续）、`disengage`（按目标碰撞圈边缘计算的 `minRangeYalms`、`maxRangeYalms` 及 `targetKey`）、`station`（`anchorKey` 和可停留区间）。后两者也必填示例的公共字段 `id/phaseId/kind/slots/startMs/endMs`；范围上下界有序，目标/锚点不可解析则未知。控制、伤害、身位和停手直接投影现有来源，禁止从伤害事件凭空生成个人走位。v1 不接受独立概率推算联合分支。
- 注解缺失按旧轴运行；格式错误、哈希不符或歧义隔离整个注解，记录来源和原因，不让上一代注解黏在新轴上。热替换在更新边界发布只读快照，注解变化有独立内容修订。入口、覆盖优先级和安装失败处理详见 [内容包迁移](content-packs.md)。
- 宿主按会话预分配；建议首版每帧投影至多 64 个窗口，每组最多 8 个现场分支。按硬限制、最近截止、稳定事件键排序；溢出标记受影响分区 `Truncated`，撤销该区肯定放行与乐观规划，绝不截断原护栏输入。预排序和校验在加载期做，运行期按当前阶段取有界窗口，不承诺任意输入为 O(1)。

### 4.3 查询与缓存

`EncounterForecastView` 是回调栈上的只读视图。每个分区区分 `Known/Unknown/Truncated`，单次查询返回 `Allowed/Blocked/Unknown` 和证据期限。`CanHardcastAt` 表示已知限制下是否可完成必要静止，不替代提交许可；`IsTargetableAt` 必须带目标。短期几何查询最多看 6 秒，超过来源实际覆盖返回未知；计划查询最多看 60 秒。5–6 秒重叠带依事件键合并，不按时间硬切两套结果。

缓存仅保存标量：`内容修订 + run/phaseVisit + 目标身份 + 攻略/槽位 + 资源状态 + nextWakeAtMs`。窗口进入预算、到期、CD 恢复或预报失效中的最早时刻唤醒；不用每帧倒计时参与哈希。例：31 秒后移动，预算 30 秒，即使没有事件也要在 1 秒后重算。阶段重入即便 ID 相同也换代。场地或目标变化只作废相关投影；换包、团灭或时钟回退清空会话缓存。

## 5. 合作接口与提交事务

### 5.1 加法接入

现状：`src/AEAssist4.CombatRoutine.Contracts/Identity/PackageIdentity.cs:66-72` 是 `[1,2]`；`src/AEAssist4/Modules/CombatRoutine/Rotation/RotationCandidateValidator.cs:53-61` 会拒绝不受支持的版本。旧加载规格与此有偏差，本次只在增量中校正。拟将 `Current` 提至 3，`MinSupported` 保持 1；仓库清单检查和 DLL 校验同口径。新功能包须声明 v3，旧宿主明确拒绝 v3；新宿主对未注册新能力的 v1/v2/v3 包仍走原回调。发布顺序为宿主先行，保留旧包用于回滚。

特别注意 `src/AEAssist4/Modules/CombatRoutine/Rotation/RotationCandidateValidator.cs:21-41` **解析命名参数，缺省按 v1**，并非简单读取特性类的属性初值。旧测试程序集缺特性的兼容路径不扩展为新能力授权。v3 需显式声明，不能仅凭加载到了新 Contracts 就调用新回调。

以下为 **拟议接口形状**，不是已可编译的 SDK 示例：

```text
Rotation.WithCandidates(lane, name, build, accepted)   // 附加到同键已有 Resolver
build(ICombatFrame, in DecisionView, ref CandidateWriter) -> void
accepted(in AcceptedCandidate) -> void
DecisionView = { Forecast, Constraints, SettingsRead, InvocationKey }
Candidate = { LocalId, ActionIntent, Plan }
AcceptedCandidate = { LocalId, AttemptId, ActualId, FrozenTarget, SubmittedAtMs }
```

`Rotation.Resolver` 原有非空处理函数、键顺序及五态结果不变（`src/AEAssist4.CombatRoutine.Contracts/Rotation/Rotation.cs:33-63`）。附加声明只许已有普通 Gcd/Ogcd 键，每键一次，重复、悬空、错误 lane、空回调在冻结时拒绝。仅对原本产出 Execute/NoDecision 的键选择候选路径；需 `StopLane`、`StopForFrame`、`PlanRequest` 的逻辑继续由原有独立键表达。一次调用只走一种处理函数。对照期只在隔离回放中比较完整新旧职业；线上只记录纯预检，不并行执行两个有副作用的 resolver。

`PackageRotationProxy` 通过 `PackageInvocationRegistry` 绑定所有者、计数、异常隔离、卸载排空，见 `src/AEAssist4/Modules/CombatRoutine/Rotation/PackageRotationProxy.cs:151-183`、`src/AEAssist4/Modules/CombatRoutine/Rotation/PackageInvocationRegistry.cs:128-169`。**不要**将 `ref struct` 放入现有泛型 `TState` 元组或 `CombatFrame` 字段。注册表传通常的宿主缓冲区引用与索引，静态调用桥在栈内构造视图与 writer；复用 `FrameView`，不得装箱整帧。writer 用预分配槽保存可能含字符串的 `ActionIntent`，不可 `stackalloc` 含托管引用的结构；返回前清理未选引用，回调结束不保留 Span。后台只复制几何、时间、枚举和 ID，不传包委托、服务、帧或 ALC 对象。

| 意图内容 | 首版语义与旧能力映射 |
|---|---|
| 候选 0–3 项 | 本次调用局部唯一 ID，顺序即偏好；旧 `ResolverResult.Execute` 按现行单候选处理，不为旧包伪造备选 |
| `PlannedGcdStep` 0–8 步 | 动作、目标、相对起手/生效、读条和位置锁、射程、期望/备选身位、损失威力、重排代价、可推迟 GCD、爆发与插入拥塞。只报可信前缀，不把 4 步搜索填成 8 步；旧身位 ETA 不反推读条 |
| 位移报价 0–4 项 | 动作、对象/落点类型、可用窗口、最低保留充能、`FreeUtility/CheapUptime/ExpensiveBurst/SurvivalOnly`。只有授权、已就绪且路线安全才可选；生存必要性由机制裁决，报价不授予权限。收益相同时保留步行，其次较低代价、较早截止、稳定动作键 |
| 可选驻留偏好 | 锚点、半径、有效期和离开代价。只影响软目标；保留旧承诺、位移租约、逐步安全掩码、真北和姿态反馈。来源取同一包同一代的一种，不叠加重复预留 |

预测不应等到下一发技能才刷新：增加可选 `Rotation.WithOutlook`，在生命周期观察后、普通候选前每次有效决策更新至多一次，输出纯计划而非动作，可在排队窗关闭时更新未来停步提示。只在当前会话、目标、阶段、资源摘要匹配且未过期时可用；首版最长 500ms，沿用 `src/AEAssist4/Modules/CombatRoutine/Timeline/CasterMoveCommitmentChannel.cs:12-56` 的量级，不是预测视野。它可被 P11 和下次 P5 消费，不回写已经完成的求解。候选若带后续计划，仅在该候选受理时替代；抢占、改选或资源改变即撤销冲突部分。没有计划时走现有安全逻辑，不能凭空推断下一发瞬发。

**旧能力不是空白。** `src/AEAssist4/Modules/CombatRoutine/Scheduling/CombatRoutineService.cs:2757` 将接收器挂到包代理，`src/AEAssist4.CombatRoutine.Contracts/Callback/Contexts.cs:235-240` 经回调发布，`src/AEAssist4/Modules/CombatRoutine/Scheduling/MobilityLeaseChannel.cs:9-30` 接收。即使服务白名单不直接暴露通道，`acr/src/AEAssist.ACR.SamuraiAI/SamuraiPackageEntry.cs:68` 仍有发布路径。保留旧包的授予、撤销、到期及手动覆写，不由 v3 报价反向授予权限。旧身位步缺少精确起手、时长、射程时按未知处理，不映射成 0ms 瞬发或自动刹停；旧帧实现不新增必实现成员。

### 5.2 只在正式目标解析前选择一次

| 判据 | 处理 |
|---|---|
| 非普通循环、手动、Forced、High、Plan、减伤、机关技、预约位移、Pull 或 Always | 保持原优先级与独立语义，不进入候选路径 |
| `build` 无输出 | 等价于 `NoDecision`。异常丢弃整个缓冲并按既有异常分类；设置故障停用该轮转。超容量、重复 ID、跨 lane 或非法目录键整批拒绝并记录，不执行部分结果 |
| 同一候选已知读条放不下、预览目标超距、动作将转入禁弧、路径/落点明确不安全 | 可看下一项；三项均不适用则本帧不再选动作。预览只读帧索引和受控探针，不切目标、不写拒绝记忆、射程反馈、计划步数或资源 |
| 动画锁、窗口未开、待确认、资源不足、用户禁令、时序等待 | 不以备选绕过，停止本批并结束本帧新动作；保持原先正常等待诊断 |
| 安全前提不明 | 不能证明新自动位移或狭弧放行安全时禁用该优化；普通动作缺预览信息时交唯一正式校验，不把未知当拒绝理由去消耗低优先级资源 |
| 已进入 `Freeze`、替换后复核、`ValidateLive` 或 `Request` | 任何失败或延后都不改选；最终目标变化重新验证但不重定向。原生调用前耗用配额，返回 false 不生成 attempt |

原因不能直接以 `WindowUnavailable` 判断：`src/AEAssist4/Modules/CombatRoutine/Scheduling/CombatScheduler.cs:2177-2219,2248-2279` 中既可能是重入也可能是时机；`src/AEAssist4/Modules/CombatRoutine/Scheduling/CombatRoutineService.Execution.cs:945-1006` 的正式校验还会改变反馈。预检用独立封闭原因码，不循环调用正式提交函数。被跳过的首选如果是唯一超距证据，且没有可提交备选，允许宿主在整批结束后一次性发布当前目标的只读接敌需求，不能伪造已失败的游戏请求。

**读操作也要核实副作用。** `src/AEAssist4/Modules/CombatRoutine/Scheduling/CombatRoutineService.cs:103-104,259` 将视线拒绝记忆接到查询路径，`src/AEAssist4/Modules/CombatRoutine/Scheduling/CombatRoutineService.Execution.cs:945-978` 会更新射程反馈与拒绝记忆。候选视图只读已发布的实体、动作和可达性样本，不允许通过预检调用带记账的探针。`src/AEAssist4/Modules/CombatRoutine/Scheduling/FrameRangeCheckCache.cs:17-24` 以整帧头相等复用缓存；协作入口应按 UpdateSeq 清空或隔离，覆盖同毫秒内位置变化的用例。

**提交事务。** 请求受理后将 attempt 写入原账本，再通知 `accepted` 一次，随后投递原 `Submitted`；这是在 `src/AEAssist4/Modules/CombatRoutine/Scheduling/CombatScheduler.cs:2353-2399` 的记录与投递间增加关联，不新建账本。此时只允许写待确认请求与预测状态；命中、资源到账、位移完成由原有终态或下一次实测确定。通知异常不撤销已发请求、不重复通知，丢弃附带计划并由下一帧实测修正。拒绝、取消或超时按 attempt 释放预留；迟到回执不恢复旧计划。

**拒绝与确认并不对称。** `src/AEAssist4/Modules/CombatRoutine/Rotation/IRotationCallbackHost.cs:87` 的 `OnSubmissionFailed` 默认空实现；`src/AEAssist4/Modules/CombatRoutine/Scheduling/CombatScheduler.cs:2020-2029` 会调用它，也能当帧确认 `FireAndForget`。所以未受理不能依赖失败通知回滚，必须从未写入；受理只建立待证状态。账本 `Confirmed` 可以结束调度预留，但仅有请求凭据不能证明位移、资源到账或状态切换。对应世界事实由真实效果、状态或坐标建立，独立预期超时只清预测，不改写账本终态。

## 6. 安全与运动的具体算法

### 6.1 三个时间预算不能混用

**先算还能站多久，再算能读多长。** `src/AEAssist4.Mechanics/Solver/HybridAvoidanceSolver.cs:925-935,953-983` 的 `slackSec` 已扣折线行程和必要等待，非炮台未持有读条的有限死线分支却用 `deadline - now - budget`。两者不是同一含义。先让所有路径产出同源的纯驻留值，再评估 R2 和滑步；不能把旧 `TimeUntilMandatoryMoveSec` 直接加信用。统一转换成毫秒，安全余量向上取整、可用时长向下取整：

```text
travelMs = 1000 * max(0, validatedPathYalms - arrivalDeadbandYalms) / effectiveSpeedYps
exitMs   = max(snapshotCushionMs, exitMarginMs)
slackMs  = deadlineAtMs - sampledAtMs - travelMs - mandatoryWaitMs - exitMs
MaxStationaryMs = max(0, min(earliestValidSlackMs, safeDwellHereMs))
```

只扣必经且无法与当前驻留重叠的等待。若输入是求解后的净 `slack`，直接使用而不再扣行程、等待和退出余量。无有效速度、不可达、无解或已触发逃生时不得据此批准新读条；无期限的软偏好不制造硬截止。缺少某项时保留其他已知限制，未知不能扩大许可。负余量单独保留用于紧急程度判断。

**数值反例。** 判定还剩 3000ms，净路径 9y、速度 6y/s、必等 250ms、退出预算 450ms，实际只剩 `3000−1500−250−450=800ms`，不是 2550ms。即便能滑步 400ms，也放不下 1300ms 读条。移动决策与提交门要对这一例返回一致结论。

```text
startDelay     = max(0, expectedStart - now)      // 排队至真实起手，只计一次
available      = max(0, MaxStationaryMs - startDelay)
credit         = eligibleCast ? min(castMs, verifiedSlideMs) : 0
requiredStill  = max(castMs - credit, positionLockMs, requiredChannelMs)
fits           = startDelay <= MaxStationaryMs && requiredStill <= available
```

上述 `max` 只适用于从起手同时开始的限制；若动作另有读条后位置锁，使用各段**最晚结束偏移**。移动可用的普通瞬发不因 `fits` 失败自动被封；仍受动作禁令、强制面向、目标及动画锁校验。读条上限仅对可滑步动作等于 `available + credit`，再取外部硬上限的最小值。位置锁、引导和热病没有滑步信用。未知安全时长不凭空补滑步，按旧保守门控。`src/AEAssist4/Modules/CombatRoutine/Scheduling/ExecutionWindowGates.cs:61-107` 另查位置锁，所以不能将含滑步的 `MaxCastTimeMs` 再当纯站立预算传入。

回到开头算例：已停稳且信用 400ms，起手延迟 100ms 时恰好可行；延迟 101ms 就不可行。若有 1,200ms 位置锁，两种都不可行。`src/AEAssist4/Modules/Mechanics/MechanicsSolverHintsAdapter.cs:216-253` 现有驻留截断和 `HoldCasts` 必须同源改算；不能只放宽时间值却留下无条件封锁。有限死线的 R2 仅在已知下一发可行、允许等候且等待后路径仍可行时改为延迟；即时移动策略、强制脱离、越界、当前读条已来不及优先逃生。每帧重新评估，不固定等一个 GCD。

**旧包兼容反例。** `acr/src/AEAssist.ACR.NinjaAI/NinjaContext.cs:222-245` 同时读取 `MaxCastTimeMs` 与脚下停留来保护天地人 3200ms 定身。不可全局放宽旧字段：旧帧保留既有限制，另加纯驻留上限约束位置锁；v3 只对确认可滑步的实际动作计算专用信用。2900ms 纯驻留加 400ms 滑步可放行合适读条，不能据此允许 3200ms 定身。覆盖双字段齐全、仅旧字段、驻留未知三种输入。

#### 6.1.1 800ms 起步锁存与 StopFlush 分开

`src/AEAssist4/Modules/Movement/MovementArbiter.cs:82-91,1071-1107` 有读条导致移动饥饿的触发器（两次进入或累计 3.5s）和独立的停步保护。`src/AEAssist4/Modules/CombatRoutine/Scheduling/CombatRoutineService.cs:35,2277-2304` 在需要让运动起步且没有读条时可反复写 `now+800`，只有低优先级运动实际驱动时才维持后续锁存。它不是固定禁打 800ms，也不是单纯慢一帧。保留解除饥饿的目的，调整续期条件：

| 情况 | 起步锁存的目标行为 |
|---|---|
| 饥饿信号上升，仍有合法接敌/宏观移动需要 | 按会话、运动所属与这次请求建立一次 800ms 上限；同请求重复采样不得刷新截止 |
| 仍有移动需要，尚未观察到 P11 执行 | 给本次起步一次执行机会；不能因起步前速度恰为零立即取消，也不能凭旧计划认定已经停稳 |
| 已到达且驱动释放、请求撤销、目标失效、换代或手动接管 | 清相应自动锁存，不等待到期；若人仍在动，真实速度仍限制读条 |
| 到期或驱动无进展 | 解除该锁存并重评路径；同一持续信号不能重新武装，须新请求或饥饿解除后再次触发。到期不能绕过速度、排队冻结或硬危险 |
| 紧急逃生或可移动瞬发 | 前者立即让权给安全动作，后者不因普通起步锁存被拦截 |

StopFlush 是反方向的“让运动给读条让路”。其超时与冷却仍使用已有机制（`src/AEAssist4/Modules/Movement/MovementArbiter.cs:910-913`），不与 800ms 相加。只对当前可达、已解锁且预算足够的下一发读条提出预停；没有可信起手时保持接敌。记录 `owner/request/armedAt/releasedAt/releaseReason`，同时检查拒绝读条和接敌饥饿两种回归。

### 6.2 面向与延迟

1. 合并生效弧，保留凝视、反向凝视、薄冰、强制移动、显式锁向、格挡和外部限制各自的原因与时窗。格挡是玩家相对敌人的位置约束，不是玩家视角。`src/AEAssist4.Mechanics/Async/SyncRealtimeGuard.cs:421-468` 已有最小转角；无安全交集时必须另报无解，不能把兜底翻转当作安全证明。
2. 用实际对象或地面点计算动作执行后可能的朝向；自动面向未知按可能强转处理。目标不是施法源也可能同向，多个禁弧必须全部满足。只有纯凝视且整段可能转向都合法才放开动作；无指向动作仍受热病/停手约束。预览后正式冻结若改变对象、替换技或时窗，重新判定，失败不回退。避免改变手动锁向、自动攻击和切目标的独立语义。
3. 不把回放器 `src/AEAssist4.CombatReplay.Core/Evaluation/FourAxisMetricsTracker.cs:31` 的 45° 当成服务器定律。先保留 `src/AEAssist4/Modules/Mechanics/CombatObjectiveBuilder.cs:143-148` 的生产角；没有角度、发包、客户端选项和命中对照证据就不收窄。对多眼、同向不同源、跨 ±π、移动目标、空安全弧和强制锁向叠加做负例。
4. 当前 `src/AEAssist4/Modules/Mechanics/CombatObjectiveBuilder.cs:544`、`src/AEAssist4/Modules/Mechanics/MechanicsSolveDispatcher.cs:366` 和 `src/AEAssist4/Modules/Mechanics/TacticalActuationBridge.cs:247-272` 传的是配置；`src/AEAssist4.Mechanics/Async/LatencyBudgetModel.cs:31-78` 有 150ms 上限和多种发包预算。先统一每帧一份带来源的预算，记录实测缺口。动作请求到效果含排队/服务器处理，不等于 RTT；仅可信传输采样才可统计分位数。缺样、陈旧、超过当前支持上限时关闭激进延迟出发，不能截成 150ms 后宣称覆盖长尾。禁止同时调整角度、额外边距、信用和 RTT。

#### 6.2.1 同源凝视：去重不等于缩小禁区

源码可确认：`src/AEAssist4/Modules/Mechanics/AutoHazardSensor.cs:25,886-906` 可同时产生 45° 弧与 Gaze；`src/AEAssist4/Modules/Mechanics/EncounterPerceptionPipeline.cs:604-610` 两路都提交；`src/AEAssist4/Modules/Mechanics/EncounterMechanicSink.Submissions.cs:392-410,585-600` 分别存储；`src/AEAssist4/Modules/Mechanics/CombatObjectiveBuilder.Constraints.cs:15-43` 会再从普通 Gaze 构弧。**待复现**的是两路的实际激活区间、最终并集、误停次数，不把“存在两种表示”当成“必定双重惩罚”。

1. 产生时为同一观测附 `(run, 施法者, 动作, 本次施法序号, 判定序号, 正反向)`，两路共享；关联不唯一时保持独立。只按来源 ID、仅按方向或仅按 ActionId 去重都不安全。
2. 统一到同一时钟，按各弧生效/结束边界切片。每个切片仅合并**当前生效**的禁区并集，同一观测只计一次；45° 与 72° 同心重叠段保留 72°，仅 45° 活跃段不前推或延后 72°。方向不同保持完整几何并集；不同眼、反向凝视及强制锁向不得误删。无可靠来源时不做缩弧优化。
3. 选敌、动作预检、最终门与运动共享同一代有效弧及原因；动作冻结后仍复核当前方位。近距离不能只看一帧：3y 处横移 0.6y 的角变化约 `atan(0.6/3)=11.3°`，是几何算例而非服务器阈值。检查从动作起手到判定的可能方位范围；位置或强转能力不明则不新增放行。记录输入弧、有效弧、时间和实际阻断源，实测前不调角。

#### 6.2.2 RTT 不是唯一时间余量

默认 `SnapshotCushionSec=0.45`，硬空间余量 0.25y、额外可退让余量 1.0y（`src/AEAssist4/Config/MechanicsSettings.cs:79-102,149-152`）。对终点停步分支，`src/AEAssist4.Mechanics/Async/LatencyBudgetModel.cs:7-17,52-62` 给出 `RTT + 17 + 33ms`，封顶 RTT 为 150ms。代入 §6.1：20/50/100/150ms 对应 70/100/150/200ms，取大后全是 **450ms**。该路径只改 RTT 不应承诺更晚出发。其他分支按实际调用参数记录，不能把 450ms 套给所有门。

每次对照记录原始样本、是否限幅、有效 RTT、快照预算、实际主导项、硬边距与最终额外量。超过上限、来源不可信或尾部风险未知时退回保守策略并标记超出验证范围；不能同时缩小硬边距与时间预算。用同轨迹改变一个输入，先核验实际主导项确实变化，再归因于速度、距离或停手收益。

### 6.3 异步与位移

`src/AEAssist4/Modules/Mechanics/MechanicsSolveDispatcher.Snapshot.cs:72-86` 已分紧急、协作、周期；`src/AEAssist4.Mechanics/Async/AsyncTacticalComputeHost.cs:151-219` 已区分提交与抢占。保留当前周期提交、三缓冲与启动/熔断时的同步求解（`src/AEAssist4/Modules/Mechanics/MechanicsSolveDispatcher.cs:490-550,619-665`），不承诺主线程永远只做常数探针。职业偏好只在有效计划、必要起手区间或授权变化时更新，不把每帧减少的 ETA 放进抢占键。危险上升、可通行拓扑失效和护栏熔断不去抖。

普通轨迹按**原输入时刻**超过 150ms 或偏差超过 0.60y 会回退，见 `src/AEAssist4.Mechanics/Async/SyncRealtimeGuard.cs:105-107,326-339`。未来若降频，先证明 `刷新间隔 + 排队与求解尾延迟 + 消费帧抖动 < 150ms`；这不是取消运行时超时的理由。禁刷新旧结果时间戳，禁主线程等待。连续移动、贴墙撤离、下一波落点、后台阻塞和迟到旧代必须同时复测，特别保留 `test/AEAssist4.CombatRoutine.Tests/Mechanics/WallCircleDispatchTests.cs:9-15` 对下一航点的约束。

| 位移状态 | 转移与行为 |
|---|---|
| 未提交 | 用现有位移策略、租约、充能和路径探针。滑行查全段，瞬移按对应通行规则及落点检查；队友移动重新算目的地。未发前保留步行方案 |
| 请求受理 | 记录 `(attempt, session, actualId, origin, expectedRegion, expiry)`；只防重复和记录预期，不改坐标、不关闭危险/偏差检查。期限取已有 attempt 截止与本技能在途保护期限较早者，无可靠落点模型不启用特殊重锚 |
| 观测到位移 | 动作关联成立且实测进入预期落点范围、地形与当前危险复核通过，才以**实测位置**作废旧轨迹并请求重算。动作确认早于坐标变化时继续等待；坐标先到只做普通实测纠偏 |
| 超时、拒绝、取消、位置不符、强制击退或换代 | 清预期、按真实位置走同步护栏与重算；旧确认不补锚，保留正常的疾跑与位移去重 |

在途期间原地等待、已确认但尚未出现坐标变化、已到达但回执晚到是不同情况。允许匹配起点或预期终点只用于解释偏差，不能豁免新危险、越界或路径穿越；滑行中间点按路径核验。`FireAndForget` 单独纳入负例。统计同步重算次数与耗时，不把一次回退直接等同于急停，也不将原有 900ms 输出型疾跑抑制算作偏差损失（`src/AEAssist4/Modules/CombatRoutine/Scheduling/CombatScheduler.cs:211-214`）。

## 7. 试点与独立交付边界

- **FRU 黑魔。** 同时有短期移动计划、随机需求与人工留瞬发时，解释每一份需求覆盖哪个窗口，不能简单相加或只读第一来源。`acr/src/AEAssist.ACR.BlackMageAI/BlackMageTracker.cs:901-943` 与 `acr/src/AEAssist.ACR.BlackMageAI/BlackMageContext.cs:235-279,945-950` 必须使用同一停手判断。新预算先与原轴对照，保留团减和人工约束。
- **M10S 武士。** 有连续伤害不等于需要离开近战圈。先按就绪与过期时间评估瞬发回返，再考虑可站定读条、燕飞和安全回场。区分真无目标与仍可转火；默想必须能及时退出。具体反例、阈值和对照见 [职业试点](job-pilots.md)。
- **无时间轴与无协作能力的旧包。** 不依赖下载和脚本标注，原生目标、动作与短期避险照常运行；未知预报既不全局停手也不放宽风险。用旧二进制和没有新接口的帧实现验证。赤魔 `acr/src/AEAssist.ACR.RedMageAI/RedMageOgcdRules.cs:412,452-466` 分别查询无约束和无损瞬发前瞻。同帧在连咏待回包、移动和站定三种输入下调换两个查询的顺序，结果不得串用，也不得因此消耗加速或改变真实执行动作。
- **内容路径。** 已执行全量迁移：运行时资产全部位于官方内容包 `data/packs/_official/{duties,timeline}/`（运行时 `Packs/_official/`，`pack.json` 2446 条全部 `root=bundle`）；旧 `data/duties/`、`acr/config/timelines/_baseline/` 与运行时旧根均已删除，不保留双根或旧根回退。v4 与声明式流程保留；脚本按角色隔离。1062 机关、M10S 队位减伤、FRU 分支、Studio/编辑器与隔离安装回读已验证（见 [内容包迁移](content-packs.md) 与 [任务与门禁](tasks.md) 验收读数）。

## 8. 怎样判定设计有效

每个实验固定宿主/ACR/内容版本、职业等级、装备与技能速度、初始状态、队位、种子、输入事件与延迟序列。执行 A（旧行为）、B（只打开一个变化）配对；先跑 A/A 测确定性。无有效输入、零匹配、基线不一致或缺指标均为未验证。事件级对齐按 `run + phaseVisit + eventId + occurrence + actor`，不从总伤害反推单次正确性。

### 8.1 先证明测到了改动

`acr/tools/AEAssist4.Timeline.Validator/Validation/EvalAcrCommand.cs:513-548,1300-1312` 的部分输入是木桩，且使用静态时间轴；`acr/src/AEAssist.ACR.BlackMageAI/BlackMageTracker.cs:921-924` 会排除当前木桩目标。不能由评测进程启动推断真实门控已激活，也不能断言所有场景必然无覆盖。每个样本事先声明**要触发的条件、唯一机会数、应观察的结果和禁止结果**。计数按窗口/动作机会去重，帧数仅作分母；同一事件连跑两帧不算两次机会。

| 对照样本 | 必须记录的输入与分支 | 判据与负对照 |
|---|---|---|
| 非木桩黑魔，有/无完整移动先验 | 有效帧、`CasterMobility`、`MovementPlan`、风险视界、保守门控命中、消费前后储备、预报撤回 | 明确制造一次可放宽、一次必须保留、一次撤回；已覆盖却结论错误为失败。无轴对照允许长期预报为 0，但必须命中未知降级 |
| 武士走位、停稳与回场 | 可达目标、预停请求、实际刹停、回返可用/过期、引导退出、首个可行动 GCD | 验证站定与持续移动两条分支；目标在 7y 且回返就绪时不得靠虚构读条通过 |
| 同源凝视、Top-K、位移 | 输入与有效弧、预检拒绝原因、获选序号、请求次数、确认凭据、实测落点 | 至少一次同源双输入、一次合法替代和一次正式失败不改选；原地确认不重锚 |
| 延迟与轨迹 | 请求年龄、保鲜提交、紧急抢占、同步回退、预算主导项 | 正常持续走位不得误过期；故意延迟必须触发回退。只改变被遮蔽的 RTT 作为无变化对照 |

报告以 `caseId / variant / seed / opportunityId` 为键，区分输入未供给、条件不成立、已触发、结果匹配。正例缺少必需输入或没有合法机会为 **未验证**，与失败一样阻止放行；已确认条件满足却没有执行应有分支为 **失败**。负例须证明存在尝试机会且正确拒绝，不能凭结果为零通过。旧版本没有新计数器时用同一外部观察器建立机会基线，不要求旧版命中新能力。只比较通过覆盖检查的成对样本，缺样不能从汇总中剔除后宣称成功。

### 8.2 再比较安全、输出和代价

| 维度 | 口径与通过标准 |
|---|---|
| 安全与控制权 | 逐场比较新增可避免命中集合、失约硬机制、错误目标、重复请求、手操争用和错误换代，新增均为 0；不得以另一场少受击抵消 |
| 移动与朝向 | 分开统计实际自动步行折线长度/可控战斗分钟、位移次数、强制移动、角度变化总量、仅因面向而损失的合法出手机会毫秒。按同输入影子预检确定原因，手操、动画锁或无合法动作不计误停 |
| 输出 | 统计可行动且有合法目标时间上，实际 GCD 活跃区间并集与该时间交集的比例；分开报告不可选期资源收益、断条、身位、魔纹有效在圈时间和逐场 rPPS。基础评测 `acr/tools/AEAssist4.Timeline.Validator/Validation/EvalAcrCommand.cs:26,589-646` 每 100ms 推进再触发两帧、用固定 2.5 秒估算，不作同帧和真实覆盖证明 |
| 性能 | `acr/test/AEAssist4.CombatRoutine.Benchmarks/Program.cs:150-156,425-442,490-517` 的职业上限 64 B/frame，不等于验证了 0。新预报读取、三候选最坏分支、在线预算重算分别预热 1 万、测 10 万更新，要求新增稳态分配 0 字节且专档无 GC；分别比较常态/重算帧 P99、最大值、同步回退率和排队年龄；离线续演另计 |

确定性样本受保护项按相同精度不退化，预先指定的目标至少改善一个可观测单位（一次断条、一个有效采样帧或一段可量测行走距离）；纯兼容任务只要求等价。耗时在同机 Release 交错测五轮，取各轮 P99 的中位数，初始门槛为基线的 110%，A/A 本身超出则环境不合格，不放宽基线。真机角度与网络参数单独收证，离线过关不能自动启用。

诊断复用现有结构化战斗日志和单帧寄存器。只在来源/代次切换、拒绝、超时、获选或回退边沿写入 `updateSeq, run, visit, source, coverage, reason, rank, actualId, attempt, sampleAgeMs`；汇总计数不逐帧拼字符串。任何安全反例先关对应新偏好并回到原路径，保留事件前后快照。**可逆的是策略选择和内容快照，不是已经发出的动作。**
