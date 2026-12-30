# ACR 文档索引

ACR 半边（`acr/`）的现行文档索引。宿主文档索引在 `../../docs/README.md`。

## 快速导航

| 主题 | 文档 |
|---|---|
| 全 23 职 PvE 循环基线、基础职业与外部攻略核对 | [ai-acr/README.md](ai-acr/README.md)（索引 23 职业基线、基础职业、等级同步与外部攻略来源）、[negative-results.md](ai-acr/negative-results.md) |
| ACR 纯优先级策略优化方法论与基线评测（`eval-acr` / `eval-bard`） | [ai-acr/strategy-optimization-playbook.md](ai-acr/strategy-optimization-playbook.md) |
| 1~3 层预言机驱动策略推导与 Route A/B 闭环体系（`audit-acr` / 微前瞻 / `--grid` / `optimize-acr`） | [ai-acr/oracle-driven-optimization.md](ai-acr/oracle-driven-optimization.md) |
| ACR 实战与工程错题集（脱战、四人本资源、移动、v3 候选/前瞻与边界检查清单） | [ai-acr/acr-pitfalls.md](ai-acr/acr-pitfalls.md) |
| ACR 发布门禁与性能基准（40 档分配基准 + `--collaboration-perf` 专档） | [combat-routine-release-baseline.md](combat-routine-release-baseline.md)、[combat-routine-performance.md](combat-routine-performance.md) |
| 诗人技能表与世界机制外部核对 | [ffxiv-brd-pve.md](ffxiv-brd-pve.md)、[ffxiv-mechanics-crosscheck.md](ffxiv-mechanics-crosscheck.md) |
| 内置职业契约与策略迁移（宿主文档） | [内置职业](../../docs/contracts/jobs.md)、[策略迁移与新增职业](../../docs/simulation-add-a-job.md) |
| 行为契约（WHEN/THEN） | `../openspec/specs/combat-routine-ai-bard/`、`../openspec/specs/combat-routine-bard-parity/`、`../openspec/specs/job-strategy/` |
| 时间轴离线作者资产与再生成脚本 | `../../data/packs/AGENTS.md`、[timelines/README.md](../config/timelines/README.md)、[timelines/BASELINE-README.md](../config/timelines/BASELINE-README.md)、[timelines/tools/README.md](../config/timelines/tools/README.md) |
| 官方内容包（Pack v2：`data/packs/_official/duties/<dutyKey>/timeline/`）与校验 | [content-packs.md](../../docs/content-packs.md)（宿主文档） |

## 契约与架构图

- 与宿主共用的契约（`fight-schedule`、`jobs`）位于 `../../docs/contracts/`。
- 宿主 `src/AEAssist4.Jobs/<Job>/` 提供 23 个职业的事实与量谱。特职策略入口在 `acr/src/AEAssist.ACR.<Job>AI/`，基础职业（1–30 级）入口在 `acr/src/AEAssist.ACR.BaseClassAI/`，均以 `Private=false` 引用 `AEAssist4.Jobs`。
- `diagrams/acr-architecture.mmd` / `diagrams/acr-architecture.svg` 为 ACR 架构图，遵循 `../../docs/conventions/diagrams-and-guides.md`。

## 通用规范

文档写法、注释、i18n 与绘图规则沿用宿主仓 `../../docs/conventions/`。

### 攻击目标准入

- 所有 ACR 复用宿主 [TargetSelection](../../src/AEAssist4.CombatRoutine.Contracts/CombatFrame/TargetSelection.cs)，使用 `Admit` 检查指定目标、`Collect` 收集候选。存活、可选中、视线阻挡冷却、敌对列表与倒计时等通用准入规则由宿主契约统一处理；职业策略不重复实现准入检查，也不以 `IsHostile` 否决宿主已准入的当前目标。
- 当前目标缺少敌对标志时，读取 [ActionStateSnapshot.NativeAcceptedTargetObjectId](../../src/AEAssist4.CombatRoutine.Contracts/CombatFrame/ActionState.cs) 逐技能确认目标匹配；射程与视线查询使用 [ICombatFrame.IsActionTargetReachable](../../src/AEAssist4.CombatRoutine.Contracts/CombatFrame/ICombatFrame.cs)。
- 职业策略在宿主准入结果之上裁决技能和主目标优先级。AoE 命中数按技能形状与可攻击实体的碰撞箱相交统计，敌对列表外的单位也能计入溅射。
