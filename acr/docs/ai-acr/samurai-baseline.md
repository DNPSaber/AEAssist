# 武士 PvE 循环（国服 7.58）

适用 1–100 级 PvE，按有效等级与游戏实时状态选招。循环键 `AEAssist.ACR.SamuraiAI::ai.sam`，策略包位于 `Output/<配置>/ACR/SamuraiAI/`（`SamuraiAI.dll`）。时间轴 `jobGauge` 导出 `kenki`（0–100）、`meditation`（0–3）、`sen`（0–7）与 `kaeshi`（0–4）四个字段。

## 输出与爆发逻辑

- **纯优先级调度与三闪循环（`SamuraiPolicy` + `SamuraiContext` + `SamuraiGcdRules` / `SamuraiOgcdRules`）**：
  - 采用基于 `PriorityChain` 与栈上只读求值上下文（`SamuraiGcdContext` / `SamuraiOgcdContext`）的零分配纯优先级链；`SamuraiPolicy` 维护跨帧时间轴与切片缓存并驱动 `SamuraiGcdRules` / `SamuraiOgcdRules` 求值。
  - 单体连击以 `刃风` / `晓风`（Lv92）起手，按自身 `风月`（+13% 伤害）、`风花`（13% 咏唱/复唱加速）与缺闪顺序推进 `阵风 → 月光`（月闪）、`士风 → 花车`（花闪）与 `雪风`（雪闪）。
  - 3 闪齐备后打出 `纷乱雪月花` 或 `天道雪月花`（Lv100 明镜止水赋予 `天道`），并立即接续对应 `回返雪月花` / `天道回返雪月花`。
  - 3+ 目标时切入 `风雅` / `风光`（Lv86）→ `满月` / `樱花` 循环，2 闪打出 `天下五剑` / `天道五剑` 并接续对应回返五剑；当目标位于 `3.1–5.0y`（超出 3y 近战但仍在 5y 圆形范围内，如双目标走位期）且开启群攻时，自动以 `风光 → 满月/樱花` 维持双 buff 并通过 8y 五剑/6y 居合避免断档。
- **读条门控、彼岸花 DoT 与时间轴感知**：
  - 通过 `FrameQuery.CannotHardcast` 检测移动禁读条状态，在移动中暂缓 `奥义斩浪`、`雪月花/天道雪月花`、`天下五剑/天道五剑` 与 `彼岸花` 的读条。
  - 1 闪 `彼岸花` 严格在自身持有 `风月`、非明镜止水连击中、目标未进 `TimelineSchedule.DotBlacklist`，且剩余战斗/停手/离场时长 `>= 24s` 时施加；残余 `<= 5s`（临近团辅末窗 `<= 8s`）时以 `晓风 → 雪风 → 彼岸花` 两步刷新。非 Boss/训练假人/玩家角色的小怪默认不挂 `彼岸花`，仅最大生命达到玩家最大生命 `trash-higanbana-hp-multiple` 倍（默认 5，范围 2–20）的厚血小怪（如高难团本精英 add、副本厚血小怪）放行；时间轴明确给出目标离场且剩余 `>= 24s` 时优先按时间轴放行。4 人本残血波次在 `dungeon-save-burst` 开启时仍按单怪 `<= 40%` / 怪群均值 `<= 45%` 跳过（含厚血小怪），高难非 Boss 目标血量 `<= 35%` 时也不再续。
  - 双 Buff 就绪且急需补 `彼岸花` 时，非即将满层溢出的第二层 `明镜止水` 延后一拍待 DoT 挂上后再开，使首轮 `彼岸花` 吃满 `风月` 与开场团辅快照。
- **通道保护、突进安全与资源倾泻（`ChannelGuard` + `PartyBurstWindow` + `AcrTimelineView`）**：
  - `Gcd` 与 `Ogcd` 入口首位接入 `ChannelGuard.HoldIfChanneling(frame, ChannelGuard.SamuraiMeditateStatus)`（状态 `1231`），引导「默想」期间返回 `ResolverResult.StopLane` 阻止常规队列打断。
  - `意气冲天`（120s，+50 剑气）在剑气 `<= 50` 且非禁止爆发时开启，起手前 5 秒或低剑气（`<= 35`）时不因临近团辅而空转 120 秒冷却；当 `意气冲天` 在 1 GCD 内转好且剑气 `> 40` 时允许提前倾泻 `震天`，防止下发 GCD 推高剑气卡死爆发。触发 `奥义斩浪` → `回返斩浪` 与 `残心`（Lv96，50 剑气）；`奥义斩浪` 仅在团辅激活、无即将开窗的团辅或临期/停手/终战时释放（不以自身状态短路等待）。`震天` / `九天` 在持有 `残心预备` 时预留 50 剑气、临近 `闪影` / `红莲` 时预留 25 剑气（若残心余量 `<= 6s` 且剑气不足兼顾则优先放行残心），并在剑气 `>= 85` 或即将开启 `意气冲天` 前自动倾泻防溢出。
  - `必杀剑·晓天` 仅在非移动（受 `hold-gyoten-moving` 默认开启保护）、宿主 `frame.WorldHints` 允许突进（`IsDashSafe != false` 且 `ImminentSpecialMode != WorldSpecialMode.NoMovement`）且满足双插或安全插槽余裕时，用于团辅终窗 / 停手 / 终战前倾泻 `10–24` 剑气，或单目标离开近战位时突进追击；近战外使用晓天要求目标未在读条（`IsCasting` 读不到时按旧行为放行），近战位内的爆发尾窗倾泻不受影响。四人本残血小怪（`DungeonSaveBurst` 开启）自动跳过低收益 `意气冲天` / `闪影` / `红莲` / `明镜止水`（含低等级单层明镜，双充能保持留 1 层给 Boss），Boss 与训练假人自动放行。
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
  - **奇数分钟明镜保留、剑气管理与双目标/停手感知（`SamuraiMicroRollout` / `SamuraiGcdRules` / `SamuraiContext`）**：存在团辅队友或时间轴爆发窗时保留奇数分钟 `明镜止水` 层数以保底 2m 免费双 `天道雪月花`；剑气防溢阈值抬升至 `90` 并在 `Medicated` 爆发药窗口主动倾泻 `震天`；合并 `Frame.WorldHints.NextDowntimeInMs` 到停手余量；修复拉远脱离近战时 `UseAoeIaijutsu` 误烧单目标 `天道` 的缺陷与 `ShouldUseEndgameTenkaGoken` 雪闪位掩码缺陷；支持双 Boss（`m2s`）自动给 6y 内副目标补挂 `彼岸花` 与临近刷新提前蓄雪闪。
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

## 验证

```powershell
dotnet build acr/src/AEAssist.ACR.SamuraiAI/AEAssist.ACR.SamuraiAI.csproj -c Debug -p:Platform=x64
```
