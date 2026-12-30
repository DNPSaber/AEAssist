# Agent 协作工作流规范

本文规定 AEAssist4 仓库在编码、重构与契约变更中的任务分流、三角色分工、标准执行波次及 OpenSpec 联动约定。文档与目录规则见 [documentation.md](documentation.md)，测试口径见 [testing.md](testing.md)。

## 任务分流准则

### 简单任务（主 Agent 直接实现）

**同时满足**以下全部条件时，由主 Agent 直接完成，无需拆分多角色子 Agent：

- 变更仅涉及 1–2 个紧密关联文件；
- 目标与步骤明确且 ≤ 2 步；
- 无跨层 ABI 或行为契约变动（不修改 `src/AEAssist4.CombatRoutine.Contracts/`、`src/AEAssist4.Jobs/`、`openspec/specs/`、`acr/openspec/specs/`）；
- 或属于纯问答、定点查询与局部源码阅读。

### 复杂任务（强制标准工作流）

满足以下**任一**条件时，强制走「主 Agent 统筹 + 子 Agent 执行 + 独立子 Agent 验收」标准工作流：

- 涉及 OpenSpec 提案或行为契约变动（`openspec/`、`acr/openspec/`）；
- 涉及 `Contracts`（`src/AEAssist4.CombatRoutine.Contracts/`）或 `Jobs`（`src/AEAssist4.Jobs/`）契约变动；
- 跨越宿主（`src/`）与 ACR（`acr/`）两半边；
- 影响 ≥ 3 个独立模块或职业；
- 涉及调度（`Modules/CombatRoutine/Scheduling/`）、状态机、自动选敌（`Modules/TargetSelector/`）或时间轴核心机制；
- 包含宽范围调研、全局审计、结构重构或跨多波次的缺陷修复。

## 三角色职责、边界与禁区

| 角色 | 核心职责 | 硬性边界与禁区 |
|---|---|---|
| **主 Agent** | 总览全局、划分波次与依赖、定义契约/接口边界、分配互斥文件所有权、审阅验收报告并裁决返工范围 | 必须保证并行执行子 Agent 的文件所有权严格互斥；控制子 Agent 回传正文 ≤ 2 KB，详表落盘 `artifacts/handoff/<主题>.md`；**在复杂任务中不直接下场大段改写业务实现代码** |
| **执行子 Agent** | 边界内编码实现、补充对应单测、完成局部增量自测并精准回报 | 动手前必须执行 `powershell -NoProfile -ExecutionPolicy Bypass -File .agents/scripts/rules.ps1 <目标路径>` 加载目录规则链；仅在分配的文件所有权内修改，并运行 `.agents/scripts/verify.ps1` 或定点测试；回报精确改动清单、测试读数与越界依赖；**遇到边界外文件需联动时立即上报主 Agent 协调，严禁私自跨边界修改** |
| **独立验收子 Agent** | 客观审计实现、执行跨项核查与独立回归测试、给出门禁签收结论 | **必须由未参与本轮编码工作的独立子 Agent 担任**；输出明确 `PASS` 或 `FAIL`（附阻塞项列表与日志/测试读数）；**严禁通过下调基准阈值、删减或跳过断言、放宽容差或绕过检查来让测试变绿** |

### 独立验收核查清单

独立验收子 Agent 签收前必须逐项核对：

1. **契约与错题集核对**：对照 OpenSpec 行为契约、任务验收标准及错题集（`acr/docs/ai-acr/acr-pitfalls.md`）逐项核验实现语义。
2. **编译与分析器清零**：目标工程构建 **0 Error / 0 Warning**（含分析器 `AEAS0001`–`AEAS0004`、`AEAS0006`–`AEAS0015`）。
3. **双语本地化一致性**：核查受影响词条在 `src/AEAssist4/Config/loc/zh-cn.json` 与 `en.json` 中的键名与语义一致。
4. **文档链与体积预算**：运行 `powershell -NoProfile -ExecutionPolicy Bypass -File docs/conventions/check-agents-chains.ps1`，退出码必须为 0。
5. **独立测试复跑**：独立复跑受影响测试集（必要时使用 `.agents/scripts/run-tests.ps1` 或 `.agents/scripts/verify.ps1`），核实全部断言通过且无跳过或降级。

## 标准执行波次模板（Wave 0 ~ 收尾）

```text
Wave 0（并行只读调研/审计）
  └─▶ Wave 1（契约/公共基础与单测）
        └─▶ Wave 2（互斥边界并行实现）
              └─▶ Wave 3（独立验收签收；FAIL 仅针对失败项返工并复验）
                    └─▶ 收尾（文档链检查与发布门禁）
```

1. **Wave 0 — 并行只读调研 / 审计**：派发 `research` 子 Agent 只读摸底代码路径、引用面、既有契约与风险点，回传 ≤ 2 KB 摘要（详表写 `artifacts/handoff/<主题>.md`），主 Agent 据此定界并切分互斥文件所有权。
2. **Wave 1 — 契约 / 公共基础与单测**：先行落地共享接口、`Contracts`/`Jobs` 契约定义、公共辅助类型及基础单测，验证编译通过后冻结公共接口面，再开启并行实现。
3. **Wave 2 — 按互斥边界并行实现**：按严格互斥的文件所有权并行分派执行子 Agent；各子 Agent 先运行 `rules.ps1` 加载目录规则，在边界内实现并自测，回报改动清单与测试读数；如发现跨边界联动需求立即上报主 Agent。
4. **Wave 3 — 独立验收子 Agent 签收**：分派未参与 Wave 1/2 编码的独立子 Agent 执行核查清单并输出 `PASS` 或 `FAIL`。若为 `FAIL`，主 Agent 仅针对阻塞项向对应边界重新派发修正，并再次交由独立子 Agent 复验直至 `PASS`。对于共享冻结公共契约且文件所有权严格互斥的多批次大规模改造（如全仓 ACR 按职业成批迭代），各执行子 Agent 完成各自单工程 0 Error / 0 Warning 编译与定向自检后，可将按批验收合并为**全部批次完成后的单次全量 Wave 3 整体验收**，以缩短周期并避免重复构建开销。
5. **收尾 — 文档链与发布门禁**：确认受影响 `AGENTS.md` 与 `docs/` 已同步，执行 `docs/conventions/check-agents-chains.ps1`；按改动面与发布要求运行 `.agents/scripts/verify.ps1 -Full`（或 `tools/gate/gate-run.ps1`）完成终验。

## OpenSpec 联动约定

复杂任务优先通过 `openspec-propose` 生成提案；在 `tasks.md` 中为每个 Phase / Wave 显式标出四项信息：

- **主 Agent 统筹点**：波次切分时机、契约冻结检查点与验收裁决节点；
- **子 Agent 互斥文件范围**：每个执行子 Agent 唯一可写的文件或目录清单；
- **独立验收命令**：供独立验收子 Agent 复跑的精确构建、脚本与测试命令；
- **独立验收门禁**：明确 `PASS` 判定条件（0 Error / 0 Warning、契约与错题集核对项、双语 `loc`、文档链检查及测试通过指标）。
