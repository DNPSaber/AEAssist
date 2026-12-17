# 武僧 PvE 循环（7.58 CN）

适用 1–100 级 PvE，按有效等级与实时帧状态选招。循环键 `AEAssist.ACR.MonkAI::ai.mnk`，策略包位于 `Output/<配置>/ACR/MonkAI/`（`MonkAI.dll`）。时间轴 `jobGauge` 对外暴露 9 项自定义字段：`chakra`（0–10）、`beastChakra1`..`beastChakra3`（0–3）、`nadi`（0–2）、`opoOpoFury`（0–1）、`raptorFury`（0–1）、`coeurlFury`（0–2）与 `blitzRemainingMs`（0–20000）。

## 输出与爆发逻辑

- **纯优先级调度与身形循环（`MonkPolicy` + `MonkContext` + `MonkGcdRules` / `MonkOgcdRules`）**：
  - 采用基于 `PriorityChain` 与栈上只读求值上下文（`MonkGcdContext` / `MonkOgcdContext`）的零分配纯优先级链。
  - 单体按 `魔猿身形`（`双龙脚` 攒 1 层魔猿功力 → `连击`/`猿舞连击` 消耗功力并必定暴击）→ `盗龙身形`（`双掌打` 攒 1 层盗龙功力 → `正拳`/`龙颚正拳` 消耗功力）→ `猛豹身形`（`破碎拳` 攒 2 层猛豹功力 → `崩拳`/`豹袭崩拳` 消耗功力）循环；处于 `无相身形` 时优先打魔猿高威战技。
  - 自身周围 5 码内可攻击目标达到 3 个（或近战单体够不到但 5 码范围内存在敌人）时使用范围连击。94 级起三目标且可近战时，魔猿用范围技，盗龙和猛豹用单体战技。30–44 级用单体盗龙推进至地烈劲；关闭框架 AoE 后保持单体循环与单目标能力技。
- **震脚与必杀技（`Masterful Blitz`）**：
  - `震脚`（2 充能，40s 回转）对齐 `红莲极意`（60s）释放，支持在 `红莲极意` 就绪前（2 层/近溢出 `<= 6.5s`、1 层 `<= 4s`）预开铺垫兽形查克拉，同时防止在 `红莲极意` 距离就绪大于 10s 时 2/2 充能溢出；在 `无相身形` 未消耗完前（除非红莲剩余 `<= 5 GCD` 抢收尾）、`BlitzRemainingMs > 0` 或刚释放震脚 `1s` 内延后开启以免覆盖免费身形或未打必杀。
  - `ProtectPerfectBalance`：震脚生效期间、刚释放震脚 `1s` 内与待发必杀技（`BlitzRemainingMs > 0`）期间，对近战可达且非终战/停手倾泻场景保护震脚序列，不让 `乾坤斗气弹` 或 `绝空拳` 插队覆盖。
  - 按当前命轮状态构造兽形查克拉：存在团队团辅职业或高难时间轴（非四人本且剩余战斗时长 `> 125s`）时，起手 40s 内采用双太阴（0m 双 `真空波` → 1m `凤凰舞` → 2m/4m/6m/8m 起 `梦幻斗舞` 稳定落入 2 分钟团辅爆发窗）；四人本与单人无团辅木桩保持太阴 → 太阳 → 梦幻斗舞顺序。
- **团辅、回应战技与斗气（`PartyBurstWindow` + `PartyBuffOverlapQuery` + `AcrTimelineView`）**：
  - 起手在 3 GCD 铺垫后（`>= 4.8s`）开启 `义结金兰`（120s，全队 +5% 伤害与斗气获取；开启前经 `PartyBuffOverlapQuery.HasOtherPartyMemberBuff` 避让同队其他武僧已施放的 `义结金兰`）与 `红莲极意`（60s，自身 +15% 伤害），并在接近 `PartyBurstWindow` 预期团辅窗或时间轴 `BurstWindows` 前做短停留（`<= 2.5s`）以使两者完整落入爆发窗；偶数分钟爆发药支持在 `红莲极意`/`义结金兰` 或团辅窗极临近（`<= 3s`）时提前 1 拍顺插，完整覆盖双必杀技与 `乾坤斗气弹`/`绝空拳`，并经 `BurstPotionGuard` 校验 800ms 织入窗、防重交、>15s 战斗/停手余量及道中留爆发保护。
  - `疾风极意`（90s）若距离下轮 `红莲极意` `<= 6s`（含红莲已就绪待团辅落齐且非道中扣留）且战斗与停手余量充足则短等对齐红莲，否则卡 CD 释放；100 级 `乾坤斗气弹`（20 码，附加 `无相身形`）与 96 级 `绝空拳`（10 码直线）在爆发期优先打出或临期抢救（红莲即将开启时 `绝空拳` 短等），同时不覆盖未消费的 `无相身形` 与震脚必杀链。
  - 斗气达到 5 档后在 `义结金兰` / `红莲极意` 之后、先于 `疾风极意` / `震脚` 倾泻 `铁山靠`/`阴阳斗气斩` 或 `空鸣拳`/`万象斗气圈`（按命中数与射程自动切换）；当 `红莲极意`、`义结金兰` 或预期团辅极临近（`<= 1s`）且当前斗气未达硬防溢出阈值（`< 9`）时让路高优爆发。
- **战前准备、副本留爆发与停手/终战（`AcrTimelineView` + `DungeonTrashQuery`）**：
  - 脱战时即使没有目标或倒计时，也可按 `auto-meditation` 开关用 `铁山斗气`/`万象斗气` 补满 5 斗气。战前 `演武` 限倒计时剩余时间大于 0.5 秒且不超过 15 秒，或选中训练假人/迷宫副本，且需缺少 `无相身形`、无剩余震脚层数、无三枚兽形查克拉且 `BlitzRemainingMs <= 0`。倒计时自动突进受私有开关 `hold-thunderclap-moving`（默认 `true`）及宿主 `frame.WorldHints` 安全门控（`IsDashSafe != false` 且 `ImminentSpecialMode != WorldSpecialMode.NoMovement`）保护，移动中或危险机制窗口暂缓 `轻身步法`。
  - 开启 `dungeon-save-burst`（默认 `true`）时，四人本小怪残血波次与无时间轴四人本 Boss 极残血（`<= 5%`）保留 `义结金兰`、`红莲极意`、`疾风极意` 与双充能 `震脚`；高难、团本、带时间轴战斗与训练假人自动放行。
  - 停手前或终战前最后一拍（`<= 1 GCD + 250ms`）且目标在近战范围内时，若无更高威力的 `乾坤斗气弹`（1400）或 `绝空拳`（1040，非 4 斗气），自动施放 `六合星导脚`（消耗剩余斗气每档 +80 威力）收尾。

## 减伤、控制面与面板

- **自动减伤（`MonkMitigation`）**：响应宿主识别的团队伤害，优先对 10 码内可达施法者施放 `牵制`（98 级起 15s），其次使用个人减伤 `金刚极意`（20% 减伤与 `金刚周天预备`），最后在临近判定（`<= 3s`）且附近有队友时使用 `真言`。开启宿主的「自动减伤」时，战斗内按血量自动穿插 `金刚周天`与 `浴血`（`<= 60%`）。
- **标准化控制命令（`MonkCommands`）**：注册 `mit.party.feint`、`mit.party.mantra`、`mit.self.riddle_of_earth`（若 `金刚周天预备` 生效中则转为施放 `金刚周天`）、`util.true_north` 与 `util.anti_kb`，均附带 `CommandSpec` 元数据供时间轴脚本与 `export-api` 导出。
- **面板、双预设与调试视图（`MonkSettings` + `MonkDebugPanel`）**：提供 `auto-meditation`、`auto-form-shift`、`countdown-pull`、`potion`、`auto-true-north` 与 `dungeon-save-burst` 开关、私有设置 `hold-thunderclap-moving`、高难（`preset.high_end`）与四人本（`preset.dungeon`）双预设、5 组对应标准热键（保持 5 槽浮窗锁点）及独立调试面板（斗气/兽形查克拉进度条、命轮、三系功力、当前身形、红莲/金兰/疾风/震脚冷却与决策轨迹）。

## 模拟基准快照（`eval-acr` 三种子均值 + `m1s` 单场景）

以下为当前实现在离线模拟六类标准场景（`eval-acr --job mnk --seeds 1,2,3`，含 `free-390` / `lindwurm` / `m1s` / `m2s` / `m3s` / `aoe-3target`）中的实测读数（相对优化前均值 `385.57 rPPS` / `22.60%` 团辅占比提升 **`+5.61 rPPS (+1.45%)` / `+1.30pp`**）：

| Scenario | Mode | rPPS | Contrib | Supp% | GcdCpm | Failed |
|---|---|---:|---:|---:|---:|---:|
| `free-390` | reactive | `392.76` | `170165` | `25.7%` | `30.0` | `0` |
| `lindwurm` | timeline | `398.26` | `167496` | `26.7%` | `30.8` | `0` |
| `m1s` | timeline | `388.69` | `222466` | `23.2%` | `30.0` | `0` |
| `m2s` | timeline | `231.16` | `141075` | `16.5%` | `23.5` | `0` |
| `m3s` | timeline | `389.98` | `271647` | `22.7%` | `30.1` | `0` |
| `aoe-3target` | reactive | `546.22` | `71920` | `28.8%` | `30.0` | `0` |

- `m1s`（含爆发药、`JobSimDump`）：`rPPS 395.57`（基线 `391.97`）、`TotalContrib 226293.4`（基线 `224291.2`）、`SuppShare 23.12%`、`Failed 0`、`TripleWeave 0`；`义结金兰` 与 `红莲极意` 起手精准落齐团辅窗（`5.2s` / `6.6s`），双太阴开局下 `Phoenix`（100% 红莲内）与 `ElixirBurst`（100% 爆发内）大幅收敛对轴漂移。

## 验证

```powershell
dotnet build acr/src/AEAssist.ACR.MonkAI/AEAssist.ACR.MonkAI.csproj -c Debug -p:Platform=x64
```

注：动作 ID、等级、复唱、充能、射程、状态 ID 与中文译名均核对国服 7.58 客户端数据（`MNK.json`、`role-actions.json`、`statuses.json`）及官方技能机制。
