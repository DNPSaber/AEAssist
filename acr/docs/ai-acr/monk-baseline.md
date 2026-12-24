# 武僧 PvE 循环（7.58 CN）

适用 1–100 级 PvE，按有效等级与实时帧状态选招。循环键 `AEAssist.ACR.MonkAI::ai.mnk`，策略包位于 `Output/<配置>/ACR/MonkAI/`（`MonkAI.dll`）。时间轴 `jobGauge` 对外暴露 9 项自定义字段：`chakra`（0–10）、`beastChakra1`..`beastChakra3`（0–3）、`nadi`（0–2）、`opoOpoFury`（0–1）、`raptorFury`（0–1）、`coeurlFury`（0–2）与 `blitzRemainingMs`（0–20000）。

## 输出与爆发逻辑

- **纯优先级调度与身形循环（`MonkPolicy` + `MonkContext` + `MonkGcdRules` / `MonkOgcdRules` + `MonkMicroRollout` + `MonkResidualRules`）**：
  - 采用基于 `PriorityChain`、栈上只读求值上下文（`MonkGcdContext` / `MonkOgcdContext`）与栈上紧凑微前瞻（`MonkMiniState` / `MonkMicroRollout`）的零分配纯优先级链（`0.00 B/frame`，GC `0/0/0`）；关键时间阈值均以实时 `GcdMs` 无量纲倍数表达，自适应高/低技速与等级同步。
  - **相对爆发时钟（`BurstAnchorTracker` / `BurstRelativeClock`）**：`MonkTracker` 嵌入 `BurstAnchorTracker` 与 `EngagementGcdCount`（脱战或 `> 6s` 停手/无目标间隙重置，每次进战 GCD 按 `1200ms` 防抖递增），通过 `BurstClock`（`SinceLastBurstStartMs`、`UntilNextBurstStartMs`、`ObservedBurstCount`、`InActiveBurst`）替代绝对战斗时间截断（移除 `OpenerBurstDelay` 与 `PartyBurstWindow.Phase`），经 `ShiftedTwoMinuteBurstAfterDowntimeFiresPotionBrotherhoodAndPerfectBalance` 验证停手错峰后 2 分钟爆发自动重锚。
  - **Route A 零分配残差规则表（`MonkResidualRules.g.cs` + `MonkResidualOverride`）**：在手工与微前瞻骨架上挂载 2 条经 `eval-acr` 全量、`19/19` 网格及全量 `AcrTests` 单调门禁验证的零分配残差规则（`MonkGcdRules` 置于 `mnk.gcd.blitz` 之上、`MonkOgcdRules` 将 oGCD 分发置于 `HowlingFistRanged` 之下并通过 `GetSuppressedOgcdMask` 按位屏蔽对应能力技，严格遵守 5 斗气距红莲 `> 1s` 即泄的既有契约）；`MonkResidualOverride` 供离线 `eval-worker` / `optimize-acr` 免重编译注入候选规则数组（未激活时零开销直通）：
    1. `mnk.r2.ogcd.pb-preburst-1charge`（`ogcd: perfect-balance`）：`pb_pre_burst_window > 0.5 && opener_settled > 0.5 && has_formless <= 0.5 && rof_cd_gcds > 0.05 && !rof_ready && !bh_ready && !chakra_spend_now && fight_rem_gcds > 6 && downtime_in_gcds > 6`，在不抢占 `红莲极意`/`义结金兰`/满 5 斗气铁山靠的前提下放行奇数分钟与停手后 1 层充能 `震脚` 在 `红莲极意` 前预开，使双必杀/单必杀对齐爆发窗；
    2. `mnk.r2.sup.pb-hold-before-dt-4.0`（`suppress-ogcd: perfect-balance`）：`downtime_in_gcds <= 4 && fight_rem_gcds > 6`，距不可选中停手不足 4 GCD 时屏蔽 `震脚`，避免 3-GCD 震脚 + 必杀技在停手前断档浪费。
  - 单体按 `魔猿身形`（`双龙脚` 攒 1 层魔猿功力 → `连击`/`猿舞连击` 消耗功力并必定暴击）→ `盗龙身形`（`双掌打` 攒 1 层盗龙功力 → `正拳`/`龙颚正拳` 消耗功力）→ `猛豹身形`（`破碎拳` 攒 2 层猛豹功力 → `崩拳`/`豹袭崩拳` 消耗功力）循环；处于 `无相身形` 时优先打魔猿高威战技。
  - 自身周围 5 码内可攻击目标达到 3 个（或近战单体够不到但 5 码范围内存在敌人）时使用范围连击。94 级起三目标且可近战时，魔猿用范围技，盗龙和猛豹用单体战技；其中 92 级起三目标若已持有现成魔猿功力（`OpoOpoFury > 0`，常规魔猿/无相身形或震脚中均可触发），优先以 `猿舞连击`（460 必暴）兑现后再切回 `破坏神脚`（360 必暴），无功力时仍打 `破坏神脚`；30–44 级用单体盗龙推进至地烈劲；关闭框架 AoE 后保持单体循环与单目标能力技。
- **震脚与必杀技（`Masterful Blitz`）**：
  - `震脚`（2 充能，40s 回转）对齐 `红莲极意`（60s）释放：预开路径通过 `TimelineAllowsPerfectBalancePreBurst`（`<= 3 * GcdMs + ProcMarginMs`）与 `MonkMicroRollout.ComputeOptimalPbPreBurstLeadMs`（基于 `GcdMs` 无量纲倍数计算预开提前量）前瞻必杀技落地窗口，确保高难时间轴起手第 1 个 GCD（`双龙脚`）后即可预开震脚；2 层或临近 2 层满溢（`<= 3 * GcdMs`）时在 `红莲极意` 就绪前预开窗内预开，单层充能仅在起手（`RofCd == 0`）预开而奇数分钟等待 `红莲极意` 开启后再进震脚以覆盖全部震脚战技。
  - 红莲尾声防漏拍与防抢跑保护：通过 `MonkMicroRollout.CanCompleteBlitzInsideRof`（`K <= 5` 步栈上直线推演，计入 `GcdRemainingMs`、可能插队的临期 `乾坤斗气弹`/`绝空拳` 与 `3 - BeastChakraCount` 战技 GCD）与 `CanHoldForNextRofWithoutOvercap` 判定必杀技是否仍在当前红莲极意有效期内或能否无溢出保留至下轮红莲前，从而稳定维持奇数分钟单必杀（`凤凰舞`）、偶数分钟双必杀（`梦幻斗舞` + `真空波`）对齐 2 分钟团辅；防 2/2 充能溢出分支（`pbOvercapSoon`）仅在 `<= 1 * GcdMs` 临近满溢且下轮红莲距今 `> 7.5 * GcdMs` 时触发，避免在 2 分钟红莲前提前交震脚导致 `梦幻斗舞` 抢跑出爆发窗；终战或停手前无下一轮红莲时自动放行倾泻。
  - 在 `无相身形` 未消耗完前（除非红莲剩余 `<= 5 * GcdMs` 且能覆盖必杀技）、`BlitzRemainingMs > 0` 或刚释放震脚 `1s` 内延后开启以免覆盖免费身形或未打必杀。
  - `ProtectPerfectBalance`：震脚生效期间、刚释放震脚 `1s` 内与 60 级及以上待发必杀技（`Level >= MasterfulBlitzLevel && BlitzRemainingMs > 0`）期间，对近战可达且非终战/停手倾泻场景保护震脚序列，不让 `乾坤斗气弹` 或 `绝空拳` 插队覆盖；50–59 级尚未习得 `必杀技` 时在 3 层震脚战技打完后立即退回常规身形连击，战前 `演武` 同样不因 50–59 级累积的兽形查克拉受阻。
  - 按当前命轮状态构造兽形查克拉：`opener-blitz` 为 `auto` 时，存在团队团辅职业或高难时间轴（非四人本且剩余战斗时长 `> 125s`）时，起手 40s 内采用双太阴（0m 双 `真空波` → 1m `凤凰舞` → 2m/4m/6m/8m 起 `梦幻斗舞` 稳定落入 2 分钟团辅爆发窗）；四人本与单人无团辅木桩保持太阴 → 太阳 → 梦幻斗舞顺序。手动可选 `yin-yang`（阴阳）、`yang-yin`（阳阴）、`double-yin`（双阴）与 `double-yang`（双阳），按本场战斗前 2–3 个必杀技执行所选命轮顺序并覆盖自动策略，之后回到缺什么补什么的常规判断。
- **团辅、回应战技与斗气（`BurstCycleAnchor` + `PartyBurstWindow` + `PartyBuffOverlapQuery` + `AcrTimelineView`）**：
  - 起手在相对进战 3 GCD / 爆发锚点铺垫后开启 `义结金兰`（120s，全队 +5% 伤害与斗气获取；开启前经 `PartyBuffOverlapQuery.HasOtherPartyMemberBuff` 避让同队其他武僧已施放的 `义结金兰`）与 `红莲极意`（60s，自身 +15% 伤害），并在接近 `PartyBurstWindow` 预期团辅窗或时间轴 `BurstWindows` 前做短停留（`<= 2.5s`）以使两者完整落入爆发窗；偶数分钟爆发药通过 `ctx.BurstClock.IsWithinBurstWindow(25_000, preBurstLead)` 与 2 分钟 `义结金兰`/团辅锚点守卫在 `红莲极意`/`义结金兰` 或团辅窗极临近（`<= 3s`）且具备有效输出接触（`HasUptime`）时提前 1 拍顺插，完整覆盖双必杀技与 `乾坤斗气弹`/`绝空拳`，并经 `BurstPotionGuard` 校验 800ms 织入窗、防重交、>15s 战斗/停手余量及道中留爆发保护。
  - `疾风极意`（90s）若距离下轮 `红莲极意` `<= 6s`（含红莲已就绪待团辅落齐且非道中扣留）且战斗与停手余量充足则短等对齐红莲，否则卡 CD 释放；100 级 `乾坤斗气弹`（20 码，附加 `无相身形`）与 96 级 `绝空拳`（10 码直线）在爆发期优先打出或临期抢救（红莲即将开启时 `绝空拳` 短等），同时不覆盖未消费的 `无相身形` 与震脚必杀链。
  - 斗气防溢出与常规消费分离：在爆发药/震脚/真北之上设 `mnk.ogcd.chakra-overcap`（义结金兰期间 ≥ 8 斗气、常态 ≥ 9 斗气立即倾泻防溢出），常规 5 档斗气保持在震脚之后以免延迟震脚落地；当 `红莲极意`、`义结金兰` 或预期团辅极临近（`<= 1s`）且当前斗气未达防溢出阈值时让路高优爆发。太阳震脚（`PickPerfectBalanceGcd`）在红莲极意开启前优先消耗无功力生成器，开启后优先消耗高威力功力战技；原生 `< 4 * GcdMs` 停手前震脚屏蔽（融合 `frame.WorldHints.NextDowntimeInMs`）覆盖双目标/群体与 60–99 级；高难环境兼容空 `IsBoss` 目标（`AllowNullBossInHighEndDuty` / `IsBossOrHighEndTarget`）。
  - **远距空闲斗气接入 `ResolverLane.Always`（`IdleOgcd`）**：注册 `monk-idle-ogcd` 经 `AcrResolverRouter.FilterIdleOgcd` 仅放行带 `AllowIdleOgcd = true` 的远程 `空鸣拳`/`万象斗气圈`（绝不放行常规爆发/真北）；当离开近战且无 5 码范围命中（`!HasUptime`）而目标处于 10 码直线内时，若满足直线多目标净收益、高斗气防溢出（`>= 9`）、终战/停手前倾泻，或开启 `auto-meditation` 且远距满斗气持续达到 `3_000ms` 防抖窗（避免短时拉扯把 `400` 威力 `阴阳斗气斩` 贱卖给单目标 `160` 威力并触发跨边界 `冥想` 延迟），则主动通过 `IdleOgcd` 倾泻 `万象斗气圈` 并衔接 `1s` `冥想` 回充斗气。
- **战前准备、副本留爆发与停手/终战（`AcrTimelineView` + `DungeonTrashQuery`）**：
  - 脱战时即使没有目标或倒计时，也可按 `auto-meditation` 开关用 `铁山斗气`/`万象斗气` 补满 5 斗气。战前 `演武` 限倒计时剩余时间大于 0.5 秒且不超过 15 秒，或选中训练假人/迷宫副本，且需缺少 `无相身形`、无剩余震脚层数、无三枚兽形查克拉且 `BlitzRemainingMs <= 0`。倒计时自动突进受私有开关 `hold-thunderclap-moving`（默认 `true`）及宿主 `frame.WorldHints` 安全门控（`IsDashSafe != false` 且 `ImminentSpecialMode != WorldSpecialMode.NoMovement`）保护，移动中或危险机制窗口暂缓 `轻身步法`。
  - 开启 `dungeon-save-burst`（默认 `true`）时，四人本小怪残血波次与无时间轴四人本 Boss 极残血（`<= 5%`）保留 `义结金兰`、`红莲极意`、`疾风极意` 与双充能 `震脚`；高难、团本、带时间轴战斗与训练假人自动放行。
  - 停手前或终战前 `<= 6 * GcdMs` 窗口内激活零分配栈上精确微搜索（`MonkMicroRollout.TryPickEndWindowAction`，深度 ≤ 6、节点上限 128、`0.00 B/frame`），纳入准确必暴相对倍率（`1.3925`）、爆发药/团辅剩余窗口与义结金兰 10 斗气上限（Lv88+ 战技额外斗气），并在剩余步数无法完成必杀技时仍选择最高威力震脚战技，统筹 `Masterful Blitz`、`Fire's Reply` / `Wind's Reply`、残余 `Perfect Balance` 与 `Six-Sided Star` 收尾；近战远离 8y–15y 时按 10y/20y 射程优先级优先使用 `Wind's Reply` / `Fire's Reply`，红莲/金兰尾 `<= 2s` 提前放行 10y `Enlightenment`。

## 减伤、控制面与面板

- **自动减伤（`MonkMitigation`）**：响应宿主识别的团队伤害，优先对 10 码内可达施法者施放 `牵制`（98 级起 15s），其次使用个人减伤 `金刚极意`（20% 减伤与 `金刚周天预备`），最后在临近判定（`<= 3s`）且附近有队友时使用 `真言`。开启宿主的「自动减伤」时，战斗内按血量自动穿插 `金刚周天`（`浴血` 由宿主共通技能统一管理）。
- **标准化控制命令（`MonkCommands`）**：注册 `mit.party.feint`、`mit.party.mantra`、`mit.self.riddle_of_earth`（若 `金刚周天预备` 生效中则转为施放 `金刚周天`）、`util.true_north` 与 `util.anti_kb`，均附带 `CommandSpec` 元数据供时间轴脚本与 `export-api` 导出。
- **面板、双预设与调试视图（`MonkSettings` + `MonkDebugPanel`）**：提供 `auto-meditation`、`auto-form-shift`、`countdown-pull`、`potion` 与 `dungeon-save-burst` 开关（自动真北统一由宿主共通动作 `CombatRoutineSettings.AutoTrueNorth` 控制，本包通过 `ManagesAutoTrueNorth()` 保留在 `MonkOgcdRules` 中的精细优先级）、私有设置 `hold-thunderclap-moving` 与 `opener-blitz`（起手必杀技命轮组合：自动/阴阳/阳阴/双阴/双阳）、高难（`preset.high_end`）与四人本（`preset.dungeon`）双预设、5 组对应标准热键（保持 5 槽浮窗锁点）及独立调试面板（斗气/兽形查克拉进度条、命轮、三系功力、当前身形、红莲/金兰/疾风/震脚冷却与决策轨迹）。

## 模拟基准快照（`eval-acr` 三种子均值，Release x64）

以下为当前默认配置（含 Route A 2 条残差规则与 Layer 2++ 终战栈上微搜索）在离线模拟六类标准场景（`eval-acr --job mnk --seeds 1,2,3`，含 `free-390` / `lindwurm` / `m1s` / `m2s` / `m3s` / `aoe-3target`）中的实测读数（均分 **`429.46 rPPS`** vs baseline `+0.14`, `contrib 192386.5` `+77.6`, `supp 26.05%` `+0.04pp`, 压力 `--suite stress` **`412.69 rPPS`** `+0.18`, `audit-acr` 150s+药 **`467.63 rPPS`** `gap -2.40%` **`20/20 PASS`**, `failedActions=0`；`Benchmarks` 实测 `monk decisions` 为 **`0.00 B/frame`**）。

| Scenario | Mode | rPPS | Contrib | Supp% | Failed |
|---|---|---:|---:|---:|---:|
| `free-390` | reactive | `435.42` | `188100` | `29.8%` | `0` |
| `lindwurm` | timeline | `442.49` | `185537` | `28.7%` | `0` |
| `m1s` | timeline | `430.65` | `245802` | `25.4%` | `0` |
| `m2s` | timeline | `268.65` | `163134` | `16.9%` | `0` |
| `m3s` | timeline | `427.22` | `296453` | `23.5%` | `0` |
| `aoe-3target` | reactive | `572.31` | `75294` | `32.0%` | `0` |

## 验证

```powershell
dotnet build acr/src/AEAssist.ACR.MonkAI/AEAssist.ACR.MonkAI.csproj -c Debug -p:Platform=x64
```

注：动作 ID、等级、复唱、充能、射程、状态 ID 与中文译名均核对国服 7.58 客户端数据（`MNK.json`、`role-actions.json`、`statuses.json`）及官方技能机制。
