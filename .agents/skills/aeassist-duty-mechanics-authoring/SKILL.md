---
name: aeassist-duty-mechanics-authoring
description: 编写、补全或修复 AEAssist4 副本（4人迷宫、8人普通讨伐歼灭战、8人普通团本等）Boss 机制脚本时使用——串联 Lumina/sqpack、FFLogs v2 与真机 combat-log-v1 生成单本 Dossier，按 AutoHazardSensor 边界只补盲区，遵循四级置信度与防跨难度串 ID 红线，并完成离线复现测试、Pack v2 索引重建与串行门禁。
---

# AEAssist4 副本机制脚本编写与补全流水线

面向 `data/packs/_official/duties/*/scripts/*.cs` 的标准化多源取证、盲区补全与验证闭环。本页保留稳定流程、选本原则与门禁命令；数据源细节与组件映射见 `references/`。

## 参考索引

- 数据源能力矩阵、ID 校验与防误判规则：[references/datasource-and-id-verification.md](references/datasource-and-id-verification.md)
- `AutoHazardSensor` 边界、组件签名与测试模板：[references/component-mapping-cookbook.md](references/component-mapping-cookbook.md)
- 单本取证脚本：[scripts/collect-dossier.mjs](scripts/collect-dossier.mjs)
- 相关规则与技能：[data/packs/AGENTS.md](../../../data/packs/AGENTS.md)、[src/AEAssist4.Mechanics/AGENTS.md](../../../src/AEAssist4.Mechanics/AGENTS.md)、[tools/AEAssist4.DutyDataGen/AGENTS.md](../../../tools/AEAssist4.DutyDataGen/AGENTS.md)、[aeassist-mechanics-triage](../aeassist-mechanics-triage/SKILL.md)、[aeassist-dutyflow-grounding](../aeassist-dutyflow-grounding/SKILL.md)

## Step 0：环境、规则链与目标优先级

1. 加载子目录规则链（根 `AGENTS.md` 不自动覆盖子目录）：
   ```powershell
   powershell -NoProfile -ExecutionPolicy Bypass -File .agents/scripts/rules.ps1 data/packs src/AEAssist4.Mechanics tools/AEAssist4.DutyDataGen
   ```
2. 批量推进时按以下通用优先级从 `data/packs/_official/duties/` 筛选目标（**一副本一作者互斥**，建议每批并发 4–6 本）：
   - **P0 结构缺失**：缺 Boss 模块（如 4 人迷宫少于 3 Boss）、仍使用 `Unbounded()` 或占位场地边界；
   - **P1 空壳/薄弱高活跃本**：现行版本及近几代 8 人普通团本/讨伐、4 人满级迷宫中的空壳脚本；
   - **P2 其余薄弱本与巡检**：低级迷宫/旧版团本补全，以及结合真机战斗日志复盘既有脚本盲区。
3. 确认离线 Lumina 工具已构建（仅含 `Lumina.dll`/`Lumina.Excel.dll` 依赖，无需进游戏）：
   ```powershell
   dotnet build tools/AEAssist4.DutyDataGen.Lumina -c Release -p:Platform=x64
   ```

## Step 1：运行 `collect-dossier.mjs` 生成单本真值工作包

产物默认落 `artifacts/dossiers/<dutyKey>.dossier.{json,md}`（gitignore，不入库；**禁写入任何凭据**）：

```powershell
# 8 人普通团本 / 4 人满级本（支持 FFLogs v2 自动检索 + archived 跳过回退）
node .agents/skills/aeassist-duty-mechanics-authoring/scripts/collect-dossier.mjs `
  --duty <dutyKey> `
  --credentials <fflogs.json>

# 8 人普通讨伐 / 4 人练级本（无 FFLogs 独立 Zone：优先传入真机录制或 Lumina 段位反查）
node .agents/skills/aeassist-duty-mechanics-authoring/scripts/collect-dossier.mjs `
  --duty <dutyKey> `
  --combat-log <path/to/combat-log-v1.jsonl>   # 或用 --id-min <n> --id-max <n>

# 按需指定额外选项
#   --game-dir <ffxiv-client-dir>   省略时自动探测常见国服/国际服路径或 $env:FFXIV_GAME_DIR
#   --fflogs-report <code> --fight <id>   显式指定单场 FFLogs 报告
#   --query-names "名1,名2"         按中文名在 Lumina 中筛选（与 --id-min/--id-max 同时传入时为 AND）
#   --fflogs-realm <cn|global>      默认 cn；--max-fights <n> 默认 2
#   --out-dir <dir>                 默认 artifacts/dossiers；--data <dir> 默认 data/packs/_official
```

## Step 2：`AutoHazardSensor` 自动覆盖过滤

按 Dossier 的预分类表（`ALREADY_IN_SCRIPT` / `AUTO_SENSED_LIKELY` / `NEEDS_SCRIPT_REVIEW`）筛选，**只补引擎盲区**：

- 保留带有效 `CastType` + `Omen` 的常规圆/扇/直线/月环/十字给 `AutoHazardSensor` 自动跟踪，**不要**过度登记进三桶。
- 重点审查 `NEEDS_SCRIPT_REVIEW` 项：无读条瞬发、无 Omen 顺劈/直线/大圈、`CastType=1/6`、头标/连线/击退/踩塔/地板格，以及含 `trap`/`tower` 的特殊 `Omen`（`558/638/639/640` 等已被 `AutoHazardSensor` 豁免不作避让圆，需要主动踩塔时须脚本显式建模 `TowerComponent`）。
- 精确判定规则与组件映射见 [references/component-mapping-cookbook.md](references/component-mapping-cookbook.md)。

## Step 3：多源交叉核验与四级置信度

严格按置信度分级记录到 `artifacts/handoff/<dutyKey>-evidence.md`：

| 等级 | 含义 | 允许动作 |
|---|---|---|
| `VerifiedLog` | 真机 `combat-log-v1` 或 FFLogs v2 通关实录 + Lumina 几何闭环 | 可直接写入脚本 ID |
| `CrossCheckedCommunity` | 社区开源参考（如 BMR / Cactbot）+ Lumina 几何与机制语义一致 | 可写入 ID（注明交叉源） |
| `WikiSemantic` | Wiki / 图文攻略语义与名称线索 | **禁止**直接产出未验证数字 ID |
| `HeuristicPrior` | `extract-deathwall-prior` / 静态先验占位 | 仅作初始占位，须由回放/实录覆核 |

**硬红线**：严禁跨难度串 ID（如将零式/极神脚本中的 `OID`/`ActionId`/`HeadmarkerId`/`TetherId` 混入普通难度）；怀疑某旧 ID（如共享隐形辅助动作 `26708u`）为脏数据前，必须先跑 `dump-actions` 核查；明细见 [references/datasource-and-id-verification.md](references/datasource-and-id-verification.md)。

## Step 4：脚本编写不变量

- **三桶归属**：接管的 `ActionId`、`HeadmarkerId`、`TetherId` 全部注册（`EcsEncounterModule.Emit` 会一并注册 `OwnedTetherIds`）。
- **显式归因**：调用 `HazardSpec.*` / `SubmitFutureHazard` / `CombatHintSpec` 须显式传入 `actionId:`。
- **延迟快照**：瞬时 AoE 设 `StartSec = MathF.Max(world.NowSec, endSec - 0.35f)`；持续地面危险设 `StartSec = world.NowSec`。
- **场地边界**：以 `extract-deathwall-prior` + 实录坐标包络核实 `ArenaBounds`（多 Boss 迷宫按各 Boss 独立配置）。
- **代码卫生**：脚本与测试均须**纯 ASCII**、**0 `TODO`**、通过 `ScriptSafetyPolicy`（无 LINQ/IO/反射/热路径堆分配）、禁中文字符串字面量（`AEAS0001`）。
- **宁缺毋滥**：无可靠证据的运行时 `HeadmarkerId`/`TetherId`/`MapEffect`（`index/state`）**绝不瞎填**，登记为「待实机日志确认」。

## Step 5：离线复现测试与串行门禁

按 [references/component-mapping-cookbook.md](references/component-mapping-cookbook.md) 模板新增 `test/AEAssist4.CombatRoutine.Tests/Mechanics/<Duty>MechanicsTests.cs`，覆盖三桶归属、延迟快照、核心几何/求解安全点与结算/`ResetRun` 清零。

所有本批脚本改动收齐后，由单一角色**串行**执行门禁（勿并发运行 `index` 或测试构建）：

```powershell
# 1. 构建并校验全部副本脚本（0 Errors / 0 Warnings，Roslyn safetyFail=0）
dotnet build tools/AEAssist4.DutyDataGen -c Release -p:Platform=x64
dotnet Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll validate --data data/packs/_official

# 2. 重建 Pack v2 三层 Merkle 索引并校验哈希（严禁手改 pack.json / index/**）
dotnet Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll index --pack data/packs/_official
dotnet Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll validate-pack --pack data/packs/_official
node tools/check-pack-hashes.mjs

# 3. 构建并运行本批测试类（本机禁 dotnet test 直接跑 .exe）
dotnet build test/AEAssist4.CombatRoutine.Tests/AEAssist4.CombatRoutine.Tests.csproj -c Release -p:Platform=x64
powershell -NoProfile -ExecutionPolicy Bypass -File .agents/scripts/run-tests.ps1 `
  -Dll test/AEAssist4.CombatRoutine.Tests/bin/x64/Release/AEAssist4.CombatRoutine.Tests.dll `
  -Class AEAssist4.CombatRoutine.Tests.Mechanics.<Duty>MechanicsTests
```

## Step 6：多副本并发推进规程

1. **互斥领本**：每名作者仅可修改自己认领副本的 3 个文件（`duties/<dutyKey>/scripts/*.cs`、`test/.../<Duty>MechanicsTests.cs`、`artifacts/handoff/<dutyKey>-evidence.md`）；禁止触碰 `pack.json`、`index/**`、`metadata.json` 或其他副本。
2. **禁止并发构建/打包**：作者完成后仅做静态卫生检查（ASCII / 0 `TODO` / 串难度 ID 排查）并回报审核者，不各自跑 `AEAssist4.CombatRoutine.Tests` 构建或 `index --pack`。
3. **统一串行验收**：审核者逐本核查 ID 证据与卫生后，统一执行一次 Step 5 门禁，失败项定点退回原作者修复直至全绿。
4. **凭据零落盘**：交付与汇总前确认 `artifacts/` 与 `.agents/` 中不含任何 FFLogs `clientId` / `clientSecret`。
