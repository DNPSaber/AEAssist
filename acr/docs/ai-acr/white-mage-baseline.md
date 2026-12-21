# 白魔法师 PvE 基线

适用 1–100 级 PvE，按客户端解锁与同步等级计算伤害收益。循环键 `AEAssist.ACR.WhiteMageAI::ai.whm`，策略包位于 `Output/<配置>/ACR/WhiteMageAI/`（`WhiteMageAI.dll`）。

## 模块分工

| 职责 | 实现 |
|---|---|
| 包入口与时间轴 | `WhiteMagePackageEntry` 实现 `ICombatRoutinePackageHost`，将宿主 `ICombatTimeline` 注入 `WhiteMagePolicy` 并在 `OnEnter` / `OnUpdate` 零分配刷新 `AcrTimelineView`，注册 6 条带 `CommandSpec` 的标准控制面命令与 `WhiteMageDebugPanel`（`whm.debug`，经 `AcrDebugMonitor<WhiteMageDebugMetrics>` 采样） |
| 规则调度 | `WhiteMagePolicy` 维护 `HealerPartySnapshot` 并构建单帧栈上下文 `WhiteMageContext`，通过 `PriorityChain` 调度 `WhiteMageGcdRules` 与 `WhiteMageOgcdRules` |
| 职业事实 | 职业动作表 `WhiteMageActions` 与量谱/常量事实 `WhiteMageJobFacts` 由宿主 `AEAssist4.Jobs.WhiteMage` 提供 |
| 输出与时机 | `WhiteMageDamage` 以 `PriorityChain` + `readonly ref struct` 零分配求值：结合 `AcrTimelineView`（终战/停手/爆发窗/DoT 黑名单）、`RaidBuffQuery` 与 `PartyBurstWindow`（队友团辅窗检测）、`DungeonTrashQuery`（4 人本残血留神速/非应急法令/苦难/低血量 DoT）、平滑百合倾泻（临近满花优先防溢出抢救，0 溢出喂养血百合，临近不可选中停手期 <=45s 时蓄留非临满蓝花至停手期零损白嫖红花，爆发/爆发药期间非临近溢出保留百合，仅差 1 朵红花且窗内来得及落苦难时含 3T 2800 威力苦难均提前补花）、神速咏唱（纯急速）与真实队友团辅解耦以防苦难早泄于团辅落齐前、法令对齐 5 秒内临近爆发窗（仅在健康满蓝且不损失总次数时延后）、神圣视线临期抢救与 2–4 目标首领/假人天辉多目标维护（`2400ms + GcdLeadMs` 续跳，动态按神圣对比威力计算回本跳数，单体停手回本线 `12000ms`） |
| 治疗与减伤 | `WhiteMageHealing` 与 `HealerPartySnapshot` 接入 `HealerStatusQuery`（优先抢救 `WalkingDead` 死而不僵、在死刑前瞻及最低血坦克与常规单奶中均跳过未触发 `LivingDead` 行尸走肉的 `Benediction`/`Tetra`/`Aquaveil`/`Benison`），按血量、治疗能力技窗口、队员位置与覆盖选招；AoE 团减（全大赦 / 节制）由宿主「自动减伤」触发 |
| 驱散 | 自动康复已收归宿主「共通技能 → 自动康复」统一管理（默认开启，H1 从上到下、H2 从下到上） |
| 玩家控制 | `WhiteMageSettings` 提供 `heal`（自动治疗）、`moving_lily`（移动蓝花）、`delay_caress`（神爱延迟，默认关）、`potion`（双数分钟爆发意念药，默认关）与 `dungeon-save-burst`（四人本残血留爆发，默认开），并提供高难静默预设 `preset.high_end` 与日常预设 `preset.dungeon`；所有设置读取走 `SettingQuery.ReadBoolOrDefault` 安全回退。自动康复、复活与读条许可在宿主「共通技能」页配置 |

- **标准控制面命令（均附 `CommandSpec`）**：`mit.party.temperance`、`mit.party.liturgy`、`mit.party.plenary`、`mit.ally.benison`、`mit.ally.aquaveil`、`util.anti_kb`。
- **决策优先级（`WhiteMagePolicy` / `WhiteMageGcdRules` / `WhiteMageOgcdRules`）**：全大赦滞后群疗（避让 `WalkingDead` 与濒死队友）→ 死而不僵（`WalkingDead`）最高优单奶急救 → 常规紧急治疗 GCD → 常规治疗 GCD → 输出 GCD（`glare4-rescue` → `misery` → `lily-cap-rescue` → `dot-primary` → `glare4` → `dot-secondary` → `lily-blood-feed` → `holy` → `filler` → `dot-movement`）→ 空闲 oGCD（`AllowIdleOgcd` 防止低蓝空闲期卡住法令/神速咏唱）；自动康复由宿主「共通技能 → 自动康复」在 ACR 决策前统一调度；oGCD lane 优先治疗能力技（同样优先 `WalkingDead`、在死刑前瞻与最低血坦克处跳过未触发 `LivingDead`），空余插槽交输出能力技（`potion` 经 `BurstPotionGuard` 对齐神速咏唱 2 分钟爆发窗 → `presence` → `assize`）。
- **4 人本道中留爆发（`dungeon-save-burst`）**：开启后在 4 人本非 Boss 小怪波次（`DungeonTrashQuery.IsDungeonTrash`）进入残血收尾（`IsDyingPack()`）时保留 `PresenceOfMind`、非应急团血 `Assize`（`hurt >= 3` 应急团血仍放行）、`AfflatusMisery` 与低血量（`<= 25%`）目标的 `Dia`/DoT；Boss 战、训练假人与高难副本自动放行。
- **双预设隔离**：`preset.high_end`（`heal=false, moving_lily=false, build_blood_lily=true, dungeon-save-burst=false, delay_caress=false`）与 `preset.dungeon`（`heal=true, moving_lily=false, build_blood_lily=false, dungeon-save-burst=true, delay_caress=false, potion=false`）。
- **分摊预放**：开启「自动减伤」和「自动治疗」时，普通分摊标记优先放庇护所，连续分摊标记优先放礼仪之铃，无需先掉血。优先放在可达的被点名队友脚下，否则放在自己脚下。明确的分摊标记优先于时间轴多段提示。
- **避免重复预放**：普通分摊与时间轴或读条指向同一波伤害时，若状态或冷却显示已放出庇护所或礼仪之铃，后续穿插窗口不会为这波伤害再预放另一项。预计命中时间相差不超过 400 毫秒且已知的敌方动作 ID 不冲突时，视为同一波。按血量触发的紧急治疗不受影响。
- **连续分摊**时，若礼仪之铃处于冷却且未在场，优先使用节制。节制也不可用时沿用常规团减判断。
- **战斗中优先群疗**。先处理暗骑「死而不僵」和血量 ≤25% 的濒死急救。天赐祝福可用时优先于群疗和预放。其余情况下群疗优先于常规单疗，康复优先于常规群疗。常规群体 GCD 要求至少 3 人血量 ≤65%，法令的治疗判断要求至少 3 人血量 ≤80%。普通群体能力技不会为抢先治疗而推迟已就绪的 GCD。
- **单体治疗**在目标血量 ≤35% 时优先用安慰之心。有蓝花时救疗阈值为 25%，未学会安慰之心或无蓝花时为 50%。治疗和再生的单体兜底同样不超过 50%。神名和单体减伤保留 55% 判断。
- **预设切换**时，高难开启「主动攒红花」，日常关闭。两个预设都关闭「移动蓝花」。日常副本中连续走位可能耗尽蓝花，导致队友突然掉血时没有蓝花可用。玩家可手动调整，再次应用预设会重置该选择。未应用预设时两个开关初始均开启。
- **主动攒红花**（`build_blood_lily`）控制可读条时的输出用花。移动、暂停读条或允许读条时长不大于零时由「移动蓝花」控制。关闭相应开关后不为填补空转用花，但不限制治疗用花。红花未满时，蓝花满 3 朵或预计出手时有 2 朵且距满花 ≤2.5 秒，允许防溢出。红花已满且临近蓝花溢出时优先释放苦难之心。
- **神爱延迟**默认关闭。100 级自动减伤开启时，所有自动节制后均暂停常规 GCD，获得前置状态后优先使用神爱抚。穿插空间不足时让 GCD 转好后先放神爱抚，最多等待 2.5 秒。开启延迟后不暂停 GCD，等自身周围 20 米内至少 3 人血量不高于 80% 时再使用神爱抚。
- **全大赦期间的群疗**：自动治疗开启且本人施加的告解生效时，周围 20 米内至少 3 人（含自己）血量 ≤80%，优先使用狂喜之心、能覆盖至少 3 名伤员的愈疗、医济或其升级技能、医治。保留濒死急救，并检查群疗能否在告解结束前生效。告解期间暂停按血量补庇护所，普通分摊仍可预放。群疗确认后重新记录血量，等待下一段伤害。
- **连续分摊的全大赦**：礼仪之铃在冷却中且不在场、节制也在冷却时，距伤害落点不足 10 秒优先使用可用的全大赦。此时按每段实际掉血判断，周围至少 3 人掉血即可优先群疗，不要求降至 80%。
- **时间轴字段**：百合在 `jobGauge` 中使用 `lily`、`bloodLily`、`lilyRemainingMs`（满百合时剩余时间为 0）。
- **当前边界**：离线模拟以显式血线输入验证选招，未建治疗量/护盾吸收对账与训练模型。

## 策略评估基准快照（Release x64 `eval-acr --job whm --seeds 1,2,3`）

| 指标 | 当前基线 | 优化前 |
|---|---:|---:|
| Mean rPPS (default 6 场景) | `261.79` (`+6.84` / `+2.68%`) | `254.95` |
| Mean Contribution (default) | `113749.3` (`+1066.3` / `+0.95%`) | `112683.0` |
| Support Window Share (default) | `29.03%` | `29.25%` |
| Stress Mean rPPS (4 场景) | `229.07` (`0.00`) | `229.07` |
| `aoe-3target` rPPS | `374.49` (`+38.15`) | `336.34` |
| `m2s` / `lindwurm` rPPS | `245.68` / `240.27` | `244.10` / `238.98` |
| `audit-acr --grid` | `20/20 PASS` (`minUptime 100.0%`) | `20/20 PASS` |
| Dia Uptime | `99.20%` | `99.15%` |
| Misery / Glare IV In Support | `37.04%` / `93.33%` | `37.04%` / `93.33%` |
| Assize CPM | `1.52` | `1.52` |
| Lily Overcap / Expired Sacred Sight / Failed | `0.00ms` / `0.00` / `0` | `0.00ms` / `0.00` / `0` |

## 验证

```powershell
dotnet build AEAssist4.sln -c Release -p:Platform=x64
dotnet build acr/AEAssist.ACR.sln -c Release -p:Platform=x64
dotnet acr/test/AEAssist4.CombatRoutine.AcrTests/bin/x64/Release/AEAssist4.CombatRoutine.AcrTests.dll -automated -noColor -class AEAssist4.CombatRoutine.Tests.WhiteMageCombatRunTests -class AEAssist4.CombatRoutine.Tests.WhiteMageStrategyBenchmarkTests
dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll eval-acr --job whm --acr-dir Output/Release/ACR --schedules-dir test/AEAssist4.Simulation/Schedules --seeds 1,2,3
```

技能 ID、状态与等级按国服客户端核对，威力与团减按官方 7.5 [白魔法师技能指南](https://na.finalfantasyxiv.com/jobguide/whitemage/)，基础循环参考 The Balance 7.3 攻略。
