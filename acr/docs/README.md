# ACR 文档索引

ACR 半边（`acr/`）的现行文档索引。宿主文档索引在 `../../docs/README.md`。

## 快速导航

| 主题 | 文档 |
|---|---|
| 全 23 职 PvE 循环基线与外部攻略核对 | [ai-acr/README.md](ai-acr/README.md)（索引 23 职业基线与外部攻略来源）、[negative-results.md](ai-acr/negative-results.md) |
| ACR 纯优先级策略优化方法论与基线评测（`eval-acr` / `eval-bard`） | `ai-acr/strategy-optimization-playbook.md` |
| 1~3 层预言机驱动策略推导与 Route A/B 闭环体系（`audit-acr` / 微前瞻 / `--grid` / `optimize-acr`） | [ai-acr/oracle-driven-optimization.md](ai-acr/oracle-driven-optimization.md) |
| ACR 实战与工程错题集（脱战、四人本资源、移动与边界检查清单） | `ai-acr/acr-pitfalls.md` |
| ACR 发布门禁与性能基准 | `combat-routine-release-baseline.md`、`combat-routine-performance.md`（含 B14 `--collaboration-perf` 专档与 Benchmark gate 修复/归因：40/40、24 个 `*decisions` 档全部 0.00256 B/frame） |
| 默认关闭实验与离线续演（B15a/B15b） | [black-mage-baseline.md](ai-acr/black-mage-baseline.md)、[samurai-baseline.md](ai-acr/samurai-baseline.md)、[acr-pitfalls.md](ai-acr/acr-pitfalls.md)（P-26 与巡检清单 21） |
| 诗人技能表与世界机制外部核对 | `ffxiv-brd-pve.md`、`ffxiv-mechanics-crosscheck.md` |
| 内置职业契约与策略迁移（宿主文档） | [内置职业](../../docs/contracts/jobs.md)、[策略迁移与新增职业](../../docs/simulation-add-a-job.md) |
| 行为契约（WHEN/THEN） | `../openspec/specs/combat-routine-ai-bard/`、`../openspec/specs/combat-routine-bard-parity/`、`../openspec/specs/job-strategy/` |
| 时间轴/副本内容数据（运行时已迁 `data/packs/_official/{duties,timeline}/`）与作者资产/再生成 | `../../data/packs/AGENTS.md`、`../config/timelines/README.md`（作者资产与命令）、`../config/timelines/BASELINE-README.md`（覆盖/来源/校验）、`../config/timelines/tools/README.md`（脚本与前置） |
| 官方内容包（2446 条全部 `bundle`：`duties/` 795 + `timeline/` 1864 文件）、`validate --level=all --pack`（L1–L3 + forecast）、Studio Packs 布局与旧 v1 退役 | [content-packs.md](../../docs/content-packs.md)（宿主文档）、[contracts/timeline-repository-v1.md](../../docs/contracts/timeline-repository-v1.md)（已退役·历史）、[contracts/external-acr-repo-v1.md](../../docs/contracts/external-acr-repo-v1.md)（已退役·历史） |

## 契约与架构图

- 与宿主共用的契约（`fight-schedule`、`jobs`）与已退役历史契约（`external-acr-repo-v1`、`timeline-repository-v1`）位于 `../../docs/contracts/`。
- 宿主 `src/AEAssist4.Jobs/<Job>/` 提供 23 个职业的事实与量谱。策略入口在 `acr/src/AEAssist.ACR.<Job>AI/`，以 `Private=false` 引用 `AEAssist4.Jobs`。
- `diagrams/acr-architecture.mmd` / `diagrams/acr-architecture.svg` 为 ACR 架构图，遵循 `../../docs/conventions/diagrams-and-guides.md`。

## 通用规范

文档写法、注释、i18n 与绘图规则沿用宿主仓 `../../docs/conventions/`。

### 攻击目标准入

- 所有 ACR 复用宿主 [TargetSelection](../../src/AEAssist4.CombatRoutine.Contracts/CombatFrame/TargetSelection.cs)，使用 `Admit` 检查指定目标、`Collect` 收集候选。存活、可选中、视线阻挡冷却、敌对列表与倒计时等通用准入规则由宿主契约统一处理；职业策略不重复实现准入检查，也不以 `IsHostile` 否决宿主已准入的当前目标。
- 当前目标缺少敌对标志时，读取 [ActionStateSnapshot.NativeAcceptedTargetObjectId](../../src/AEAssist4.CombatRoutine.Contracts/CombatFrame/ActionState.cs) 逐技能确认目标匹配；射程与视线查询使用 [ICombatFrame.IsActionTargetReachable](../../src/AEAssist4.CombatRoutine.Contracts/CombatFrame/ICombatFrame.cs)。
- 职业策略在宿主准入结果之上裁决技能和主目标优先级。AoE 命中数按技能形状与可攻击实体的碰撞箱相交统计，敌对列表外的单位也能计入溅射。
