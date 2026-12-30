---
name: acr-strategy-eval
description: 评估或迭代全 23 职业纯优先级 ACR 策略表现时使用——涵盖跨职业 `eval-acr`（默认/高难压力/FFLogs 回放）、诗人专项 `eval-bard`、`audit-acr` 预言机与网格证伪、`eval-worker`/`optimize-acr` 闭环优化及零分配基准。
---

# 多职业 ACR 纯优先级策略评估与迭代

适用于全 23 职业 ACR 的自动化评估、预言机诊断、闭环策略优化与防退化门禁。

- 方法论与通用优化杠杆：[`acr/docs/ai-acr/strategy-optimization-playbook.md`](../../../acr/docs/ai-acr/strategy-optimization-playbook.md)
- 1~3 层预言机驱动策略推导与 Route A/B 闭环体系：[`acr/docs/ai-acr/oracle-driven-optimization.md`](../../../acr/docs/ai-acr/oracle-driven-optimization.md)
- 职业基线与负向结论：[`acr/docs/ai-acr/README.md`](../../../acr/docs/ai-acr/README.md)（诗人基线见 [`acr/docs/ai-acr/bard-baseline.md`](../../../acr/docs/ai-acr/bard-baseline.md)）

## 1. 构建

若改动了宿主或 `Simulation`，先构建 `AEAssist4.sln`；仅改动 `acr/` 时可直接构建 ACR 解决方案：

```powershell
dotnet build AEAssist4.sln -c Release -p:Platform=x64   # 仅改动 acr/ 时可跳过
dotnet build acr/AEAssist.ACR.sln -c Release -p:Platform=x64
```

## 2. 跨职业自动化评估（`eval-acr`）

`--job` 支持全 23 职业：`mch|pct|war|pld|drk|gnb|whm|sch|ast|sge|bard|dnc|blm|smn|rdm|blu|bst|mnk|drg|nin|sam|rpr|vpr`。

**首次采集基线**（不传 `--compare` / `--fail-below-baseline`，基线文件缺失会退出 2）：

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

**候选版本回归对比**（基线存在后启用防退化门禁）：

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

- 默认覆盖 6 个多机制场景：`free-390`、`lindwurm`、`m1s`、`m2s`（双目标）、`m3s`、`aoe-3target`（三目标群攻），输出个人预期伤害、团辅贡献、总贡献、`rPPS`、团辅窗占比、核心爆发命中率与资源溢出/浪费计数。
- 常用扩展选项：`--suite <default|stress|all>`（切换默认 6 场景与 4 项高难压力场景）、`--tape-dir <dir>`（真实 FFLogs `EncounterTape` 三引擎闭环评测）、`--setting <key>=<value>`（覆写配置项）、`--workers <N>`（多进程分片加速）。

## 3. 诗人深度评测（`eval-bard`）

需要对 `BardAI` 做 15 场景多种子评估与 FFLogs Top-20 横向对照时使用 `eval-bard`（核对要点与 6 类诗人回归测试见 [`acr/docs/ai-acr/bard-baseline.md`](../../../acr/docs/ai-acr/bard-baseline.md)）：

```powershell
# 首次采集基线不传 --compare 与 --fail-below-baseline
dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll eval-bard `
  --acr-dir Output/Release/ACR `
  --schedules-dir test/AEAssist4.Simulation/Schedules `
  --fflogs-dir artifacts/fflogs `
  --seeds 1,2,3,4,5 `
  --tag <label> `
  --json artifacts/bard-eval/<label>.json `
  --markdown artifacts/bard-eval/<label>.md `
  [--compare artifacts/bard-eval/baseline.json --fail-below-baseline]
```

## 4. 预言机诊断与网格证伪（`audit-acr`）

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

- 同步输出第 1 层模型束搜索上界、真实 ACR 策略同窗反事实 Top-5 归因、FFLogs 共识起手编辑距离与结构不变量，以及第 3 层 `--grid` 五维 20 格（`--grid-suite default`）及高难压力扩展（`--grid-suite stress|all`，共 24 格）证伪结果；支持 `--scenario m1s`、`--workers <N>` 与 `--setting <key>=<value>`。
- 调整爆发周期对齐时，通过 `BurstWindowSnapshot`（`BurstWindowOptions`）、`SelfBurstCadenceTracker` 与 `AcrTimelineView` 追踪爆发窗口与自身节拍，避免对 `CombatElapsedMs` 做绝对周期截断。

## 5. 免重编译快筛与闭环优化（`eval-worker` / `optimize-acr`）

覆盖全 23 职业（经 `AcrOptimizationRegistry` 约定式反射发现 `<Job>Tuning` / `<Job>ResidualOverride`）：

```powershell
dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll eval-worker `
  --job <job> `
  --acr-dir Output/Release/ACR `
  --suite <fast|full|grid-full|stress> `
  [--tuning-json <path.json>] [--residual-json <path.json>] `
  [--setting <key>=<value>] `
  --out artifacts/acr-eval/<job>-worker.json

dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll optimize-acr `
  --job <job> `
  --mode <residual|param> `
  --acr-dir Output/Release/ACR `
  --workers 4 `
  --candidates <path.json> `
  --json artifacts/acr-eval/<job>-opt.json `
  --markdown artifacts/acr-eval/<job>-opt.md
```

- `--mode residual`（Route A 残差提升）须显式传入 `--candidates <path.json>`（基于 `audit-acr` 分歧与 `--grid` 反例构造）；`--mode param`（Route B 搜参）传入 `--param-spec <path.json>`。
- 两者均通过并行 `eval-worker --suite fast` 快筛，最终须通过 `full` + `grid-full` 全通与 `eval-acr --fail-below-baseline` 单调门禁。

## 6. 全量测试与零分配门禁

```powershell
dotnet acr/test/AEAssist4.CombatRoutine.AcrTests/bin/x64/Release/AEAssist4.CombatRoutine.AcrTests.dll -automated -noColor
dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll verify-acr --acr-dir Output/Release/ACR --duration-sec=30
dotnet acr/test/AEAssist4.CombatRoutine.Benchmarks/bin/x64/Release/AEAssist4.CombatRoutine.Benchmarks.dll --output artifacts/CombatRoutineBenchmarks
```

- `AEAssist4.CombatRoutine.Benchmarks.dll` 共 40 档基准，覆盖调度/发布/高密度团队场景与全部 23 个职业决策热路径（每职业硬上限 `64 B/frame`）。
- 运行基准时保持默认 `10,000` 帧预热 / `100,000` 帧测量，避免手工缩小样本导致极小冷启动常量分配被放大并误触回归门禁。
