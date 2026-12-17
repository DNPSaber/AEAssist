---
name: acr-strategy-eval
description: 评估或迭代纯优先级 ACR（23 职业）或跨职业 6 场景 `eval-acr` 实战策略表现时使用（诗人深度验收另见 bard-eval）——遵循跨职业优化手册，运行多轴多种子自动化跑分与对比防退化门禁。
---

# 多职业 ACR 纯优先级策略评估与迭代

适用于全 23 职业 ACR 及跨职业 6 场景横向评估与策略优化（诗人专项五原则与 15 场景深度验收使用 [`bard-eval`](../bard-eval/SKILL.md)）。

方法论与通用优化杠杆详见 [`acr/docs/ai-acr/strategy-optimization-playbook.md`](../../../acr/docs/ai-acr/strategy-optimization-playbook.md)；1~3 层预言机驱动策略推导与 Route A/B 闭环体系（`audit-acr` / 栈上微前瞻 / `--grid` 网格证伪 / `eval-worker` / `optimize-acr`）详见 [`acr/docs/ai-acr/oracle-driven-optimization.md`](../../../acr/docs/ai-acr/oracle-driven-optimization.md)。

## 自动化评估命令

**① 构建（若改动了宿主或 `Simulation`，先构建 `AEAssist4.sln`）**

```powershell
dotnet build AEAssist4.sln -c Release -p:Platform=x64   # 仅改动 acr/ 时可跳过
dotnet build acr/AEAssist.ACR.sln -c Release -p:Platform=x64
```

**② 首次采集基线（`--job` 支持全 23 职业：`mch|pct|war|pld|drk|gnb|whm|sch|ast|sge|bard|dnc|blm|smn|rdm|blu|bst|mnk|drg|nin|sam|rpr|vpr`；不带 `--compare` / `--fail-below-baseline`）**

```powershell
dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll eval-acr `
  --job <job> `
  --acr-dir Output/Release/ACR `
  --schedules-dir test/AEAssist4.Simulation/Schedules `
  --seeds 1,2,3 `
  --tag baseline `
  --json artifacts/acr-eval/<job>-baseline.json `
  --markdown artifacts/acr-eval/<job>-baseline.md
```

**③ 候选版本回归对比（基线已存在时再带 `--compare` 与 `--fail-below-baseline`；基线缺失会退出 2）**

```powershell
dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll eval-acr `
  --job <job> `
  --acr-dir Output/Release/ACR `
  --schedules-dir test/AEAssist4.Simulation/Schedules `
  --seeds 1,2,3 `
  --tag <label> `
  --json artifacts/acr-eval/<job>-<label>.json `
  --markdown artifacts/acr-eval/<job>-<label>.md `
  --compare artifacts/acr-eval/<job>-baseline.json `
  --fail-below-baseline
```

- 诗人深度验收可通过 `eval-bard` 额外载入 `artifacts/fflogs/` Top-20 实机数据做横向对照。
- `eval-acr` 默认覆盖 6 个典型多机制场景：`free-390`（训练假人反应式）、`lindwurm`（timeline）、`m1s`（timeline）、`m2s`（双目标 timeline）、`m3s`（timeline）与 `aoe-3target`（三目标群攻），输出个人预期伤害、团辅贡献、总贡献、`rPPS`、团辅窗占比、各职业核心爆发命中率与溢出/浪费计数。

**④ 预言机诊断、真实策略反事实归因与 19 格五维网格证伪（`audit-acr`）**

```powershell
dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll audit-acr `
  --job <job> `
  --acr-dir Output/Release/ACR `
  --schedules-dir test/AEAssist4.Simulation/Schedules `
  --scenario free-390 `
  --horizon-sec 150 `
  --beam-width 96 `
  --potion true `
  --grid `
  --json artifacts/acr-eval/<job>-audit.json `
  --markdown artifacts/acr-eval/<job>-audit.md
```

- 同步输出第 1 层模型束搜索上界对比与真实 ACR 策略 60s 同窗反事实 Top-5 归因、FFLogs 共识起手编辑距离与结构不变量，以及第 3 层 `--grid`（技速/咏速 × 起手/时间轴 × 停手/移动/6y 远程/95s–130s 错峰停手爆发 `free-lv100-shifted-burst` × 无药/多目标 × Lv50–Lv100）19 格五维证伪结果；检查时间轴分歧可改用 `--scenario m1s`。调整爆发周期对齐时须通过 `BurstCycleAnchor`（`BurstAnchorTracker` / `BurstRelativeClock`）与 `AcrTimelineView.CurrentAllowedBurstStartMs`/`LastAllowedBurstStartMs` 追踪相对爆发时钟，避免对 `CombatElapsedMs` / `PartyBurstWindow.Phase` 做绝对周期截断。

**⑤ Route A/B 免重编译快筛与闭环优化（`eval-worker` / `optimize-acr`，当前支持 `mnk` / `blm`）**

```powershell
dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll eval-worker `
  --job <mnk|blm> `
  --acr-dir Output/Release/ACR `
  --suite <fast|full|grid-full> `
  [--tuning-json <path.json>] [--residual-json <path.json>] `
  --out artifacts/acr-eval/<job>-worker.json

dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll optimize-acr `
  --job <mnk|blm> `
  --mode <residual|param> `
  --acr-dir Output/Release/ACR `
  --workers 4 `
  --candidates <path.json> `
  --json artifacts/acr-eval/<job>-opt.json `
  --markdown artifacts/acr-eval/<job>-opt.md
```

- `--mode residual`（Route A 残差提升）**必须**传入 `--candidates <path.json>`（由 Agent 基于 `audit-acr` 分歧与 `--grid` 反例构造的候选规则集）；`--mode param`（Route B 微前瞻搜参）改传 `--param-spec <path.json>`。两者均以并行 `eval-worker --suite fast` 快筛，严选后须通过 `full` + `grid-full`（**19/19 全通**）与 `eval-acr --fail-below-baseline` 单调门禁。`eval-acr` 与 `audit-acr --grid` 同样支持 `--workers <N>` 多进程分片加速。

**⑥ 全量测试与零分配门禁**

```powershell
dotnet acr/test/AEAssist4.CombatRoutine.AcrTests/bin/x64/Release/AEAssist4.CombatRoutine.AcrTests.dll -automated -noColor
dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll verify-acr --duration-sec=30
dotnet acr/test/AEAssist4.CombatRoutine.Benchmarks/bin/x64/Release/AEAssist4.CombatRoutine.Benchmarks.dll --output artifacts/CombatRoutineBenchmarks
```

> - `AEAssist4.CombatRoutine.Benchmarks.dll` 共 40 档基准，覆盖全 23 职业决策热路径及多目标 AoE 目标/减伤（`multi-target AoE targeting & mitigation`）、8 人小队治疗与团辅决策（`8-party healer & raid-buff decisions`）等基础与高密度场景。
> - 运行 `Benchmarks` 时使用默认 `10,000` 帧预热 / `100,000` 帧测量，避免手工缩小样本导致冷启动极小常量分配除以小帧数误触 `+20%` 基线门禁。
