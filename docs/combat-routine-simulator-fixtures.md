# 模拟世界、替身与模拟器指南

宿主侧离线模拟由三个工程协作，整体职业无关：

- `test/AEAssist4.Simulation`：`SimulatedCombatWorld`（`net10.0-windows`，直接引用 `AEAssist4`、`Contracts`、`Jobs`、`CombatReplay.Core`），模拟环境下唯一持有可变战斗状态的对象；实现 `ICombatFrameSnapshotSource` 并由 `MockMemApiAction` 包装应答 `IMemApiAction`，由虚拟时钟显式推进时间（另暴露 `CastTotalMs` 供对象视图快照填充总咏唱时长）。
- `test/AEAssist4.Simulator.Mocks`：独立纯库，封装全部 Dalamud 服务 Mock、`WorldGameObject` 视图与 `SimulatorEnvironment`（环境面与适配器替换清单）；`MockMemApiMovement.StopLagMs` 提供切片无关的显式停步延迟（毫秒，覆盖 `StopLagFrames`）。
- `test/AEAssist4.Simulator`：WinExe 壳与职业无关验证模式（`--headless-smoke` / `--combat-smoke` / `--ui-test`），组合 Core、`Simulation` 与 `Simulator.Mocks`。

ACR 端到端战斗跑道与无头校验见 `acr/test/AEAssist4.CombatRoutine.AcrTests/`（`BardCombatRunTests`、`MachinistCombatRunTests` 等）及 `acr/tools/AEAssist4.Timeline.Validator/`（`verify-acr`）。

## 模拟战斗世界（`SimulatedCombatWorld`）

### 单一状态与技能表

- 玩家、遭遇、实体、队伍、状态、量谱与复唱状态全部由 `SimulatedCombatWorld` 持有；时间只能通过 `Advance` 推进，不读墙钟，与渲染帧率无关。
- 动作规格（`SimulatedActionSpec`）由职业定义的 `IJobWorld.Actions` 声明注入。未在技能表中声明的动作一律不可用（就绪为假、`TryUseAction` 返回带动作 ID 的失败）。
- 每个动作的可用性判定共用同一入口，依次检查：
  - **等级门**（`Level`）：低于玩家等级时上报 `Availability.Available`、`IsUnlocked = false`（`Locked`），区别于未声明（`Unavailable` / `NotDeclared`）。
  - **替换门**（`ReplacementMinLevel`）：达到等级门槛且职业钩子 `AllowActionReplacement` 允许时解析为升级形态，否则保留当前形态。
  - **前提**（`Preconditions`）：`SimulatedActionCondition` 列表全部满足，失败时指出未满足项。
- 职业定义可通过 `IJobWorld.SimulationHooks`（`IJobSimulationHooks`）介入自定义条件判定、动作后效果、动态威力与复唱调整。

### 量谱、状态落地与概率

- **量谱演化**：动作按 `GaugeEffects` 改量谱；`AdvanceGauge` 推进 `GaugeTimeScope.Timers` 模型的计时并处理 `TryTakeRecastAdvance` 请求；累积规则由 `DeclareGaugeRules` 声明。钳位逻辑与职业规则由职业定义的 `JobGaugeModel` 负责。
- **状态落地延迟**：`SimulatedCombatWorld.StatusLandDelayMs = 300`。动作在提交时刻捕获资格并入队 `WorldEventKind.StatusLand`，到达 `use + 300ms` 时挂载状态、拍摄 DoT 快照并起算持续时间；帧回填直读世界状态表。
- **独立确定性采样**：所有概率 proc 经 `SimulatedProcSampler.Judge(seed, source, 绝对时刻, 序号, 分子, 分母)` 裁决，键落在语义位置而非调用次数；单次提交的预检与施加共用同一份 proc 位图（`ProcAllows`）。声明 `SimulatedProcScript` 时由脚本替代采样。
- **有序择一消耗**：声明 `ConsumeOnlyFirstAvailableStatus` 的动作按序消耗首个在场状态，未声明时消耗全部列举状态。
- **SAM 默想通道建模**：`Meditate`（7497）在动作表以 `GaugeEffects = [SamuraiGaugeModel.MeditateChannelStartEffect]` 作为通道开始信号（不新增量谱槽位）；`SamuraiGaugeModel` 从下一段推进起按 `3s` 结算每跳（+10 剑气 / +1 剑压，钳位 100 / 3，最多 5 跳），`OnPlayerStatusRemoved(1231)` 或任意其他动作立即停止后续跳点、不补发，`ResetToEmpty` 清通道态；`SamuraiSimulationHooks` 在已处于默想状态时拒绝再次引导（`EvaluateCondition(7497)`）。常量与 `FactsHash` 由 `SamuraiJobFacts` 维护（`MeditateTickIntervalMs=3000`、`MeditateMaxTicks=5`、`MeditateKenkiPerTick=10`、`MeditateMeditationPerTick=1`）。

### 副属性、DoT 快照与记账

- `SimulatedCombatStats` 按 100 级公式换算暴击率/暴击倍率、直击率（倍率 1.25）、信念倍率与 DoT 速度倍率；暴击与直击采用确定性累加器节拍（不引入随机数）。
- 直伤在动作出手时（咏唱技能在读条完成时）记录暴击率、直击率、对应倍率与信念倍率。`EffectLandDelayMs` 期间新增或消失的发动率增益不影响这次攻击。主目标、副目标和各段共用同一份快照，落地时逐段判定。范围目标和对应的目标增伤仍在落地时计算。
- DoT 在施加或刷新时将增伤和双率保存到 `StatusRuntime`，每跳沿用快照。模拟伤害结算不扣减目标 HP。
- `GuaranteedCriticalHit` 只保证暴击，直击仍按常规概率判定。`GuaranteedCriticalDirectHit` 同时保证暴击和直击。由状态触发的保证在消耗状态前判定，适用于该动作的各段直伤和范围内的副目标，不传给后续 DoT。
- 对保证命中的一项，先合计出手时生效的对应发动率增益。合计值小于等于 0 时不调整倍率，正值时将该项倍率乘以 `floor(1000 × (1 + (倍率 − 1) × 增益)) / 1000`。例如暴击倍率为 1.593 时，探戈为流星舞带来的倍率为 `1.118 × 1.050 = 1.1739`。普通技能的发动率达到 100% 不会触发这项换算。
- 100 级必直动作的有效信念倍率为 `基础信念倍率 + floor(140 × max(直击 − 420, 0) / 2780) / 1000`。直接调用 `SetHitRates` 时不使用面板直击的额外加成。公式参考 [XIVGear 的必暴直换算](https://github.com/xiv-gear-planner/gear-planner/blob/main/packages/xivmath/src/xivmath.ts#L278-L298) 和 [Allagan Studies 的直击说明](https://www.akhmorning.com/allagan-studies/stats/dh/)。
- `TotalPotency` 累计原始威力，`TotalWeightedPotency` 只计入增伤倍率。`TotalDamageDealt` 和 `TotalExpectedDamage` 分别按实际判定和期望值计入有效信念倍率。`TotalAdjustedPotency` 和 `TotalRatedPotency` 分别计入实际和期望暴直收益，其中必直的面板收益按有效信念倍率与基础信念倍率之比计入。

### 近战身位与位移模拟（可选开启）

- **身位威力结算**（`SimulatedCombatWorld.Positional.cs`）：`EnforcePositionals` 默认 `false`（保持既有无身位测试与木桩基准口径不变）；设为 `true` 后，对非全向（`IsOmnidirectional != true`）目标施放身位战技时按 `EvaluateSector`（FF14 90° 正/背与左右各 90° 侧扇区）及玩家真北状态（`1250`）判定，未命中时在 `DealDamage` 前按 `JobActionPositional.MissedPotencyPenalty`（覆盖全六近战）扣减威力，并统计 `PositionalAttempts` / `PositionalHits` / `PositionalMisses` / `PositionalTrueNorthSaves` / `TrueNorthCasts` / `TrueNorthWastedCasts` / `PositionalPenaltyPotency`。
- **近战副本驱动器**（`test/AEAssist4.Simulation/Melee/`）：`MeleeEncounterDriver` 配合 `MeleeEncounterScenario`（内置 `MeleeEncounterPresets.BossChase`、`PositionalGauntlet`、`DisengageMovement`、`StationaryPlayerStress`、`ImperfectRaider(seed)`），默认按真实高难近战习惯紧贴背/侧 135° 交界角微步走位并尊重 500ms 滑步窗与真北/冲刺状态，支持通过 `MovementSeed` + `MovementImperfectionProfile`（`Ideal` / `SavageRaider` / `ProgRaider`）注入钟形分布的可复现走位噪声，同时支持追击跳跃/移动目标、机制锁身位、Boss 转向、圈内绕行（`ForcedOrbitWindow`）与周期短时远离，并输出 `MeleeEncounterReport`。身位预测已解耦至 ACR 命名事实 `melee.desired_positional` 与宿主 `MeleePositionalAdvisor`，模拟驱动器通过 `Step(stepMs, desiredPositional)` 显式接收期望身位，或借助 `AEAssist4.HostTestKit` 的 `MeleeEncounterBridge`（`StepWithFactSource` / `StepWithService` / `StepWithProvider`）桥接推演。

### 铺中间态

`PutOnRecast(actionId, elapsedMs)` 与 `PutItemOnRecast(itemId, elapsedMs)`（`test/AEAssist4.Simulation/SimulatedCombatWorld.Setup.cs`）用于在 setup 阶段写入复唱已过去时间：

- 仅修改复唱表，不伪造提交历史（`ActionRequests`、`LastActionId` 与待投递事件不变）。
- `elapsedMs` 钳位在 `[0, 总时长]`，多充能按充能语义计算；未声明 ID 或动作/物品混用直接抛异常。

## 对象视图与替身降级（`AEAssist4.Simulator.Mocks`）

`MockObjectTable`、`MockPartyList` 与 `MockTargetManager` 均直接读取/写入 `SimulatedCombatWorld`。`WorldGameObject` 仅持有 `(world, objectId)`，属性读取实时查询世界状态。

`SimulatorEnvironment.Apply`（`test/AEAssist4.Simulator.Mocks/SimulatorEnvironment.cs`）是模拟器唯一的容器覆盖入口，由三张声明表驱动：

- **环境面（`Face`）**：`ICombatFrameSnapshotSource`（world）、`IMemApiAction`（world）、`IClock`（`world.Clock`）、`IMemApiAura`（真实实现）、`IMemApiClient`（真实实现）。
- **窄口子绑定（`Ports`）**：`ITargetFacts` → `MockTargetFacts(world)`，回答 `MemApiTarget` 中涉及内存与 `BNpcBase` 表的三处读取（`CanUseActionOn`、`ShieldPercent`、`HasPositional`）。
- **每帧槽抑制**：抑制真实 `MemApiAction` 的 `IFrameworkUpdate` 槽位（优先级 3），避免离线读 `ActionManager` 内存。

### 适配器归属与降级形态（`SimulatorEnvironment.Ledger`，28/28）

| 接口 | 归属 | 模拟环境形态 |
|---|---|---|
| `IMemApiAura` | 真实实现 | 读 `MockCondition`（由世界供给） |
| `IMemApiClient` | 真实实现 | 读 `MockClientState` / `MockPlayerState` / `MockObjectTable` |
| `IMemApiTextures` / `IMemApiTexture` | 真实实现 | 读 `MockTextureProvider` |
| `IMemApiTarget` | 窄口子后真实实现 | 几何与硬目标走 Mock 对象表/目标管理器，三处撞墙读取走 `MockTargetFacts` |
| `IMemApiWorldProjection` | 真实实现（不可用时返回 false） | 模拟角色的 `Address == 0`，跳过原生相机读取 |
| `IMemApiTargetOutline` | 真实实现（空操作） | 模拟对象 `Address == 0`，适配器直接跳过 |
| `IMemApiAction` | 整体替换 | `MockMemApiAction` 透传 `SimulatedCombatWorld`，真实每帧槽位被抑制 |
| `IMemApiData` | 整体替换 | `MockMemApiData`：内置静态技能/物品名与 5 瓶测试药水 |
| `IMemApiEnemyActionEffects` | 真实实现（未启动） | 离线入口不启动原生动作效果采集 |
| `IMemApiCombatEventCapture` | 整体替换 | `MockMemApiCombatEventCapture`：空实现采集器；模拟事件由世界直接发布 |
| `IMemApiDamageVfx` | 真实实现（未启动） | 离线入口不启动在线名单与监听 |
| `IMemApiIcon` | 整体替换 | `MockMemApiIcon`：图标 ID 返回 `0`、纹理返回 `null`，UI 走降级分支 |
| `IMemApiJobGauge` | 整体替换 | `MockMemApiJobGauge`：返回世界当前量谱，其余职业返回空值 |
| `IMemApiDuty` | 整体替换 | `MockMemApiDuty`：随战斗变化字段读世界遭遇快照，副本名与人数为固定夹具 |
| `IMemApiCombat` | 整体替换 | `MockMemApiCombat`：从世界读取移动、可选中、GCD 剩余与 Boss/训练假人判定 |
| `IMemApiCountdown` | 真实实现（无替身） | 未被离线路径调用 |
| `IMemApiFieldMarkers` | 整体替换 | `MockMemApiFieldMarkers`：8 槽位内存标点表，默认全未激活 |
| `IMemApiMovement` | 整体替换 | `MockMemApiMovement`：按 dt × speed 回写玩家坐标与 `IsMoving`，支持按键抢占、`SetFacing` 与 `StopLagMs` |
| `IMemApiWorldInteraction` | 整体替换 | `MockMemApiWorldInteraction`：枚举非战斗交互体并模拟距离校验与宝箱开启 |
| `IMemApiDutyControl` | 整体替换 | `MockMemApiDutyControl`：离线模拟排本、确认、退本、复活、过场跳过、掷骰与耐久/修理 |
| `IMemApiNpcRepair` | 整体替换 | `MockMemApiNpcRepair`：模拟修理 NPC、修理窗口、费用确认与关闭 |
| `IMemApiEventDialog` | 整体替换 | `MockMemApiEventDialog`：由测试弹出确认框并区分交互前后 |
| `IMemApiReturn` | 整体替换 | `MockMemApiReturn`：模拟返回确认框与确认结果 |
| `IMemApiManualActions` | 整体替换 | `MockMemApiManualActions`：空操作替身并支持合成按键注入 |
| `IMemApiStatus` | 真实实现（无替身） | 读取状态表文本，离线未注入真实客户端表时安全降级 |
| `IMemApiNavigation` | 整体替换 | `MockMemApiNavigation`：可配置可行走边界、障碍物、自定义路径与 `SessionEpoch` |
| `IMemApiCollision` | 整体替换 | `MockMemApiCollision`：离线模拟地面与墙体碰撞射线检测及视线查询 |

## 模拟器运行模式（`AEAssist4.Simulator`）

模拟器直接使用宿主 `JobCatalog` 中的内置职业，不依赖 ACR 目录。`--acr=<目录>` 只指定策略来源。

```powershell
# 交互窗口模式
dotnet run --project test/AEAssist4.Simulator -p:Platform=x64

# 无头健康验证（不开窗口、不碰 OpenGL，推进 10 步 × 100ms 并校验管线）
dotnet Output/Release/Simulator/AEAssist4.Simulator.dll --headless-smoke

# 无头回放校验：用 FFLogs 缓存回放驱动模拟世界并打印阶段轨迹（可配 --encounter 提供阶段图）
dotnet Output/Release/Simulator/AEAssist4.Simulator.dll --replay-check --replay=<FFLogs 缓存.json> --encounter=<副本轴.encounter.json>

# 窗口战斗面板烟雾校验（切到战斗模块并校验 ACR 切换链）
dotnet Output/Release/Simulator/AEAssist4.Simulator.dll --combat-smoke
dotnet Output/Release/Simulator/AEAssist4.Simulator.dll --combat-smoke --folder=BardAI

# UI 自动化测试（离屏 RGBA8 FBO + 布局审计 + HTML 报告，详见 imgui-ui-automation.md）
powershell -NoProfile -ExecutionPolicy Bypass -File tools/ui-test/run-ui-tests.ps1 -NoBuild -Configuration Release
```

支持的 CLI 参数（`test/AEAssist4.Simulator/Program.cs`）：

| 参数 | 说明 |
|---|---|
| `--headless-smoke` | 无头模式：装配 Core + `SimulatorEnvironment` + `SimulatedCombatWorld`，重载 ACR 并推进 10 帧（100ms/步），输出帧数与加载数量 |
| `--combat-smoke` | 窗口模式：切到 `CombatRoutineModule`，切换并校验指定（或首个）已加载 ACR |
| `--ui-test` | 离屏 FBO 自动化 UI 测试模式（支持 `--suite` / `--lang` / `--out` / `--viewport` / `--headed` / `--annotate` / `--baseline` / `--update-baselines`） |
| `--replay-check` | 无头回放模式：配合 `--replay=<缓存.json>` 运行整场回放，输出事件数、仿真时长与阶段轨迹 |
| `--smoke` | 窗口首帧渲染完成后即退出（也可设环境变量 `AEASSIST_SIMULATOR_SMOKE=1`） |
| `--acr=<目录>` | 指定 ACR 根目录 |
| `--folder=<目录名>` | 配合 `--combat-smoke` 指定目标 ACR 包目录 |
| `--level=<1..100>` | 设置玩家等级（非法值直接抛异常） |
| `--skill-speed=<1..5000>` / `--spell-speed=<1..5000>` | 设置技速/咏速 |
| `--crit=<1..10000>` / `--dh=<1..10000>` / `--det=<1..10000>` | 设置暴击/直击/信念 |
| `--schedule=<free\|demo\|immune\|boss-id>` | 加载内置或 `test/AEAssist4.Simulation/Schedules/` 下的副本轴 |
| `--encounter=<path>` | 读取 `*.encounter.json` 的 `schedule`（含阶段图）；与 `--schedule` 互斥 |
| `--replay=<path>` | 加载 FFLogs 缓存、`combat-log-v1` 或脱敏 `.zip`。交互模式可步进宿主或独立拖动预览 |

`--combat-smoke`、`--headless-smoke`、`--ui-test` 与 `--replay-check` 互斥，同时传入会抛出 `ArgumentException`。窗口模式运行后应检查 `Output/<配置>/Log/Simulator/Log-*.log` 中 `Framework update ... threw` 与 `OnUpdateFrame error` 均为 0。

## 日志回放（共享核心与模拟世界驱动器）

回放输入复用 `AEAssist4.CombatReplay` 的共享核心（`src/AEAssist4.CombatReplay.Core/`：`FflogsCachedFightBundle`、`ReplayFightTimeline`、`ReplayTimelineEvent`、`ReplayInputLoader`），不再维护第二套 FFLogs 解析。`tools/AEAssist4.CombatReplay` 与本仓库模拟器、时间轴校验器共用同一份输入模型。

- `ReplayWorldPlayer`（`test/AEAssist4.Simulation/Replay/`）：把 `ReplayFightTimeline` 按事件时刻、世界内部事件时刻与步长上界切点喂给 `SimulatedCombatWorld`；读条开始与完成、`ActionEffect`、状态、可选中、血量、死亡、天气与入场边全部来自上游时间轴。只有开始边、没有完成边的读条走一次性 `CastStarted` 帧事件，不保留实体读条状态，也不伪造完成边。
- 已按 `(AtMs, Sequence)` 排好序的上游事件直接复用，不复制排序；上游轨道的 `SpawnAtMs`/`DespawnAtMs` 与事件时刻一起纳入切点，即使没有独立事件边也能准时触发 `ActorSpawn`/`ActorDespawn`。
- 帧事件按回放事件时刻打时间戳（不再落在上一个切点）；演员生命周期窗口外的事件不会改状态或触发阶段；`PlayActionTimeline`、`Headmarker`、`Tether`、`MapEffect`、`NpcYell` 与 `ActionEffect` 均走统一帧事件流。回放只装载本场事件、显式生命周期或轨迹涉及的演员，避免多 Pull 报告里大量无关演员放大实体扫描；显式初始实体按开战在场，零长度/倒置生命周期按从未存在处理，`EventObj` 支持同一 ActorId 重生。
- 开战 0ms 事件与当前时刻状态变化会在当前时刻立即求值；下一排队动作时刻纳入切点，避免世界在事件时刻前切段时提前观测未来帧事件；实体提交保留世界当前不可选中窗口语义。
- `ReplayWorldSchedule.WithoutTargets`：回放用时间轴去掉静态目标表，避免时间轴再造实体并覆盖回放记录的可选中边沿。
- 无头回放每步经 `CopyEvents`/`OnPublished` 回收已投递帧事件，避免长场次累积到事件容量上限后丢事件；交互模式由宿主发布器回收。
- `ReplayFightTimeline` 的离散事件与轨迹采样都携带可选血量字段（`SourceHp`/`TargetHp`/`Waypoints.CurrentHp` 等），供 `HpBelow` 等阶段触发消费；EventObj 的未知最大血量保持未知，不被伪造成固定满血；模拟世界阶段图现已支持 `weather-changed` 触发器。
- FFLogs 与 `combat-log-v1` 两条输入通路都会传递这些事件血量字段；`combat-log-v1` 导出器同步写出 `sourceHp`/`sourceMaxHp`/`targetHp`/`targetMaxHp` 与轨迹 `hp`。

### 复盘与回归样本

脱战后点击战斗浮层的「复盘上一把」，或在 Studio 的「回放与复盘」中选取日志。命令行可用 `--open-latest-replay --logs-dir <Log目录>` 直接打开最近一场。Studio 从 `combats/` 或指定的日志目录选取带 `combat.end` 的已结束日志。红色标记对应有记录的非预期受击、公共冷却（GCD）空档和中断读条。点选标记可查看当时的求解决策。没有日志依据时不推断原因。

选中异常后可微调起止毫秒数并下载脱敏样本。命令行使用同一导出器，输出路径须为新文件。

```powershell
dotnet Output/Tools/CombatReplay/AEAssist4.CombatReplay.dll export-fixture --combat-log fight.jsonl --from-ms 54000 --to-ms 64000 --out-file case.zip
dotnet Output/Tools/CombatReplay/AEAssist4.CombatReplay.dll replay-log --combat-log case.zip --pos D4
dotnet Output/Release/Simulator/AEAssist4.Simulator.dll --replay-check --replay=case.zip
```

`slice.jsonl` 使用切片相对时间，重编号角色，保留允许的战斗数据和切入时仍生效的上下文。`case.json` 记录时长、角色数、事件数和可核对的受击或断读条。单测可直接用 `ReplayInputLoader.LoadFromCombatLogFile` 读取压缩包。对外提供样本前仍应检查战斗坐标与队伍构成。

保留 `--replay` 并去掉 `--replay-check` 可打开模拟器。用 `Replay preview` 在 2D 与 3D 之间切换、拖动定位，或以 0.25 至 4 倍速播放。预览使用独立的模拟世界，往回拖动不会重复投递宿主事件。`Host time` 回到宿主进度。Studio 也可查看原始轨迹与模拟结果，缺失坐标时只能核对事件。

### 从日志导轴

1. 在 Studio「从日志导轴」载入 `combat-log-v1` 或 FFLogs 单场缓存，或选「使用当前回放」。核对区域 ID 和职业模板。
2. 有阶段记录时沿用记录，否则按首领可选中变化推断。相同来源与技能在 400 毫秒内的受击合并。已知伤害达到目标最大生命的 35% 标为高伤，90% 标为致命。日志没有伤害值时，按同阶段相邻血量快照中的净掉血量估算。若至少半队同时掉血且前 1500 毫秒只有一个可归因的读条结算，可将这次变化关联至该技能。缺少最大血量时使用本场观测峰值估算等级。虚线标明推断项。多人同时出招、角色消失或死亡等情况需要人工核实。
3. 点击「生成副本轴与职业轴」。在甘特图上拖动阶段、读条、减伤和团辅窗口，或输入精确毫秒数。修改阶段或机制后重新生成职业方案。
4. 相同技能在同一时间开始读条时，共用一个时钟校准点，独立的机制事件全部保留。同技能连续读条的校准窗口不会重叠。点击「校验 L1–L5」运行完整的 `Timeline.Validator`。校验需要对应职业的 ACR 包和随工具提供的职业模板。开发环境可指定 `--acr-dir` 和环境变量 `AEASSIST4_TIMELINE_CLI`（指向校验器 DLL）。检查各层结果和冲突后下载 v4 草稿包。包内包含 `timeline/encounter.json`、`timeline/jobs/<acrId>/*.job.json` 及各阶段脚本。下载不会写入已启用的内容包。

### 模拟世界与阶段对账

时间轴侧用 `replay-simulator` 子命令对账（同一份独立判据与 500ms 容差，判定对象是模拟世界阶段图）：

```powershell
dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll replay-simulator `
  --encounter data/packs/_official/duties/m9s/timeline/encounter.json `
  --oracle acr/config/timelines/tools/specs/savage/m9s.replay.json --cache-dir <缓存根>/m9s --set training
```

`replay-simulator` 与 `replay-encounter` 共用 `ReplayOracle`/`ReplayBoundary` 语义（含 `Pool`、`Effect`、`Weather`、`Retirement`、`Recovery`、`Optional` 与 `--drop-first-cast`）；前者跑模拟世界阶段图，后者投影到生产 `EncounterPhaseTracker`。`--step-ms` 限定在 `1..500` 毫秒内，与判据容差一致。

> 回放执行层是一份基准实现（模板）：事件范围、步长与对账口径按最小可用集给出，具体取舍由后续开发者按目标副本调整。

高难 FFLogs 影子替换三引擎闭环仿真（使用 `SimulationMode.MechanicsOnly` 无伤害模式 + `MockMemApiFieldMarkers` 可选标点）详见 [docs/mechanics-and-dutyflow.md](mechanics-and-dutyflow.md) 与 `tools/AEAssist4.CombatReplay/`。
