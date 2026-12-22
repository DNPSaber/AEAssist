# AEAssist4 ACR 纯优先级策略优化方法论与工程手册

本手册用于指导全仓 23 个生产纯优先级 ACR（统一遵循分层模态路由范式：`Context + GcdRules + OgcdRules + PriorityPhase`，其中 `BardAI` 兼容保留 `Core/`、`Rules/` 目录命名）及外部 ACR（`templates/ExternalAcr/StarterAcr/`）的策略优化、A/B 消融实验与自动化防退化验证。

---

## 一、纯优先级架构约束

1. **标准 ACR 代码结构范式与零堆分配热路径**：各包按以下职责拆分，确保 `Benchmarks` 门禁下决策路径保持 **`0.00 B/frame`**（≤ 64 B/frame 上限）：
   - `<Job>Context.cs`：轻量帧核 `readonly ref struct` 单帧只读上下文，仅直接携带核心帧/目标/量谱字段，高频派生查询按需通过 `readonly` 成员结合 `FrameSliceMemo` 延迟求值。
   - `<Job>GcdRules.cs` / `<Job>OgcdRules.cs`：使用 `PriorityPhase<TContext>[]`（组合 `PriorityPhase.Table`、`PriorityPhase.SubChain` 与 `PriorityPhase.Rule` 及阶段守卫）与 `PriorityChain.EvaluatePhases` 实现分层模态路由；所有求值与守卫委托均为 `static` 无捕获方法，命中规则以 `"<job>.<lane>.<rule>"` 写入 `AcrDebugMonitor<TMetrics>` / `DecisionTraceRing`。
   - `<Job>Policy.cs`：建帧调度、持有 `FrameSliceMemo` 与 `GcdForecastMemo`；通过 `GcdEvalMode`（`Execute` / `ForecastConstrained` / `ForecastLosslessInstant` / `ForecastUnconstrained`）驱动同一套 GCD 规则链进行前瞻预测，替代手写镜像逻辑。
   - `<Job>Tracker.cs`（有跨帧状态职业）：纯标量跨帧状态追踪器，仅在帧观测入口（`Observe` / `ObserveUpdate`）更新状态，决策与前瞻调用保持纯函数无副作用（读取只读快照或无写入查询）。
   - `<Job>PackageEntry.cs`：唯一包入口，装配动作目录、UI、命令与生命周期。
2. **禁止重型搜参 / 状态树规划内核，采用离线预言机 + 栈上微前瞻体系**：参见 [negative-results.md](negative-results.md) 与 [oracle-driven-optimization.md](oracle-driven-optimization.md)，7KB 帧投影或在线搜参收益不如明确的高优先级机制护栏；长视界求解、反事实归因与网格证伪统一放在离线 `audit-acr`，在线仅允许 `<= 64 B`、`0.00 B/frame` 的 `K <= 5` 步栈上确定性微前瞻（`<Job>MicroRollout`）与 `GcdMs` 无量纲尺度判定。
3. **单线程、时间隔离与统一爆发窗快照**：受 `AEAS0010`/`AEAS0011` 约束，禁止文件与系统时钟读取；一切时间、冷却、位置、目标、团辅与时间轴均从宿主帧快照 / `ICombatTimeline` / 虚拟单调时间读出。爆发周期判定禁止对绝对战斗时间（`CombatElapsedMs`、`TimelineNowMs` 或 `% 120_000` 模周期切分）做硬截断（仅单人高难 / 木桩讨伐战 `1191` 虚拟练习模式除外），统一遵循「`TimelineBurstState` 时间轴权威 > 自身核心爆发节奏 + 当前帧瞬时团辅 + 环境守卫」，通过 `SelfBurstCadenceTracker`、`AcrTimelineView.ReadBurstState` 与 `BurstWindowSnapshot.Read` 读取 `RemainingMs`、`ExpectedInMs`、`SinceBurstStartMs` 与 `UntilNextBurstMs`。
4. **设置与安全优先于输出贪婪**：
   - `IsBurstEnabled == false`、`IsAoeEnabled == false`、`AutoMitigationEnabled == false`、限时抑制与 `DotBlacklist` 一律硬拦截。注意区分 `IsOffensiveAoe`（纯群攻开关门控）与 `DealsAreaDamage`（单体必打溅射 metadata，供宿主多目标回包确认，不受 `AoeDisabled` 拦截）。
   - 宿主已收归的共通技能（康复、浴血、内丹、醒梦、防击退、打断、真北、治疗复活）不在 ACR 重复实现；治疗/减伤/驱散/坦克拉怪/防跌落保护/低等级同步（Lv1–100）及单人无团辅合约优先于攒资源；禁止修改 `AEAssist4.Jobs.*` 公开常数或破坏 `FactsHash`。

---

## 二、核心宿主与公共 API 工具箱

| API / 原语 | 所在位置 | 核心能力与策略用法 |
|---|---|---|
| `RaidBuffQuery` | `AEAssist4.ACR.Common` | `ActiveRemainingMs(frame, targetId, excludePlayerSource)` 感知队友团辅与敌方易伤剩余毫秒；`HasPartyBuffer(frame)` 判断队内是否存在团辅队友（避免单人训练假人死等）。 |
| `FrameQuery.Action` | `Contracts` | 读取 `CurrentCharges`、`MaximumCharges`、`NextChargeRemainingMs`、`CooldownRemainingMs`、`CastTimeMs`、`ResolvedId` 与 `NativeAcceptedTargetObjectId`，用于精确防溢出与充能对齐。 |
| `AcrTimelineView` | `AEAssist4.ACR.Common` | 按 `ReferenceEquals` 零分配投影 `ICombatTimeline`：`FightRemainingMs`、`NextDowntimeInMs`、`IsBurstAllowed`、`CurrentAllowedBurstStartMs`、`LastAllowedBurstStartMs`、`NextAllowedBurstStartMs`、`CurrentAllowedBurstEndMs`、`IsDotBlacklisted`。`NextDowntimeInMs` / `NextDowntimeStartMs` / `NextUntargetableStartMs` 同时合并宿主发布的 `ICombatTimeline.DowntimeForecast`（血量阈值退场的停手时刻预测，由宿主时间轴层每帧计算一次，只读，不参与阶段切换）；ACR 不自行采样血量。 |
| `SelfBurstCadenceTracker` | `AEAssist4.ACR.Common` | 标量追踪器与只读快照 `SelfBurstCadenceSnapshot`（`HasOwnBurst`、`OwnBurstCount`、`IsCurrentBurstMajorFor60sJob`、`IsNextBurstMajorFor60sJob`、`UntilNextMajorBurstMsFor60sJob`），仅观测自身核心爆发上升沿（带不应期）以校准无时间轴错峰周期。 |
| `TargetQuery` | `AEAssist4.ACR.Common` | 统一目标准入、`CanReach` 原生可达性、圆/扇形/直线敌人数统计；**2 目标顺劈**与 **3+ 目标群攻**阈值按实际威力分别判定。 |
| `ActionReadyQuery` / `PartyQuery` | `AEAssist4.ACR.Common` | 统一 `AoeDisabled`、升级替换 ID 解析、队员可达/黑名单隔离。 |
| `StatusQuery` / `PendingEffectQuery` | `AEAssist4.ACR.Common` | 遍历 `StatusIndex` 链（兼容无索引回退）避免同键多来源状态遮蔽（`AEAS0015` 强制）；按技能与目标做在途提交/确认防抖并屏蔽次级回退。 |
| `TankMitigationQuery.TimelineControlsInvulnerability` | `AEAssist4.ACR.Common` | 时间轴存在有效事实时暂停四坦自动无敌兜底（显式时间轴无敌命令仍照常执行）。 |
| `DecisionTraceRing` / `AcrDebugMonitor<TMetrics>` | `AEAssist4.ACR.Common` | 按帧头去重采样指标并以 `"<job>.<lane>.<rule>"` 零分配记录命中规则，供单测与调试面板核对。 |
| `PriorityPhase<TContext>` / `PriorityChain` | `AEAssist4.ACR.Common` | `PriorityPhase.Table`（守卫规则表）、`PriorityPhase.SubChain`（守卫子优先级链）与 `PriorityPhase.Rule`（守卫单规则）配合 `PriorityChain.EvaluatePhases` 顺序求值分层模态路由。 |
| `GcdForecastMemo` / `GcdEvalMode` | `AEAssist4.ACR.Common` | 内联 4 槽位值类型单帧 GCD 前瞻缓存，按帧头、动作切片、目标键、`GcdEvalMode` 与附加标志隔离复用；以多模态前瞻替代手写镜像规则。 |
| `BurstWindowSnapshot` / `FrameSliceMemo` | `AEAssist4.ACR.Common` | 零分配统一爆发窗快照（`BurstWindowSnapshot.Read`，融合 `TimelineBurstState` 时间轴权威、自身核心爆发节奏与当前帧瞬时团辅，支持 `TimelineSettleDelayMs`/`OwnBurstLeadDelayMs`）及单帧切片缓存槽（`FrameSliceMemo<TSlice, TValue>` / `FrameMemo`）。 |
| `MeleePositionalQuery` | `AEAssist4.ACR.Common` | `CanEvaluate` 与 `FromPredictedGcd` 基于前瞻 GCD 决策统一解析近战期望身位，内建真北状态豁免与全向目标排除。 |
| `TankDungeonEnmity` / `HealerPartySnapshot` / `AoeTargetingHelper` | `AEAssist4.ACR.Common` | 迷宫拉怪补仇恨、13 字段帧身份缓存小队治疗快照、AoE 几何命中计数、威力评分与 `TryResolveAdvice`（消费 `ICombatFrame.AoeTargeting` 建议并复核锁定目标）。 |
| `AcrResolverRouter` / `AcrCommonCommands` / `AcrStandardUiBuilder` | `AEAssist4.ACR.Common` | `FilterIdleOgcd` 过滤空闲窗口插入的 oGCD 决策（仅放行 `AllowIdleOgcd`）；标准化 `mit.*` / `util.*` 命令规格与流式 `RotationUi` 构建器。 |

---

## 三、六大纯优先级增益杠杆

### 1. 临近高增伤爆发窗的「有限攒层 / 攒量谱」（带近上限兜底）
- 当距离下一波己方爆发或 2 分钟团辅 `<= HoldWindowMs`（`10s–36s` 依充能回复率而定）且 `HasPartyBuffer || TimelineHasBurstWindows || OwnBurstEnabled` 时，保留非满层充能。
- **双保险**：（1）`charges >= maxCharges || (charges >= maxCharges - 1 && nextChargeRemainingMs <= NearCapMs)` 立即释放防溢出（近战/远敏可留 1–2 GCD 提前量约 `2.5s–5s`）；（2）机制高触发期（如诗人贤者歌 7.5s 刷碎心、机工高热前先清层至 `<= 1`）自由倾泻。

### 2. 「爆发头待落齐」门（`BurstHeadPending`）与 `TimeToNextBurstMs > 0` 保护
- 检测「爆发前倒计时等待」时，必须同时限定**当前核心爆发未激活**（如 `RagingRemainingMs == 0 && TimeToNextBurstMs is > 0 and <= HoldMs`），避免 `TimeToNextBurstMs == 0` 时在爆发期内反向死等。
- 「爆发头未落齐」须要求主爆发刚开启且后续团辅仅剩短冷却（`<= 5s`），防止单状态单测误锁高威力技能。

### 3. 临期预备抢救（Urgent Proc / Buff Rescue）
- 将限时预备触发单独拆为高优先级规则置于大爆发与常规填充之上，在 `RemainingMs is > 0 and <= 4_000~4_500ms` 时优先兑现，消除停手错位带来的过期浪费。

### 4. 停手与终战前瞻（Timeline Downtime & Fight-End Dump）
- 借助 `AcrTimelineView` 在距停手 `< 6–9s` 或终战 `< 12s` 时跳过常规 DoT 与长铺垫 Buff；在 `FightRemainingMs <= 8–12s` 或 `NextDowntimeInMs <= 3–6s` 时打破攒爆发条件，倾泻充能、量谱与收尾技（画作类职业于不可选中停手期空场补画）。

### 5. 起手爆发药与首轮能力技顺位微调（以 A/B 实测裁决）
- 30s 爆发药前移至己方起手爆发刚开、团辅即将落地（`<= 3s`）的顺插位常可多覆盖收尾节拍；短 CD 核心技（15s 九天、40s 钻头、120s 解放）避免为等团辅而减少全场总次数，顺位改动均以多场景 A/B 跑分裁决。

### 6. 目标数收益边界精细化（2 目标顺劈 vs 3+ 群怪）
- 按「单目标期望威力 vs 多目标衰减后总威力」显式比较，不把 `>= 3` 目标一刀切用于 2 目标即反超的顺劈或高溅射技能。

---

## 四、可复现的预言机审计、A/B 消融实验与门禁验收流程

遵循「预言机归因与网格证伪 → 基线采样 → 单项改动 → 多场景多种子对比 / Route A/B 闭环优化 → 固化单测 → Release 门禁」闭环（三层推导与 Route A/B 闭环细节见 [oracle-driven-optimization.md](oracle-driven-optimization.md)）：

1. **离线双源预言机诊断与网格证伪（`audit-acr`）**：
   ```powershell
   dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll audit-acr `
     --job <job> --acr-dir Output/Debug/ACR --scenario free-390 --grid `
     --json artifacts/acr-eval/<job>-audit.json --markdown artifacts/acr-eval/<job>-audit.md
   ```
   - 核对第 1 层模型束搜索上界差距（`OptimalityGapPercent`）、Top-5 反事实分歧（`CounterfactualDeltaRpps`）、FFLogs 共识与结构不变量，以及第 3 层 19 格速度/起手/停手错峰爆发（`free-lv100-shifted-burst`）与多工况/等级网格的 `FailedActions == 0`、`GcdUptime` 与防停转（`ResourceOrRotationStallMaxGapMs`）。
2. **采集改动前基线**：
   ```powershell
   dotnet build acr/AEAssist.ACR.sln -c Debug -p:Platform=x64
   dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll eval-acr `
     --job <bard|mch|pct|war|whm> --acr-dir Output/Debug/ACR --seeds 1,2,3 `
     --tag baseline --json artifacts/acr-eval/<job>-baseline.json --markdown artifacts/acr-eval/<job>-baseline.md
   ```
3. **单项消融实验（每次只改 1–2 个机制或阈值）**：
   ```powershell
   dotnet build acr/src/AEAssist.ACR.<Job>AI -c Debug -p:Platform=x64
   dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll eval-acr `
     --job <job> --acr-dir Output/Debug/ACR --seeds 1,2,3 `
     --tag v1 --json artifacts/acr-eval/<job>-v1.json --markdown artifacts/acr-eval/<job>-v1.md `
     --compare artifacts/acr-eval/<job>-baseline.json --fail-below-baseline
   ```
   - 核对 **TotalContribution**、**rPPS**、**SupportWindowShare**、**OvercapMs**、**Waste** 与 **`FailedActions == 0`**。若某项改动破坏低等级、无团辅训练假人、治疗/减伤安全或 `*CombatRunTests` 契约，必须收敛其作用域。
4. **Route A/B 离线快筛与闭环优化（`eval-worker` / `optimize-acr`，`mnk` / `blm`）**：
   ```powershell
   dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll eval-worker `
     --job <mnk|blm> --acr-dir Output/Release/ACR --suite <fast|full|grid-full> `
     [--tuning-json <path.json>] [--residual-json <path.json>] [--out artifacts/acr-eval/<job>-worker.json]

   dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll optimize-acr `
     --job <mnk|blm> --mode <residual|param> --acr-dir Output/Release/ACR --workers <N> `
     --candidates <path.json>   # --mode residual 必填；--mode param 使用 --param-spec <path.json>
   ```
   - `--mode residual`（Route A 残差提升）**必须**通过 `--candidates <path.json>` 注入由 Agent 结合 `audit-acr` 分歧与 `--grid` 反例诊断构造的候选规则集；`--mode param`（Route B 参数寻优）配合 `--param-spec <path.json>` 执行坐标模式 + `(1+λ)` 演化搜参。两者均以并行 `eval-worker --suite fast` 快筛，并经 `full` + `grid-full` 单调门禁后才可写入 `MonkResidualRules.g.cs` 或 `<Job>Tuning`。
5. **测试固化与文档同步**：补充 `*PriorityRuleTests` / `*CombatRunTests` 精确单测与 `<Job>StrategyBenchmarkTests.cs` 回归下限，并同步 `acr/docs/ai-acr/<job>-baseline.md`。
6. **Release x64 发布门禁**：
   - `dotnet build AEAssist4.sln -c Release -p:Platform=x64`（0 警告 0 错误）
   - `dotnet build acr/AEAssist.ACR.sln -c Release -p:Platform=x64`（0 警告 0 错误）
   - `dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll eval-acr --job <job> --acr-dir Output/Release/ACR --seeds 1,2,3 --compare artifacts/acr-eval/<job>-baseline.json --fail-below-baseline`
   - `dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll audit-acr --job <job> --acr-dir Output/Release/ACR --grid`（19/19 网格全通）
   - `dotnet acr/test/AEAssist4.CombatRoutine.AcrTests/bin/x64/Release/AEAssist4.CombatRoutine.AcrTests.dll -automated -noColor`（`TestsFailed: 0`）
   - `dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll verify-acr --duration-sec=30`（`23/23 passed, 0 failed`）
   - `dotnet acr/test/AEAssist4.CombatRoutine.Benchmarks/bin/x64/Release/AEAssist4.CombatRoutine.Benchmarks.dll --output artifacts/CombatRoutineBenchmarks`（使用默认 10,000 帧预热 / 100,000 帧测量；所有 40 档达标且全 23 职决策档均 `<= 64 B/frame`）
