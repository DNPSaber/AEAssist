# 青魔法师（7.58 国服 Lv 1–80 设限职业）PvE ACR

`BlueMageAI` 的循环键为 `AEAssist.ACR.BlueMageAI::ai.blu`，覆盖设限职业青魔法师 1–80 级 PvE 循环，策略包位于 `Output/<配置>/ACR/BlueMageAI/`（含 `BlueMageAI.dll`、`AEAssist4.ACR.Common.dll` 与时间轴 API 文档）。

> **青魔无量谱约束**：游戏侧青魔法师没有职业量谱槽位（`JobGaugePayload.HasSlotForKind` 对 `JobGaugeKind.BlueMage` 恒为 `false`）。`BlueMageJobClient.TryReadGauge` 恒返回 `false`，`BlueMageGaugeModel.GetPayload()` 恒返回 `default`，帧内 `frame.JobGauge` 为 `null` 且不影响常规帧发布与决策。

## 动态 24 格青魔书兼容

青魔法师可从 125 个青魔法中自由挑选最多 24 个激活技能进入「有效技能」栏位。`BlueMagePolicy` 通过 `BlueMageContext.cs`（`BlueMageGcdContext` 与 `BlueMageOgcdContext` 只读栈上下文）驱动 `BlueMageGcdRules` 与 `BlueMageOgcdRules` 经 `PriorityChain` 零堆分配求值，在每一条选招、前瞻与连携前均通过 `FrameQuery.Action` 校验 `Availability.Available && IsUnlocked == true && IsUsable == true`：

- 未放入 24 格有效栏位的技能（`IsUnlocked == false` 或 `Availability.Unavailable`）会被自动跳过，零误报、零卡顿；
- 依赖前置增伤的连携（如 `口笛` / `哔哩哔哩` → `渔叉三段`，`怒发冲冠` → `魔法吐息` / `必灭之炎` / `苦闷之歌`）会先确认对应高收益技能已装载且即将就绪，再开启前置增益。

## 策略机制与时间轴感知

- **月之笛爆发窗口（15s 狂战士化 + 15s 副作用）与终极针斩杀**：开关 `moon_flute`（默认开启）且 `!frame.BurstDisabled` 时，在 `月下彼岸花`、`咕噜咕噜`、`终有一死`、`鬼宿脚` 等 120 秒大爆发齐备且距离停手 > 15 秒 / 终战 > 18 秒时开启 `月之笛`（+50% 伤害）。另提供默认关闭的 `potion` 开关（入 `controls` 浮层，`preset.dungeon` 经 `mut.potion.off` 关闭），开启后在月之笛爆发前夕或大爆发窗口内经 `BurstPotionGuard` 对首领/木桩自动饮用意力之宝药。窗内优先倾泻 `破防`/`惊奇光`、`口笛+哔哩哔哩+渔叉三段`、`马特拉魔术`（8 段）、`断罪飞翔` / `加强信音`、`斗灵弹`、`月下彼岸花`、`咕噜咕噜`、`终有一死`、`轰雷`、`冰雪乱舞`、`正义飞踢`/`类星体`、`地火喷发`、`穿甲散弹` 4 连，并以 `鬼宿脚` 收尾进入 15 秒副作用窗。`BlueMageSettings` 另提供 `final_sting`（默认关闭），开启后 `BlueMageGcdRules.FinalStingRule` 在终战前 `FightRemainingMs <= 4.5s`、近战可达且无 `BrushWithDeath` 副作用时打出 `终极针` 斩杀。
- **4 人本残血留爆发与双预设**：遵循宿主「副本道中保留爆发」（`ICombatFrame.DungeonSaveBurstDisabled`，默认开启），通过 `DungeonTrashQuery.Measure` 在 4 人本小怪残血收尾（`IsDyingPack()`）及无轴副本 Boss `<= 5%` HP 时保留 `月之笛`、90s/120s 蛮神大招（`月下彼岸花`、`如意大旋风`、`咕噜咕噜`、`终有一死`、`鬼宿脚`、`冰雪乱舞`、`穿甲散弹`、`轰雷`、`类星体`、`正义飞踢`、`马特拉魔术`、`渔叉三段`）及 DoT（`魔法吐息`、`必灭之炎`、`苦闷之歌`），保留 30s 短冷蛮神技清理残血；高难、训练假人与健康 Boss 战自动放行。面板通过 `AddMutation` + `AddPreset` 提供高难（`preset.high_end`）与四人本（`preset.dungeon`）双预设。
- **怒发冲冠快照 DoT 与黑名单**：在 `月之笛` 外优先使用 `怒发冲冠`（+50%）快照 `魔法吐息`（120p/60s）与 `必灭之炎`（40p/永久）；`苦闷之歌`（50p/30s）仅在未触发 `月下彼岸花`（75p/60s 出血）覆写风险时补挂；遵守 `AcrTimelineView.IsDotBlacklisted`、停手窗（`NextDowntimeInMs`）与终战止损（`FightRemainingMs`）。
- **脱战准备、空闲即刻与回蓝/突进门控**：`BlueMagePackageEntry` 注册 `ResolverLane.Pull`（脱战驱散、复活与进攻以太复制）与 `ResolverLane.Always`（空闲窗口激活带 `OgcdWeavePolicy.AllowIdle` 的 `即刻咏唱`）；移动中若近战可打瞬发 `哥布林乱拳` 则跳过 `即刻咏唱`，站定施放 `即刻咏唱` 前经 `PickGcd(..., forecast: true)` 核验下发确需读条；通过 `MagicHammer`（MP `< 8500` 或非临近月之笛）与 `CandyCane`（MP `< 8000`）维持回蓝，低蓝（`< 800 MP` 且回蓝技能即将转好）暂留常规耗蓝填充。`BlueMageOgcdRules.MidPrimalsRule` 在施放 `正义飞踢`（`JKick`）前检查 `WorldHints.IsDashSafe != false` 与 `WorldHints.ImminentSpecialMode != WorldSpecialMode.NoMovement`。全部设置读取使用 `SettingQuery.ReadBoolOrDefault`，全部目标距离与原生可达性校验统一走 `TargetQuery.CanReach`。
- **群体与控制连携**：3+ 目标且开启群攻时，若附近存在 `冻结` 状态非训练假人敌人且 `超振动` 就绪，立即打出群体即死；常规群怪循环按 `寒冰咆哮` → `水力吸引` → `冰焰` → `哔哩哔哩` 填充，并通过 `BlueMageTargeting` 评估圆形、扇形与直线矩形期望总威力选点。
- **治疗、驱散与统一减伤控制面**：支持 `heal` 与 `cleanse` 开关，`BlueMageHealing` 在 `SelectCleanse`、`SelectHeal` 与脱战 `SelectRaiseGcd` 中均检查 `FrameQuery.CannotHardcast(frame) && !HasStatus(frame, SwiftcastStatus)`，在移动或禁止读条且无即刻咏唱时跳过读条治疗/驱散/复活；可读条时按 `以太复制：治疗`、血线与人数调度 `天使的点心`、`白风`、`绒绒治疗`、`哥布防御`、`蜕皮` 驱散及 `即刻咏唱` + `天使低语` 复活。`BlueMageCommands` 注册 5 项标准命令（均附 `CommandSpec`）：`mit.party.addle`（昏乱）、`mit.party.gobskin`（哥布防御）、`mit.self.diamondback`（超硬化）、`util.cleanse.exuviation`（蜕皮）、`util.anti_kb`（沉稳咏唱）。
- **自动减伤（`BlueMageMitigation`）**：团伤优先对施法者使用昏乱。无法使用时，若已装载哥布防御，下一次 GCD 会复查覆盖与命中时间。移动中或剩余读条时间不足时，可先用即刻咏唱，确认状态生效才按瞬发处理。需要即刻复活时优先保留即刻咏唱。宿主仅向坦克发送死刑请求，青魔的超硬化保留命令入口。
- **独立调试面板**：`BlueMageDebugPanel` 继承 `PriorityDebugPanelBase`，基于 `AcrDebugMonitor<BlueMageDebugMetrics>` 实时展示 `月之笛`（狂战士化剩余/副作用状态）、`月下彼岸花` 冷却、`穿甲散弹` 充能、`断罪飞翔` 层数、MP 进度条与最近 24 条决策轨迹。

## 验证

```powershell
dotnet build acr/src/AEAssist.ACR.BlueMageAI/AEAssist.ACR.BlueMageAI.csproj -c Release -p:Platform=x64
dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll verify-acr --acr-dir Output/Release/ACR --acr BlueMageAI
dotnet acr/test/AEAssist4.CombatRoutine.AcrTests/bin/x64/Release/AEAssist4.CombatRoutine.AcrTests.dll -automated -noColor -class AEAssist4.CombatRoutine.Tests.BlueMageCombatRunTests -class AEAssist4.CombatRoutine.Tests.BlueMageStrategyBenchmarkTests
```
