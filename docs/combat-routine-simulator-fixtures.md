# 模拟世界、替身与模拟器指南

宿主侧离线模拟由三个工程协作，整体职业无关：

- `test/AEAssist4.Simulation`：`SimulatedCombatWorld`，模拟环境下唯一持有可变战斗状态的对象，零 Dalamud/Lumina 依赖；实现 `ICombatFrameSnapshotSource` 与 `IMemApiAction`，由虚拟时钟显式推进时间。
- `test/AEAssist4.Simulator.Mocks`：独立纯库，封装全部 Dalamud 服务 Mock、`WorldGameObject` 视图与 `SimulatorEnvironment`（环境面与适配器替换清单）。
- `test/AEAssist4.Simulator`：WinExe 壳与职业无关验证模式（`--headless-smoke` / `--combat-smoke` / `--ui-test`），组合 Core、`Simulation` 与 `Simulator.Mocks`。

ACR 端到端战斗跑道与无头校验见 `acr/test/AEAssist4.CombatRoutine.AcrTests/`（`BardCombatRunTests`、`MachinistCombatRunTests` 等）及 `acr/tools/AEAssist4.Timeline.Validator/`（`verify-acr`）。

## 模拟战斗世界（`SimulatedCombatWorld`）

### 单一状态与技能表

- 玩家、遭遇、实体、队伍、状态、量谱与复唱状态全部由 `SimulatedCombatWorld` 持有；时间只能通过 `Advance` 推进，不读墙钟，与渲染帧率无关。
- 动作规格（`SimulatedActionSpec`）由职业定义的 `IJobWorld.Actions` 声明注入。未在技能表中声明的动作一律不可用（就绪为假、`TryUseAction` 返回带动作 ID 的失败）。
- 每个动作的可用性判定共用同一入口，依次检查：
  - **等级门**（`Level`）：低于玩家等级时上报 `Availability.Available`、`IsUnlocked = false`（`Locked`），区别于未声明（`Unavailable` / `NotDeclared`）。
  - **替换门**（`ReplacementMinLevel`）：低于门槛停留在低级形态，达到门槛解析为升级形态。
  - **前提**（`Preconditions`）：`SimulatedActionCondition` 列表全部满足，失败时指出未满足项。
- 职业定义可通过 `IJobWorld.SimulationHooks`（`IJobSimulationHooks`）介入自定义条件判定、动作后效果、动态威力与复唱调整。

### 量谱、状态落地与概率

- **量谱演化**：动作按 `GaugeEffects` 改量谱；`AdvanceGauge` 推进 `GaugeTimeScope.Timers` 模型的计时并处理 `TryTakeRecastAdvance` 请求；累积规则由 `DeclareGaugeRules` 声明。钳位逻辑与职业规则由职业定义的 `JobGaugeModel` 负责。
- **状态落地延迟**：`SimulatedCombatWorld.StatusLandDelayMs = 300`。动作在提交时刻捕获资格并入队 `WorldEventKind.StatusLand`，到达 `use + 300ms` 时挂载状态、拍摄 DoT 快照并起算持续时间；帧回填直读世界状态表。
- **独立确定性采样**：所有概率 proc 经 `SimulatedProcSampler.Judge(seed, source, 绝对时刻, 序号, 分子, 分母)` 裁决，键落在语义位置而非调用次数；单次提交的预检与施加共用同一份 proc 位图（`ProcAllows`）。声明 `SimulatedProcScript` 时由脚本替代采样。
- **有序择一消耗**：声明 `ConsumeOnlyFirstAvailableStatus` 的动作按序消耗首个在场状态，未声明时消耗全部列举状态。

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

### 适配器归属与降级形态（`SimulatorEnvironment.Ledger`）

| 接口 | 归属 | 模拟环境形态 |
|---|---|---|
| `IMemApiAura` | 真实实现 | 读 `MockCondition`（由世界供给） |
| `IMemApiClient` | 真实实现 | 读 `MockClientState` / `MockPlayerState` / `MockObjectTable` |
| `IMemApiTextures` / `IMemApiTexture` | 真实实现 | 读 `MockTextureProvider` |
| `IMemApiTarget` | 窄口子后真实实现 | 几何与硬目标走 Mock 对象表/目标管理器，三处撞墙读取走 `MockTargetFacts` |
| `IMemApiAction` | 整体替换 | 由 `SimulatedCombatWorld` 接管，真实每帧槽位被抑制 |
| `IMemApiData` | 整体替换 | `MockMemApiData`：内置静态技能/物品名与 5 瓶测试药水 |
| `IMemApiIcon` | 整体替换 | `MockMemApiIcon`：图标 ID 返回 `0`、纹理返回 `null`，UI 走降级分支 |
| `IMemApiJobGauge` | 整体替换 | `MockMemApiJobGauge`：返回世界当前量谱，其余职业返回空值 |
| `IMemApiDuty` | 整体替换 | 随战斗变化字段读世界遭遇快照，副本名与人数为固定夹具 |
| `IMemApiCombat` | 整体替换 | `MockMemApiCombat`：从世界读取移动、可选中、GCD 剩余与 Boss/训练假人判定 |
| `IMemApiTargetOutline` | 真实实现（空操作） | 模拟对象 `Address == 0`，适配器直接跳过 |
| `IMemApiWorldProjection` | 真实实现（不可用时返回 false） | 模拟角色的 `Address == 0`，跳过原生相机读取 |
| `IMemApiEnemyActionEffects` / `IMemApiDamageVfx` | 真实实现（未启动） | 离线入口不启动采集与监听 |
| `IMemApiCountdown` | 真实实现（无替身） | 未被离线路径调用 |

## 模拟器运行模式（`AEAssist4.Simulator`）

模拟器直接使用宿主 `JobCatalog` 中的内置职业，不依赖 ACR 目录。`--acr=<目录>` 只指定策略来源。

```powershell
# 交互窗口模式
dotnet run --project test/AEAssist4.Simulator -p:Platform=x64

# 无头健康验证（不开窗口、不碰 OpenGL，推进 10 步 × 100ms 并校验管线）
dotnet Output/Debug/Simulator/AEAssist4.Simulator.dll --headless-smoke

# 窗口战斗面板烟雾校验（切到战斗模块并校验 ACR 切换链）
dotnet Output/Debug/Simulator/AEAssist4.Simulator.dll --combat-smoke
dotnet Output/Debug/Simulator/AEAssist4.Simulator.dll --combat-smoke --folder=BardAI

# UI 自动化测试（离屏 RGBA8 FBO + 布局审计 + HTML 报告，详见 imgui-ui-automation.md）
powershell -NoProfile -ExecutionPolicy Bypass -File tools/ui-test/run-ui-tests.ps1 -NoBuild -Configuration Debug
```

支持的 CLI 参数（`test/AEAssist4.Simulator/Program.cs`）：

| 参数 | 说明 |
|---|---|
| `--headless-smoke` | 无头模式：装配 Core + `SimulatorEnvironment` + `SimulatedCombatWorld`，重载 ACR 并推进 10 帧（100ms/步），输出帧数与加载数量 |
| `--combat-smoke` | 窗口模式：切到 `CombatRoutineModule`，切换并校验指定（或首个）已加载 ACR |
| `--ui-test` | 离屏 FBO 自动化 UI 测试模式（支持 `--suite` / `--lang` / `--out` / `--viewport` / `--headed` / `--annotate` / `--baseline` / `--update-baselines`） |
| `--smoke` | 窗口首帧渲染完成后即退出（也可设环境变量 `AEASSIST_SIMULATOR_SMOKE=1`） |
| `--acr=<目录>` | 指定 ACR 根目录 |
| `--folder=<目录名>` | 配合 `--combat-smoke` 指定目标 ACR 包目录 |
| `--level=<1..100>` | 设置玩家等级（非法值直接抛异常） |
| `--skill-speed=<1..5000>` / `--spell-speed=<1..5000>` | 设置技速/咏速 |
| `--crit=<1..10000>` / `--dh=<1..10000>` / `--det=<1..10000>` | 设置暴击/直击/信念 |
| `--schedule=<free\|demo\|immune\|boss-id>` | 加载内置或 `test/AEAssist4.Simulation/Schedules/` 下的副本轴 |

`--combat-smoke`、`--headless-smoke` 与 `--ui-test` 互斥，同时传入会抛出 `ArgumentException`。窗口模式运行后应检查 `Output/<配置>/Log/Simulator/Log-*.log` 中 `Framework update ... threw` 与 `OnUpdateFrame error` 均为 0。

高难 FFLogs 影子替换三引擎闭环仿真（使用 `SimulationMode.MechanicsOnly` 无伤害模式 + `MockMemApiFieldMarkers` 可选标点）详见 [docs/mechanics-and-dutyflow.md](mechanics-and-dutyflow.md) 与 `tools/AEAssist4.CombatReplay/`。
