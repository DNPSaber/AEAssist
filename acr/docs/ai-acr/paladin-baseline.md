# 骑士 PvE 循环

适用 1–100 级 PvE，按有效等级、7.58 国服动作表与游戏就绪状态选招。循环键 `AEAssist.ACR.PaladinAI::ai.pld`，策略包位于 `Output/<配置>/ACR/PaladinAI/`（`PaladinAI.dll`）。忠义值在时间轴 `jobGauge` 中使用 `oath` 字段（槽位 0，值域 `0..100`）。

## 输出与爆发逻辑

- **单体与 AoE**：单体沿「先锋剑 → 暴乱剑 → 王权剑（60 级前战女神之怒）」积攒资源，76 级起王权剑连击付与「神圣魔法效果提高」与「赎罪剑预备」，依次衔接「赎罪剑 → 祈告剑 → 葬送剑」与瞬发「圣灵」（4 级后连击、赎罪三段与偿赎剑持续恢复魔力）。自身 5 码内达 3 个可攻击目标（或 76 级前 / 非首领小怪 / 脱离近战 3 码但仍在 5 码内达 2 个目标）切「全蚀斩 → 日珥斩」，并在多目标时按命中数对比「圣环」与「圣灵」威力。
- **战逃反应与绝对统治爆发窗（60s / 120s）**：
  - 单目标 64 级以上起手等待「王权剑」付与预备（或约 4.5s 后第二拍暴乱剑）于约 `5.6s` 开启「战逃反应」（+25% 伤害，20s），随后若启用爆发药且织入窗充足则优先织入爆发药再接「绝对统治 / 安魂祈祷」（60s 复唱，4 层安魂与悔罪预备），使战逃反应、绝对统治与后续爆发全覆盖 2m 团辅与爆发药窗口；3+ 目标、2 目标/近战外（> 2s 门限）及 64 级以下沿用快开起手。
  - 90–100 级爆发期内按「悔罪 → 信念之剑 → 真理之剑 → 英勇之剑」倾泻 4 层安魂，100 级解锁并立刻插入「荣耀之剑」（1000 威力能力技）；54 级以上优先将「沥血剑」（700 威力）打进战逃反应。
  - 神圣魔法效果提高与安魂祈祷并存时，优先适用并消耗神圣魔法效果提高而不扣减安魂层数；进入下一轮战逃反应前若不覆盖王权剑/日珥斩预备，优先保留高威力「葬送剑」与「神圣魔法效果提高」进爆发。
- **能力技与时间轴对齐（`PartyBurstWindow` + `AcrTimelineView`）**：
  - `PartyBurstOptions` 启用 `AllowNullBossInHighEndDuty: true`，使无显式 `IsBoss` 标记的高难多目标副本也能正常对齐 2 分钟团辅窗；「偿赎剑 / 深奥之灵」与「厄运流转」在战逃临近（`<= gcdMs`）时短暂等待以落入 25% 增伤窗；「调停」（2 层充能）在战逃反应或团辅窗内倾泻，其余时间保留充能并在临近溢出（`2 * gcdMs`）或停手前泄出一层防停转。
  - 借助 `AcrTimelineView`（无轴时回落 `WorldHints.NextDowntimeInMs`）感知终战（`<= 3 * gcdMs`）与停手窗口（`<= 2 * gcdMs`），停手前避免白开战逃/绝对统治并抢救临期预备技能。

## 架构、防御与设置

- **规则链与调试面板**：`PaladinPackageEntry` 注入 `ICombatTimeline` 并在 `OnEnter` / `OnUpdate` 维护 `MotionStateTracker` 与 `AcrDebugMonitor<PaladinDebugMetrics>`；`PaladinPolicy` 聚合单帧上下文 `PaladinGcdContext` / `PaladinOgcdContext`，通过 `PriorityChain` 依次求值 `PaladinGcdRules` 与 `PaladinOgcdRules`（`PaladinGcdRules` 在倒计时圣灵、濒死深仁厚泽与远程圣灵兜底处检查 `FrameQuery.CannotHardcast`），并暴露独立调试面板 `PaladinDebugPanel`（`pld.debug`）。
- **通道保护（`ChannelGuard`）**：引导「武装戍卫」（Buff `1175`）期间，`PaladinPolicy.Gcd` / `Ogcd` 与 `TankDungeonEnmity.Pull` / `Gcd` / `Ogcd` / `IdleOgcd` 首位均返回 `ResolverResult.StopLane` 全面停手，`PaladinDefense.Mitigation` 与 `TankBusterMitigation` 同样通过 `ChannelGuard.IsChanneling` 返回 `null`，避免抢招误打断通道。
- **拉怪停稳与小怪互斥减伤链（`MotionStateTracker` + `TankMitigationPlanner`）**：`PaladinPackageEntry` 在 `OnEnter` 重置、`OnUpdate` 追踪移动/静止与失目标时长；开启「自动减伤」后，在四人本非 Boss 战中需停稳（连续静止 `>= 1000ms`）且自身周围 5 码内至少有 4 只血量各自 ≥ 40% 的小怪时，按「极致防御/预警 → 铁壁 → 亲疏自行 → 壁垒 → 雪仇」互斥轮转，任意减伤生效或 1500ms 回包窗口内不叠交，无敌期间也不开小怪减伤；移动途中暂缓交大减。常规自保（`PaladinDefense.Personal`）同样对「亲疏自行」（`ArmsLengthStatus` 及 1500ms 内施放）保持互斥，避免叠交。进入 Boss 战或检测到存活的敌对 Boss 已进战时，自动退回 Boss 减伤逻辑。
- **自动打断与标准命令（`InterruptQuery`）**：开启 `auto-interrupt`（默认开启）时，oGCD 窗口在好友/小怪减伤之后、仇恨与输出能力技之前扫描近战可及且准入的敌方读条，自动施放「插言」；同步暴露 `util.interrupt` 命名命令及 `CommandSpec`。
- **四人本残血留爆发（`DungeonTrashQuery`）**：开启 `dungeon-save-burst`（默认开启）时，四人本非 Boss 小怪进入残血收尾阶段（`IsDyingPack()`）自动保留「战逃反应」、「绝对统治 / 安魂祈祷」以及非临近溢出充能的「调停」（Boss、训练假人与高难副本自动放行）。
- **移动防误突进与濒死深仁厚泽自救**：私有开关 `hold-intervene-moving`（默认开启）在角色移动期间暂缓自动「调停」，且接入宿主 `frame.WorldHints` 位移安全门控（`IsDashSafe != false` 且 `ImminentSpecialMode != WorldSpecialMode.NoMovement`）；私有开关 `auto-clemency`（默认关闭）开启后，站定（`!FrameQuery.CannotHardcast`）、Lv ≥ 58 且 MP ≥ 2000 时，若自身 HP ≤ 30%（或小队存在治疗职业且全部阵亡同时自身 HP ≤ 50%），在 GCD 极高优先级（倒计时之后、`requiescat-urgent` 之前）对自己施放「深仁厚泽」。
- **自动减伤与钢铁信念**：接入统一 `TankMitigationQuery` / `TankMitigationPlanner` Boss 读条感知分层减伤。宿主的「自动减伤」统一控制自身常规自保（神圣领域、圣盾阵/盾阵、壁垒、极致防御/预警、铁壁；常规兜底在 Boss 死刑读条较早时暂留圣盾阵与长减，无 Boss 威胁且忠义 ≥ 95 时自动泄圣盾阵防溢出）、死刑分层减伤（普通本默认在 `<= 2.4s` 窗单交圣盾阵，短减不可用时兜底长减；高难本、高危/多段死刑或血量 ≤ 75% 提前开铁壁/极致防御/壁垒并设 `IsPreparation`，含 1500ms 落地防抖，临近命中再叠加圣盾阵）与 AoE 团减（近身优先雪仇，高威胁或多段分摊再叠圣光幕帘）；**自动开启盾姿（钢铁信念）由宿主统一管理**。
- **强制 1 血保护（`auto-invuln` + `TankHpToOneTracker`）**：自身 HP 恰为 1 或已知强制 1 血技能（佐迪亚克「悲痛」等）命中后，暂缓 `Personal` 的自动无敌（神圣领域），其余个人自保仍可使用，血量回到 12% 以上解除；`auto-invuln` 默认开启，所有预设不强制关闭；死刑无减伤兜底仍可自动交无敌。
- **保留 50 忠义**（`reserve-oath`，战斗控制，默认关闭）：开启后，常规自保与死刑自动减伤仅在忠义满 100 且没有干预或保护消耗在途时使用盾阵或圣盾阵。忠义不足时可用长减应对死刑。干预、保护、手动施放和时间轴明确下达的指令不受此开关限制。
- **干预与保护**：开启「自动减伤」且 ≥ 62 级时，对 30 码内存活队友在死刑点名时（经统一坦克无敌覆盖与干预/保护状态检查确认未受保护后）提前施放「干预」，或常规战斗中优先自保后保护血量最低且 ≤ 50% 的队友；同时暴露 `mit.ally.intervention` 与 `mit.ally.cover` 标准命令。
- **标准控制面命令（均附 `CommandSpec`）**：`ShirkOtherTank`、`mit.party.reprisal`、`mit.party.divine_veil`、`mit.party.passage_of_arms`、`mit.self.rampart`、`mit.self.sentinel`、`mit.self.sheltron`、`mit.self.bulwark`、`mit.self.hallowed_ground`、`mit.ally.intervention`、`mit.ally.cover`、`util.anti_kb`、`util.interrupt`。
- **面板控件、私有设置、双预设与热键（`PaladinSettings`）**：
  - `reserve-dash`（保留一层突进，默认关闭）。开启后，自动调停在爆发和终战时仍会保留最后一层充能，自动返场和常规避险也遵守此限制。手动施放、时间轴明确指定的动作和强制救命位移仍可消耗最后一层。
  - `auto-pull`（自动拉怪并维持一仇，迷宫道中，默认关闭；不受宿主「主动攻击」开关影响）：由 `TankDungeonEnmity` 驱动，在迷宫非 Boss/训练假人/禁打目标阶段，全蚀斩/日珥斩拉近处怪、投盾拉远处怪、挑衅补漏怪。
  - `countdown-pull`（倒计时远程开怪，默认关闭）：在宿主预拉窗口内对 Boss 或训练假人预读圣灵（≤ 1500ms 且 `!FrameQuery.CannotHardcast`）或低等级投盾（≤ 500ms）。
  - `potion`（双数分钟爆发力量药，默认关闭）：在首轮或双数分钟战逃反应期间经 `BurstPotionGuard` 统一门控（`>= 800ms` 织入窗、`Medicated` 49 与 2s 防重交、`> 15s` 终战/停手保护）自动饮用力量药。
  - `auto-interrupt`（自动打断可打断读条，默认开启，入 `controls` 浮层）。
  - 道中留爆发已收归宿主「战斗循环 → 副本道中保留爆发」（`ICombatFrame.DungeonSaveBurstDisabled`，默认开启）。
  - 私有开关（不入 `controls` 浮层）：`hold-intervene-moving`（默认开启）、`auto-clemency`（默认关闭）。
  - 双预设：`preset.high_end`（`auto-pull=false, auto-clemency=false, dungeon-save-burst=false, auto-interrupt=true, hold-intervene-moving=true`）与 `preset.dungeon`（`auto-pull=true, dungeon-save-burst=true, auto-interrupt=true, potion=false`）。
  - 热键 `shirk-other-tank`（默认 `Ctrl+Alt+T`）：退避给另一名坦克（`hotkeys` 浮层仅此 1 项）。

## 离线基准快照（Release x64，`eval-acr` 6 场景 + `stress` 4 场景 + `audit-acr --grid`）

- **7.58 策略迭代（`PaladinMicroRollout` 48 B 栈上微前瞻 + 战逃预备蓄池与起手防截断）**：
  - 放宽战逃前预备蓄池窗口至 `5 * GcdMs`（不覆盖王权剑/日珥斩预备时保留葬送剑/祈告剑/神圣魔法效果提高进战逃），在握有暴乱剑连击且无预备可覆盖时于悔罪前保连击交王权剑；起手将暴乱剑晚等门限调整至 `6_500ms` 消除无倒计时起手战逃抢跑截断；接入有界时间轴爆发等待（`<= 5_000ms`）与 `ShouldHoldForFightOrFlight` 2 GCD 对齐窗。
  - 为「调停」补充 `800ms` 动画锁织入余量检查与 2m 团辅前段避让；3 目标跳过单体赎罪链、4+ 目标跳过单体沥血剑，76–93 级双目标放开群体连击；新增 `PaladinMicroRollout`（48 B ≤ 64 B，`0.00 B/frame`）处理 `<= 6 * GcdMs` 终战倾泻与无待插能力技时站定读条圣灵（400p）替代先锋剑/暴乱剑。

| 指标 | 优化前基线 | 当前实测（Release x64） | 变化 |
|---|---:|---:|---:|
| `eval-acr` 默认 6 场景均值 `rPPS` | `412.24` | `412.76` | `+0.52` (`+0.13%`) |
| `eval-acr` 默认 6 场景均值 `Contrib` | `177622.2` | `177904.6` | `+282.4` (`+0.16%`) |
| `eval-acr` 默认 6 场景 `SuppShare` | `25.30%` | `26.41%` | `+1.11pp` |
| `eval-acr --suite stress` 4 场景均值 `rPPS` | `391.01` | `392.14` | `+1.13` (`+0.29%`) |
| `audit-acr` (`free-390`, 150s, potion) `rPPS` / Gap | `428.50` (`-13.26%`) | `428.50` (`-13.26%`) | `0.00` |
| `audit-acr --grid` 20 格五维证伪 | `20/20 PASS` | `20/20 PASS` | `0 failed` |
| `PaladinCombatRunTests` + `PaladinStrategyBenchmarkTests` | — | `72 + 4 PASS` | `0 failed` |

## 验证

```powershell
dotnet build acr/src/AEAssist.ACR.PaladinAI/AEAssist.ACR.PaladinAI.csproj -c Debug -p:Platform=x64
dotnet build acr/AEAssist.ACR.sln -c Release -p:Platform=x64
dotnet acr/test/AEAssist4.CombatRoutine.AcrTests/bin/x64/Release/AEAssist4.CombatRoutine.AcrTests.dll -automated -noColor -class AEAssist4.CombatRoutine.Tests.PaladinCombatRunTests -class AEAssist4.CombatRoutine.Tests.PaladinStrategyBenchmarkTests
```

动作、威力与状态核对国服 7.58 客户端数据与官方骑士技能体系。
