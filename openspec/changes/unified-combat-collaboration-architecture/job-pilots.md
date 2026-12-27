# 职业试点：黑魔（BLM）与武士（SAM）

> 归属：[主设计](design.md)。事实基线 `5d4c7085`。本文件只规定两个试点的决策边界、确定性修正与实验顺序；不新增生产实现承诺，不改变旧职业轴和人工覆写的权威性。

## 1. 范围与不可交换的优先级

- **只做两个试点**：BLM 与 SAM。其余 21 个包继续原有 Resolver、旧通道与旧 ABI。契约现状为 `[1,2]`（`src/AEAssist4.CombatRoutine.Contracts/Identity/PackageIdentity.cs:66-72`）；拟将支持区间扩为 `[1,3]`（`Current=3`、`MinSupported=1`），仅显式声明新能力的 v3 包启用候选/受理与前瞻回调，旧 v1/v2 及未声明能力的 v3 包仍走原回调（见 [主设计](design.md) §5.1 与加载规格）。
- **共享原语只做兼容修改**：黑魔、武士与赤魔等职业共享 `GcdForecastMemo`。保留六近战已有的身位重排、真北和接敌逻辑。特别验证 `acr/src/AEAssist.ACR.RedMageAI/RedMageOgcdRules.cs:452-466` 中无损瞬发与无约束预判两种模式不串结果。
- **安全否决最高**：宿主读条/站位/位移约束（`MaxCastTimeMs`、`IsPositionSafe`、`IsDashSafe`、`IsBackdashSafe`、`ImminentSpecialMode`、`HoldCasts`）、人工移动、旧职业轴命令优先于任何输出偏好；预报缺失、过期或超出视界按未知处理，不假设安全，也不假设停手。
- **未获选前不写提交状态**：候选回调与纯前瞻（`WithOutlook`）只读；当前候选未获选前，其下一发停步提示只来自 `WithOutlook` 的纯计划（首版 ≤500ms，可在排队窗关闭时更新，只供 P11 与下次 P5 预告，不是预测视野，不产生动作、不回写已完成求解），已受理的既有承诺仍按原语义有效。游戏受理请求后宿主才通知 `accepted` 并建立排队冻结；效果由终态/实测确认。
- **验收只认逐场对照**：同一副本、角色、起始状态与延迟轨迹下，先证明不新增可避免受击/错误目标/非法动作，再证明预先指定的走位、停手或输出指标改善；不能用单次数值或主观体感替代。
- **先修确定性偏差**：停手来源和已受理状态先用现有帧、执行历史与对照夹具验证。新候选与新停步前瞻依赖 v3；旧包不自动切换。
- **顺序**：① 确定性偏差 → ② 在现有字段上的偏好改进 → ③ 独立实验（离线首步续演、双落点、默想/夜天自动化）。③ 不得随 ①/② 默认启用。
- **旧轴人工优先**：FRU BLM `AtPhaseTime` 脚本（`acr/config/timelines/_baseline/jobs/ultimate/ai.blm/scripts/fru/P01_P1.cs:52-62,96-152`）、M10S 的减伤/爆发窗、用户手动移动继续生效；预报与自动逻辑只能叠加为下限或兜底，不得压低脚本租约或覆盖人工。

## 2. 真实输入与反例（先钉住）

| 输入（当前仓库事实） | 对职业设计的约束 |
|---|---|
| FRU P1 Fatebreaker 可选中 `0–35698`、`80888–159530`（`acr/config/timelines/_baseline/encounters/ultimate/fru.encounter.json:21-41`），中间约 45.2s 空窗 | 45s 远超 15s 运动计划视界（`src/AEAssist4/Modules/Mechanics/MechanicsSolverHintsAdapter.cs:166-167,188`）；长停手只能靠显式轴/脚本或新语义注解，不能靠 `MovementPlanIntent` 猜。 |
| FRU BLM 脚本 `AtPhaseTime(81000)` 释放 LL/储备，`98000` 预留 3 瞬发并停 LL 22s，`124000` 收尾（`acr/config/timelines/_baseline/jobs/ultimate/ai.blm/scripts/fru/P01_P1.cs:52-62,96-152`） | 98s 的预留是 P1 内走位机制（非上天不可选中），旧轴掌握语义早于现有 15s 视界；本变更保留其优先，不退场。 |
| FRU P2 可选中 `161714–196832`、`233804–293705`、`322660–347040`（`acr/config/timelines/_baseline/encounters/ultimate/fru.encounter.json:44-68`）；P2.5 水晶/冰纱 `369127–414075`（同文件 `:70-126`） | 阶段过渡常有 add/水晶可打；“主目标不可选中”不等于停手。 |
| M10S `red_hot` 可选中 `0–89487, 152861–162757, 178230–339713, 392725–521791`（`acr/config/timelines/_baseline/encounters/savage/m10s.encounter.json:20-50`）；`deep_blue` `91364–106770, 117938–162757, ...`（同文件 `:51-89`）；`watery_grave` `339713–391826`（同文件 `:90-108`） | `339713–391826` 主 Boss 不可选中但 `watery_grave` 可打。停手必须是“任一敌对可攻击目标”的并集；按主目标会把可输出窗口误判成停手。 |
| M10S BLM 脚本只配爆发窗与两个减伤（`acr/config/timelines/_baseline/jobs/savage/ai.blm/scripts/m10s/P01_P1.cs:11-24`）；SAM 脚本只配两个爆发窗与减伤/天眼通（`acr/config/timelines/_baseline/jobs/savage/ai.sam/scripts/m10s/P01_P1.cs:11-40`） | M10S 可作为无旧循环覆写的对照；FRU 必须带旧脚本对照，二者不可混算。 |
| 既有紧凑状态与缓存：`BlackMageMiniState` 56 B（`acr/src/AEAssist.ACR.BlackMageAI/BlackMageMicroRollout.cs:29-31,51-72`），`SamuraiMiniState` 60 B（`acr/src/AEAssist.ACR.SamuraiAI/SamuraiMicroRollout.cs:10-14`），`GcdForecastMemo` 4 槽（`acr/src/AEAssist4.ACR.Common/GcdForecastMemo.cs:32-57`） | 栈上状态大小与每帧堆分配是不同指标。维持紧凑状态，新增热路径专档要求零堆分配；允许缓存必要标量，不保留借用对象。 |

## 3. 黑魔：先修确定性偏差

**D1 停手/读条预算单一来源。** 现状至少四份判断：
- `acr/src/AEAssist.ACR.BlackMageAI/BlackMageContext.cs:235-240,945-950`：`ReadWorldDowntimeMs` 在 `FightEndMs` 已知时忽略 `WorldHints.NextDowntimeInMs`；`GcdDowntimeImminent`/`OgcdDowntimeImminent`（同文件 `:271-279`）另写分支。
- `acr/src/AEAssist.ACR.BlackMageAI/BlackMageGcdRules.cs` 与 `acr/src/AEAssist.ACR.BlackMageAI/BlackMageMicroRollout.cs` 对 `NextDowntimeInMs` 的十余处消费，语义随上述值变化。
- `acr/src/AEAssist.ACR.BlackMageAI/BlackMageTracker.cs:901-908` 在 `UpdateCvarReserveScalars` 重算 `fightRemainingMs`/`nextDowntimeMs`，同文件 `:989-1002` 又直接读 `WorldHints` 算“不可选中/被动回蓝”。
- `acr/src/AEAssist.ACR.BlackMageAI/BlackMageTracker.cs:921-924` 的 `liveMechanicsConservative` 与 `UsingWorldDowntime` 的消费互不一致。

修正：解析一次 `next = min(timeline.NextDowntimeInMs, WorldHints.NextDowntimeInMs)`，两者皆未知才未知；同一值供储备、倾泻、施法上限与 `UsingWorldDowntime` 使用。SAM 已是 `Math.Min`（`acr/src/AEAssist.ACR.SamuraiAI/SamuraiContext.cs:78-87`），BLM 对齐它；`WorldHints` 不再因已知终战被丢弃。未知仍以 `long.MaxValue` 哨兵传递；旧代码中把未知写成负数/零的分支（如 `acr/src/AEAssist.ACR.BlackMageAI/BlackMageContext.cs:670` 的 `NextDowntimeInMs < 0` 实为死分支）改为显式未知判断，避免“未知=立即停手/永不停手”的二义。

**D2 一档保守门控与需求合并。** `IsLiveMechanicsConservative`（`acr/src/AEAssist.ACR.BlackMageAI/BlackMageOgcdRules.cs:1151-1160`）与 `CanSpendGreedySwift/Triple`（同文件 `:1162-1192`）、`acr/src/AEAssist.ACR.BlackMageAI/BlackMageTracker.cs:921-924,1028-1029` 的 `liveMechanicsConservative`/`ReserveBlocksGreedy*` 是三套谓词；阈值分别为 Swift 12s / Triple 20s，是否含 `PlanAllDowntime`、`OgcdDowntimeImminent` 各不相同。且 `acr/src/AEAssist.ACR.BlackMageAI/BlackMageTracker.cs:942` 的 `planEval.HasPlan ? planEval.DemandInstantGcds : stochMin` 只读第一来源，短计划存在时会丢掉随机先验的尾部需求。修正：
- **合并规则**：计划需求覆盖 `MovementPlanIntent.HorizonMs`，随机先验需求覆盖 `StochasticWindowHorizonMs`；重叠区间取 `max`，不相加；任一来源未覆盖的尾段按未知处理，不因另一来源较小而放松。短计划 + 随机需求的缺口由随机先验的更长窗口承担，不得只读计划或简单求和；在 `StochasticWindowHorizonMs` 未由来源填充前（见 §4），无法证明随机窗口更长，合并按未知处理，不放松保守。
- **充分覆盖才放松**：按拟议消费后的余量逐个检查需求截止，不能提前使用尚未恢复的充能。必须满足显式下限及适用的 Swift/Triple 缓冲；覆盖不足时沿用原保守逻辑。终战收尾、停手迫近和防溢出例外只放宽自动储备，不突破人工或脚本下限。
- 保留 `WillCap(Triplecast, max(7.5s, capGuard))` 逃生阀（`acr/src/AEAssist.ACR.BlackMageAI/BlackMageOgcdRules.cs:1177-1192`）；删除独立的 `Conservative` 一刀切分支，不再声称“禁用全部进攻即刻”。

**D3 先获选且接受，再改提交状态；未获选前只走纯前瞻。** 现状 `TrackPostDecision` 在 resolver 内按自身 `Execute` 改写转态/回蓝/灵极心状态（`acr/src/AEAssist.ACR.BlackMageAI/BlackMagePolicy.cs:185,214,237,252` → `acr/src/AEAssist.ACR.BlackMageAI/BlackMageTracker.cs:656-713`），`PublishDecisionCommitment` 同样在决策回调发布（`acr/src/AEAssist.ACR.BlackMageAI/BlackMagePolicy.cs:215,238,253`）。宿主拒绝或游戏拒绝时会留下错误的“已切态/已交即刻”。修正：
- 候选构建（`WithCandidates`：单 Resolver、同 lane、一次纯回调最多 3 项）与纯前瞻（`WithOutlook`：每次有效决策至多一次）只读，不写 tracker/租约/请求标志；
- 宿主仅在正式目标解析前跳过已知环境冲突；进入正式解析后，最终校验/请求失败即止，不回退；首候选获选后失败或超时也不改选第二项；
- 仅当游戏受理请求且已记账后，宿主通知 `accepted` 一次；ACR 不调用宿主受理函数。职业只在 `accepted` 回调写待确认状态/移动承诺/后续计划；对应终态或超时释放；
- 效果确认只认 `Confirmed` 与证据（`ActionEffect`/`Cast`/`Status`），`Rejected`/`TimedOut`/`Cancelled` 清理待生效状态（现有结构见 `src/AEAssist4.CombatRoutine.Contracts/CombatFrame/ExecutionHistory.cs:7-37,79-110`、`src/AEAssist4.CombatRoutine.Contracts/CombatFrame/FrameQuery.cs:181-228`）。
反例：`Transpose` 尚在候选阶段就被 `TrackPostDecision` 写入 `_transposePendingUntilMs`（`acr/src/AEAssist.ACR.BlackMageAI/BlackMageTracker.cs:701-712`）；若首候选被拒，下一帧 `TransposePending` 会错误压制 GCD 决策，`_requestLeyLinesUntilMs` 等一次性请求也已被提前清除。

**D4 候选与前瞻是可选 ABI，不是职业调用宿主。** 沿用 [主设计 §5](design.md) 的注册和选择规则。`WithOutlook` 只在当前会话、目标、阶段、资源摘要匹配且未过期时可用（首版 500ms，沿用 `src/AEAssist4/Modules/CombatRoutine/Timeline/CasterMoveCommitmentChannel.cs:12-56` 量级）；候选所带后续计划仅在受理时替代，抢占、改选或资源变化撤销冲突部分。无计划时走现有安全逻辑。

```text
// ACR 侧：候选与前瞻均为纯函数，获选且受理前不写状态
outlook    = BuildOutlook(frame, view)            // 纯计划, <=500ms, 不产生动作
candidates = BuildCandidates(frame, lane, view)   // <=3, same lane, one call
// 宿主：预检仅跳过已知环境冲突 -> 正式解析/冻结/请求
// 游戏受理且已记账 -> 宿主调用 accepted(AcceptedCandidate) 一次（非 ACR 调用）
onAccepted(in c): State.OnAccepted(c)             // 只写待确认/后续计划，不写“已生效”
onObserved(c): History.Confirmed(c, Cast|ActionEffect|Status) => State.Confirm(c)
               History.Rejected|TimedOut|Cancelled(c)        => State.Rollback(c)
```

## 4. 黑魔：只沿用现有字段的预报增量

- **储备公式与合并**：`rInst = max(scriptReserveMin, min(StochasticMaxReserveInstants, demand))`；`demand` 按 D2 合并计划与随机先验（重叠取 `max`、不相加、缺口未知不放宽），`alpha=0.70`、上限 4（`acr/src/AEAssist.ACR.BlackMageAI/BlackMageTracker.cs:935-943`、`acr/src/AEAssist.ACR.BlackMageAI/BlackMageTuning.cs:39-43,72-74`）；脚本 `ReserveMinInstants` 保持下限优先。
- **P95 距离补缺口**：`CasterMobilityHints.StochasticMoveDistanceP95Yalms`（`src/AEAssist4.CombatRoutine.Contracts/CombatFrame/CasterMobilityHints.cs:71-80`）目前 BLM 未消费；以与 `EvaluateMovementPlan` 相同的移速和 `max(1500,gcdMs)` 除数（`acr/src/AEAssist.ACR.BlackMageAI/BlackMageTracker.cs:1180-1187`）换算瞬发需求，与 CVaR/均值上限在重叠窗口取 `max` 后夹在既有上限内。不要把 P95 距离与 CVaR 相加；`HasStochasticPrior=false` 时按未知处理。
- **概率只做门控**：`StochasticMoveProb`、`StochasticStationDwellProb` 继续按现有阈值语义使用（如 `acr/src/AEAssist.ACR.BlackMageAI/BlackMageOgcdRules.cs:1497` 的 `LeyLinesMinDwellProb`）；不引入未经逐场验证的概率相乘或加权和。若确需用 `StochasticMoveProb` 放宽缺口，按独立参数实验评估。
- **视界即边界**：只信 `StochasticWindowHorizonMs` 与 `MovementPlanIntent.HorizonMs` 覆盖的区间；超出即未知，不预留、不臆造 5–60s 分布。现有 20s 驻留先验已用于黑魔纹（`acr/src/AEAssist.ACR.BlackMageAI/BlackMageOgcdRules.cs:1497`）与魔纹移步（同文件 `:303-310`），不要改称 30s；`30s 双点/延迟开纹` 属独立实验，需要新证据。
- **生产缺口：`StochasticWindowHorizonMs` 无人赋值**：该字段在代码中仅在 `src/AEAssist4.CombatRoutine.Contracts/CombatFrame/CasterMobilityHints.cs:92` 声明、`acr/src/AEAssist.ACR.BlackMageAI/BlackMageTracker.cs:999` 读取与测试 `acr/test/AEAssist4.CombatRoutine.AcrTests/BlackMage/BlackMageMobilityP1ATests.cs:294`（=20_000）出现；`src/AEAssist4/Modules/Mechanics/MechanicsSolverHintsAdapter.cs:347-373` 构造 `CasterMobilityHints` 时未赋值，`src/AEAssist4.Mechanics/Solver/HybridAvoidanceSolver.MultiBranch.cs:588-596` 的 `StochasticSummary` 也无此字段，故生产实际为 0。`acr/src/AEAssist.ACR.BlackMageAI/BlackMageTracker.cs:999` 的 `>0 ? value : long.MaxValue` 会把 0 兜底为无限窗口，与“视界即边界/不臆造长期”冲突。实现前须由求解器/时间轴引导源补写该窗口；未补前按未知处理，不得用 `long.MaxValue` 当作无限覆盖或据此放松保守。
- **前瞻与承诺**：未获选前只用 `WithOutlook` 预告下一发停步；`CasterMoveCommitment` 及后续计划只在受理后生效，避免未获选/被拒的候选驱动 P11。
- **人工轴与安全**：脚本 `blm.reserve_instants`/`blm.hold_leylines`/`blm.set_turret_mode` 等现有命令与人工临时覆写不被预报降级；`MaxCastTimeMs`/`HoldCasts`/`EmergencyBreak` 不被任何候选绕过；未知预报不得放宽既有保守约束。

**验算例（合成数据）。** 90% 的分支不需瞬发，10% 的分支需 4 发，最坏 20% 的 CVaR 为 2，均值 0.4，`ceil(0.7 × 2 + 0.3 × 0.4) = 2`。若同期确定计划需 1 发，距离折算不超过 2，则同一需求只保留 2 发，不是 1 或 3。若旧轴要求至少 3 发，再提升至 3。对独立、先后发生的需求，按时间顺序扣除已用资源，不能一概取最大值；例如第 8 秒的需求不能提前抵扣第 30 秒停手才获得的恢复。试算拟议消费后仍能满足每个有效下限才允许消费。

### 4.1 不能用终战价值判断普通窗口

`acr/src/AEAssist.ACR.BlackMageAI/BlackMageMicroRollout.cs:705-725` 在真实终战可以返回零，中途停手则对部分通晓留有残值。两者都不是“普通循环在任意第六步结束”的价值。若只算窗口内威力，提前耗尽 MP、三连或通晓的首步会因窗口截断而看起来更好。`acr/docs/ai-acr/strategy-optimization-playbook.md:15` 与 `acr/docs/ai-acr/oracle-driven-optimization.md:16,92` 区分常规确定性直线前瞻和既有终战例外。**不为普通窗口增加线上分支搜索**；既有终战路径不扩大触发面。新在线判断限于至多 5 步确定性推演，无法证明改进就沿用原优先级。

离线比较采用相同后续策略，不给零威力准备技或每点 MP 人工定价：

1. 固定真实初始状态、事件带、动作延迟、随机种子和完整旧轴，保留原策略首步作基准；最多再挑两个可行首步，例如继续火、提前转冰或消费瞬发。所有路径只改变第一步，后续按相同旧优先级续演，禁止递归调用待评方案。
2. 在同一绝对时刻 `T` 结算，首版取起点后六个基准 GCD 时长，不按各自打完六招的时刻截断。以 `T` 到 `T2` 的续演净收益作为终值：`T2` 至少再覆盖六个基准 GCD、已知相关移动后的第一发合法 GCD 及最近受影响的团辅窗结束；超过可信输入范围则该比较未验证。真终战按实际终点截断，中途停手按重新可选后的状态继续。
3. `score = 已实际生效的 [now,T) 收益 + [T,T2) 续演收益`，跨界技能按生效时间只计一次。先否决受击、违约、过期或资源下限不满足的路径，再比较同一时间上的输出与回场延误。保留窗口末 MP、相位、通晓、三连充能和溢出对照；若差异仍影响下一已知机制但缺失后续样本，或把终点延长一个基准 GCD 后排序反转，保留基准。
4. 离线首步短推演总上限 128 个展开节点，按相同深度轮转分配；任何候选缺完整对照或超预算，整个比较回退基准，禁止只取先完成的一条。后续无头真实续演单独计时。交换候选顺序不得改变首步，平局保留基准。要把获益规律带回线上，另写确定性规则并重新跑逐场对照，不将离线搜索直接搬入回调。

**反例夹具。** A 在 `T` 领先 150，但后续强制移动少打 300；B 续演后领先 150。只看 `T` 会选 A，完整对照应选 B。删掉移动后半段、预算不足或附加约束不明确时，两者都不能作为接管证据。

### 4.2 与旧轴及原测试的兼容

`acr/test/AEAssist4.CombatRoutine.AcrTests/BlackMage/BlackMageLiveAuditRegressionTests.cs:462-508` 的非木桩、无计划且无先验场景必须保留。旁边增加相同资源、仅改变覆盖与期限的正反例，不能删除原断言来证明放宽成功。`acr/config/timelines/_baseline/jobs/ultimate/ai.blm/scripts/fru/P02_P2.cs:46-82,95-118,145-168` 还管理等读条再转火、以太步队友偏好、移纹策略、冰晶点名和 D4 减伤。分别记录触发时刻、对象、优先级、租期与作用域；自动预报没有等价承接者的指令不退场。新预算只可取代自动储备，不覆盖手动或职业轴显式设置。

## 5. 武士：先修确定性偏差

**现状口径（保留）**：GCD/oGCD 均为纯优先级链（`acr/src/AEAssist.ACR.SamuraiAI/SamuraiGcdRules.cs:36-47`、`acr/src/AEAssist.ACR.SamuraiAI/SamuraiOgcdRules.cs:24-35`）；居合/奥义/彼岸花靠 `CannotCast*` 二元跳过（`acr/src/AEAssist.ACR.SamuraiAI/SamuraiContext.cs:56-61`、`acr/src/AEAssist.ACR.SamuraiAI/SamuraiGcdRules.cs:143-181,184-220,245-287`）；脱离只靠 `MeleeReach/ApproachingMeleeSoon/DowntimeInMs`（`acr/src/AEAssist.ACR.SamuraiAI/SamuraiContext.cs:236-237,299-312`、`acr/src/AEAssist4.ACR.Common/MeleeEngagementTracker.cs:42-120`）；身位与真北由 `GlobalTrueNorthPlanner` + `MeleePositionalQuery` 闭环（`acr/src/AEAssist.ACR.SamuraiAI/SamuraiOgcdRules.cs:415-557`、`acr/src/AEAssist.ACR.SamuraiAI/SamuraiPolicy.cs:154-516`）。试点只改衔接点，不更换优先级架构。

**S1 读条战技用纯前瞻预告停步、受理后才有排队冻结。** `IsCastGcd` 已被宿主身位/真北消费（`src/AEAssist4/Modules/CombatRoutine/Scheduling/GlobalTrueNorthPlanner.cs:265,518`、`src/AEAssist4/Modules/Mechanics/PositionalExecutionCoordinator.cs:230`），但 `MovementService` 的下一发读条停止量只从 `_moveCommitment` 计算（`src/AEAssist4/Modules/Movement/MovementService.cs:302-314`），`SyncStopFlushState` 的 `StopFlush` 另一路来自 micro 请求与移动承诺（`src/AEAssist4/Modules/CombatRoutine/Scheduling/CombatRoutineService.cs:2308-2355`），没有 SAM 读条入口。修正：
- 未获选前不得凭候选起停步或写承诺；下一发读条提前量经 `WithOutlook` 纯计划进入 P11 与下次 P5，只影响预告，不证明人物已停稳；
- 仅当该候选获选且游戏受理后，宿主才建立排队冻结（`src/AEAssist4/Modules/CombatRoutine/Scheduling/CombatRoutineService.cs:1739-1745`），并把获选候选的读条提前量交给 P11；
- 读条能否启动按当前有效读条时长（74 级+ 1.3s、以下 1.8s；`acr/src/AEAssist.ACR.SamuraiAI/SamuraiContext.cs:56-61`、`src/AEAssist4.Jobs/Samurai/SamuraiActionTable.cs:20`）、`HardcastGuard`/`MaxCastTimeMs`、`MaxStationaryMs` 与滑步信用共同判断（见 [主设计](design.md) §6.1）；放不下则不启动，不把“1.3s 必能打完”视为常量。

**S2 按移动状态和已就绪技能判定，不按距离硬编连招。** `src/AEAssist4.Jobs/Samurai/SamuraiActionTable.cs:115-158,166-185` 区分雪月花、奥义的读条与瞬发回返；`acr/src/AEAssist.ACR.SamuraiAI/SamuraiGcdRules.cs:113-130,144-177` 已按射程和就绪状态出招。需要补的是脱离前的安排，不是再写一份射程规则。距离按目标碰撞圈边缘计算，实际仍须通过可达性和等级检查。

| 仍有合法目标 | 持续移动 | 允许停稳且静止预算足够 |
|---|---|---|
| ≤3y | 沿用近战链及已就绪瞬发 | 保持正常循环 |
| (3,6]y | 评估已准备好的回返雪月花、天道变体或回返斩浪 | 还可按资源与策略评估雪月花/奥义 |
| (6,8]y | 已就绪的回返斩浪可用；回返雪月花超距 | 奥义需已解锁且有奥义预备；五剑仅按真实群体命中判定 |
| (8,20]y | 在既有填充策略允许时评估强化燕飞/燕飞 | 仅在确需回场且全段安全时评估晓天 |
| >20y | 不承诺攻击或突进；检查其他可攻击目标 | 不因预计很快接近就冻结当前移动 |

回返可用性由量谱、状态和实际替换技共同判定（`acr/src/AEAssist.ACR.SamuraiAI/SamuraiContext.cs:96-105`）。在脱离前 1–2 GCD 查看已有回返或本来就要施放的前置技：仅当脱离时仍在有效期、不会被中间步骤覆盖、不会丢次数或错过现有爆发窗，才可把回返移到移动期。无法证明保留合法则按原顺序及时用掉，不空等。奥义预备受意气冲天的 120s 复唱约束，不假设每次脱离都有。等级同步后重读解锁状态，例如 50 级无晓天/夜天/回返/奥义。

夜天目标射程 5y、固定后跳 10y，晓天射程 20y，各耗 10 剑气及 800ms 动画锁（`src/AEAssist4/Modules/CombatRoutine/Scheduling/JobMobilityProfile.cs:346-384`）。若回场必须晓天，先扣在途支出再验证双动作剑气、两次插槽和起落点。缺任一条件即保留步行解；夜天未生效不预支 15s 强化燕飞。7y 移动时优先验证回返斩浪而非强读奥义；5y 内也不能只凭射程执行后跳。

**S3 生产常规循环默认没有自动夜天/默想。** `acr/src/AEAssist.ACR.SamuraiAI/SamuraiOgcdRules.cs:24-35` 未注册这两项；`acr/src/AEAssist.ACR.SamuraiAI/SamuraiPackageEntry.cs:77-88` 只有 Gcd/Ogcd 两个 Resolver。`acr/src/AEAssist.ACR.SamuraiAI/SamuraiResidualOverride.cs:105,728-745` 的残差分支不能算作默认行为。夜天与默想分别实验：前者要求有效敌方目标；后者才需要无目标窗口及 `Always`/`IdleOgcd` 通道。两者都不改变原有手动操作。

**S4 既有身位/脱离原语够用，不重造。** 8 步 `MeleePositionalPlan` 与 `IsCastGcd`（`src/AEAssist4.CombatRoutine.Contracts/CombatFrame/MeleePositionalPlan.cs:56-78,105-106,171`）、前瞻安全扇区/`StepSafeMask`（`src/AEAssist4.CombatRoutine.Contracts/CombatFrame/MeleePositionalFeedback.cs:168-181`）已由 SAM 与宿主消费（`acr/src/AEAssist.ACR.SamuraiAI/SamuraiPolicy.cs:154-516`）；`MeleeEngagementTracker` 仅后向统计接近/离圈（`acr/src/AEAssist4.ACR.Common/MeleeEngagementTracker.cs:42-56,62-120`），不能预测脱离窗口。保留它们；预报只补充“即将脱离/回场”的确定性输入。

**S5 不为不可行读条刹停。** 发出预停前必须有可解析目标、有效射程、合法朝向、预计起手时仍有效的资源和技能、可完成的静止预算。仅 `IsCastGcd` 置位、同帧已换目标或仍在追近战圈都不足以刹停。瞬发回返不得继承前置技能的读条标记。首候选确认前不消费闪或剑气，受理后建立 `PostCast` 预期；沿用 `acr/src/AEAssist.ACR.SamuraiAI/SamuraiTracker.cs:97-150` 对实际读条和断条的观察。

## 6. 武士：预报增量与边界

- **区分脱离与无目标**：脱离（disengage）时目标仍可攻击，夜天/晓天/燕飞/奥义按目标射程与安全门控决定，不要求“无目标”。只有任一敌对目标都不可攻击（并集为空）才按无目标/上天处理默想、叶隐与预攒；不得用“无目标”作为夜天等目标突进技能的前提。主目标暂不可选但仍有可打目标（M10S `watery_grave`，`acr/config/timelines/_baseline/encounters/savage/m10s.encounter.json:90-108`；FRU 水晶/冰纱，`acr/config/timelines/_baseline/encounters/ultimate/fru.encounter.json:70-126`）不算停手。
- 读条错峰与脱离决策只在预报**明确覆盖**对应 `Untargetable`/`disengage` 窗口（起止、距离/范围、目标）时改变偏好；未知或只覆盖主目标时退回现有 `MeleeReach/ApproachingMeleeSoon/DowntimeInMs`，不提前叶隐、不提前交夜天/晓天。
- 脱离前预攒与回场序列只在安全期与已知窗口内执行；`IsDashSafe`/`IsBackdashSafe=false`、`ImminentSpecialMode=NoMovement`、人工移动中一律否决（`acr/src/AEAssist.ACR.SamuraiAI/SamuraiOgcdRules.cs:651-696` 既有门控保留，并为夜天/默想补同门禁）。
- `acr/src/AEAssist.ACR.SamuraiAI/SamuraiContext.cs:78-87` 的 `DowntimeInMs` 已是 `min(timeline, worldHints)`，保留为统一入口；它与“是否仍有可攻击目标”是两个条件，不能互相替代。
- 旧轴（`melee.desired_positional` 事实、`mit.*` 命令、时间轴爆发/停手）与人工覆写优先；预报结果不得覆盖显式指令，自动突进/后跳不得越过人工移动。

```text
// 各分支只向自己的通道提供建议；不把 GCD 与 oGCD 混成一张候选表
if hardLock || manualOverride: yieldToHost()
else if explicitStrategy: honorIfLegal()
else if targetValid && knownDisengage:
    Gcd:  consider ready in-range Kaeshi; then legal stationary casts; then eligible Enpi
    Ogcd: consider authorized Gyoten or experimental Yaten only if pathAndLandingSafe
else if knownDowntime && noAttackableTarget && safeChannelWindow:
    Idle: consider experimental Meditate if enabled and a useful tick fits
else: keepExistingReactiveRules()
```

### 6.1 默想必须能及时退出

`acr/src/AEAssist4.ACR.Common/ChannelGuard.cs:42-61` 保护引导及默认 1200ms 启动防抖；`acr/src/AEAssist.ACR.SamuraiAI/SamuraiGcdRules.cs:90-91`、`acr/src/AEAssist.ACR.SamuraiAI/SamuraiOgcdRules.cs:82-83` 和 `acr/src/AEAssist.ACR.SamuraiAI/SamuraiMitigation.cs:13` 都会受影响。新增自动默想不能只增加一个起手规则。

- **起手**：自动实验单独授权，确知没有合法目标且可以安全静止。退出截止取最早可攻击、必须移动、团队任务三者的最早时刻，扣除实测取消、恢复排队和延迟余量；只计算截止前能到账且未溢出的有效跳数。跳点或退出耗时不明、收益不足一次或无法安全结束时不启动。
- **保持**：只跟踪本模块受理的 attempt，保护正常引导；不要把手动默想当作可自动取消的动作。每次更新在普通通道守卫之前复核实际可选目标、硬危险、授权及下一个有效跳点。
- **退出**：目标提前恢复、硬机制到来或再等一跳会越过截止时，撤销本次自动保持并经已有合法控制能力请求结束。区分状态尚未消失与旧启动防抖，不能凭撤销意图假定已解除，也不能让旧防抖阻塞已确认退出后的首个合法 GCD。无可靠退出能力则实验保持关闭。验收按实际到账、引导中断原因和回场首个 GCD 相对未引导基线的延迟比较，不以播放满 15 秒为目标。

## 7. 独立实验、非试点与验证缺口

- **独立实验**：① 黑魔普通窗口仅离线续演，已有终战/停手搜索维持原触发范围（`acr/src/AEAssist.ACR.BlackMageAI/BlackMageMicroRollout.cs:385-460`）；② 30s 双点黑魔纹需两个锚点的有效区间及转移证据；③ 武士默想、夜天、回返预留分别对照。后两类默认关闭，不通过则不启用。
- **非试点兼容**：13 个包依赖 `GcdForecastMemo`、6 个近战发布身位计划、6 个近战共用 `MeleeEngagementTracker`；新能力必须是可选入口，旧包保持原行为且不重编译。`SamuraiResidualOverride` 仍仅离线评测使用；`SamuraiMiniState`/`BlackMageMiniState` 尺寸约束不变。
- **现有验证**：`eval-acr` 默认 6 场景与 4 个 stress（`acr/tools/AEAssist4.Timeline.Validator/Validation/EvalAcrCommand.cs:53-69`）不等于 FRU/M10S 整场对照。该命令的 `--tape-dir` 路径与聚合阈值判定分开（同文件 `:235-258`）；不能只看退出码。`acr/test/AEAssist4.CombatRoutine.AcrTests/Timeline/M10StrategyTests.cs:24-46` 的机工/诗人用例也不能证明黑魔与武士收益。
- **验证缺口（必须补）**：`eval-acr` 每 `StepMs=100` 推进并触发两帧（`acr/tools/AEAssist4.Timeline.Validator/Validation/EvalAcrCommand.cs:26,589-609`），`GcdUptime = min(1, gcdCasts * 2500 / activeMs)`（同文件 `:646`）按固定 2.5s 估算，未计入黑魔纹/风花加速，也未区分“获选/接受/确认/效果”；`failedActions` 只数 `world.LastFailureActionId` 与 attempt 拒绝/超时（同文件 `:602-615`）。**默想模拟缺口**：`src/AEAssist4.Jobs/Samurai/SamuraiSimulationHooks.cs:66-211` 的 `ApplyAfterAction` 无 7497 默想分支，`GrantMeditation` 只由彼岸花/奥义/居合触发（同文件 `:127,165,268,283`）；`src/AEAssist4.Jobs/Samurai/SamuraiActionTable.cs:179-182` 只落状态 1231 的 15s，模拟器未对默想的每跳层数累积与主动打断/提前结束建模。因此自动默想无法用现有模拟器验收，需先补模拟钩子与引导建模。
- **必补测试（BLM）**：仅时间轴停手 / 仅 WorldHints 停手 / 两者同时存在 / 两者未知四态；FRU P1 式显式 `reserve_instants` 3 与 `hold_leylines` 22s 优先；P95 距离与 CVaR-20% 同时存在时取 `max` 且夹在上限内；候选（`WithCandidates`）仅预检跳环境冲突、资源/冷却失败不回退；接受后状态、效果确认与拒绝/首候选超时回滚。
- **必补测试（SAM）**：已停稳且其他条件满足时，1.3s 读条在最终可读上限 1300ms 时可选，800ms 时不可选。拒绝/超时后无 `PostCast` 残留。验证 5/6/8/20y 边界、未获得强化状态不能预支强化燕飞、M10S 水牢可打时不停手、停步预告不等于排队冻结。
- **必补测试（实验与非试点）**：线上专档零分配；离线首步比较验证截断、终值与分支顺序。其余包测试原入口、共享前瞻和基准。FRU/M10S 的 BLM/SAM 真实回放应独立验收，不以合成场景替代。
