# 吟游诗人 PvE 基线

适用 100 级 PvE。循环键 `AEAssist.ACR.BardAI::ai.bard`，策略包位于 `Output/<配置>/ACR/BardAI/`（`BardAI.dll`），职业事实在宿主 `AEAssist4.Jobs.Bard`（`BardJobFacts` / `BardActions` / `BardJobStatusIds`）。基于 `PriorityChain` 与 `readonly ref struct BardContext` 实现零分配纯优先级调度。

## 倒计时起手与开窗

- 倒计时（`PrePullOpenMs > 0`）由 `PrePullGuard` 拦截战歌、爆发与伤害能力技；仅在最后 800ms 提交 `PrePull` 首发射击（优先 `狂风蚀箭`，禁 DoT 或黑名单退回 `爆发射击`）。
- 进战按 `AcrTimelineView` 的 `BurstWindows` 或 `burst_start_gcd`（默认 3G100）依次开启 `猛者强击 → 战斗之声 → 光明神的最终乐章 → 纷乱箭`。爆发药在双团辅剩余 ≥ 10s、或猛者剩余 ≥ 16s 且 `战斗之声` CD ≤ 3s 时按 `BurstPotionGuard.HasWeaveRoom`（800ms 动画锁）与 2000ms 防重交护栏饮用。
- 猛者尾段对齐快照：双 DoT 施加于开窗前（`DoT 剩余 < 45s − 20s + 猛者剩余`）时，在猛者剩余 `<= 4s` 且战斗剩余 `>= 15s` 以 `伶牙俐齿` 强制续期。

## 核心纯优先级循环

### GCD 优先级链（`BardGcdRules`）

1. **倒计时预拉守卫**：拦截提前拉怪，尾窗提交 `PrePull` 首发射击。
2. **紧急 DoT 安全续期**：双 DoT 临期（`<= max(iron_jaws_safety, 3s)`）、猛者尾段快照或军神期临期（`<= 3s`）强制 `伶牙俐齿`；战斗 `< 8s` 或停手 `< 6s` 跳过。
3. **临期预备抢救**：`爆裂箭`、`纷乱箭`、`光明神的返场余音`、`共鸣箭` 剩余 `<= 4.5s` 优先兑现。
4. **纷乱箭强化**：优先于终结技与绝峰箭，≥ 3 目标用 `影噬箭`，否则打三段 `辉煌箭`。
5. **高威力终结技**：按 `3 尾音返场 → 爆裂箭 → 1~2 尾音返场 → 共鸣箭` 兑现；爆发头未齐或距爆发 `<= 7.5s` 短等，终战 `<= 6s` 或停手 `<= 4.5s` 泄尽。
6. **绝峰箭**：灵魂之声 100 防溢出（距爆发 `<= 8s` 或爆发头未齐短留），或 `>= 80` 在贤者剩余 `(18, 21]` 秒且下轮爆发 `>= 50s` 时释放；终战 `< 8s` 或停手 `< 6s` 提前打出（终战 `< 3s` 时 `>= 40` 收尾）；猛者 `>= 8s` 且未满 100 或距爆发 `< 12s` 暂缓。
7. **双目标 DoT 维护**：`狂风蚀箭 → 烈毒咬箭 → 伶牙俐齿`（`<= 4.5s` 刷新），`<= 2` 目标由 `BardTargetAnalyzer` 维护第二焦点目标，跳过快死目标（非 Boss `<= 5%` 或寿命 `< 12s`）、停手前及 `DotBlacklist`。
8. **AoE 与填充**：`>= 2` 目标用 `影噬箭`（5y 圆）与 `百首龙牙箭`（12y 扇形），单体消费 `鹰眼` 打 `辉煌箭`，保底 `爆发射击`。

### oGCD 优先级链（`BardOgcdRules`）

0. **防御与职能请求**：`BardDefensiveRules` 响应时间轴或命令下发的 `行吟`、`大地神`、`光阴神`、`亲疏自行`（3s 窗口）。
1. **倒计时预拉守卫**：`PrePullOpenMs > 0` 返回 `StopLane`。
2. **自动打断**：开启 `auto-interrupt` 时经 `InterruptQuery.TryInterrupt` 打断 25m 内可打断读条。
3. **爆发药**：响应手动/时间轴触发，或自动对齐双团辅/起手猛者（`BurstPotionGuard.HasWeaveRoom` + 2000ms 防重交）。
4. **切歌前完美音调泄栈**：放浪神临近切歌/到期（`<= 3s` 或切点前 800ms）、停手/终战 `<= 2.5s` 或强切命令时，`>= 1` 层诗心先打 `完美音调`。
5. **战歌 120s 循环**：`放浪神（43s）→ 贤者（43s）→ 军神（34s）`；军神剩余 `> 12s` 且爆发已开或 `<= 3s` 将开时允许提前切放浪神；首选歌 CD 且当前歌 `<= 1.5s` 时回退其余战歌。
6. **爆发窗头对齐**：`猛者强击 → 战斗之声 → 光明神的最终乐章 → 纷乱箭`（停手 `<= 5s` 或终战 `<= 4s` 跳过 `纷乱箭`），受开关、抑制、时间轴与死亡恢复锁约束；停手前瞻综合时间轴与 `WorldHints.NextDowntimeInMs`。
7. **完美音调**：放浪神满 3 层诗心泄出。
8. **九天连箭**：战歌期卡 CD（起手 1.3s + 16.3s 双九天进窗）；爆发头待齐时避让，贤者期与满爆发窗内 `碎心箭`/`死亡箭雨` 满 3 层先让路。
9. **侧风诱导箭**：卡 CD 释放；满 3 层 `碎心箭` 先泄出防溢出，爆发头未齐或距爆发 `<= 10s` 对齐爆发。
10. **碎心箭 / 死亡箭雨**：`>= 2` 目标切 `死亡箭雨`；满 3 层，或 `2` 层且下层 `<= 3s`（距爆发 `> max(5s, 下层剩余 + 2.5s)`）防溢出，或终战 `<= 12s` / 停手 `<= 3s` 倾泻；贤者期（`> 3s`）自由消费；军神期距爆发 `<= 36s` 攒层进窗。满爆发 + 爆发药窗且猛者剩余 `>= 14.5s` 时满 3 层可抢先于 `纷乱箭` 泄出。

## 设置、浮窗与时间轴联动

- **三大浮窗（`BardAiSettings` + `AcrStandardUiBuilder`）**：
  - `hotkeys`：5 项单技能热键（`mit.party.troubadour`、`util.anti_kb`、`mit.party.natures_minne`、`util.cleanse.wardens_paean`、`bard.potion`）与 3 项宏热键（`bard.emergency_ceasefire`、`bard.cut_song`、`bard.restore_defaults`），保留 `ai.burst.*` / `ai.dot.*` 键盘热键。
  - `controls`：除框架开关外含 `dot`、`auto_potion`、`auto_mitigation`、`hold_apex`、`auto-interrupt`。
  - **ACR 总览与 `BardDebugPanel`**：含 `Changelog`、分段设置（`opener`、`dungeon-save-burst`、`ban`、`lock_seconds`、`iron_jaws_safety`，`BurstShot` 不可禁用）、三预设（`preset.restore`、`preset.high_end`、`preset.dungeon`）及 `BardDebugPanel`（战歌、爆发/CD、量谱、双目标 DoT、轨迹与采集开关）。
- **时间轴、命令与事实（`AcrTimelineView` / `BardAiCommands` / `BardAiRotationEntry`）**：每帧引用对比零分配同步 `ICombatTimeline.Current`，消费 `BurstWindows`、`DotBlacklist` 与不可选中窗口；注册参数化命令（`bard.cut_song`、`bard.suppress_burst`、`bard.suppress_dot`、`bard.set_dot_mode`、`bard.hold_apex` 等）并发布 `bard.active_song`、`bard.song_remaining_ms`、`bard.soul_voice`、`bard.repertoire`、`bard.in_burst`。
- **死亡恢复（`BardRuntimeState`）**：死前已开爆发或进入长 CD 时，复活后锁定爆发直至下一轮 120s 周期或新爆发窗。

## 验证

```powershell
dotnet build AEAssist4.sln -c Release -p:Platform=x64
dotnet build acr/AEAssist.ACR.sln -c Release -p:Platform=x64
dotnet acr/test/AEAssist4.CombatRoutine.AcrTests/bin/x64/Release/AEAssist4.CombatRoutine.AcrTests.dll -automated -noColor -class AEAssist4.CombatRoutine.Tests.BardCombatRunTests -class AEAssist4.CombatRoutine.Tests.BardPriorityRuleTests -class AEAssist4.CombatRoutine.Tests.BardStrategyBenchmarkTests
dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll eval-bard --acr-dir Output/Release/ACR --schedules-dir test/AEAssist4.Simulation/Schedules --fflogs-dir artifacts/fflogs --seeds 1,2,3,4,5 --compare artifacts/bard-eval/baseline.json --fail-below-baseline
```
