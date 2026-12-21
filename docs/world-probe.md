# 世界探针（`WORLD` 日志）

世界探针把运行期 ACR 实际看到的帧数据、动作提交与事件按固定键值格式写入主日志，用于将真机读数与离线模拟环境（`test/AEAssist4.Simulation`）逐字段对照。

实现入口为 `WorldProbe`（`src/AEAssist4/Modules/CombatRoutine/Diagnostics/WorldProbe.cs`）；职业中立行骨架位于 `JobProbeLines`（`src/AEAssist4.Jobs/Client/JobProbeLines.cs`），职业专属行由职业定义提供（如诗人 `src/AEAssist4.Jobs/Bard/BardProbeTracker.cs`、机工 `src/AEAssist4.Jobs/Machinist/MachinistProbeTracker.cs`）。

## 开关、输出与工具

- **默认关闭**：这类逐帧读数只用于排障，常开会把日志写满，因此默认不记录。设置窗口「世界探针」段可实时切换（`ConfigWindow.DrawProbeSection`）；配置在 `ProbeSettings`（`src/AEAssist4/Config/ProbeSettings.cs`：`Enabled = false`、`SampleIntervalMs = 1000`、`IncludeStatuses = true`）。
- **环境变量覆盖**：`AEASSIST_PROBE=0` 强制关闭，`AEASSIST_PROBE=1` 强制开启，均优先于配置。探针独立于调度诊断开关 `_diagnosticsEnabled`。
- **日志落点**：写入主日志 `Output/<Debug|Release>/Log/<AEAssist4|Simulator>/Log-*.log`（真机部署目录为插件目录下 `Log/Log-*.log`），每行以 `WORLD ` 开头，不另开文件。战斗中约每秒 5–6 行；主日志使用异步 sink，缓冲满时可能丢行。
- **统计汇总与对照**：退出或卸载插件时 `CoreEntry.Dispose` 经 `CoreEntry.ReleaseCoreResources` 在关闭日志前调用 `_worldProbe.FlushSummary`写出 `WORLD stop`。可用脚本汇总或与离线日志并排对比：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools/probe-report.ps1 -LogPath '<真机日志>'
powershell -NoProfile -ExecutionPolicy Bypass -File tools/probe-report.ps1 -LogPath '<真机日志>' -Compare '<对照日志>'
```

GCD 输入属性（技能速度、咏唱速度、暴击、直击、信念）与结果读数通过调试接口 `/query?path=stats` 获取（`src/AEAssist4/Modules/CombatRoutine/Diagnostics/PlayerStatsDebugStateProvider.cs`）。

## 无 `WORLD` 行排查顺序

1. 核对加载目录中的 `AEAssist4.dll` 修改时间及日志首行 `AEAssist4 initialized ... buildUtc:` / `logDir:`，确认运行的构建包含最新代码。
2. 检查启动日志是否有 `World probe is not registered` 警告（缺失说明 DI 源生成物未注册 `IWorldProbe`）。
3. 确认设置窗口「世界探针」已开启（默认关闭）且环境变量未设置 `AEASSIST_PROBE=0`。
4. `WORLD start` 在首帧由 `CombatRoutineService` 触发（`CombatRoutineService.RunFrame` 末尾调用 `_probe.ObserveFrame`）；若日志无 `ACR heartbeat`，说明每帧管线未运行。

## 行格式与种类

```text
2026-10-18 12:00:00.000 | INF | WORLD tick | t=123456 | ... | job=Bard | lvl=100 | ...
```

- 固定前缀 `WORLD <kind> | t=<单调毫秒>`，其余字段为 `key=value` 以 ` | ` 分隔；子字段用 `,` 与 `:`。
- **`-` 表示不可读/缺失**，三态布尔仅用 `1`/`0`/`-`（禁止把 `-` 读成 `0`）。`t` 来自 `IClock` 单调毫秒，跨次运行仅比较差值。

| kind | 触发时机 | 关键字段与用途 |
|---|---|---|
| `start` | 会话首帧 | 版本、采样间隔、日志级别、`mchAoe` 开关、`baseDir` |
| `tick` | 每 `SampleIntervalMs` | 玩家、目标、执行窗口、遭遇、量谱与实体计数快照 |
| `cd` | 每 `SampleIntervalMs` | 所有冷却中或充能未满动作的 `键:id:总时长:剩余:充能/上限:下一层:复唱组:射程:可用:解锁:转好:资源:读条` |
| `use` | 每次 `TryUseAction` 后 | 提交瞬间实时读数（`unlocked/lvlOk/ready/offcd/res/cd/next/dur/chg/chgBefore/grp/cast/range/rangeCheck`）+ 目标几何 + `ok/fail` |
| `blocked` | `ValidateLive` 拒绝提交 | 同 `use` 字段 + 拒绝码 `code` |
| `mchAoe` | 机工开启详细日志时的战斗战技提交/拒绝/观测事件 | AoE 开关、硬目标、玩家位姿、全量实体位姿/半径/自身毒菌剩余、动作就绪状态 |
| `accept` | 帧中观察到动作事件 | `id/seq/at/lagMs/pending` + 当前窗口与量谱 |
| `miss` | 提交后 3000 ms 未观测到确认事件 | 未确认动作的 `pending` 与 `lagMs` |
| `lock` | 动画锁由非 0 回 0 | 该段动画锁 `peak`/`spanMs`（毫秒）及首尾 GCD |
| `flags` | 遭遇/门控/区域变化 | `inCombat/boss/mission/deep/pvp/highEnd/lvlSync/weather/between/occupied/countdown` |
| `status` | 玩家或目标状态变化（含跨秒） | `id:剩余:Param:来源`（`s`=自身，`o`=他人） |
| `gauge` | 首帧或量谱变化 | 宿主默认输出 `gauge=<Kind>`（`JobProbeLines.AppendGauge` / `WorldProbe.EmitGaugeKindLine`）；有职业 tracker（如诗人 `BardProbeTracker.EmitGauge`）时由 tracker 输出带职业字段的 `gauge` 行，宿主不重复写 |
| `songProc` | 诗人诗心上升 | `songElapsed`、`boundaryIndex`（`songElapsed / 3000`）、`checkIndex`、`repBefore/repAfter`、`soulBefore/soulAfter`、`source=ea\|trait\|natural` |
| `muse` | 诗人 GCD 总时长、歌曲或诗心变化 | `rep`、`museStacks`（当前 `-`）、`remainMs`（当前 `-`）、`gcdDurationMs`、`sourceSong`、`songRemain` |
| `link` | 诗人歌/诗心/灵魂之声变化 | 同帧 `rep/repDelta/song/songRemain/soul/soulDelta/soulSource` + 多充能动作 `charges` + 目标状态（最多 8 条） |
| `events` | 事件批不完整 | `loss`/`reason`/`n` |
| `stop` | 会话结束 | 计数汇总与各动作统计（次数、锁峰值、GCD 范围、总时长、射程、读条） |

## 模拟模型与真机读数对照

| 模拟环境模型 | 真机实测目标 | 对应探针行 |
|---|---|---|
| 技能表手写复唱、动画锁（默认 600 ms）、状态时长、射程与等级充能上限 | 真实锁峰值（~590 ms）、复唱组、充能与射程校验码 | `lock`、`cd`、`status`、`use`、`blocked` |
| 诗心按歌内 3 s 边界 80% 判定（`BardGaugeModel.AdvanceTime` / `BardGaugeModel.JudgeRepertoire`，常量 `BardGaugeFacts.SongProcIntervalMs` / `BardGaugeFacts.ProcPermille`），贤者段直接减碎心箭复唱 7.5 s 且 `rep` 为 0 | 实际诗心变化、碎心箭 7500 ms 复唱跳减与灵魂之声 +5 联动 | `songProc`、`cd`、`link` |
| 灵魂之声每次获得诗心 +5（`BardGaugeModel.GrantRepertoire`，`BardGaugeFacts.SoulVoicePerRepertoire`） | 灵魂之声增量与触发来源相关性 | `link`、`songProc` |
| 军神加护 1–4 层加速 1%/2%/4%/12%（`BardGaugeFacts.MuseSpeedPercentByStack` / `MuseDurationMs` / `MuseMaxStacks`，`BardGaugeModel.ActionSpeedMultiplier`） | 切歌后 `gcdDurationMs` 变化曲线 | `muse`、`gauge` |
| 事件确认与 100 ms 离线推进步长 | 动作确认延迟、未确认事件与真实帧间隔 | `accept`、`miss`、`tick` |

## 读数注意事项

- **与帧同源**：探针只读取 `WorldProbe.ObserveFrame` 收到的帧快照，仅动画锁、占用状态与提交瞬间原始状态直读 `IMemApiAction` / `IMemApiAura`。任何探针读取异常仅使该字段输出 `-` 并限流记录 `WORLD probe fault in ...`（`WorldProbe.ReportFault`），不中断战斗链。
- **`use` 与 `accept` 时序**：`use` 记于提交后，`accept` 记于后续帧动作事件到达时，`lagMs` 反映帧与网络延迟。
- **`use.chgBefore` 与 `chg`**：`chgBefore` 取帧快照（提交前层数，同帧多次提交按已提交次数递减），`chg` 为提交后实时读数；仅对上限 ≥ 2 的多充能动作及职业 tracker 声明 `HasChargePool`（诗人：`BardProbeTracker.HasChargePool` 声明九天连箭与侧风诱导箭）的单层池输出，其余写 `-`。道具/药水输出 `owned/itemActive/itemRemain/itemTotal/itemElapsed`。
- **`status` 的 `Param`**：可叠状态为层数，DoT 状态为每跳威力（如 1200/1201 显示 40）；判断 DoT 存在须看 ID 与剩余时间。
- **`lock` 单位**：`MemApiAction` 的 `IFrameworkUpdate.OnFrameworkUpdate` 已将 `ActionManager.AnimationLock`（秒）换算为毫秒；`peak` 受帧采样影响，`spanMs` 含一帧检测误差。
- **`mchAoe` 对齐**：与对应 `use`/`blocked`/`accept` 共用时间戳 `t`；`source=observed` 表示检测到动作序号变化（含手动施放），不等价于服务器命中。
- **诗人相关性标签**：`songProc.boundaryIndex` 为 3 s 判定窗序号，`checkIndex` 为探针自首次观测该歌起的计数；`source=ea` / `soulSource=ea` 按距最近九天连箭提交 1000 ms 内判定，属相关性标签而非因果证明。`muse.museStacks` 与 `remainMs` 当前帧不可读（输出 `-`），`muse.rep` 为当前歌诗心，判断军神加护层数须结合切歌前 `songProc`/`gauge` 与 `gcdDurationMs`。

## 字段修改同步点

字段分两层维护：

1. 职业中立骨架：`src/AEAssist4.Jobs/Client/JobProbeLines.cs` 与转发层 `src/AEAssist4/Modules/CombatRoutine/Diagnostics/WorldProbeLines.cs`；
2. 职业专属行：`src/AEAssist4.Jobs/Bard/BardProbeLines.cs` / `BardProbeTracker.cs`、`src/AEAssist4.Jobs/Machinist/MachinistProbeTracker.cs`。

修改既有 token 名须同步更新 `tools/probe-report.ps1`、本文件及对应单元测试；增加字段须同步更新本文件与测试。
