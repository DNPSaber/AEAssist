# 吟游诗人 PvE 基线

适用 1–100 级 PvE：100 级走完整循环，1–99 级走等级同步回退链。循环键 `AEAssist.ACR.BardAI::ai.bard`，策略包位于 `Output/<配置>/ACR/BardAI/`（`BardAI.dll`），职业事实在宿主 `AEAssist4.Jobs.Bard`（`BardJobFacts` / `BardActions` / `BardJobStatusIds`）。基于 `PriorityChain` 与 `readonly ref struct BardContext` 实现零分配纯优先级调度。

## 等级同步回退链（1–99 级）

- 入口按 `RoutineGuard.EffectiveLevel`（等级同步时取同步等级）路由：100 级继续走下文完整循环，1–99 级走 `BardLevelSyncGcdRules` / `BardLevelSyncOgcdRules`。
- 动作形态按宿主替换链自动降级：强力射击/爆发射击、直线射击/辉煌箭、毒咬箭/烈毒咬箭、风蚀箭/狂风蚀箭、连珠箭/百首龙牙箭、广域群射/影噬箭、失血箭/碎心箭；`IsReady` 以实际解析 ID 为准，升级后的低级形态自然判为不可用。
- GCD：倒计时尾窗预拉 → 纷乱箭强化 → 爆破/共鸣/绝峰（按解锁等级）→ 主副目标 DoT 与伶牙俐齿（56 级前按剩余时长手动补）→ 群攻（连珠箭/广域群射，包含 12 码扇形几何）→ 触发战技与填充。
- oGCD：战歌循环（放浪神 → 贤者 → 军神，仅使用已解锁战歌）、爆发头（猛者 → 战斗之声 → 光明神的最终乐章 → 纷乱箭）、完美音调、九天连箭、侧风诱导箭、失血箭/死亡箭雨/碎心箭；保留显式 `bard.cut_song` / `bard.potion` 等停手期命令。
- 未接入 100 级专有的起手序列开关、时间轴爆发窗强制对齐与倒计时自动爆发药；这些设置仅影响 100 级链路。

## 倒计时起手与开窗

- 倒计时（`PrePullOpenMs > 0`）由 `PrePullGuard` 拦截战歌、爆发与伤害能力技；GCD 仅在最后 800ms 提交 `PrePull` 首发射击（优先 `狂风蚀箭`，禁 DoT 或黑名单退回 `爆发射击`）；oGCD 在开启 `auto_potion` 且非禁爆发、首领/高难目标在场时于最后 1500ms（或显式触发 `bard.potion` 时）提交 `PrePull` 爆发药。
- 进战按 `AcrTimelineView` 的 `BurstWindows` 与起手设置 `opener`（`1g100` / `2g100` / `3g100` [默认] / `4g100`；开场前 15s 即使时间轴声明了 `AllowBurstWindow` 仍尊重起手延迟，除非切换至 `compress_1g` 或 `bard.set_opener`）开启爆发头；常规顺序为 `猛者强击 → 战斗之声 → 光明神的最终乐章 → 纷乱箭`，`1g100` / `compress_1g` 模式先发 `战斗之声 + 光明神的最终乐章` 再紧接 `猛者强击 + 纷乱箭`，`strict_wm` 模式等待放浪神激活再起爆发。爆发药支持无主目标停手期显式 `bard.potion`，自动模式在双团辅剩余 ≥ 10s、或猛者剩余 ≥ 16s 且 `战斗之声` CD ≤ 3s、`compress_1g` 模式下不抢先于就绪的 `猛者强击`，并在终战 `<= 32s` 且已无下一轮爆发（`TimeToNextBurstMs > FightRemainingMs`）时支持 4:45–5:15 收尾药，均按 `BurstPotionGuard.HasWeaveRoom`（800ms 动画锁）与 2000ms 防重交护栏饮用。
- 猛者尾段对齐快照：主目标与第二焦点目标双 DoT 施加于开窗前（`DoT 剩余 < 45s − 20s + 猛者剩余`）时，在猛者剩余 `<= 4s` 且战斗剩余 `>= 15s` 以 `伶牙俐齿` 强制续期。

## 核心纯优先级循环

### GCD 优先级链（`BardGcdRules`）

1. **倒计时预拉守卫**：拦截提前拉怪，尾窗（`<= 800ms`）提交 `PrePull` 首发射击。
2. **紧急 DoT 安全续期**：优先响应显式 `bard.force_iron_jaws`；主/副目标双 DoT 临期（`<= max(iron_jaws_safety, 3s)`）、猛者尾段快照或军神期临期（`<= 3s`）强制 `伶牙俐齿`；常规路径战斗 `< 8s` 或停手 `< 6s` 跳过。
3. **临期预备抢救**：`爆裂箭`、`纷乱箭`、`光明神的返场余音`、`共鸣箭` 剩余 `<= 4.5s` 优先兑现。
4. **纷乱箭强化**：优先于终结技与绝峰箭，≥ 3 目标用 `影噬箭`，否则打三段 `辉煌箭`。
5. **高威力终结技**：按 `3 尾音返场 → 爆裂箭 → 1~2 尾音返场 → 共鸣箭` 兑现；爆发头未齐或距爆发 `<= 7.5s` 短等，终战 `<= 6s` 或停手 `<= 4.5s` 泄尽。
6. **绝峰箭**：优先响应显式 `bard.dump_apex`（阈值 `60..100`）；受留绝峰开关约束，满 100 防溢出（距爆发 `<= 8s` 或爆发头未齐短留），或 `>= 80` 在贤者剩余 `(18, 21]` 秒且下轮爆发 `>= 50s` 时释放；停手 `< 6s` 支持 `>= 60` 保底泄出，终战 `< 8s` 按 `>= 80`（`< 3s` 时非鹰眼 `>= 35` / 2T+ `>= 25` / 其余 `>= 40`）收尾；猛者 `>= 8s` 且未满 100 或距爆发 `< 12s` 暂缓。
7. **双目标 DoT 维护**：`狂风蚀箭 → 烈毒咬箭 → 伶牙俐齿`（`<= 4.5s` 刷新），`<= 2` 目标或双 Boss 共存（无视近身临时小怪干扰）时由 `BardTargetAnalyzer` 维护第二焦点目标；非迷宫 `>= 4` 目标波次跳过新挂双毒，同时结合时间轴目标退场时间跳过快死目标（非 Boss `<= 5%` 或寿命 `< 12s`）、停手前及 `DotBlacklist`。
8. **AoE 与填充**：`>= 2` 目标用 `影噬箭`（5y 圆）与 `百首龙牙箭`（12y 扇形），单体消费 `鹰眼` 打 `辉煌箭`，保底 `爆发射击`。仅纯多目标替换技（`ladonsbite`/`shadowbite`/`rain-of-death`）受宿主 `IsOffensiveAoe` 开关约束，不误伤单体终结技。

### oGCD 优先级链（`BardOgcdRules`）

1. **倒计时预拉守卫**：`PrePullOpenMs > 0` 仅放行显式或尾窗（`<= 1500ms`）自动 `PrePull` 爆发药，其余能力技返回 `StopLane`。
2. **爆发药**：响应手动/时间轴 `bard.potion`（允许停手期无主目标且支持空闲能力技窗），或自动对齐双团辅/起手猛者（`BurstPotionGuard.HasWeaveRoom` + 2000ms 防重交）。
3. **切歌前完美音调泄栈**：放浪神临近切歌/到期（`<= 3s` 或切点前 800ms）、停手/终战 `<= 2.5s` 或强切命令时，`>= 1` 层诗心先打 `完美音调`。
4. **战歌循环**：默认 `放浪神（43s）→ 贤者（43s）→ 军神（34s）`（`BardRuntimeState.ResyncThresholdMs = 3000ms`，长停手移位爆发时重锚实际放浪神起点，避免提前切断放浪神），支持 `bard.set_song_durations` 按阶段覆写切点与 `bard.set_song_mode("hold")` 暂停自动开唱/切歌；终战 `<= 3s` 跳过 0 威力自动起歌/切歌；无主目标或处于时间轴停手窗时自动循环暂停，仅响应显式 `bard.cut_song`（允许空闲能力技窗）。终战剩余 `> 12s` 且爆发已开或 `<= 3s` 将开时，可从军神提前切入放浪神。默认循环中，若军神起唱偏晚、复唱剩余超过放浪神与贤者的计划总时长（86s），且战斗还将持续超过 86s，则保留军神至复唱剩余 `<= 86s` 或已唱满 34s。放浪神因原周期锚点提前切入贤者时，若军神复唱还剩超过 43s、战斗剩余超过 43s，则等到贤者能覆盖军神剩余冷却或放浪神已唱满 43s。`strict_wm` 模式下，仅当等待会错过当前时间轴的允许爆发窗，且提前切放浪神后猛者强击能在窗尾至少还剩 8s 时插入，才提前切歌。按猛者强击冷却、动画锁预算、延迟和剩余插槽估算最早插入时间，安全余量只在最后一插预留一次。首选歌尚未就绪且当前歌剩余 `<= 1.5s` 时回退其余战歌。
5. **爆发窗头对齐**：`猛者强击 → 战斗之声 → 光明神的最终乐章 → 纷乱箭`（`1g100` / `compress_1g` 模式压缩 `战声 + 光明神` 与 `猛者 + 纷乱` 至首两 GCD；`strict_wm` 模式等待放浪神；停手 `<= 5s` 或终战 `<= 4s` 跳过 `纷乱箭`），受开关、抑制、单技能暂缓、时间轴与死亡恢复锁约束；停手前瞻综合时间轴与 `WorldHints.NextDowntimeInMs`。
6. **完美音调**：放浪神满 3 层诗心泄出；2 层诗心且 `九天连箭` 就绪/临近并处于单插槽或临近 3s 诗心跳点时先泄 2 层防溢出。
7. **九天连箭**：战歌期卡 CD（起手 1.3s + 16.3s 双九天进窗）；爆发头待齐时避让，贤者期与满爆发窗内 `碎心箭`/`死亡箭雨` 满 3 层先让路。
8. **侧风诱导箭**：卡 CD 释放；满 3 层 `碎心箭` 先泄出防溢出，爆发头未齐或距爆发 `<= 10s` 对齐爆发。
9. **碎心箭 / 死亡箭雨**：`>= 2` 目标切 `死亡箭雨`；支持 `bard.pool_heartbreak` 覆盖攒层/立即倾泻；满 3 层，或 `2` 层且下层 `<= 3s`（距爆发 `> max(5s, 下层剩余 + 2.5s)`）防溢出，或终战 `<= 12s` / 停手 `<= 3s` 倾泻；贤者期（`> 3s`）自由消费；军神期距爆发 `<= 36s` 攒层进窗。满爆发 + 爆发药窗且猛者剩余 `>= 14.5s` 时满 3 层可抢先于 `纷乱箭` 泄出。

## 设置、浮窗与时间轴联动

- **三大浮窗（`BardAiSettings` + `AcrStandardUiBuilder`）**：
  - `hotkeys`：5 项单技能热键（`mit.party.troubadour`、`util.anti_kb`、`mit.party.natures_minne`、`util.cleanse.wardens_paean`、`bard.potion`）与 3 项宏热键（`bard.emergency_ceasefire`、`bard.cut_song`、`bard.restore_defaults`），保留 `ai.burst.*` / `ai.dot.*` 键盘热键。
  - `controls`：除宿主框架开关（含框架 `auto-interrupt`）外，诗人自有 `dot`、`auto_potion`、`auto_mitigation`、`hold_apex` 胶囊开关，提供对称变更键（含 `auto_mitigation.off`、`hold_apex.on`）。
  - **ACR 总览与 `BardDebugPanel`**：含 `Changelog`、分段设置（`opener` 含 `1g100`~`4g100`、`dungeon-save-burst`、`ban`、`lock_seconds`、`iron_jaws_safety`，`BurstShot` 不可禁用）、三预设（`preset.restore`、`preset.high_end`、`preset.dungeon`）及 `BardDebugPanel`（战歌、爆发/CD、量谱、双目标 DoT、轨迹与采集开关）。
- **时间轴、命令与事实（`AcrTimelineView` / `BardAiCommands` / `BardAiRotationEntry`）**：每帧引用对比零分配同步 `ICombatTimeline.Current`，消费 `BurstWindows`、`DotBlacklist` 与不可选中窗口；注册参数化命令（`bard.cut_song`、`bard.set_song_mode`、`bard.set_song_durations`、`bard.hold_action`、`bard.use_buff`、`bard.set_burst_mode`、`bard.force_iron_jaws`、`bard.dump_apex`、`bard.pool_heartbreak`、`bard.set_opener`、`bard.suppress_burst`、`bard.suppress_dot`、`bard.set_dot_mode`、`bard.hold_apex`、`bard.emergency_ceasefire`、`bard.restore_defaults`、`bard.potion`、`util.cleanse.wardens_paean`（支持 `target`/`slot`）、`mit.party.*`、`util.anti_kb`、`util.interrupt`）并发布 6 项事实：`bard.active_song`、`bard.song_remaining_ms`、`bard.soul_voice`、`bard.repertoire`、`bard.in_burst`、`bard.coda_count`。
- **死亡恢复（`BardRuntimeState`）**：死前已开爆发或进入长 CD 时，复活后锁定爆发直至下一轮 120s 周期或新爆发窗。

## Release x64 基准读数

- `eval-acr`（6 场景，seeds 1,2,3）：rPPS `342.53`（vs 基线 `342.51`，`+0.02`），贡献 `159031.7`（`+11.3`），团辅占比 `30.30%`，`failed=0`；`--suite stress` rPPS `301.81`（`0.00`），`failed=0`。
- `eval-bard`（15 场景，seeds 1,2,3,4,5）：rPPS `312.62`（vs 基线 `312.59`，`+0.03`，`m2s +0.49`），贡献 `129959.6`（`+18.7`），`failed=0`。
- `audit-acr --scenario free-390 --horizon-sec 150 --beam-width 96 --potion true --grid`：rPPS `333.17`（Gap `-17.41%`），`20/20 PASS`，`failed=0`。

## 验证

```powershell
dotnet build AEAssist4.sln -c Release -p:Platform=x64
dotnet build acr/AEAssist.ACR.sln -c Release -p:Platform=x64
dotnet acr/test/AEAssist4.CombatRoutine.AcrTests/bin/x64/Release/AEAssist4.CombatRoutine.AcrTests.dll -automated -noColor -class AEAssist4.CombatRoutine.Tests.BardCombatRunTests -class AEAssist4.CombatRoutine.Tests.BardPriorityRuleTests -class AEAssist4.CombatRoutine.Tests.BardStrategyBenchmarkTests
dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll eval-bard --acr-dir Output/Release/ACR --schedules-dir test/AEAssist4.Simulation/Schedules --fflogs-dir artifacts/fflogs --seeds 1,2,3,4,5 --compare artifacts/bard-eval/baseline.json --fail-below-baseline
```
