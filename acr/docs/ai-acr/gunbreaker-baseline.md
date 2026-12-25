# 绝枪战士 PvE 循环（7.58 口径）

适用 1–100 级 PvE，按有效等级和游戏就绪状态选招。循环键 `AEAssist.ACR.GunbreakerAI::ai.gnb`，策略包位于 `Output/<配置>/ACR/GunbreakerAI/`（`GunbreakerAI.dll`）。量谱在时间轴 `jobGauge` 中暴露 `ammo`（常态 Lv30–87 为 0–2、Lv88+ 为 0–3；血壤期间临时上限分别为 Lv76–87 最多 4、Lv88+ 最多 6）与 `ammoComboStep`（0–5）字段。

## 输出与爆发逻辑

- **续剑最高优先级（防吞）**：oGCD 队列始终最先处理 `Jugular Rip`（撕喉）、`Abdomen Tear`（裂膛）、`Eye Gouge`（穿目）、`Hypervelocity`（超高速）与 `Fated Brand`（命运之印），确保每次 `Gnashing Fang` 3 连、`Burst Strike` 与 `Fated Circle` 的续剑窗口绝不被后续战技顶掉。
- **60 秒无情 + 血壤循环（7.58 口径）**：
  - **起手与团辅对齐（`ExpectedBuffStartMs = 5_000`）**：存在团辅队友时，第 1 GCD 后先交 `Bloodfest` 开启 60 秒冷却并补满晶壤与 `Ready to Reign`；第 2 GCD 后（`WaitingForImminentRaidBuff` 仅在团辅尚超过当前 GCD/1.2s 时等待）开启 `No Mercy`（若爆发药就绪且本 GCD 剩余 `>= 1.4s` 含延迟余量，先以 `Asap` 切入 `No Mercy` 再同窗双插 `Potion`，否则使用 `WeaveTiming.SecondHalf`）以确保 8 个核心爆发 GCD 全吃无情、爆发药与 20 秒团辅窗；无团辅单人木桩仍保持 `No Mercy` 优先于 `Bloodfest`。
  - **防 `No Mercy` 漂移与 `Blasting Zone` 同步**：`HoldForNoMercy` 在起手等待团辅期间同样扣住 `Danger Zone / Blasting Zone` 与 `Bow Shock`，并在非起手期禁止 `Bloodfest` 抢占 `No Mercy` 转好前的最后一个插槽，消除 60 秒轴 +2.5s 漂移与半数 `Blasting Zone` 空吃无情的问题。
  - `Bloodfest`（血壤，60s 冷却）与无情窗口同步，30 秒内将晶壤上限临时翻倍（Lv76–87 临时上限 4 并补充 2 档、Lv88+ 临时上限 6 并补充 3 档），已有晶壤可保留。100 级附加 `Ready to Reign`（心有灵狮）。
  - 无情窗内按目标数与剩余生效时间排序：1–2 目标为 `Double Down`（1000p）→ `Sonic Break`（340p + 5×120p DoT，剩余可打时间 `<= 6s` 时让位于瞬发高威技）→ `Reign of Beasts` 3 连（800p → 900p → 1000p）→ `Gnashing Fang` 3 连（2280p/3 GCD）→ `Burst Strike` / `Fated Circle`；3+ 目标将 `Reign of Beasts` 3 连与 `Fated Circle` 置于 `Sonic Break` 之前。
  - `Bow Shock`（弓形冲波，60s）与 `Danger Zone / Blasting Zone`（危险领域 / 爆破领域，30s）在无情窗外接近无情时短暂延后最多 5s 以吃满 +20% 增伤。
- **晶壤防溢出与团辅对齐（`PartyBurstWindow` + `AcrTimelineView`）**：
  - 平时保留晶壤至无情/团辅窗口；仅当下一段基础连击（`Solid Barrel` / `Demon Slaughter`）将导致晶壤溢出、或血壤即将结束且持有额外晶壤、或处于外部团辅窗口时通过 `Burst Strike`（单体）/ `Fated Circle`（2+ 目标）倾泻。
  - 2 层 `Gnashing Fang` 充能临近满层（2 GCD 内）且不紧邻无情或团辅时提前泄 1 层以维持充能回转。
  - 接入 `AcrTimelineView`（无轴时回落 `WorldHints.NextDowntimeInMs`）识别副本爆发窗、停手前（`<= 2 * gcdMs`）与终战前（`<= 3 * gcdMs`）资源倾泻，并抢救临期 `Ready to Break` / `Ready to Reign`。
- **单体与 AoE**：基础单体为 `Keen Edge → Brutal Shell → Solid Barrel`；自身周围 5 码达 3 目标（或双目标且在 26 级前、40–93 级无需续第三段、或单体超出近战范围时）切 `Demon Slice → Demon Slaughter`。关闭框架 AoE 开关时停用全部范围伤害技能，回退纯单体循环。

## 架构、防御与命令

- **规则链与拉怪管线**：`GunbreakerPackageEntry` 注入 `ICombatTimeline`、维护 `MotionStateTracker` 与 `AcrDebugMonitor<GunbreakerDebugMetrics>`，并注册 `TankDungeonEnmity.Pull` / `IdleOgcd` / `Gcd` / `Ogcd`（基于 `GunbreakerPolicy.EnmitySpec` 驱动迷宫 `auto-pull`）；`GunbreakerPolicy` 构建 `GunbreakerGcdContext` / `GunbreakerOgcdContext` 并经 `PriorityChain` 调度 `GunbreakerGcdRules` 与 `GunbreakerOgcdRules`。
- **拉怪停稳与小怪互斥减伤链（`MotionStateTracker` + `TankMitigationPlanner`）**：`GunbreakerPackageEntry` 在 `OnEnter` 重置、`OnUpdate` 追踪移动/静止与失目标时长；开启「自动减伤」后，在四人本非 Boss 战中需停稳（连续静止 `>= 1000ms`）且自身周围 5 码内至少有 4 只血量各自 ≥ 40% 的小怪时，按「大星云/星云 → 铁壁 → 亲疏自行 → 伪装 → 雪仇」互斥轮转，任意减伤生效或 1500ms 回包窗口内不叠交，超火流星期间也不开小怪减伤；移动途中暂缓交大减。常规自保（`GunbreakerDefense.Personal`）同样对「亲疏自行」（`ArmsLengthStatus` 及 1500ms 内施放）保持互斥，避免叠交。进入 Boss 战或检测到存活的敌对 Boss 已进战时，退回 Boss 减伤逻辑。
- **自动打断与标准命令（`InterruptQuery`）**：开启 `auto-interrupt`（默认开启）时，oGCD 窗口在个人/队友/小怪减伤之后、仇恨与输出能力技之前扫描近战可及且准入的敌方读条，自动施放「插言」；同步暴露 `util.interrupt` 命名命令及 `CommandSpec`。
- **四人本残血留爆发（`DungeonTrashQuery`）**：开启 `dungeon-save-burst`（默认开启）时，四人本非 Boss 小怪进入残血收尾阶段（`IsDyingPack()`）自动保留「无情」与「血壤」（Boss、训练假人与高难副本自动放行）。
- **队友刚玉与极光防同窗连交（`GunbreakerDefense.AllyEmergency`）**：对血量 `<= 50%` 的可达队友优先施放「刚玉之心/石之心」，无刚玉时兜底「极光」；同一队友在 1500ms 最近施放锁内或已有刚玉/极光/坦克无敌覆盖时禁止同窗连交，等刚玉结束下一轮再补极光（Boss 死刑点名搭档坦克仍正常给刚玉）。
- **自动减伤与王室亲卫**：接入 `TankMitigationQuery` + `TankMitigationPlanner` 统一 Boss 读条感知分层减伤体系。开启宿主「自动减伤」后，普通本自身死刑默认在 `<= 2.4s` 窗单交 `Heart of Stone / Heart of Corundum`（短减不可用时兜底长减），高难本、高危/多段死刑或血量 ≤ 75% 支持提前先开 `Rampart` / `Nebula / Great Nebula` / `Camouflage`（`IsPreparation`，含 1500ms 落地防抖）并在临近命中（`<= 2.4s`）叠加 `Heart of Stone / Heart of Corundum`，危机血量兜底 `Superbolide`；常规血量兜底感知到 Boss 定向死刑读条时暂留短减与长减，极危阈值（`Superbolide ≤ 15%`、`Aurora ≤ 70%`、`Heart of Corundum ≤ 40%`）仍立即触发，并在队友 `≤ 50% HP` 或队友死刑时提供 `Heart of Stone / Heart of Corundum`（避开全部坦克无敌状态）；团队减伤优先近身 `Reprisal`（雪仇）其次 `Heart of Light`（光之心），高威胁或多段分摊允许先雪仇（`IsPreparation`）再叠光之心。**`Royal Guard`（王室亲卫）由宿主自动盾姿统一开关管理。**
- **强制 1 血保护（`auto-invuln` + `TankHpToOneTracker`）**：自身 HP 恰为 1 或已知强制 1 血技能（佐迪亚克「悲痛」等）命中后，暂缓 `Personal` / `EmergencyInvuln` 的自动无敌（超火流星），其余个人自保仍可使用，血量回到 15% 以上解除；`auto-invuln` 默认开启，所有预设不强制关闭；死刑无减伤兜底仍可自动交无敌。
- **标准化控制面命令（均含 `CommandSpec`）**：`ShirkOtherTank`、`mit.party.reprisal`、`mit.party.heart_of_light`、`mit.self.rampart`、`mit.self.nebula`、`mit.self.camouflage`、`mit.self.heart_of_corundum`、`mit.self.aurora`、`mit.self.superbolide`、`mit.ally.heart_of_corundum`、`mit.ally.aurora`、`util.anti_kb`、`util.interrupt`。
- **面板控件、双预设与热键（`GunbreakerSettings`）**：
  - `reserve-dash`（保留一层突进，默认关闭）。战斗循环不主动使用 `Trajectory` 输出。开启后，宿主自动返场和常规避险会保留最后一层充能。手动施放、时间轴明确指定的动作和强制救命位移仍可消耗最后一层。
  - `auto-pull`（迷宫自动拉怪与挑衅补仇恨，默认关闭；不受宿主「主动攻击」开关影响）、`countdown-pull`（倒计时闪雷弹开怪，默认关闭）、`potion`（偶数分钟无情窗口饮用力量药，默认关闭；经 `BurstPotionGuard` 统一门控 `>= 800ms` 织入窗、`Medicated` 49 与 2s 防重交及 `> 15s` 终战/停手保护）、`auto-interrupt`（自动打断可打断读条，默认开启）、`dungeon-save-burst`（四人本残血波次保留爆发，默认开启）。
  - 双预设：`preset.high_end`（`auto-pull=false, dungeon-save-burst=false, auto-interrupt=true`）与 `preset.dungeon`（`auto-pull=true, dungeon-save-burst=true, auto-interrupt=true, potion=false`）。
  - 热键 `shirk-other-tank`（默认 `Ctrl+Alt+T`，`hotkeys` 浮层仅此 1 项）及独立调试面板 `GunbreakerDebugPanel`（`gnb.debug`）。

## 无头基准快照（Release x64，`eval-acr` 6 场景 + `stress` 4 场景 + `audit-acr --grid`）

- **7.58 策略迭代（60s 血壤奇偶轮修正 + `InOwnBurst` 误触发修复 + `GunbreakerMicroRollout` 40 B）**：
  - 统一全等级以 60s `NoMercy` 驱动 `SelfBurstCadenceTracker` 奇偶轮并开启 `AllowNullBossInHighEndDuty: true`；从 `InOwnBurst` 移除 `ReadyToReign`/`AmmoStep`，修复起手第 1 GCD 血壤误触发自身爆发导致无情与倍攻在团辅前抢跑的问题。
  - 支持无情前 1 GCD 预喝爆发药以保持无情后半插；将终战无情拦截线由 `<= 8_000ms` 放宽至 `<= 1_000ms`；单体无情期将 30s `BlastingZone`（800p）置于 60s `BowShock`（450p）之前，2+ 目标切回 `BowShock`（900p+）优先；为 `SonicBreak` 补齐 `Timeline.IsDotBlacklisted` 与精确跳数阈值（`>= 15s / 12s / 9s / 6s`）；新增 `GunbreakerMicroRollout`（40 B ≤ 64 B，`0.00 B/frame`）实现 `<= 6 * GcdMs` 终战资源倾泻。

| 指标 | 优化前基线 | 当前实测（Release x64） | 变化 |
|---|---:|---:|---:|
| `eval-acr` 默认 6 场景均值 `rPPS` | `410.36` | `412.11` | `+1.75` (`+0.43%`) |
| `eval-acr` 默认 6 场景均值 `Contrib` | `177946.3` | `178305.3` | `+359.0` (`+0.20%`) |
| `eval-acr` 默认 6 场景 `SuppShare` | `24.00%` | `25.96%` | `+1.96pp` |
| `eval-acr --suite stress` 4 场景均值 `rPPS` | `390.12` | `392.21` | `+2.09` (`+0.54%`, `+4.23pp supp`) |
| `audit-acr` (`free-390`, 150s, potion) `rPPS` / Gap | `423.76` (`+1.13%`) | `428.08` (`+0.12%`) | `+4.32` (收敛 `89.4%` Oracle 缺口) |
| `audit-acr --grid` 20 格五维证伪 | `20/20 PASS` | `20/20 PASS` | `0 failed` |
| `GunbreakerCombatRunTests` + `GunbreakerStrategyBenchmarkTests` | — | `69 + 4 PASS` | `0 failed` |

## 验证

```powershell
dotnet build acr/src/AEAssist.ACR.GunbreakerAI/AEAssist.ACR.GunbreakerAI.csproj -c Debug -p:Platform=x64
```

动作 ID、等级、复唱与中文官方译名核对国服 7.58 EXD 数据（`GNB.json`、`role-actions.json`、`statuses.json`）。
