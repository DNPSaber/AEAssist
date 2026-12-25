# 暗黑骑士 PvE 循环

适用 1–100 级 PvE，按有效等级和游戏就绪状态选招。循环键 `AEAssist.ACR.DarkKnightAI::ai.drk`，策略包位于 `Output/<配置>/ACR/DarkKnightAI/`（`DarkKnightAI.dll`）。量谱在时间轴 `jobGauge` 中暴露 `blood`、`hasDarkArts`、`darksideRemainingMs`、`shadowRemainingMs`、`deliriumStep` 五个字段。

## 输出与爆发逻辑

- **单体与 AoE**：单体 1–2–3 连击（重斩 → 吸收斩 → 噬魂斩）维持魔力与暗血；自身周围 5 码内的可攻击敌人达到 3 个（噬魂斩解锁前、40–93 级或近战够不到时为 2 个）时切换释放 → 刚魂。首领战中同时覆盖首领与至少两个其他目标时优先范围消费。
- **暗血与血乱三连**：62–95 级用血溅 / 寂灭消费暗血；68–95 级血乱提供 3 层免费血溅 / 寂灭；96 级及以上血乱开启后依次打出 **血红乱 → 报应 → 戮山**（群体切 **刺穿**）。常规期仅在下一连击或嗜血将溢出 100 暗血时泄出，并在团辅与终战窗口倾泻。
- **暗黑与魔力管理**：通过暗黑锋 / 暗黑波动（74 级升级为暗影锋 / 暗影波动）维持暗黑 +10% 增伤；暗黑剩余 `<= 5s`（或停手前 `<= 35s`）、持有暗技（`hasDarkArts`）或魔力接近上限（`>= 8800`）时立即释放；其余时间保留 `3000` MP 用于至黑之夜或团辅窗口集中倾泻。
- **掠影示现与爆发能力技**：暗黑激活后按团辅与时间轴节奏编排爆发窗织入顺位（偶分钟爆发药优先于掠影示现落地并支持起手预对齐；满层 2 充能暗影使者先起转冷却 → 腐秽大地 → 精雕怒斩/吸血深渊按目标周围 5 码命中选群 → 第 2 层暗影使者 → 腐秽黑暗并兼顾临期/停手抢救）；80 暗血以内不因预留暗血空间而延迟血乱（60s CD）起转。
- **团辅与时间轴对齐（`PartyBurstWindow` + `AcrTimelineView`）**：
  - 优先读取 `RaidBuffQuery.ActiveRemainingMs` 与 `AcrTimelineView` 爆发窗口（开场前 5s 处起手对齐）；停手前（`<= 2 * gcdMs`，无时间轴时回落 `WorldHints.NextDowntimeInMs`）抢救临期掠影的蔑视并续期暗黑，终战前（`<= 3 * gcdMs`）倾泻所有暗血、暗影使者与剩余魔力。

## 架构、防御与设置

- **规则链、拉怪与调试面板**：`DarkKnightPackageEntry` 注册 `TankDungeonEnmity.Pull` / `IdleOgcd` / `Gcd` / `Ogcd`（基于 `DarkKnightPolicy.EnmitySpec` 驱动 `auto-pull` 迷宫拉怪）与独立调试面板 `DarkKnightDebugPanel`（`drk.debug`）；`DarkKnightPolicy` 构建 `DarkKnightGcdContext` / `DarkKnightOgcdContext` 并经 `PriorityChain` 调度 `DarkKnightGcdRules` 与 `DarkKnightOgcdRules`。
- **小怪停稳与亲疏互斥减伤**：开启「自动减伤」后，4 人本小怪波次经 `MotionStateTracker` 停稳判定（连续静止 ≥ 1000ms）后，由 `TankMitigationPlanner.TrashMitigation` 按 **暗影墙/暗影卫 → 铁壁 → 亲疏自行 → 献奉 → 雪仇** 互斥轮转（含无敌与 1500ms 延迟锁）；移动中与未停稳时暂缓，地面阵地 **腐秽大地** 在 `pack.IsDungeonTrash` 下同样受停稳门控（Boss/高难/训练假人不受影响）。进入 Boss 战或检测到存活的敌对 Boss 已进战时，退回 Boss 减伤逻辑。
- **4 人本残血留爆发**：默认开启 `dungeon-save-burst`，通过 `DungeonTrashQuery.Measure` 识别残血收尾小怪波次（`IsDyingPack`），自动保留 **血乱/嗜血（`Delirium`）**、**掠影示现（`LivingShadow`）**、**腐秽大地（`SaltedEarth`）**、**精雕怒斩/吸血深渊** 及非临近溢出的 **暗影使者** 充能与暗血池，Boss/高难/训练假人自动放行。
- **自动打断与命令**：默认开启 `auto-interrupt`，战斗中近战范围出现可打断读条时经 `InterruptQuery.TryInterrupt` 自动 weave **插言（`Interject`）**，并暴露命名命令 `util.interrupt`。
- **自动减伤与深恶痛绝**：宿主的「自动减伤」通过 `DarkKnightDefense` 接入统一坦克减伤规划器控制分层减伤与魔力纪律——普通本死刑默认在 `<= 2.4s` 窗单交至黑之夜（短减不可用时兜底长减），高难本、高危/多段死刑或血量 ≤ 75% 提前开启铁壁/暗影卫/暗影墙（魔法死刑优先弃明投暗）并附带 `IsPreparation`（含 1500ms 落地防抖）、临近命中叠加至黑之夜，纯物理死刑跳过仅魔减的弃明投暗；常规自保（`DarkKnightDefense.Personal`）在 **死而不僵（`WalkingDeadStatus`）与行尸走肉重生期间（`UndeadRebirthStatus`）跳过至黑之夜与献奉**，并对「亲疏自行」（`ArmsLengthStatus` 及 1500ms 内施放）保持互斥，且仅在低血量（至黑之夜 `<= 50%` 且无即将落地的早期 Boss 死刑或 `<= 35%`）开启，避免高血量空耗 `3000` MP，Boss 读条窗口内暂留大减给死刑规划器；高威胁 AoE 支持雪仇与暗黑布道先后叠加；**自动开启盾姿（深恶痛绝）由宿主统一管理**。
- **强制 1 血保护（`auto-invuln` + `TankHpToOneTracker`）**：自身 HP 恰为 1 或已知强制 1 血技能（佐迪亚克「悲痛」等）命中后，暂缓 `Personal` 的自动无敌（行尸走肉），其余个人自保仍可使用，血量回到 12% 以上解除；`auto-invuln` 默认开启，所有预设不强制关闭；死刑无减伤兜底仍可自动交无敌。
- **队友死刑与紧急保护**：开启「自动减伤」且达到解锁等级时，对 30 码内受死刑点名或低血量（`<= 50%`）存活队友依次提供至黑之夜与献奉；常规下守护 `6000` MP 蓝低保（且自身 HP `> 65%`）避免误耗自保蓝量，开启私有开关 `emergency-ally-tbn` 后，可在自身自保优先的前提下、MP `>= 3000` 且存活队友 HP `<= 30%` 时打破低保为其套上 **至黑之夜** 救急（默认关闭，高难零干扰）。
- **命名命令（`CommandSpec`）**：`ShirkOtherTank`、`mit.party.reprisal`、`mit.party.dark_missionary`、`mit.self.rampart`、`mit.self.shadow_wall`、`mit.self.dark_mind`、`mit.self.oblation`、`mit.self.blackest_night`、`mit.self.living_dead`、`mit.ally.blackest_night`、`mit.ally.oblation`、`util.anti_kb`、`util.interrupt`。
- **面板控件、私有设置、预设与热键（`DarkKnightSettings`）**：
  - `reserve-dash`（保留一层突进，默认关闭）。战斗循环不主动使用 `Shadowstride` 输出。开启后，宿主自动返场和常规避险会保留最后一层充能。手动施放、时间轴明确指定的动作和强制救命位移仍可消耗最后一层。
  - `auto-pull`（自动拉怪并维持一仇，迷宫道中，默认关闭；不受宿主「主动攻击」开关影响）
  - `countdown-pull`（倒计时伤残开怪，默认关闭）
  - `potion`（双数分钟爆发力量药，默认关闭；经 `BurstPotionGuard` 统一门控 `>= 800ms` 织入窗、`Medicated` 49 与 2s 防重交及 `> 15s` 终战/停手保护）
  - `auto-interrupt`（自动打断可打断读条，默认开启）
  - `dungeon-save-burst`（四人本残血波次保留爆发，默认开启）
  - 私有设置 `emergency-ally-tbn`（紧急破低保队友至黑之夜，默认关闭）
  - 双预设 `preset.high_end`（高难：关自动拉怪/破低保/留爆发，开自动打断）与 `preset.dungeon`（四人本：开自动拉怪/留爆发/自动打断，关爆发药）
  - 热键 `shirk-other-tank`（默认 `Ctrl+Alt+T`）：退避给另一名坦克（`hotkeys` 窗格仅此一项）。

## 无头基准回归门禁（`DarkKnightStrategyBenchmarkTests`）

| 场景 | 暗黑覆盖率下限 | rPPS 下限 | 团辅窗口占比下限 | 失败动作 |
|---|---:|---:|---:|---:|
| `free`（390s reactive） | `98.5%` | `340.0` | `25.0%` | `0` |
| `lindwurm`（390s timeline） | `98.5%` | `340.0` | `25.0%` | `0` |
| `m1s`（515.9s timeline） | `98.5%` | `335.0` | `25.0%` | `0` |
| `m2s`（573.3s 双目标） | `80.0%` | `180.0` | `12.0%` | `0` |

- **7.58 策略与微前瞻迭代（快技速起手保护 + 停手/时间轴门控 + 蔑视团辅前置 + `WillMpOvercap` 接线）**：
  - 新增 `OpenerWaitingForBurst`（覆盖 `Max(2 * GcdMs, OpenerDelayMs)`），修复 `< 2.50s` 快技速下掠影示现/血乱/腐秽大地抢跑团辅问题；为 `LivingShadow` 接入 `IsTimelineForbidden` 与 `DowntimeInMs > 3 * GcdMs`，为 `Delirium`/`SaltedEarth`/`CarveAndSpit` 补齐有界时间轴等待（`<= 15s`）及 `SaltedEarth` 停手与 `> 3s` 终战门控。
  - 将 `NearMpCap` 正式接入 `DarkKnightMicroRollout.WillMpOvercap`（纳入下一拍回蓝、200 MP 自然跳蓝与嗜血/精雕裕度，同时团辅前避免提早泄暗影锋）；奇数分钟血乱前将 `NeedsBloodRoomBeforeDelirium` 放宽至 `2 * GcdMs` 消除 80 暗血溢出，团辅窗口内血乱余量充足时将 1000p/2T 1750p「蔑视」置于血乱三连之前；`FromOgcdContext` 全面迁移至 `StatusQuery.TryGetActive`（消除槽位遮蔽）并修正终战 `ShouldUseBloodSpenderInEndWindow` 凑双血溅逻辑。

| 指标 | 优化前基线 | 当前实测（Release x64） | 变化 |
|---|---:|---:|---:|
| `eval-acr` 默认 6 场景均值 `rPPS` | `355.95` | `355.95` | `0.00` (`+0.07pp supp`) |
| `eval-acr --suite stress` 4 场景均值 `rPPS` | `342.72` | `343.89` | `+1.17` (`+0.34%`, `stress-add-execute +4.90`) |
| `audit-acr` (`free-390`, 150s, potion) `rPPS` / Gap | `397.73` (`-1.29%`) | `397.73` (`-1.29%`) | `m2s-timeline +2.48` |
| `audit-acr --grid` 20 格五维证伪 | `20/20 PASS` | `20/20 PASS` | `0 failed` |
| `DarkKnightCombatRunTests` + `DarkKnightStrategyBenchmarkTests` | — | `88 + 4 PASS` | `0 failed` |

## 验证

```powershell
dotnet build acr/src/AEAssist.ACR.DarkKnightAI/AEAssist.ACR.DarkKnightAI.csproj -c Debug -p:Platform=x64
dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll verify-acr --acr-dir Output/Debug/ACR --acr DarkKnightAI --duration-sec 30
```

动作、威力与状态核对国服 7.58 客户端数据与官方 [暗黑骑士职业指南](https://na.finalfantasyxiv.com/jobguide/darkknight/)。
