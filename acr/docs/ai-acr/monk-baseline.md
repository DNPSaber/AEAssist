# 武僧 PvE 基线（国服 7.58）

适用 1–100 级 PvE，按有效等级与实时帧状态选招。循环键 `AEAssist.ACR.MonkAI::ai.mnk`，策略包位于 `Output/<配置>/ACR/MonkAI/`（`MonkAI.dll`）。时间轴 `jobGauge` 对外暴露 9 项自定义字段：`chakra`（0–10）、`beastChakra1`..`beastChakra3`（0–3）、`nadi`（0–2）、`opoOpoFury`（0–1）、`raptorFury`（0–1）、`coeurlFury`（0–2）与 `blitzRemainingMs`（0–20000）。

## 输出与爆发逻辑

- **纯优先级调度、微前瞻与残差规则（`MonkPolicy` + `MonkContext` + `MonkGcdRules` / `MonkOgcdRules` + `MonkMicroRollout` + `MonkResidualRules`）**：
  - 采用基于 `PriorityChain`、栈上只读求值上下文（`MonkGcdContext` / `MonkOgcdContext`）与栈上紧凑微前瞻（`MonkMiniState` / `MonkMicroRollout`）的零分配纯优先级链；关键时间阈值以实时 `GcdMs` 无量纲倍数表达，自适应技速与等级同步。
  - **统一爆发快照（`SelfBurstCadenceTracker` / `BurstWindowSnapshot`）**：`MonkTracker` 嵌入 `SelfBurstCadenceTracker` 与 `EngagementGcdCount`（脱战或 `> 6s` 停手间隙重置，每次进战 GCD 按 `1200ms` 防抖递增），通过 `BurstClock`（`BurstWindowSnapshot`）驱动爆发期判定，支持停手错峰后 2 分钟爆发自动重锚。
  - **Route A 零分配残差规则表（`MonkResidualRules.g.cs` + `MonkResidualOverride`）**：在微前瞻骨架上固化 2 条零分配残差规则（`MonkGcdRules` 置于 `mnk.gcd.blitz` 之上、`MonkOgcdRules` 置于 `HowlingFistRanged` 之下并经 `GetSuppressedOgcdMask` 按位屏蔽对应能力技）；`MonkResidualOverride` 供离线 `eval-worker` / `optimize-acr` 免重编译注入候选规则：
    1. `mnk.r2.ogcd.pb-preburst-1charge`（`ogcd: perfect-balance`）：在不抢占 `红莲极意`/`义结金兰`/满 5 斗气铁山靠的前提下，放行奇数分钟与停手后 1 层充能 `震脚` 在 `红莲极意` 前预开对齐爆发窗；
    2. `mnk.r2.sup.pb-hold-before-dt-4.0`（`suppress-ogcd: perfect-balance`）：距不可选中停手不足 4 GCD 时屏蔽 `震脚`，避免 3-GCD 震脚与必杀技在停手前断档。
  - 单体按 `魔猿身形`（`双龙脚` 攒 1 层魔猿功力 → `连击`/`猿舞连击` 消耗功力必暴）→ `盗龙身形`（`双掌打` → `正拳`/`龙颚正拳`）→ `猛豹身形`（`破碎拳` → `崩拳`/`豹袭崩拳`）循环；`无相身形` 优先打魔猿高威战技。
  - 自身周围 5 码内可攻击目标达到 3 个（或近战单体够不到但 5 码内有敌）时使用范围连击；94 级起三目标近战时魔猿用范围技、盗龙和猛豹用单体战技，92 级起持有现成魔猿功力时优先以 `猿舞连击` 兑现再切回 `破坏神脚`；关闭框架 AoE 后保持单体循环与单目标能力技。
- **震脚与必杀技（`Masterful Blitz`）**：
  - `震脚`（2 充能，40s 回转）对齐 `红莲极意`（60s）释放：通过 `TimelineAllowsPerfectBalancePreBurst` 与 `MonkMicroRollout.ComputeOptimalPbPreBurstLeadMs` 按 `GcdMs` 无量纲倍数计算预开提前量，通过 `CanCompleteBlitzInsideRof` 与 `CanHoldForNextRofWithoutOvercap` 推演必杀技是否仍在当前红莲极意有效期内或可无溢出留至下轮，维持奇数分钟单必杀（`凤凰舞`）、偶数分钟双必杀（`梦幻斗舞` + `真空波`）对齐 2 分钟团辅。
  - `ProtectPerfectBalance` 在震脚期间、刚释放震脚 `1s` 内与 60+ 级待发必杀技期间保护震脚序列，不让 `乾坤斗气弹` 或 `绝空拳` 插队覆盖；50–59 级打完 3 层震脚战技后立即退回常规身形连击。
  - `opener-blitz` 默认 `auto`：存在团辅队友或高难时间轴（非四人本且剩余战斗 `> 125s`）时起手采用双太阴（0m 双 `真空波` → 1m `凤凰舞` → 2m 起 `梦幻斗舞`）；四人本与单人木桩保持太阴 → 太阳 → 梦幻斗舞；支持手动指定 `yin-yang`、`yang-yin`、`double-yin`、`double-yang`。
- **团辅、回应战技与斗气（`BurstWindowSnapshot` + `AcrTimelineView`）**：
  - 起手在进战 3 GCD 铺垫后开启 `义结金兰`（120s）与 `红莲极意`（60s），临近团辅或时间轴 `BurstWindows` 前短等（`<= 2.5s`）；偶数分钟爆发药经 `BurstWindowSnapshot.IsWithinBurstWindow` 与 `BurstPotionGuard` 对齐 `红莲极意`/`义结金兰` 窗。
  - `疾风极意`（90s）在距下轮 `红莲极意` `<= 6s` 且余量充足时短等对齐，否则卡 CD；100 级 `乾坤斗气弹` 与 96 级 `绝空拳` 在爆发期优先或临期抢救，不覆盖未消费的 `无相身形` 与震脚必杀链。
  - 斗气防溢出规则 `mnk.ogcd.chakra-overcap`（义结金兰期间 ≥ 8、常态 ≥ 9）置于爆发药/震脚/真北之上，常规 5 档斗气在震脚之后；`monk-idle-ogcd`（`ResolverLane.Always` + `AcrResolverRouter.FilterIdleOgcd`）仅放行带 `OgcdWeavePolicy.AllowIdle` 的远程 `空鸣拳`/`万象斗气圈`，离开近战且目标在 10 码直线内时按净收益、防溢出、终战停手或远距满斗气 `3_000ms` 防抖倾泻并衔接 `冥想`。
- **战前准备、副本留爆发与停手/终战（`AcrTimelineView` + `DungeonTrashQuery`）**：
  - 脱战按 `auto-meditation` 补满 5 斗气；战前 `演武` 限倒计时 `(0.5s, 15s]` 或选中训练假人/迷宫副本且无 `无相身形`/震脚/必杀待发；倒计时自动突进受私有开关 `hold-thunderclap-moving`（默认 `true`）及 `WorldHints` 位移安全门控保护。
  - 开启 `dungeon-save-burst`（默认 `true`）时，四人本残血小怪与无轴四人本 Boss 极残血（`<= 5%`）保留 `义结金兰`、`红莲极意`、`疾风极意` 与双充能 `震脚`。
  - 停手前或终战前 `<= 6 * GcdMs` 启用栈上微搜索（`MonkMicroRollout.TryPickEndWindowAction`，深度 ≤ 6、节点上限 128），统筹必杀技、`乾坤斗气弹`/`绝空拳`、残余震脚与 `六合星导脚` 收尾。

## 减伤、控制面与面板

- **自动减伤（`MonkMitigation`）**：响应宿主团伤，优先对 10 码内可达施法者施放 `牵制`（98 级起 15s），其次 `金刚极意`（20% 减伤与 `金刚周天预备`），临近判定（`<= 3s`）且附近有队友时用 `真言`；开启自动减伤时按血量穿插 `金刚周天`（`浴血` 由宿主共通技能管理）。
- **标准化命令（`MonkCommands`）**：`mit.party.feint`、`mit.party.mantra`、`mit.self.riddle_of_earth`（持 `金刚周天预备` 时转 `金刚周天`）、`util.true_north`、`util.anti_kb`。
- **面板、预设与调试视图（`MonkSettings` + `MonkDebugPanel`）**：提供 `auto-meditation`、`auto-form-shift`、`countdown-pull`、`potion` 与 `dungeon-save-burst` 开关（自动真北由宿主 `CombatRoutineSettings.AutoTrueNorth` 总开关控制，本包声明 `ManagesAutoTrueNorth()`）、私有设置 `hold-thunderclap-moving` 与 `opener-blitz`、`preset.high_end` / `preset.dungeon` 双预设、5 组标准热键及独立调试面板 `mnk.debug`。

## 验证

```powershell
dotnet build acr/src/AEAssist.ACR.MonkAI/AEAssist.ACR.MonkAI.csproj -c Release -p:Platform=x64
dotnet acr/test/AEAssist4.CombatRoutine.AcrTests/bin/x64/Release/AEAssist4.CombatRoutine.AcrTests.dll -automated -noColor -class AEAssist4.CombatRoutine.Tests.MonkCombatRunTests -class AEAssist4.CombatRoutine.Tests.MonkStrategyBenchmarkTests
dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll eval-acr --job mnk --acr-dir Output/Release/ACR --schedules-dir test/AEAssist4.Simulation/Schedules --seeds 1,2,3
dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll audit-acr --job mnk --acr-dir Output/Release/ACR --grid --grid-suite all
```

注：动作 ID、等级、复唱、充能、射程、状态 ID 与中文译名核对国服 7.58 客户端数据与官方技能机制。
