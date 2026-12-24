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
- **团辅与时间轴对齐（`PartyBurstWindow` + `AcrTimelineView`）**：
  - 通过 `PartyBurstWindow.Read` 结合 `RaidBuffQuery` 与 `AcrTimelineView` 识别队友团辅、目标易伤、副本爆发窗与停手窗口；无时间轴时在 `5s–25s` 的 120s 团辅周期内倾泻 `蛇灵气`（支持 `6s` 开窗前导即插、避免起手首 GCD 空等）、双 `祖灵降临`、`强碎灵蛇` 与 `飞蛇之尾`。
  - 灵巧爆发药经 `BurstPotionGuard` 校验 800ms 织入窗、2s 防重交与 >15s 余量；对已知战斗剩余时长（按爆发窗起点冻结）`>= 505s` 的长高难时间轴跳过 0m 起手药以对齐 2m 双祖灵与 8m 爆发窗（短轴与无时间轴木桩保留 0m+6m 双药）。
  - 存在团辅队友或时间轴爆发窗时，窗口外于 `蛇灵气` 冷却 `> 60s` 时按 50 灵力或持有 `祖灵降临预备` 及时填充释放，`> 50s` 时于灵力 `>= 70` 或持有预备时释放，并在灵力 `>= 90` / `飞蛇之魂` 满层防溢出，从而在两分钟团辅中打出完整双祖灵爆发并对齐第 5 次 `蛇灵气`。
  - 停手前与终战前（`<= 10s`）按 `AcrTimelineView` 优先泄掉 `祖灵降临`、`飞蛇之尾` 与 `强碎灵蛇`。

## 控制面命令、减伤与 UI

- **标准化命名命令（含 `CommandSpec`）**：
  - `mit.party.feint`：对 10 码内当前目标施放 `牵制`（7549）。
  - `util.true_north`：施放 `真北`（7546）；自动真北由宿主共通动作 `CombatRoutineSettings.AutoTrueNorth` 在本包未返回动作的末段插槽兜底补发（依据 `melee.desired_positional` 事实与几何扇区）。
  - `util.anti_kb`：施放 `亲疏自行`（7548）。
- **自动减伤**：`ViperMitigation` 响应宿主团伤请求，在未覆盖且目标位于 10 码内时自动施放 `牵制`（`浴血` 由宿主共通技能统一管理）。
- **设置、预设与调试面板（`ViperSettings` / `ViperDebugPanel`）**：提供 `countdown-pull`（默认关闭；开启后，倒计时最后 0.5 秒内仅对射程内的首领或训练假人使用 `飞蛇之牙`，无倒计时不主动开怪）、`potion`（双数分钟灵巧爆发药）、`dungeon-save-burst`（默认开启；4 人本残血小怪留爆发）、`Ctrl+Alt+N` 真北热键；声明高难预设 `preset.high_end`（关闭 `dungeon-save-burst`）与四人本预设 `preset.dungeon`（开启 `dungeon-save-burst` 并关闭 `potion` 与 `countdown-pull`），以及独立调试面板 `vpr.debug`（灵力值/飞蛇之魂进度条、猛袭/疾速、祖灵降临/蛇灵气与决策轨迹）。

## 离线基准快照（Release x64，`eval-acr` Seeds=`1,2,3` + `audit-acr --grid`）

- **本轮核心策略优化（2026-12）**：
  - **消除 `Own120BurstActive` 抢跑与双祖灵提前进窗（`ViperPolicy` / `ViperTracker` / `ViperContext` / `ViperGcdRules`）**：`BurstClock` 在存在团辅队友时不以自身 `Own120BurstActive` 短路开窗，配置 `OwnBurstLeadDelayMs = 4.3s`（长停手错位 `> 124s` 或终战 `<= 25s` 自动切 `0ms` 恢复），彻底消除 `蛇灵气` 后提前 5–7s 泄 `飞蛇之尾` / 双 `祖灵降临` 的问题；新增 `1.9s` 双祖灵提前入窗前导使第二发 `祖灵大蛇牙`（1150p）稳落 20s 团辅内，同时将 `ReawakenBurstBuffMinMs` 由 `9.5s` 升至 `11.5s` 并在距团辅 `<= 12s` 时预续 `猛袭`/`疾速` 至 `>= 24s` 防止祖灵连中途断 buff。
  - **蛇灵气首拍插槽、停手/终战微操与三祖灵蓄力（`ViperOgcdRules` / `ViperGcdRules` / `ViperMicroRollout`）**：允许在 `祖灵降临` 首拍空窗（`AnguineTribute == MaxTribute && SerpentCombo == None`）直接织入 `蛇灵气`，消除 11.2s 冷却漂移；合并 `Frame.WorldHints.NextDowntimeInMs` 到停手余量，停手前仍放行临期 `ReadyToReawakenMs <= 12s`；终战不足 1 GCD 时让位 `飞蛇之尾`（1020p > 750p `祖灵降临`）；爆发药窗口允许蓄满 `100` 灵力支持三祖灵，长轴跳起手药门槛为 `505s` 并按爆发窗起点剩余时长冻结判定；`ShouldUseViceBeforeReawaken` 增补团辅临窗前瞻守卫，目标判定统一走 `TargetQuery.IsBossOrHighEndTarget`。
- **`eval-acr` 默认 6 场景（Seeds=`1,2,3`）**：Mean rPPS **`484.29`**（vs 基线 `481.38`，**`+2.91` / `+0.60%`**，6 场景零退化）| Mean Contribution `212431.2`（`+1135.5` / `+0.54%`）| Support Share `25.70%`（`+0.89pp`）| Failed `0`
- **`eval-acr --suite stress`（4 场景，Seeds=`1,2,3`）**：Mean rPPS **`474.20`**（vs 基线 `471.80`，**`+2.40` / `+0.51%`**）| Mean Contribution `142734.2`（`+945.1` / `+0.67%`）| Support Share `25.38%`（`+1.12pp`）| Failed `0`（`stress-long-move 469.90`、`stress-buff-drift 495.97` `+8.01`、`stress-add-execute 481.94`、`stress-melee-disengage 448.99`）
- **`audit-acr --grid`（`free-390`, `horizon=150s`, `beam=96`, `potion=true`）**：`acr_rpps=504.60`（vs 基线 `504.34`；Oracle `520.76`，`gap=3.10%`，Top-5 反向分歧全部降至 `0.00/s`）| **Grid `20/20 PASS`**（`minRpps=205.80`、`minUptime=100.0%`、`failedActions=0`；`ranged6y +6.03`、`lv90 +2.09`、`nopotion +1.67`）| 热路径零分配 `0.00 B/frame`（`ViperMiniState` 60 B ≤ 64 B）。

| 场景 | 模式 | rPPS | 贡献 | 团辅窗占比 | GCD CPM | 失败动作 |
|---|---|---:|---:|---:|---:|---:|
| `free-390` | reactive | `486.93` | `204714` | `26.4%` | `28.1` | `0` |
| `lindwurm` | timeline | `499.58` | `203787` | `30.1%` | `28.5` | `0` |
| `m1s` | timeline | `490.03` | `272526` | `27.7%` | `28.1` | `0` |
| `m2s` | timeline | `317.26` | `186702` | `19.6%` | `24.6` | `0` |
| `m3s` | timeline | `480.01` | `325112` | `25.4%` | `28.0` | `0` |
| `aoe-3target` | reactive | `631.92` | `81746` | `25.0%` | `28.0` | `0` |

### 历史快照参考

- **Phase 3 栈上微前瞻与 Route A 接缝（`ViperMicroRollout` / `ViperMiniState` ≤ 64 B + `ViperResidualOverride`）**：新增 `ViperMiniState`（60 B）与 `ViperMicroRollout` 推演双持连击与停手/终战蛇灵资源倾泻，并在 `ViperGcdRules` / `ViperOgcdRules` / `ViperContext` 接入 `ViperResidualOverride`（30 GCD / 24 oGCD 特征与动作映射，满足 `Batch2OptimizationRegressionTests` 与 `0.00 B/frame`）。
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
