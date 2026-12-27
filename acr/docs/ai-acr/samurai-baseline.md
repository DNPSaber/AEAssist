# 武士 PvE 循环（国服 7.58）

适用 1–100 级 PvE，按有效等级与游戏实时状态选招。循环键 `AEAssist.ACR.SamuraiAI::ai.sam`，策略包位于 `Output/<配置>/ACR/SamuraiAI/`（`SamuraiAI.dll`）。时间轴 `jobGauge` 导出 `kenki`（0–100）、`meditation`（0–3）、`sen`（0–7）与 `kaeshi`（0–4）四个字段。

## 输出与爆发逻辑

- **纯优先级调度与三闪循环（`SamuraiPolicy` + `SamuraiContext` + `SamuraiGcdRules` / `SamuraiOgcdRules`）**：
  - 采用基于 `PriorityChain` 与栈上只读求值上下文（`SamuraiGcdContext` / `SamuraiOgcdContext`）的零分配纯优先级链；`SamuraiPolicy` 维护跨帧时间轴与切片缓存并驱动 `SamuraiGcdRules` / `SamuraiOgcdRules` 求值。
  - 单体连击以 `刃风` / `晓风`（Lv92）起手，按自身 `风月`（+13% 伤害）、`风花`（13% 咏唱/复唱加速）与缺闪顺序推进 `阵风 → 月光`（月闪）、`士风 → 花车`（花闪）与 `雪风`（雪闪）。
  - 3 闪齐备后打出 `纷乱雪月花` 或 `天道雪月花`（Lv100 明镜止水赋予 `天道`），并立即接续对应 `回返雪月花` / `天道回返雪月花`。
  - 3+ 目标时切入 `风雅` / `风光`（Lv86）→ `满月` / `樱花` 循环，2 闪打出 `天下五剑` / `天道五剑` 并接续对应回返五剑；当目标位于 `3.1–5.0y`（超出 3y 近战但仍在 5y 圆形范围内，如双目标走位期）且开启群攻时，自动以 `风光 → 满月/樱花` 维持双 buff 并通过 8y 五剑/6y 居合避免断档。
- **读条门控、彼岸花 DoT 与时间轴感知**：
  - 读条可行性统一走 `SamuraiContext.CanStartHardcast(castMs)`（B13 S1，取代直接 `HardcastGuard.CannotHardcast`）：非 `ForecastUnconstrained` 且 `Player.IsMoving && !IgnoreMeasuredMovement` → 不可读；停手/`HoldCasts`/位置不安全无上限/断条防抖（`HasActiveMovePressure`、`ImminentSpecialMode`、250ms 宽限）→ 不可读；已知 `WorldHints.MaxStationaryMs` 时按 `credit=min(castMs,450ms)`、`requiredStill=castMs-credit`、`startDelay=max(0,GcdRemainingMs)` 判断 `requiredStill <= MaxStationaryMs-startDelay`（起手等待只扣一次）；未知纯驻留回退旧保守 `MaxCastTimeMs`（`< castMs` 拒绝，不补滑步信用）；`MaxCastTimeMs<=0` 仍阻塞；`ForecastUnconstrained` 仍放行纯身位意图，已知驻留预算下旧 `MaxCastTimeMs` 不再重复拦截。移动中暂缓 `奥义斩浪`、`雪月花/天道雪月花`、`天下五剑/天道五剑` 与 `彼岸花` 的读条。
  - 1 闪 `彼岸花` 严格在自身持有 `风月`、非明镜止水连击中、目标未进 `TimelineSchedule.DotBlacklist`，且剩余战斗/停手/离场时长 `>= 24s` 时施加；残余 `<= 5s`（临近团辅末窗 `<= 8s`）时以 `晓风 → 雪风 → 彼岸花` 两步刷新。非 Boss/训练假人/玩家角色的小怪默认不挂 `彼岸花`，仅最大生命达到玩家最大生命 `trash-higanbana-hp-multiple` 倍（默认 5，范围 2–20）的厚血小怪（如高难团本精英 add、副本厚血小怪）放行；时间轴明确给出目标离场且剩余 `>= 24s` 时优先按时间轴放行。4 人本残血波次在 `dungeon-save-burst` 开启时仍按单怪 `<= 40%` / 怪群均值 `<= 45%` 跳过（含厚血小怪），高难非 Boss 目标血量 `<= 35%` 时也不再续。
  - 双 Buff 就绪且急需补 `彼岸花` 时，非即将满层溢出的第二层 `明镜止水` 延后一拍待 DoT 挂上后再开，使首轮 `彼岸花` 吃满 `风月` 与开场团辅快照。
- **通道保护、突进安全与资源倾泻（`ChannelGuard` + `PartyBurstWindow` + `AcrTimelineView`）**：
  - `Gcd` 与 `Ogcd` 入口首位接入 `ChannelGuard.HoldIfChanneling(frame, ChannelGuard.SamuraiMeditateStatus)`（状态 `1231`），引导「默想」期间返回 `ResolverResult.StopLane` 阻止常规队列打断；自动夜天/默想为 B15b 默认关闭的独立私有设置实验（见「B15b」节），手动默想仍受此保护、不被自动取消。
  - `意气冲天`（120s，+50 剑气）在剑气 `<= 50` 且非禁止爆发时开启，起手前 5 秒或低剑气（`<= 35`）时不因临近团辅而空转 120 秒冷却；当 `意气冲天` 在 1 GCD 内转好且剑气 `> 40` 时允许提前倾泻 `震天`，防止下发 GCD 推高剑气卡死爆发。触发 `奥义斩浪` → `回返斩浪` 与 `残心`（Lv96，50 剑气）；`奥义斩浪` 仅在团辅激活、无即将开窗的团辅或临期/停手/终战时释放（不以自身状态短路等待）。`震天` / `九天` 在持有 `残心预备` 时预留 50 剑气、临近 `闪影` / `红莲` 时预留 25 剑气（若残心余量 `<= 6s` 且剑气不足兼顾则优先放行残心），并在剑气 `>= 85` 或即将开启 `意气冲天` 前自动倾泻防溢出。
  - `必杀剑·晓天` 仅在非移动（受 `hold-gyoten-moving` 默认开启保护）、宿主 `frame.WorldHints` 允许突进（`IsDashSafe != false` 且 `IsBackdashSafe != false` 且 `ImminentSpecialMode != WorldSpecialMode.NoMovement`）且满足双插或安全插槽余裕时，用于团辅终窗 / 停手 / 终战前倾泻 `10–24` 剑气，或单目标离开近战位时突进追击；近战外使用晓天要求目标未在读条（`IsCasting` 读不到时按旧行为放行），近战位内的爆发尾窗倾泻不受影响。四人本残血小怪（`DungeonSaveBurst` 开启）自动跳过低收益 `意气冲天` / `闪影` / `红莲` / `明镜止水`（含低等级单层明镜，双充能保持留 1 层给 Boss），Boss 与训练假人自动放行。
  - `照破`（15s 复唱，Lv94 `WayOfTheSamuraiIIILevel` 威力由 560 升至 640）在 3 层剑压时及时打出；若下一发 GCD 即将打出居合术或 `奥义斩浪` 则优先于 `明镜止水`/`闪影`/`残心` 抢救倾泻，杜绝 3 层剑压溢出。`闪影`（单体）/ `红莲`（直线内可命中第二目标或 < Lv72）共享复唱在 Lv94（`EnhancedHissatsuLevel`）由 120 秒缩短至 60 秒；当 3 闪齐备且无 `明镜止水`、距团辅开窗仅差 1 GCD（`1.3s < ExpectedInMs <= GcdMs + 1.3s`）且处于 0 闪垫步段（无连击或 `刃风/晓风` 起手）时让位 1 GCD 垫步，使 `雪月花`/`天道雪月花` 与 `燕回返` 落入团辅窗。终战前或停手前（`<= 1.4s`）若无法完成居合读条则使用 `叶隐` 折算余闪为剑气；爆发药按 `PartyBurstWindow.Phase` 对齐偶数分钟爆发，并经 `BurstPotionGuard` 校验 800ms 织入窗、2s 防重交、`Medicated (49)` 状态与 >15s 战斗/停手余量。

## 防御、控制面与设置

- **标准化命名命令（含 `CommandSpec`）**：
  - `mit.party.feint`（`牵制`）
  - `mit.self.tengentsu`（`天眼通` / Lv82 前 `心眼`）
  - `util.true_north`（`真北`）
  - `util.anti_kb`（`亲疏自行`）
- **自动减伤（`SamuraiMitigation`）**：先以 `ChannelGuard.IsChanneling(frame, ChannelGuard.SamuraiMeditateStatus)` 守卫「默想」引导不被自动减伤打断；响应宿主识别的团队伤害事件时，施法者 10y 可达且未被 `牵制` 覆盖时优先使用 `牵制`，否则在 4s 窗口内开启 `心眼` / `天眼通`；个人紧急自保在开启宿主「自动减伤」后按血线触发 `心眼`/`天眼通`（<= 35%）（`浴血` 由宿主共通技能统一管理）。
- **面板控件、私有设置、双预设与调试面板（`SamuraiSettings` + `SamuraiDebugPanel`）**：
  - 自动真北（统一由宿主共通动作 `CombatRoutineSettings.AutoTrueNorth` 控制；本包通过 `ManagesAutoTrueNorth()` 保留规则优先级与 `SuppressedOgcdMask`）：在明镜止水或阵风/士风后准备打身位终结技且不阻塞高优爆发能力技时自动开启 `真北`。
  - `potion`（公开开关，默认关闭）：在偶数分钟团辅或意气冲天窗口使用刚力爆发药。
  - `countdown-pull`（公开开关，默认关闭）：预拉倒计时最后 500ms 使用 `燕飞` 开怪。
  - `dungeon-save-burst`（公开开关，默认开启）：四人本道中残血波次保留长冷却爆发、双充能明镜留 1 层给 Boss，并跳过厚血小怪的残血 `彼岸花`；普通小怪的 `彼岸花` 门槛不受该开关影响。
  - `trash-higanbana-hp-multiple`（设置，默认 5，范围 2–20）：非 Boss 小怪的彼岸花厚血阈值（玩家最大生命倍数）；时间轴明确给出目标离场且剩余 `>= 24s` 时不使用该阈值。
  - `hold-gyoten-moving`（私有开关，默认开启）：移动中禁止自动释放 `必杀剑·晓天`，防止机制跑位期间误突进；静止或高难训练假人（`IsMoving` 为 `false`/`null`）零退化。
  - 双预设：`preset.high_end`（关闭 `dungeon-save-burst`、开启 `hold-gyoten-moving`）与 `preset.dungeon`（开启 `dungeon-save-burst`、`hold-gyoten-moving`，关闭 `potion` 与 `countdown-pull`）。
  - 独立调试面板 `sam.debug` 展示剑气/剑压进度条、雪月花闪、燕回返、风月/风花、明镜/意气冲天冷却及最近 24 条决策轨迹。

## 7.58 爆发对齐与多场景基准快照（Release x64，`eval-acr` Seeds=`1,2,3` + `audit-acr --grid`）

- **本轮核心策略优化（2026-12）**：
  - **120s 团辅对齐与错位爆发恢复（`SamuraiPolicy` / `SamuraiTracker` / `SamuraiContext` / `SamuraiOgcdRules` / `SamuraiGcdRules`）**：`BurstClock` 起手前导窗收窄至 `5s` 并引入 `OwnBurstLeadDelayMs = 4.3s`（检测到 `> 124s` 错位长停手或终战 `<= 25s` 时自动切 `0ms` 零延迟恢复）；移除 `意气冲天` 对 `waitingTimelineSettle` 的冗余阻挡；对 `闪影`/`残心`/`奥义斩浪`/`照破` 引入 30s 预备可跨窗承接（`CanCarry`）与临窗 `ExpectedWithin` 等待，消除无团辅提前 2–4s 泄爆发；团辅末窗与持有明镜层数时优先 `天道雪月花 > 奥义斩浪`。
  - **奇数分钟明镜保留、剑气管理与双目标/停手感知（`SamuraiMicroRollout` / `SamuraiGcdRules` / `SamuraiContext`）**：存在团辅队友或时间轴爆发窗时保留奇数分钟 `明镜止水` 层数以保底 2m 免费双 `天道雪月花`；剑气防溢阈值抬升至 `90` 并在 `Medicated` 爆发药窗口主动倾泻 `震天`；停手余量改用可转火 `GlobalDowntimeInMs`（全局停手与可攻击目标不一致时的停顿；`downtime_in_gcds` 离线特征仍读原始 `DowntimeInMs`，见 B13 S2）；修复拉远脱离近战时 `UseAoeIaijutsu` 误烧单目标 `天道` 的缺陷与 `ShouldUseEndgameTenkaGoken` 雪闪位掩码缺陷；支持双 Boss（`m2s`）自动给 6y 内副目标补挂 `彼岸花` 与临近刷新提前蓄雪闪。
- **`eval-acr` 默认 6 场景（Seeds=`1,2,3`）**：Mean rPPS **`474.44`**（vs 基线 `471.01`，**`+3.43` / `+0.73%`**）| Mean Contribution `209658.1`（`+1601.6` / `+0.77%`）| Support Share `29.18%`（`+1.13pp`）| Failed `0`
- **`eval-acr --suite stress`（4 场景，Seeds=`1,2,3`）**：Mean rPPS **`462.35`**（vs 基线 `460.80`，**`+1.55` / `+0.34%`**）| Mean Contribution `139040.4`（`+225.5`）| Support Share `26.55%`（`+1.84pp`）| Failed `0`（`stress-long-move 460.08`、`stress-buff-drift 480.43`、`stress-add-execute 480.51`、`stress-melee-disengage 428.38`）
- **`audit-acr --grid`（`free-390`, `horizon=150s`, `beam=96`, `potion=true`）**：`acr_rpps=532.44`（vs 基线 `525.07`，`+7.37`；Oracle `469.03`，`gap=-12.95%`，Top-5 反向分歧均 `<= 0.00/s`）| **Grid `20/20 PASS`**（`minRpps=223.69`、`minUptime=100.0%`、`failedActions=0`）| 热路径零分配 `0.00 B/frame`（`SamuraiMiniState` 60 B ≤ 64 B）。

| 场景 | 模式 | rPPS | 贡献 | 团辅窗占比 | GCD CPM | 失败动作 |
|---|---|---:|---:|---:|---:|---:|
| `free-390` | reactive | `483.48` | `203266` | `31.2%` | `27.5` | `0` |
| `lindwurm` | timeline | `487.45` | `198836` | `32.2%` | `27.6` | `0` |
| `m1s` | timeline | `483.31` | `268789` | `29.8%` | `27.6` | `0` |
| `m2s` | timeline | `311.94` | `183573` | `18.8%` | `24.8` | `0` |
| `m3s` | timeline | `481.28` | `325977` | `30.5%` | `27.6` | `0` |
| `aoe-3target` | reactive | `599.15` | `77507` | `32.6%` | `27.5` | `0` |

## 仅必暴计分与回归门槛

乱雪月花、回返雪月花、奥义斩浪、回返斩浪及天道的两种雪月花只保证暴击。按模拟器基准面板，直击率为 33.2%，这些战技的直击期望倍率从 1.25 变为 `1 + 0.332 × 0.25 = 1.083`。同一组出招在新旧计分下的原始威力一致。

`eval-acr` 使用种子 1、2、3，六场景平均计权威力为 473.92 rPPS。对受影响的三项回归下限，按 `旧门槛 × 新评分 / 旧评分` 换算后向上取到 5 的整数倍，使允许的相对降幅不增加。M2S 门槛保持 250，覆盖率、爆发对齐和失败动作断言均保持原值。

| 场景 | 原始威力 | 旧评分 | 新评分 | 旧门槛 | 新门槛 |
|---|---:|---:|---:|---:|---:|
| `free-390` | 112940 | 519.13 | 485.78 | 490 | 460 |
| `lindwurm` | 109890 | 521.99 | 488.54 | 495 | 465 |
| `m1s` | 149370 | 517.30 | 484.35 | 495 | 465 |

## 旧计分基准快照（`eval-acr`，Seeds=`1,2,3`）

- **Phase 3 栈上微前瞻与 Route A 接缝（`SamuraiMicroRollout` / `SamuraiMiniState` ≤ 64 B + `SamuraiResidualOverride`）**：新增 `SamuraiMiniState`（60 B）与 `SamuraiMicroRollout`，覆盖小怪跳过彼岸花、`<= 6*GcdMs` 终战天下五剑/天道五剑/叶隐收敛与 8y 拉远奥义波切处理，并接入 `SamuraiResidualOverride`（34 GCD / 35 oGCD 特征、`Batch2OptimizationRegressionTests` 与 `0.00 B/frame`）。`eval-acr` 6 场景均值 **`500.17 rPPS`**、`--suite stress` **`492.83 rPPS`**（Phase 2 `492.47`）、`audit-acr --grid --grid-suite all` **`23/23 PASS`**。
- 6 场景均值：rPPS `500.17`（vs 基线 `498.37`，`+1.80` / `+0.36%`）| 贡献 `222254.0`（vs 基线 `221421.7`，`+832.3` / `+0.38%`）| 团辅窗占比 `29.66%` | 失败动作 `0`

| 场景 | 模式 | rPPS | 贡献 | 团辅窗占比 | GCD CPM | 失败动作 |
|---|---|---:|---:|---:|---:|---:|
| `free-390` | reactive | `519.13` | `218251` | `32.0%` | `27.5` | `0` |
| `lindwurm` | timeline | `521.99` | `212927` | `34.0%` | `27.6` | `0` |
| `m1s` | timeline | `517.30` | `287694` | `31.3%` | `27.6` | `0` |
| `m2s` | timeline | `319.12` | `187795` | `19.5%` | `24.7` | `0` |
| `m3s` | timeline | `513.78` | `347984` | `31.0%` | `27.6` | `0` |
| `aoe-3target` | reactive | `609.72` | `78874` | `30.0%` | `27.5` | `0` |

## 历史回归快照（`SamuraiStrategyBenchmarkTests`，Seed=1）

| 场景 | 模式 | rPPS | 团辅窗贡献占比 | 爆发团辅对齐率 | 风月覆盖率 | 风花覆盖率 | 彼岸花覆盖率 | 失败动作 |
|---|---|---:|---:|---:|---:|---:|---:|---:|
| `free` (390s) | reactive | `499.97` | `28.06%` | `56.25%` | `100.00%` | `100.00%` | `93.60%` | `0` |
| `lindwurm` (390s) | timeline | `506.88` | `33.92%` | `75.00%` | `100.00%` | `100.00%` | `88.46%` | `0` |
| `m1s` (515.9s) | timeline | `507.26` | `31.04%` | `69.05%` | `100.00%` | `100.00%` | `91.39%` | `0` |
| `m2s` (573.3s) | timeline | `266.14` | `15.58%` | `25.00%` | `86.89%` | `81.14%` | `53.23%` | `0` |

## B13 有效射程、读条与脱离（S1–S3）

B13 为武士声明 v3 纯前瞻（`WithOutlook`）并修正读条可行性、有效射程/在途剑气与可转火停手语义；**未上 `WithCandidates`（有意）**，自动夜天/默想默认关闭。

### S1 读条前瞻与排队冻结

- **v3 能力声明**：`SamuraiPackageEntry` 增加 `.WithOutlook(policy.BuildOutlook)`，沿用旧 `Gcd:samurai-gcd`/`Ogcd:samurai-ogcd` 旧 `Resolve`；**未启用 `WithCandidates`**：选前不写任何待确认状态，`PostCast` 完全由实际 `Cast`/`History` 观测派生；受理后的排队冻结由宿主既有 `_pendingQueuedCast` 在 `host.Request==true` 且 attempt 记账后按实际提交的硬读条 GCD 建立（旧 Resolve 路径同样适用），不读 `AcceptedCandidate.Plan`、不要求 `CasterMoveCommitment`。
- **纯前瞻 `BuildOutlook`**：只读，不写 tracker/承诺/待生效状态/配额/冻结；`IsCasting`、引导/刚起手默想、`IsPostCastPending`、倒计时/脱战/离线残差激活、目标非当前/无当前目标、无解锁/资源证据、射程外、读条预算放不下、自身中心五剑/天道五剑 → 空。下一发用 `GcdEvalMode.ForecastConstrained` 求值，**仅在前瞻忽略当前实测移动**（“若此刻停步”，供 StopFlush；其余 `HardcastGuard`/停手/危险站位/驻留预算/射程/资源仍保守）。输出 `OutlookPlan{HorizonMs=500, Gcd=1 step}`：动作键 `midare-setsugekka`/`tendo-setsugekka`/`higanbana`/`ogi-namikiri`，`Target=ForObjectId(当前目标)`，`StartOffsetMs=ceil(max(0,GcdRemaining))`（>500 不预告），`CastTimeMs` 优先采样 `ActionStateSnapshot.CastTimeMs`、缺失回退 74+1300ms / 以下 1800ms（奥义 1300ms），`PositionLockMs=0`，`RangeYalms=6/8`；不要求 `IsUsable`/`IsOffCooldown`，要求 `Availability`/`IsUnlocked`/`IsResourceSufficient`/`ResolvedId`，目标 `ObjectId`=当前目标。
- **读条可行性 `SamuraiContext.CanStartHardcast(castMs)`**：规则见「读条门控」bullet；测试覆盖 1.3s 最终可读上限/800ms 拒绝、起手等待 100 放行/101 拒绝、已知驻留用滑步信用/未知回退旧 `MaxCast`。

### S2 有效射程、在途剑气与可转火脱离

- 有效射程：居合 6y、回返居合 6y、`Kaeshi: Namikiri`/奥义斩浪 8y、`Ogi Namikiri` 8y 且需站定预算、五剑 8y 实际命中数、`Enpi` 20y（强化/非强化，20.0 可/20.01 拒，不提前消耗强化）、`Gyoten` 20y/12y/15y 且 `IsDashSafe != false` 且 `IsBackdashSafe != false` 且非 `NoMovement`；`DamageDashMaxRangeYalms=15`；`EnpiRange=20`、`MaxMeleeRange=3` 等。
- 在途剑气：释放时即扣（`Tenka` 25、`Yaten` 10、`Zanshin` 50 等），`EffectiveKenki` 计在途，避免双算/超发；`Kaeshi` 瞬发回返不继承 `IsCastGcd`；800ms 动画锁/weave slots 共享预算。同步 50 级：1.8s 读条，锁定动作（回返/突进/后跳/奥义）不选。
- 可转火/停手：`GlobalDowntimeInMs` 实时停手（全局停手与可攻击目标不一致时的停顿）与目标可转火；M10S `watery_grave` 339713–391826ms 停手不倾泻、可攻击小怪不停手；FRU 目标差异不滞留/不提前倾泻；`GlobalDowntimeInMs` 分离后离线特征 `downtime_in_gcds` 仍读原始 `DowntimeInMs`。
- StopFlush 预停（HostObservable 测试）：移动中 Outlook 预告真、无冻结、无 attempt；停步后读条获选受理 → freeze=true 且 attempt Submitted；读条中强制移动 → `CastCancelled` → 清冻结/pending；`IsStopFlushDeferringCastNow` 在 GCD 就绪且无本地运动请求时按设计 false（未断言 true；宿主 StopFlush 由 `CollaborationOutlookTests` 44 例覆盖）。

### S3 默认关闭与未验证边界

- 自动夜天/默想已作为 B15b 默认关闭的独立私有设置实验实现（不进入公开浮层控件；手动默想仍受 `ChannelGuard` 保护、不被自动取消）；夜天仅做门控级验证，默想为完整闭环并补齐模拟器建模，见下节「B15b 独立职业实验（武士）」；不把“自动取消手动默想”当安全默认。
- **验收证据**：`SamuraiCombatRunTests` 77、`SamuraiStrategyBenchmarkTests` 4、`SamuraiDisengageTests` 21（新增）、回归 16；Release 构建 0 warning/0 error。`eval-acr --job sam --acr-dir Output/Release/ACR --suite all --seeds 1,2,3 --json artifacts/collaboration/sam-candidate.json --compare artifacts/collaboration/sam-base.json --fail-below-baseline` → `rPPS=468.47`（vs 基线 `468.47`，`0.00%`）、`contrib=180937.6`（`+0.0`）、`supp=27.77%`（`+0.00pp`）、`failed=0`，所有场景 delta 0；**仅不退化，不是收益证据**；`sam-base.json` 只读，SHA256 `32529D55…CE8` 未变。M10S Axis：`validate --level=all --encounter .../savage/m10s.encounter.json --job .../savage/ai.sam/m10s.job.json --acr-dir Output/Release/ACR` → PASS L1–L5，`errors=0`、`warnings=0`（无 FRU 式 `anti_kb` 警告）。
- **未验证边界**：SAM 仅 `WithOutlook`、未上 `WithCandidates`；真实宿主 `Request=false` 未单独注入（`CollaborationOutlookTests` 44 例覆盖）；真机/RTT/真实回放未验证；`eval-acr` 内置 10 场景不含 FRU，默想/夜天实验（默认关闭）无 Eval 证据；`SamuraiResidualOverride` 仍仅离线，`BuildOutlook` 在 residual 激活时返回空；离线 `downtime_in_gcds` 仍读原始 `DowntimeInMs`。

## B15b 独立职业实验（武士）

三项 SAM 实验均为**独立私有设置、默认 `false`、不进入 `ui.Controls`/浮层控制面板**（保持既有公开控制面）；每项只改一个变量并做 A/B 配对，触发计数/策略名事实由 `OnUpdate` 发布，`b15b-experiments.json` 记录 `caseId/variant/seed/opportunityId/enabledStrategy/triggerCount/evidence`。**默认全部关闭，无 Eval/真实回放，不宣称收益。**

### 回返预留（`experiment-kaeshi-reserve`）

- 仅当实验开启且 `Execute` 模态下证明完整时，才在 `Kaeshi` 规则暂缓立即回返，并同时暂缓 `OgiNamikiri`/`Midare`/`Tenka`（避免写入或遮蔽回返预备造成丢次数/覆盖）；`Higanbana`/明镜连击/普通连击/燕飞仍可作填充；无法证明时 `ShouldReserveKaeshi` 为 false，按原顺序立即使用、不空等、不刹停。
- 证明条件：① 当前静止、有合法目标、可立即使用的回返（雪月花/天道回返或五剑回返）且**状态剩余时长可读**（仅 `Gauge.Kaeshi` 遗留值或无独立剩余时长的 `Kaeshi: Namikiri` 不预留）；② 已知确定性移动段：`WorldHints.MovementPlan.IsAvailable`、非随机/非未来前瞻、`StartEarliestMs ∈ [0, 2*GcdMs]`、`DeadlineMs > StartEarliestMs`；③ 不过期：`remainingMs > DeadlineMs + 500ms`；④ 不超距：当前 hitbox 距离 + 移动段距离 ≤ 回返射程（雪月花 6y / 五剑 8y）；⑤ 目标在移动结束前仍可攻击：`GlobalDowntimeInMs` 未知或 > `DeadlineMs + 500ms`；⑥ 不冲突爆发窗：无生效团辅/自身爆发、`!ExpectedSoon`、`!DumpBeforeFightEnd`，`ExpectedInMs` 未知或 > `DeadlineMs + 2000ms`；⑦ 存在合法非回返填充（明镜/刃风系基础战技/燕飞），不空等。
- 触发计数 `sam.experiment.kaeshi_reserve_triggers` 按连续预留片段上升沿计一次（策略 `sam.experiment.kaeshi_reserve_strategy` = `reserve-kaeshi-before-movement`/`off`）。身位计划/真北/分队减伤/旧轴/人工覆写未改；测试覆盖默认关闭立即回返、开启后静止保留（改打 `hakaze` 填充、触发 1）→ 移动帧立即打 `kaeshi-setsugekka`（仍 1 次）、9 个负例（无移动计划、移动在 2 GCD 后、随机/未来前瞻段、回返将过期、移动后超距、生效团辅窗、无填充、关闭开关）。

### 自动默想（`experiment-meditate`，完整闭环）

- **启动**：新增 `Always:samurai-idle-ogcd` resolver（在旧 `Gcd`/`Ogcd` 前；默认关闭恒 `NoDecision`，不改变原链路），调用 `SamuraiPolicy.IdleOgcd`；仅在 `ExecutionWindow is { CanSubmitOgcd: false, CanSubmitIdleOgcd: true }` 且开关开启时尝试 `TryBuildAutoMeditate`，命中返回 `Meditate` + `AllowIdleOgcd = true`。准入：实验开启、战斗内、等级 ≥60、无任何合法/可攻击目标；未移动/未读条/`!HoldCasts`/未死亡、`ImminentSpecialMode == None`、`IsPositionSafe != false`；未处于默想/旧防抖、最近未被拒绝、默想就绪；**已知无目标窗口**（世界提示 `NextDowntimeInMs is null or 0 && NextDowntimeEndInMs > 0`，或同源时间轴当前停手窗且 `DowntimeEndMs > now`；未知不启动）；退出截止 = 最早(目标恢复可攻击、`MaxStationaryMs` 必须移动、终战剩余、`NextGuaranteedSelfDamageInMs`、`NextMitigationInMs`) 扣除退出余量 `200ms(取消) + clamp(EstimatedLatencyMs) + clamp(SafetyMarginMs)`，首跳最早 `now+3000ms`，截止前至少 1 跳有效且未溢出（剑气每跳 +10 至 100、剑压每跳 +1 至 3；皆满则 0 有效跳不启动）。每 3s 一跳、每跳 +10 剑气/+1 剑压、最多 5 跳（50 剑气）；`sam.experiment.meditate_triggers`/`..._ticks`（仅按实际观测增量 `max(Δmeditation, Δkenki/10)` 结算，不虚构）/`..._exits`；策略 `auto-meditate-idle-window`/`off`。
- **保持/退出/手动保护**：`TryBuildAutoMeditate` 记录选择时刻，`Observe` 在 1500ms 内看到 `ExecutionHistory` 的 `Meditate Submitted/Confirmed` 或状态 1231 记为自动保持并 `triggers++`（按尝试去重）；超时无受理/落地清选择可重试。保持期间 `ShouldHoldMeditateChannel` 继续 `StopLane` 保护自动引导（Gcd/Ogcd/AoeTargeting/目标选择统一走该判定）。退出触发（任一，置 `_meditateExitRequested` 并 `exits++` 一次）：开关关闭；出现可攻击目标；移动/读条/`HoldCasts`；位置不安全/特殊模式；剑气与剑压同时满；下一有效跳点会越过截止-退出余量；必要减伤请求（`SamuraiMitigation.Select` 自动让权 `RequestExitForMitigation()`）。退出后 `ShouldHoldMeditateChannel` 返回 false（覆盖状态 1231 与旧 1200ms 防抖），目标恢复后首个合法 GCD/oGCD 立即出手，由实际动作结束引导；状态未消失不虚构成功，直到观测消失才结算 ticks 并清理自动记录。**手动默想**：状态 1231 存在但无自动选择/受理记录时，永不置自动保持/退出；Gcd/Ogcd/AoeTargeting/减伤继续按原 `ChannelGuard` 保护，不自动取消。
- **模拟器建模**：`SamuraiActionTable` 为 `Meditate`（7497）新增 `GaugeEffects = [SamuraiGaugeModel.MeditateChannelStartEffect]` 作为通道开始信号（不新增量谱槽位）；`SamuraiGaugeModel` 按 `3s` 每跳结算 +10 剑气/+1 剑压（钳位 100/3、最多 5 跳），`OnPlayerStatusRemoved(1231)`（到期/取消/移除）立即停止后续跳点、不补发，`ResetToEmpty` 清通道态；`SamuraiSimulationHooks.EvaluateCondition(7497)` 在已处于默想时拒绝再次引导，任意其他动作立即移除 1231。`SamuraiJobFacts` 增 `MeditateTickIntervalMs=3000`、`MeditateMaxTicks=5`、`MeditateKenkiPerTick=10`、`MeditateMeditationPerTick=1`，`FactsHash` 更新为 `fc95d4017144e2c5fdd984cb60319568ddd74e84314d28b3f06f257e58e9fd89`（`AcrCommonTests.JobDefinitionsKeepFactsHashInSyncWithJobFactsHasher` 校验；B01 冻结的 `sam-base.json` 只读未改）。
- **测试**：`CollaborationExperimentTests`（共享）覆盖默认关闭不启动、手动默想在开关开启时 Always 不接管且 Gcd/Ogcd StopLane、已知窗口/一跳有效正例、未知/过短/移动/不安全/禁移/目标可选/满资源/未就绪负例、受理后 triggers=1、保持 StopLane、目标恢复 exits=1 且首个合法 GCD 立即 Execute、下一跳越截止提前退出释放守卫、必要减伤让权但手动受保护、模拟器 5 跳上限/到期/主动动作打断/移除取消、真实宿主 `HostObservable` 自动起手 12s 前已观测 ≥3 跳（≥30 剑气/3 剑压）且目标恢复后首个 GCD **12000ms ≤ 未引导对照 12000ms**、对照不起手，手动场景状态保持 14s 且 0 动作/0 取消。
- **边界**：真实服务器 tick 相位未对齐（模拟器从通道开始每 3s 跳、状态落地可能滞后 ~300ms）；移动取消以移除状态表达；死亡 `ResetGaugeModel` 清通道态；启动要求已知无目标窗口（未知不当长窗口）；退出余量 `200+latency+safety(默认 350ms)` 与 3s 首跳为保守常量，真机需实测校正；`NextMitigationInMs`/`NextGuaranteedSelfDamageInMs` 的生产填充取决于宿主提示来源。

### 夜天（`experiment-yaten`，仅门控级验证）

- 私有设置 `experiment-yaten` 默认 `false`；策略 `sam.experiment.yaten_strategy = yaten-gated-backdash / off`、触发计数 `sam.experiment.yaten_triggers`。仅在有显式后跳安全/目标/剑气/插槽/燕飞证据时于决策层触发（合成帧计数 1），默认关闭。
- **仅门控级验证，不是完整闭环，也未列为已验收生产策略**：未建模后跳 10y 实际位移/落点、双动作插槽执行、强化燕飞时序；无真机/回放验证。

### B15b 验收与边界

- `CollaborationExperimentTests` 20/20（4 个 case 的 A-off/B-on；BLM 3 + SAM 其余），最终三类验收 Release 复跑 `CollaborationExperimentTests` 20/20、`CollaborationCoverageTests` 9/9、`CollaborationComparisonTests` 10/10；全部定向回归类合计 493 例 0 failed（含 `SamuraiCombatRunTests` 77、`SamuraiDisengageTests` 21、`SamuraiStrategyBenchmarkTests` 4、`BlackMageCombatRunTests` 131、各 BLM 类、`UnifiedAcrControlSurfaceTests` 47 等）；`node tools/check-ui-copy.mjs` exit 0；`BlackMageCombatRunTests.DualPresetsAndChangelogConfigureHighEndAndDungeonModes` 的 `ui.Settings` 断言由 Lead 更新为允许唯一默认关闭实验项（其余断言保留）。B15b 当前读数：BLM 双点 A-off 0 / B-on 1；SAM 回返预留 0/1；SAM 默想 0/1（模拟器 5 跳）；SAM 夜天 0/1。
- **边界**：全部实验默认关闭、不进入公开控件、不改变既有公开控制面；无 Eval、无 FRU/M10S 真实回放、无真机角度/RTT/安全边距/取消恢复耗时/服务器 tick 验证；不宣称任何实验的实战收益；BLM 双点、SAM 回返预留仅合成帧证明；夜天仅门控级验证；自动默想有完整闭环与模拟器建模但真机未验证；`FactsHash` 变化已同步测试，B01 冻结产物未改。Benchmark gate 修复后 40/40 档通过（24 个 `*decisions` 档全部 0.00256 B/frame，baseline/caps 未改），与 B15b 实验无冲突；最终统一 verify all/FullGate 读数见 `docs/combat-routine-release-baseline.md`。

## 验证

```powershell
dotnet build acr/src/AEAssist.ACR.SamuraiAI/AEAssist.ACR.SamuraiAI.csproj -c Debug -p:Platform=x64
```
