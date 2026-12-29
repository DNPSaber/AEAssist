---
name: aeassist-dutyflow-grounding
description: 排查和批量修复 AEAssist4 亲信/剧情辅助副本路线（flow.json）路点浮空、埋地、离网、贴墙及陡坡大跨度（DF_LARGE_ELEVATION_STEP）导致的寻路卡死时使用——基于离线 FFXIV sqpack 静态碰撞解析（list.pcb/tr*.pcb、terrain.tera、LGB/递归 SGB 与静态地板 CollisionBox）执行基准门禁、分级修复、Pack v2 索引重建与闭环验证。
---

# AEAssist4 亲信副本路点贴地审计与修复

面向 `data/packs/_official/duties/*/flow.json` 的离线碰撞贴地审计与修复标准流程。本页保留可复用的命令、门禁与分级决策纪律；FFXIV 二进制碰撞格式、节点语义与例外判定细则见 `references/`。

## 参考索引

- 二进制碰撞格式、节点贴地语义与例外判定表：[references/pcb-and-triage-rules.md](references/pcb-and-triage-rules.md)
- 机制与副本流程架构：[docs/mechanics-and-dutyflow.md](../../../docs/mechanics-and-dutyflow.md)
- 工程约束：[src/AEAssist4.DutyFlow/AGENTS.md](../../../src/AEAssist4.DutyFlow/AGENTS.md)、[tools/AEAssist4.DutyDataGen/AGENTS.md](../../../tools/AEAssist4.DutyDataGen/AGENTS.md)、[data/packs/AGENTS.md](../../../data/packs/AGENTS.md)
- 通用机制实战排查（非路线坐标问题）：[aeassist-mechanics-triage](../aeassist-mechanics-triage/SKILL.md)

## 第 0 步：环境与前置检查

1. 先加载相关子目录规则链（根 `AGENTS.md` 不会自动覆盖子目录）：
   ```powershell
   powershell -NoProfile -ExecutionPolicy Bypass -File .agents/scripts/rules.ps1 data/packs src/AEAssist4.DutyFlow tools/AEAssist4.DutyDataGen
   ```
2. 确认本地资源可用：
   - FFXIV 客户端目录（含 `game\sqpack`，如 `G:\FF14国服\最终幻想XIV`）；
   - Lumina 依赖：`DalamudDevPath`（默认 `%AppData%\XIVLauncherCN\addon\Hooks\dev` 含 `Lumina.dll`、`Lumina.Excel.dll`）。
3. 批量修改建议在独立 git worktree 中进行，避免干扰主工作区的其他改动。
4. 构建离线审计工具：
   ```powershell
   dotnet build tools/AEAssist4.DutyDataGen.Lumina -c Release -p:Platform=x64
   ```

## 第 1 步：运行离线碰撞审计与基准门禁

先执行**干跑（`--dry-run`）**，未通过三大门禁前禁止开启 `--fix`：

```powershell
# 全量 76 副本干跑（产出 JSON 与 Markdown 报告）
dotnet artifacts/bin/DutyDataGen.Lumina/AEAssist4.DutyDataGen.Lumina.dll audit-flows `
  --game "<FFXIV客户端目录>" `
  --data data/packs/_official `
  --dry-run `
  --out artifacts/handoff/dutyflow-grounding-audit.json

# 单副本复查
dotnet artifacts/bin/DutyDataGen.Lumina/AEAssist4.DutyDataGen.Lumina.dll audit-flows `
  --game "<FFXIV客户端目录>" `
  --data data/packs/_official `
  --duty <dutyKey> `
  --dry-run
```

> 若 `--out` 指定 `foo.json`，工具会同步写出 `foo.md` 汇总报告。

### 三大强制自检门禁

| 门禁 | 检验目标 | 通过标准 |
|---|---|---|
| `Issue338_QitanaRavel_All3` | `d03qitana_ravel` 修前/修后（`2c23eff45`） | 修前检出 `lgb_wp_13`（Airborne）、`lgb_wp_14a`（WallClipped）、`trans_15.waypoints[0]`（Airborne）；修后全净 |
| `Issue336_MalikahsWell_OpeningWp` | `d04malikahs_well` 修前/修后（`14d6d5a0f`） | 修前检出 `lgb_wp_1`（OffFloor）；修后全净 |
| `MedianAbsDeltaYGate` | 全量节点垂直误差中位数 | `median |ΔY| <= 0.15y`（排除系统性坐标/PCB/SRT 变换错误） |

任一门禁失败时，先排查 `PcbCollisionParser` / `SqpackCollisionLoader` / `SpatialCollisionWorld` 的碰撞源与变换逻辑，禁止继续执行修复。

## 第 2 步：分级修复纪律

### Phase A：高置信度自动修复

1. 先人工抽检报告中的高风险 `HighConfidence*` 候选（高垂直位移、水面或高位材质标志、坡道/桥梁中点、与相邻节点 `Y` 不连续的点位），确认无误报。
2. 仅应用高置信度层级，**禁止**对 `NeedsManualReview` 盲跑自动修复：
   ```powershell
   dotnet artifacts/bin/DutyDataGen.Lumina/AEAssist4.DutyDataGen.Lumina.dll audit-flows `
     --game "<FFXIV客户端目录>" `
     --data data/packs/_official `
     --fix `
     --apply-tier HighConfidenceVertical,HighConfidenceSmallHorizontal `
     --out artifacts/handoff/dutyflow-grounding-audit.json
   ```
3. 自动修复后重跑一次 `--dry-run`，刷新剩余待人工复核清单。

### Phase B：`NeedsManualReview` 逐项人工核验

严格对照 [references/pcb-and-triage-rules.md](references/pcb-and-triage-rules.md) 与副本路线上下文逐项定性（多副本时可按互不重叠的 `dutyKey` 分片并行处理）：

- **必须修复**：确属浮空（`Airborne`）、埋地（`Buried`）、离网（`OffFloor`）或贴墙（`WallClipped`）的常规推进点位、`waypoints[]` 与 `expectedDestination` 落地高度。
- **保留不动并记录原因**：
  - 电梯/升降平台（`Interactable:Lift`，静息碰撞可能在另一楼层）；
  - 水面/涉水/水下区域（`0x380D`/`0x2380D`）；
  - 转场/跳落触发体（`Transition`、`Shortcut`、`Portal` 及其 `bypassNavmesh=true` + `directMoveDurationSec>0` 路段）；
  - 门/机关/动态 SGB 与 `InsidePushOutBox` 道具交互点；
  - `BossArena` 边界约束内的特殊点（严禁把 `position` 推出 `arenaBounds`，不自动水平挪动 `arenaBounds.center`）。

### 陡坡拆点（`DF_LARGE_ELEVATION_STEP`）

点位贴地后，若原本的悬空插值点被拉回真实上下层地面，可能暴露 `DutyFlowValidator` 的 `DF_LARGE_ELEVATION_STEP` 警告：

- 必须沿真实 `sqpack` 碰撞斜面、楼梯或折返走廊补充**已贴地**的中间路点，使每段满足 `DutyFlowValidator` 阈值且无新增点位异常；
- **严禁**插入无碰撞支撑的悬空线性插值点，也不要放宽 `DutyFlowValidator` 校验阈值。

### JSON 与索引卫生

- 修改 `flow.json` 须保留 `schemaVersion: 1`、2 空格缩进、LF 换行、无 BOM、末尾换行及原键序。
- **严禁手改** `data/packs/_official/pack.json` 与 `data/packs/_official/index/**`。

## 第 3 步：重建 Pack v2 索引与闭环验证

所有 `flow.json` 修改完成后，按顺序执行：

```powershell
# 1. 重建 Pack v2 三层 Merkle 索引
dotnet build tools/AEAssist4.DutyDataGen -c Release -p:Platform=x64
dotnet Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll index --pack data/packs/_official

# 2. 索引、资产与哈希校验（均须 exit 0，validate 须 0 Errors / 0 Warnings）
dotnet Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll validate-pack --pack data/packs/_official
dotnet Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll validate --data data/packs/_official
node tools/check-pack-hashes.mjs

# 3. 最终全量贴地审计（确认三大门禁 PASS、常规高置信度异常归零，记录 median/P90/P95 与保留例外）
dotnet artifacts/bin/DutyDataGen.Lumina/AEAssist4.DutyDataGen.Lumina.dll audit-flows `
  --game "<FFXIV客户端目录>" `
  --data data/packs/_official `
  --dry-run `
  --out artifacts/handoff/dutyflow-grounding-audit.json

# 4. 零 sqpack 依赖合成单元测试与宿主回归测试（含 DutyFlowFixesTests / DutyFlowAuditFixesTests）
dotnet build test/AEAssist4.DutyDataGen.Tests -c Release -p:Platform=x64
dotnet test/AEAssist4.DutyDataGen.Tests/bin/x64/Release/AEAssist4.DutyDataGen.Tests.dll -class AEAssist4.DutyDataGen.Tests.CollisionAndGroundingTests
powershell -NoProfile -ExecutionPolicy Bypass -File .agents/scripts/verify.ps1 -Scope host -Fast
```

> 本机若 `dotnet test` 或测试 `.exe` 受沙箱限制，一律使用 `dotnet <测试>.dll` 或 `.agents/scripts/run-tests.ps1`。
