# 蝰蛇剑士（VPR，7.58 国服）PvE 循环

适用 1–100 级 PvE，按有效等级、游戏就绪状态与量谱状态选招。循环键 `AEAssist.ACR.ViperAI::ai.vpr`，策略包位于 `Output/<配置>/ACR/ViperAI/`（`ViperAI.dll`）。量谱在时间轴 `jobGauge` 中公开 `rattlingCoil`、`serpentOffering`、`anguineTribute`、`dreadCombo` 与 `serpentCombo` 五个字段。

## 技能与量谱建模（`AEAssist4.Jobs.Viper`）

- **状态与倍率**：
  - `猛袭`（3668，+10% 伤害倍率，40s）由 `猛袭利齿` / `猛袭利牙` / `猛袭盘蛇` / `猛袭盘蝰` 施加与续期。
  - `疾速`（3669，-15% GCD/咏唱/自动攻击间隔，40s）经 `JobWorldTiming` 生效，由 `疾速利齿` / `疾速利牙` / `疾速盘蛇` / `疾速盘蝰` 施加与续期。
- **动态连击与锐牙循环**：
  - 单体 1-2-3：`咬噬尖齿` / `穿裂尖齿`（消耗并交替赋予 `咬噬锐牙` 3672 / `穿裂锐牙` 3772，+100 威力）→ `猛袭利齿` / `疾速利齿` → `侧击獠齿` / `侧裂獠齿` / `背击獠齿` / `背裂獠齿`（按 `3645`–`3648` 四段锐牙循环 +100 威力、+10 `灵力值` 并触发 `蛇尾击`）。
  - 群体 1-2-3：`咬噬尖牙` / `穿裂尖牙` → `猛袭利牙` / `疾速利牙` → `乱击獠牙` / `乱裂獠牙`（`3649` / `3650` +40 威力、+10 `灵力值` 并触发 `蛇尾闪`）。
  - 双刃充能连击：`强碎灵蛇` / `强碎灵蝰`（共享 40s 2 层复唱组 15 并附带 GCD，+1 `飞蛇之魂`）→ `猛袭盘蛇` / `疾速盘蛇`（或 `猛袭盘蝰` / `疾速盘蝰`），每段优先双插 `双牙连击` + `双牙乱击`（或 `双牙连闪` + `双牙乱闪`）。
  - 祖灵爆发：`蛇灵气`（120s，+1 `飞蛇之魂` 与 `祖灵降临预备` 3671）与 `祖灵降临`（50 灵力值或预备状态）→ `祖灵之牙一式`–`四式` 交替穿插 `祖灵之蛇一式`–`四式`（100 级）→ `祖灵大蛇牙`（96 级）。
  - 远程资源：`飞蛇之尾`（消耗 1 层 `飞蛇之魂`，92 级起依次触发 `飞蛇连尾击` → `飞蛇乱尾击`）与 `飞蛇之牙` 保底衔接。

## 输出与爆发策略（`AEAssist.ACR.ViperAI`）

- **纯优先级调度（`ViperPolicy` + `ViperContext` + `ViperGcdRules` / `ViperOgcdRules`）**：
  - 采用基于 `PriorityChain` 与栈上只读求值上下文（`ViperGcdContext` / `ViperOgcdContext`）的零分配纯优先级链；`ViperPolicy` 维护跨帧时间轴与切片缓存并驱动 `ViperGcdRules` / `ViperOgcdRules` 求值。
- **追击保护与祖灵连防插队**：
  - 战斗中仅在 GCD 仍在转动且宿主允许插入能力技时，才为双牙、蛇尾、飞蛇双牙和祖灵传承追击让路；插槽不足或 GCD 已转好时继续推进战技不卡 GCD。
  - 92 级起持有 `飞蛇双牙预备`（`Poised`）时屏蔽重复释放 `飞蛇之尾`，改为以 `飞蛇之牙` 等衔接，避免覆写尚未织入的飞蛇续剑。
  - `Ogcd` 优先级将 `祖灵传承 1–4` 与 `蛇尾术` 置于首位；处于 `祖灵降临` 窗口（1–4 式至大蛇牙）时屏蔽非传承能力技（双牙、`蛇灵气` 与 1–4 式期间的爆发药），确保 1.7s 短窗不被无关填充挤占或覆写（`ViperMitigation` 紧急 `牵制` 按撞击窗口独立放行）。
- **单/群与近战边缘（5 码）兜底**：自身周围 5 码内存在 ≥ 3 个可攻击目标时切换 AoE 循环；当目标超出 3 码近战或原生不可达且未在单体盘蛇连段中、仍处于 5 码范围内时，自动切 5 码 `咬噬/穿裂尖牙` 与 `强碎灵蝰` 维持 `猛袭`、`疾速` 与灵力获取；脱离近战且处于 20 码内（82+ 级含远程兜底）通过 `TargetQuery.CanReach` 降级使用 `飞蛇之尾` / `飞蛇之牙` 止损。
- **4 人本残血留爆发（`DungeonTrashQuery` + `dungeon-save-burst`）**：开启 `dungeon-save-burst`（默认开启）时，4 人本非 Boss 残血收尾小怪保留 `蛇灵气`、`祖灵降临` 与 `飞蛇之尾`，双充能 `强碎灵蛇` / `强碎灵蝰` 常驻留 1 层给 Boss（Boss、训练假人与高难副本自动放行）。
- **团辅、微前瞻与时间轴对齐（`BurstWindowSnapshot` + `AcrTimelineView` + `ViperMicroRollout`）**：
  - 通过 `BurstWindowSnapshot.Read`（`OwnBurstLeadDelayMs = 4.3s`，长停手错位 `> 124s` 或终战 `<= 25s` 自动切 `0ms` 恢复）、`SelfBurstCadenceTracker`、`RaidBuffQuery` 与 `AcrTimelineView`（融合 `WorldHints.NextDowntimeInMs`）识别队友团辅、目标易伤、副本爆发窗与停手窗口；双祖灵支持 `1.9s` 提前入窗前导并维持 `ReawakenBurstBuffMinMs = 11.5s`，允许在 `祖灵降临` 首拍空窗直接织入 `蛇灵气`。
  - 灵巧爆发药经 `BurstPotionGuard` 校验 800ms 织入窗、2s 防重交与 >15s 余量；爆发药窗口允许蓄满 `100` 灵力支持三祖灵，对已知战斗剩余时长（按爆发窗起点冻结）`>= 505s` 的长高难时间轴跳过 0m 起手药以对齐 2m 与 8m 爆发窗。
  - `ViperMiniState`（60 B）与 `ViperMicroRollout` 推演双持连击与停手/终战蛇灵资源倾泻，并暴露 `ViperResidualOverride`（30 GCD / 24 oGCD 特征）供离线 Route A 验证。
  - 存在团辅队友或时间轴爆发窗时，窗口外于 `蛇灵气` 冷却 `> 60s` 时按 50 灵力或持有 `祖灵降临预备` 及时填充释放，`> 50s` 时于灵力 `>= 70` 或持有预备时释放，并在灵力 `>= 90` / `飞蛇之魂` 满层防溢出；停手前与终战前（`<= 10s`）优先泄掉 `祖灵降临`、`飞蛇之尾` 与 `强碎灵蛇`（终战不足 1 GCD 让位 `飞蛇之尾`）。

## 控制面命令、减伤与 UI

- **标准化命名命令（含 `CommandSpec`）**：
  - `mit.party.feint`：对 10 码内当前目标施放 `牵制`（7549）。
  - `util.true_north`：施放 `真北`（7546）；自动真北由宿主共通动作 `CombatRoutineSettings.AutoTrueNorth` 在本包未返回动作的末段插槽兜底补发（依据 `melee.desired_positional` 事实与几何扇区）。
  - `util.anti_kb`：施放 `亲疏自行`（7548）。
- **自动减伤**：`ViperMitigation` 响应宿主团伤请求，在未覆盖且目标位于 10 码内时自动施放 `牵制`（`浴血` 由宿主共通技能统一管理）。
- **设置、预设与调试面板（`ViperSettings` / `ViperDebugPanel`）**：提供 `countdown-pull`（默认关闭；开启后，倒计时最后 0.5 秒内仅对射程内的首领或训练假人使用 `飞蛇之牙`，无倒计时不主动开怪）、`potion`（双数分钟灵巧爆发药）、`dungeon-save-burst`（默认开启；4 人本残血小怪留爆发）、`Ctrl+Alt+N` 真北热键；声明高难预设 `preset.high_end`（关闭 `dungeon-save-burst`）与四人本预设 `preset.dungeon`（开启 `dungeon-save-burst` 并关闭 `potion` 与 `countdown-pull`），以及独立调试面板 `vpr.debug`（灵力值/飞蛇之魂进度条、猛袭/疾速、祖灵降临/蛇灵气与决策轨迹）。

## 验证

```powershell
dotnet build acr/src/AEAssist.ACR.ViperAI/AEAssist.ACR.ViperAI.csproj -c Release -p:Platform=x64
dotnet acr/test/AEAssist4.CombatRoutine.AcrTests/bin/x64/Release/AEAssist4.CombatRoutine.AcrTests.dll -automated -noColor -class AEAssist4.CombatRoutine.Tests.ViperCombatRunTests -class AEAssist4.CombatRoutine.Tests.ViperStrategyBenchmarkTests
dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll eval-acr --job vpr --acr-dir Output/Release/ACR --schedules-dir test/AEAssist4.Simulation/Schedules --seeds 1,2,3
```
