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
  - `Ogcd` 优先级将 `祖灵传承 1–4` 与 `蛇尾术` 置于首位；处于 `祖灵降临` 窗口（1–4 式至大蛇牙）时屏蔽非传承能力技（双牙、`蛇灵气`、`浴血` 与 1–4 式期间的爆发药），确保 1.7s 短窗不被无关填充挤占或覆写（`ViperMitigation` 紧急 `牵制` 按撞击窗口独立放行）。
- **单/群与近战边缘（5 码）兜底**：自身周围 5 码内存在 ≥ 3 个可攻击目标时切换 AoE 循环；当目标超出 3 码近战或原生不可达且未在单体盘蛇连段中、仍处于 5 码范围内时，自动切 5 码 `咬噬/穿裂尖牙` 与 `强碎灵蝰` 维持 `猛袭`、`疾速` 与灵力获取；脱离近战且处于 20 码内（82+ 级含远程兜底）通过 `TargetQuery.CanReach` 降级使用 `飞蛇之尾` / `飞蛇之牙` 止损。
- **4 人本残血留爆发（`DungeonTrashQuery` + `dungeon-save-burst`）**：开启 `dungeon-save-burst`（默认开启）时，4 人本非 Boss 残血收尾小怪保留 `蛇灵气`、`祖灵降临` 与 `飞蛇之尾`，双充能 `强碎灵蛇` / `强碎灵蝰` 常驻留 1 层给 Boss（Boss、训练假人与高难副本自动放行）。
- **团辅与时间轴对齐（`PartyBurstWindow` + `AcrTimelineView`）**：
  - 通过 `PartyBurstWindow.Read` 结合 `RaidBuffQuery` 与 `AcrTimelineView` 识别队友团辅、目标易伤、副本爆发窗与停手窗口；无时间轴时在 `5s–25s` 的 120s 团辅周期内倾泻 `蛇灵气`（支持 `6s` 开窗前导即插、避免起手首 GCD 空等）、双 `祖灵降临`、`强碎灵蛇` 与 `飞蛇之尾`。
  - 灵巧爆发药经 `BurstPotionGuard` 校验 800ms 织入窗、2s 防重交与 >15s 余量；对已知总时长 `>= 490s` 的长高难时间轴跳过 0m 起手药以对齐 2m 双祖灵与 8m 爆发窗（短轴与无时间轴木桩保留 0m+6m 双药）。
  - 存在团辅队友或时间轴爆发窗时，窗口外于 `蛇灵气` 冷却 `> 60s` 时按 50 灵力或持有 `祖灵降临预备` 及时填充释放，`> 50s` 时于灵力 `>= 70` 或持有预备时释放，并在灵力 `>= 90` / `飞蛇之魂` 满层防溢出，从而在两分钟团辅中打出完整双祖灵爆发并对齐第 5 次 `蛇灵气`。
  - 停手前与终战前（`<= 10s`）按 `AcrTimelineView` 优先泄掉 `祖灵降临`、`飞蛇之尾` 与 `强碎灵蛇`。

## 控制面命令、减伤与 UI

- **标准化命名命令（含 `CommandSpec`）**：
  - `mit.party.feint`：对 10 码内当前目标施放 `牵制`（7549）。
  - `util.true_north`：施放 `真北`（7546）；自动真北由宿主共通动作 `CombatRoutineSettings.AutoTrueNorth` 在本包未返回动作的末段插槽兜底补发（依据 `melee.desired_positional` 事实与几何扇区）。
  - `util.anti_kb`：施放 `亲疏自行`（7548）。
- **自动减伤**：`ViperMitigation` 响应宿主团伤请求，在未覆盖且目标位于 10 码内时自动施放 `牵制`；低血量且开启自动减伤时自动使用 `浴血`。
- **设置、预设与调试面板（`ViperSettings` / `ViperDebugPanel`）**：提供 `countdown-pull`（默认关闭；开启后，倒计时最后 0.5 秒内仅对射程内的首领或训练假人使用 `飞蛇之牙`，无倒计时不主动开怪）、`potion`（双数分钟灵巧爆发药）、`dungeon-save-burst`（默认开启；4 人本残血小怪留爆发）、`Ctrl+Alt+N` 真北热键；声明高难预设 `preset.high_end`（关闭 `dungeon-save-burst`）与四人本预设 `preset.dungeon`（开启 `dungeon-save-burst` 并关闭 `potion` 与 `countdown-pull`），以及独立调试面板 `vpr.debug`（灵力值/飞蛇之魂进度条、猛袭/疾速、祖灵降临/蛇灵气与决策轨迹）。

## 离线基准快照（`eval-acr` 6 场景 3 种子 + `JobSimDump` M1S）

- **Phase 3 栈上微前瞻与 Route A 接缝（`ViperMicroRollout` / `ViperMiniState` ≤ 64 B + `ViperResidualOverride`）**：新增 `ViperMiniState`（60 B）与 `ViperMicroRollout` 推演双持连击与停手/终战蛇灵资源倾泻，并在 `ViperGcdRules` / `ViperOgcdRules` / `ViperContext` 接入 `ViperResidualOverride`（30 GCD / 24 oGCD 特征与动作映射，满足 `Batch2OptimizationRegressionTests` 与 `0.00 B/frame`）。`eval-acr` 6 场景均值 **`485.16 rPPS`**（Phase 2 `483.92`）、`--suite stress` **`475.91 rPPS`**（Phase 2 `474.22`）、`audit-acr --grid --grid-suite all` **`23/23 PASS`**（`free-390` `502.62`）。
- **`eval-acr`（`seeds=1,2,3`, `preset.high_end`）**：Mean rPPS `479.97`（基线 `478.73`，`+1.24` / `+0.26%`）| Mean Contribution `209878.5`（基线 `209290.6`，`+587.9` / `+0.28%`）| Support Share `24.19%` | Failed `0`。
  - `free-390`：`488.24` rPPS（+4.72 vs 基线 `483.52`），`lindwurm`：`503.60`，`m1s`：`487.55`（+2.49 vs 基线 `485.06`），`m2s`：`288.36`，`m3s`：`481.58`（+0.23 vs 基线 `481.35`），`aoe-3target`：`630.49`。
- **`JobSimDump`（`m1s`, 515.9s, `potion=true`）**：rPPS `495.14`（基线 `491.39`，`+3.75`）| TotalContrib `275364.6`（基线 `273280.3`，`+2084.3`）| SuppShare `26.63%` | `serpents-ire` `5/5`（对齐 FFLogs Top-10 `5` 次）| `reawaken` `14/14`（对齐 FFLogs `14` 次）| Pot1 `GCD 57`（对齐 FFLogs `GCD 57`）。

## 历史无头单测快照（`ViperStrategyBenchmarkTests`, seed=1）

| 场景 | rPPS | Support Window Share | `ReawakenInSupp` | `猛袭` 覆盖率 | `疾速` 覆盖率 | Failed Actions |
|---|---:|---:|---:|---:|---:|---:|
| `free` (390s reactive) | `471.31` | `26.94%` | `46.67%` | `99.74%` | `100.00%` | `0` |
| `lindwurm` (390s timeline) | `478.57` | `30.28%` | `58.18%` | `100.00%` | `100.00%` | `0` |
| `m1s` (515.9s timeline) | `480.59` | `26.37%` | `46.43%` | `99.70%` | `98.99%` | `0` |
| `m2s` (573.3s 2-target) | `236.93` | `10.73%` | `0.00%` | `80.84%` | `87.67%` | `0` |

## 验证

```powershell
dotnet build acr/src/AEAssist.ACR.ViperAI/AEAssist.ACR.ViperAI.csproj -c Debug -p:Platform=x64
dotnet acr/test/AEAssist4.CombatRoutine.AcrTests/bin/x64/Debug/AEAssist4.CombatRoutine.AcrTests.dll -automated -noColor -class AEAssist4.CombatRoutine.Tests.ViperCombatRunTests -class AEAssist4.CombatRoutine.Tests.ViperStrategyBenchmarkTests
```
