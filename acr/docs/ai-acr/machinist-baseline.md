# 机工士 PvE 基线

适用 1–100 级 PvE，按客户端有效等级处理等级同步。循环键 `AEAssist.ACR.MachinistAI::ai.mch`，策略包位于 `Output/<配置>/ACR/MachinistAI/`（`MachinistAI.dll`）；职业事实与动作目录（`MachinistJobFacts`、`MachinistActions`）位于宿主 `AEAssist4.Jobs.Machinist`。采用基于 `PriorityChain`、栈上只读求值上下文（`MachinistContext`、`MachinistGcdContext`、`MachinistOgcdContext`）与规则表（`MachinistGcdRules`、`MachinistOgcdRules`）的零分配纯优先级架构，由 `MachinistPolicy` 统一维护会话状态与调度。

## 倒计时起手

- 由 `MachinistOpener` 声明宿主 plan 运行：倒计时剩 4.5s 预拉整备，归零后提交首发战技（满级空气锚，低等级按工具优先级降级为钻头 / 热弹 / 分裂弹），再衔接钻头、飞锯、掘地飞轮、全金属爆发与超荷；第二次整备留给首发约 5s 后的工具技。
- 倒计时未归零不提交伤害技、枪管加热、人偶或野火；整备不可用、关闭「启用爆发」或短倒计时不足以容纳动画锁时跳过预备步骤。已进战直接进入普通循环。

## 单体循环（1–100 级）

| 等级 | 单体变化 |
|---|---|
| 1–29 | 分裂弹 → 独头弹 (2) → 狙击弹 (26)，穿插热弹、整备与虹吸弹 |
| 30–53 | 30 级超荷、35 级 5 发过热热冲击、40 级浮空炮塔、45 级野火配超荷、50 级弹射 |
| 54–75 | 54/60/64 级热弹连击升级；58 级钻头、66 级枪管加热、68 级烈焰弹、74 级双能力技 3 层 |
| 76–100 | 76 级空气锚、80 级自走人偶、84 级整备 2 层、90 级回转飞锯、92 级双将/将死、94 级钻头 2 层、96 级掘地飞轮、100 级全金属爆发 |

- **连击**：读取宿主采样的 `frame.Player.Combo`（不可用时暂缓单体连击）；临期先续段，非野火超荷前检查 5 发过热弹结束时连击是否仍有效。
- **工具与整备**：空气锚优先开启 40s 复唱，其次满层钻头、掘地飞轮、回转飞锯与剩余钻头；存在团辅职业或时间轴爆发窗时，2 层钻头在不触及满层溢出的前提下可将第 1 层顺延进即将到来的 2m 团辅窗（距满层 `<= 4s` 强制防溢出）；无团辅单人／四人本 Boss 场景下若野火 `<= 15s` 转好且不会导致钻头溢出，同样保留最后 1 层钻头进野火。全金属预备可覆盖下一拍时留最后一层钻头作野火收尾，有团辅配合且即将进团辅窗（`<= 5s`）且状态足够覆盖时顺延至团辅窗内施放，临期或终战／停手前（`<= 6s`）直接打全金属爆发。整备优先给高威力工具技，霰弹枪只在没有整备时使用。已有整备且暂无合适战技时，若工具技能在状态到期前打出，则延后填充等工具技，否则继续循环。
- **超荷与野火**：非野火超荷需预留完整 7.5s + 延迟/余量避免工具空转；打热冲击/烈焰弹前将两组伤害能力技清至各 ≤ 1 层。野火复唱 ≤ 20s 时按需保留 ≥ 50 热量、各 1 层能力技及双充能整备最后一层；存在团辅配合或时间轴爆发窗时，双将／将死在非爆发／非过热期按 `<= 30s` 窗攒层进团辅（25y 射程内双目标场景按 `<= 50s` 窗攒层，近满层 `<= 3.5s` 强制防溢出）；确认野火后优先接超荷。枪管加热可在过热期间使用。

## AoE 循环与目标覆盖

- 受宿主「启用AoE」控制。以玩家为原点朝向主目标的 12 码扇形内命中 ≥ 3 名可攻击敌人（计碰撞箱相交、含主目标）时切 AoE。扇形命中和能力技溅射按实体和范围统计，副本内的 AoE 主目标仍须通过宿主准入，且 12 码扇形技能统一经 `TargetQuery.CanReach` 校验原生可达性与几何距离。
- **等级演化**：18–51 散射填充；52–71 自动弩按扇形总威力 vs 单体过热弹 + 能力技减复唱回转（含 5 码溅射）实时比较（满级紧密怪群通常 ≥ 6 目标胜出）；72–81 加入与钻头共享充能的毒菌冲击（覆盖内 ≥ 3 敌缺自身毒菌或 ≤ 3s 到期时施放，并在 4 人本残血收尾小怪 `<= 30%` 单体 / `<= 35%` 均血时通过 TTK 门控跳过毒菌）；82–100 霰弹枪（+10 热度），全金属预备在 AoE 优先消耗。
- 空气锚就绪时排在散射/霰弹枪之前以获取 20 电能并启动 40s 复唱。

## 设置、减伤与边界

- **面板设置与预设（`MachinistSettings`）**：
  - `robot-battery`（召唤电能）：默认 `auto`（存在团辅或时间轴爆发窗时将人偶对齐团辅／野火窗召唤并防满溢，100 级起手掘地飞轮后 60 召唤；停手／终战 `<= 14s` 提前倾泻；无团辅单人场景在爆发或防溢出时召唤），可选 50/60/70/80/90/100 固定档位。
  - `dungeon-save-burst`（副本道中保留爆发）：默认开启（入 `controls` 浮层），4 人本残血小怪收尾保留长 CD 爆发与毒菌，并为 Boss 保留 1 层钻头与整备充能。
  - `auto-interrupt`（自动打断可打断读条）：默认开启（入 `controls` 浮层），进战且射程 25 码内存在可打断读条敌对目标时自动施放伤头（`7551`），优先当前目标其次最快读条结束者。
  - `wildfire-boss-only`（野火仅用于 Boss）：默认关闭（私有设置，不入浮层），开启后仅对 Boss 或训练假人自动野火并保留资源。
  - `potion`（双数分钟爆发使用巧力药）：默认关闭（入 `controls` 浮层），开启后在野火、枪管加热或团队爆发窗期间经 `BurstPotionGuard`（800ms 动画锁织入窗、2000ms 防重交与首领/木桩判定）自动饮用巧力之宝药。
  - **标准化命名命令（`MachinistCommands`，均附带 `CommandSpec`）**：`mit.party.tactician`（策动）、`mit.party.dismantle`（武装解除）、`util.anti_kb`（亲疏自行）与 `util.interrupt`（伤头打断）。
  - **双预设与调试面板（`MachinistDebugPanel`）**：提供 `preset.high_end`（高难：关闭道中留爆发、放开野火目标、自动电能与自动打断）与 `preset.dungeon`（四人本：开启道中留爆发、野火仅用于 Boss、关闭爆发药、自动电能与自动打断）；独立调试面板 `mch.debug` 展示热量/电能进度条、过热/人偶/野火/钻头状态与最近 24 条决策轨迹。
- **通道保护与宿主联动**：`Gcd` 与 `Ogcd` 首位接入 `ChannelGuard.HoldIfChanneling(frame, ChannelGuard.MachinistFlamethrowerStatus)`（状态 `1205`），玩家引导火焰喷射器期间返回 `StopLane` 防止被常规技能打断；`MachinistMitigation.Select` 同样接入 `ChannelGuard.IsChanneling` 避免自动减伤打断火焰喷射器。开启宿主「自动减伤」时优先施放策动，其次对射程内施法者武装解除；「启用爆发」关闭时暂缓野火、枪管加热与整备；内丹由宿主「技能」页统一控制。
- **时间轴与团辅联动**：`MachinistPackageEntry` 经 `ICombatRoutinePackageHost` 获取 `ICombatTimeline`，由 `AcrTimelineView` 零分配刷新副本时间轴并结合 `RaidBuffQuery` 读取队友团辅与易伤。服从 `BurstWindows`（`Allowed`/`Forbidden`）控制野火／枪管加热；停手或终战前倾泻人偶（`<= 14s`）、双将／将死／超荷（`<= 10s`）与全金属爆发（`<= 6s`），并跳过黑名单目标及临近停手／终战（`<= 9s`）的毒菌冲击。
- **当前边界**：不主动释放火焰喷射器（但对玩家手动引导的火焰喷射器提供 `ChannelGuard` 防打断保护），不接入训练模型；模拟世界已通过 `MachinistActionTable.Potion` 建模 4 级巧力之宝药 HQ 与 `Medicated` 1.10x 增伤，暂未做野火/机械召唤的事件级伤害结算。

## Phase 4 微前瞻与 16 维 Route B 快照

- **架构改进（`MachinistMiniState` 60 B + `MachinistMicroRollout` + `MachinistTuning` 16 维）**：基于栈上微前瞻推进人偶电量/工具冷却/过热期间防钻头与双将将死溢出对齐及 `<= 6*GcdMs` 终战资源倾泻，并收敛 `TwoTargetChargeShotPoolWindowMs = 50000ms` 与 `SupportLeadDeferMs = 5000ms`（`Phase4OptimizationRegressionTests` 与 `0.00 B/frame`）。
- **基准读数**：`eval-acr` 6 场景均值 **`317.40 rPPS`**（`DcCmOvercapMs` `1833.33ms -> 1516.67ms`，`failed=0`）、`--suite stress` **`290.57 -> 290.77 rPPS`**（`Supp` `25.89% -> 26.21%`，`DcCmOvercapMs` `3100.00ms -> 1200.00ms`）、FFLogs **`2/2 PASS`** 与 `audit-acr --grid --grid-suite all` **`23/23 PASS`**。

## 验证

```powershell
dotnet build AEAssist4.sln -c Debug -p:Platform=x64
dotnet build acr/AEAssist.ACR.sln -c Debug -p:Platform=x64
dotnet acr/test/AEAssist4.CombatRoutine.AcrTests/bin/x64/Debug/AEAssist4.CombatRoutine.AcrTests.dll -automated -noColor -class AEAssist4.CombatRoutine.Tests.MachinistCombatRunTests -class AEAssist4.CombatRoutine.Tests.MachinistStrategyBenchmarkTests
dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll eval-acr --job mch --acr-dir Output/Debug/ACR --schedules-dir test/AEAssist4.Simulation/Schedules --seeds 1,2,3 --tag final
```

技能数据核对官方 [机工士技能指南](https://na.finalfantasyxiv.com/jobguide/machinist/) 与国服客户端；循环参考 The Balance 7.2/7.3 机工攻略。
