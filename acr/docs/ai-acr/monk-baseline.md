# 武僧 PvE 循环（7.58 CN）

适用 1–100 级 PvE，按有效等级与实时帧状态选招。循环键 `AEAssist.ACR.MonkAI::ai.mnk`，策略包位于 `Output/<配置>/ACR/MonkAI/`（`MonkAI.dll`）。时间轴 `jobGauge` 对外暴露 9 项自定义字段：`chakra`（0–10）、`beastChakra1`..`beastChakra3`（0–3）、`nadi`（0–2）、`opoOpoFury`（0–1）、`raptorFury`（0–1）、`coeurlFury`（0–2）与 `blitzRemainingMs`（0–20000）。

## 输出与爆发逻辑

- **纯优先级调度与身形循环（`MonkPolicy` + `MonkContext` + `MonkGcdRules` / `MonkOgcdRules`）**：
  - 采用基于 `PriorityChain` 与栈上只读求值上下文（`MonkGcdContext` / `MonkOgcdContext`）的零分配纯优先级链。
  - 单体按 `魔猿身形`（`双龙脚` 攒 1 层魔猿功力 → `连击`/`猿舞连击` 消耗功力并必定暴击）→ `盗龙身形`（`双掌打` 攒 1 层盗龙功力 → `正拳`/`龙颚正拳` 消耗功力）→ `猛豹身形`（`破碎拳` 攒 2 层猛豹功力 → `崩拳`/`豹袭崩拳` 消耗功力）循环；处于 `无相身形` 时优先打魔猿高威战技。
  - 自身周围 5 码内可攻击目标达到 3 个（或近战单体够不到但 5 码范围内存在敌人）时使用范围连击。94 级起三目标且可近战时，魔猿用范围技，盗龙和猛豹用单体战技。30–44 级用单体盗龙推进至地烈劲；关闭框架 AoE 后保持单体循环与单目标能力技。
- **震脚与必杀技（`Masterful Blitz`）**：
  - `震脚`（2 充能，40s 回转）对齐 `红莲极意`（60s）释放，同时防止在 `红莲极意` 距离就绪大于 10s 时 2/2 充能溢出；在 `无相身形` 未消耗完前、`BlitzRemainingMs > 0` 或刚释放震脚 `1s` 内延后开启以免覆盖免费身形或未打必杀。
  - `ProtectPerfectBalance`：震脚生效期间、刚释放震脚 `1s` 内与待发必杀技（`BlitzRemainingMs > 0`）期间，对近战可达且非终战/停手倾泻场景保护震脚序列，不让 `乾坤斗气弹` 或 `绝空拳` 插队覆盖。
  - 按当前命轮状态构造兽形查克拉：尚未开启任何命轮或仅开太阳命轮时构造 3 枚同形（优先魔猿）触发 `苍气炮`/`真空波`（开太阴）；仅开太阴命轮时补齐魔猿+盗龙+猛豹三异形触发 `爆裂脚`/`凤凰舞`（开太阳）；双命轮同时开启时构造 3 枚魔猿触发 `斗魂旋风脚`/`梦幻斗舞`。
- **团辅、回应战技与斗气（`PartyBurstWindow` + `PartyBuffOverlapQuery` + `AcrTimelineView`）**：
  - 起手在 3 GCD 铺垫后（`>= 4.8s`）开启 `义结金兰`（120s，全队 +5% 伤害与斗气获取；开启前经 `PartyBuffOverlapQuery.HasOtherPartyMemberBuff` 避让同队其他武僧已施放的 `义结金兰`）与 `红莲极意`（60s，自身 +15% 伤害），并在接近 `PartyBurstWindow` 预期团辅窗或时间轴 `BurstWindows` 前做短停留（`<= 2.5s`）以使两者完整落入爆发窗；偶数分钟爆发药按 `PartyBurstWindow.Phase` 对齐窗内施放，并经 `BurstPotionGuard` 校验 800ms 织入窗、防重交、>15s 战斗/停手余量及道中留爆发保护。
  - `疾风极意`（90s）若距离下轮 `红莲极意` `<= 6s` 且战斗与停手余量充足则短等对齐红莲，否则卡 CD 释放；100 级 `乾坤斗气弹`（20 码，附加 `无相身形`）与 96 级 `绝空拳`（10 码直线）在爆发期优先打出或临期抢救，同时不覆盖未消费的 `无相身形` 与震脚必杀链。
  - 斗气达到 5 档后在 `义结金兰` / `红莲极意` 之后、先于 `疾风极意` / `震脚` 倾泻 `铁山靠`/`阴阳斗气斩` 或 `空鸣拳`/`万象斗气圈`（按命中数与射程自动切换）；当 `红莲极意`、`义结金兰` 或预期团辅极临近（`<= 1s`）且当前斗气未达硬防溢出阈值（`< 9`）时让路高优爆发。
- **战前准备、副本留爆发与停手/终战（`AcrTimelineView` + `DungeonTrashQuery`）**：
  - 脱战时即使没有目标或倒计时，也可按 `auto-meditation` 开关用 `铁山斗气`/`万象斗气` 补满 5 斗气。战前 `演武` 限倒计时剩余时间大于 0.5 秒且不超过 15 秒，或选中训练假人/迷宫副本，且需缺少 `无相身形`、无剩余震脚层数、无三枚兽形查克拉且 `BlitzRemainingMs <= 0`。倒计时自动突进受私有开关 `hold-thunderclap-moving`（默认 `true`）及宿主 `frame.WorldHints` 安全门控（`IsDashSafe != false` 且 `ImminentSpecialMode != WorldSpecialMode.NoMovement`）保护，移动中或危险机制窗口暂缓 `轻身步法`。
  - 开启 `dungeon-save-burst`（默认 `true`）时，四人本小怪残血波次与无时间轴四人本 Boss 极残血（`<= 5%`）保留 `义结金兰`、`红莲极意`、`疾风极意` 与双充能 `震脚`；高难、团本、带时间轴战斗与训练假人自动放行。
  - 停手前或终战前最后一拍（`<= 1 GCD + 250ms`）且目标在近战范围内时自动施放 `六合星导脚`（消耗剩余斗气每档 +80 威力）收尾。

## 减伤、控制面与面板

- **自动减伤（`MonkMitigation`）**：响应宿主识别的团队伤害，优先对 10 码内可达施法者施放 `牵制`（98 级起 15s），其次使用个人减伤 `金刚极意`（20% 减伤与 `金刚周天预备`），最后在临近判定（`<= 3s`）且附近有队友时使用 `真言`。开启宿主的「自动减伤」时，战斗内按血量自动穿插 `金刚周天`与 `浴血`（`<= 60%`）。
- **标准化控制命令（`MonkCommands`）**：注册 `mit.party.feint`、`mit.party.mantra`、`mit.self.riddle_of_earth`（若 `金刚周天预备` 生效中则转为施放 `金刚周天`）、`util.true_north` 与 `util.anti_kb`，均附带 `CommandSpec` 元数据供时间轴脚本与 `export-api` 导出。
- **面板、双预设与调试视图（`MonkSettings` + `MonkDebugPanel`）**：提供 `auto-meditation`、`auto-form-shift`、`countdown-pull`、`potion`、`auto-true-north` 与 `dungeon-save-burst` 开关、私有设置 `hold-thunderclap-moving`、高难（`preset.high_end`）与四人本（`preset.dungeon`）双预设、5 组对应标准热键（保持 5 槽浮窗锁点）及独立调试面板（斗气/兽形查克拉进度条、命轮、三系功力、当前身形、红莲/金兰/疾风/震脚冷却与决策轨迹）。

## 模拟基准快照（`MonkStrategyBenchmarkTests`, `seed=1`）

以下为当前实现在离线模拟四类代表性场景中的实测读数（`MockDalamudHost` + `SimulatedPartySpec.Default` + 2.00s 被动疾风迅雷 GCD）：

| Scenario | Mode | rPPS | Support Window Share | Blitz Count | Reply Count | Brotherhood In Support | Riddle of Fire In Support | Failed |
|---|---|---:|---:|---:|---:|---:|---:|---:|
| `free` (390s) | reactive | `393.46` | `24.22%` | `11` | `12` | `100.0%` | `57.1%` | `0` |
| `lindwurm` (390s) | timeline | `399.09` | `24.78%` | `11` | `12` | `100.0%` | `57.1%` | `0` |
| `m1s` (515.9s) | timeline | `389.81` | `22.81%` | `14` | `15` | `100.0%` | `55.6%` | `0` |
| `m2s` (573.3s) | timeline | `190.37` | `15.93%` | `9` | `14` | `20.0%` | `37.5%` | `0` |

## 验证

```powershell
dotnet build acr/src/AEAssist.ACR.MonkAI/AEAssist.ACR.MonkAI.csproj -c Debug -p:Platform=x64
```

注：动作 ID、等级、复唱、充能、射程、状态 ID 与中文译名均核对国服 7.58 客户端数据（`MNK.json`、`role-actions.json`、`statuses.json`）及官方技能机制。
