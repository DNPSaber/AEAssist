# 时间轴数据：副本轴与职业对策轴

本目录是 AEAssist4 的**官方基线时间轴仓库**（`_baseline`），随发布包分发；分两棵树：

- `encounters/` —— **副本轴**（`schema v4` `.encounter.json`）：Boss 的技能节拍、读条/生效偏移、严重度、阶段图、判定同步点。
- `jobs/` —— **职业对策轴**（`schema v4` `.job.json` + 阶段化 `scripts/*.cs`）：精简 `.job.json` 清单绑定 `acrId`、`encounterId`、`encounterHash` 与 `scripts[]`，由实现 `ITimelineJobScript` 的阶段脚本声明爆发允许/禁止窗、`OnMechanic` 减伤监听及条件反应分支，并通过 `unresolved` 记录待人工确认项。
- `plans/` —— **八位置主计划**：每个副本一对 `<slug>.pos-plan.json` 与 `<slug>.pos-plan.md`，统一定义 `MT..D4` 位次分工、错峰团减矩阵（`staggeredCooldowns` / `phaseMatrix`）、伤害属性与换T窗口。
- `guides/` —— **职业攻略**：`ai.<job>.md`，记录该职业的减伤/辅助技能表、爆发口径与公开攻略来源；`.job.json` 的 `evidence[kind=job-guide]` 引用同一批来源。
- `fights.json` / `fights.tsv` —— 本目录数据覆盖的副本目录（FFLogs encounter id、副本 ID、区域、版本、分类）。

## 覆盖范围

FF7.4 起全部高难（零式 + 极神）与全版本绝本：

| 分类 | 目录 | 副本 |
|---|---|---|
| 零式 `savage/` | 7.4 阿卡狄亚零式登天斗技场 重量级 | M9S / M10S / M11S / M12S（P1+P2 合并，`m12s`） |
| 极神 `extreme/` | 7.4 / 7.5 讨伐战 | 格莱杨拉波尔歼殛战 `ex74`、恩欧歼殛战 `ex75` |
| 绝本 `ultimate/` | 4.1–7.5 | 巴哈姆特绝境战 `ucob`、究极神兵绝境战 `uwu`、亚历山大绝境战 `tea`、幻想龙诗绝境战 `dsr`、欧米茄绝境验证战 `top`、光暗未来绝境战 `fru`、妖星乱舞绝境战 `dmad` |

职业对策轴覆盖全部 21 个高难标准战斗职业 ACR：坦克 `ai.war` / `ai.pld` / `ai.drk` / `ai.gnb`、治疗 `ai.whm` / `ai.sch` / `ai.ast` / `ai.sge`、近战 `ai.mnk` / `ai.drg` / `ai.nin` / `ai.sam` / `ai.rpr` / `ai.vpr`、远敏 `ai.bard` / `ai.mch` / `ai.dnc`、法系 `ai.blm` / `ai.smn` / `ai.rdm` / `ai.pct`（青魔 `ai.blu` 与驯兽师 `ai.bst` 为限职不入高难基线）。基线仓库包含 **13 份 v2 蒸馏副本轴 + 273 份职业对策轴（13 × 21）+ 13 对八位置主计划（`plans/`）+ 8 份职业攻略 + 13 份可读报告**；职业对策轴统一采用精简 `.job.json` + `scripts/<slug>/P*.cs`（`ITimelineJobScript`）按「`generate-job` 脚手架 / `audit-mechanics` + 人工/AI 精修脚本 + `parse-job` / L1–L5 校验」流程维护。

## 文件命名与布局

```
acr/config/timelines/_baseline/
  timeline-repo.json     # 仓库清单（schema v1，official: true）
  encounters/<savage|extreme|ultimate>/<slug>.encounter.json
  jobs/<savage|extreme|ultimate>/<acrId>/<slug>.job.json
  jobs/<savage|extreme|ultimate>/<acrId>/scripts/<slug>/P*.cs
  plans/<slug>.pos-plan.json
  plans/<slug>.pos-plan.md
  guides/ai.<job>.md
  reports/<slug>.md      # 每个副本一份可读报告（回放轨迹与事件规模）
  reports/summary.md     # 全量回放与事件统计汇总
  fights.json  fights.tsv
acr/config/timelines/tools/   阶段规格、独立回放与双轴合成脚本（见 tools/README.md）
acr/config/timelines/README.md  仓库模型与第三方仓库规则
```

`slug` 例：`m9s`、`ex74`、`ucob`、`fru`、`dmad`；带 P2 的零式终局（M12S 104/105）以分段分析参与 `merge-encounter-parts.py` 合并，不单独分发。

## 数据来源与阶段合成流程

1. **FFLogs 采样与归一化（`analyze-encounter`）**：按分桶采样击杀日志，归一化时间、剔除宠物/镜像与合成记账条目，并可选读取国服游戏数据（`--lumina-json` / `--lumina-dir`）补全中文技能名与读条时长，产出阶段候选与事件序列分析 JSON。
2. **阶段规格撰写（`specs/<分类>/<slug>.phases.json`）**：人工/AI 依据副本机制语义编写阶段名、每阶段 `rationale`、`start` 锚点与 `transitions[]` 触发条件。
3. **机械合成与校验（`compose-encounter`）**：按每场日志各自边界切段、重排阶段内偏移并合成 `syncPoints`，通过 L1+L2 校验后落盘至 `encounters/`。
4. **独立日志回放（`replay-encounter` / `replay-baselines.py`）**：对照 `specs/<分类>/<slug>.replay.json` 回放原始日志与单次漏读条轨迹，校验阶段顺序一致且入段/时钟误差 `<= 500ms`。
5. **职业对策轴生成与脚本精修（`audit-mechanics` + `generate-job` + `parse-job`）**：由 `generate-job` 依据 `job-profiles/*.json` 与副本轴生成精简 `.job.json` 及按阶段组拆分的 `scripts/P*.cs`（`ITimelineJobScript`），结合 `guides/*.md` 攻略来源印证与 `audit-mechanics` 补齐关键机制监听，再用 `parse-job` / `inspect` 与 L1–L5 校验。

## 八位置（Pos）与换T约定

- **位次过滤（`ForPositions`）**：所有基线脚本通过 `.ForPositions(PartyPosition.MT..D4)` 按八人位次派发监听（坦克包含 `MT`/`ST` 双分支、治疗包含 `H1`/`H2` 双分支、近战包含 `D1`/`D2` 双分支、远敏 `D3`、法系 `D4`），确保不同阵容下雪仇、牵制与团减错峰不重叠。
- **自动换T开关（`tank_swap`）**：存在强制换T的副本在每个坦克职业的单份阶段脚本中声明 `plan.DeclareOption("tank_swap", "自动换T (挑衅/退避)", "on", "on", "off")`，仅在单份脚本声明以避免重复选项告警（`TLPL015`）；开关开启时通过 `util.provoke`（接怪）与 `ShirkOtherTank`（退避给搭档）完成成对换T。
- **单体支援目标参数（`mit.ally.*`）**：脚本通过 `target` 参数显式指定支援目标，支持 `auto`、`cotank`、`boss_target`、`mt`、`st`（例：双T互给支援用 `"cotank"`，治疗定向支援双T死刑分别传 `"mt"` 与 `"st"`）。
- **基线非无敌规则**：官方基线脚本严禁无条件 `UseCommand` 调用坦克无敌（`hallowed_ground` / `holmgang` / `superbolide` / `living_dead`）；可无敌处理的死刑统一走常规减伤并仅在 `.Note(...)` 中注明可选无敌方案。

## 校验

```powershell
# 单副本
dotnet exec Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll validate --level=L2 --encounter acr/config/timelines/_baseline/encounters/savage/m9s.encounter.json
# 副本 + 职业轴（L1 结构 / L2 阶段图 / L3 能力绑定与 CD / L4 脚本 / L5 仿真）
dotnet exec Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll validate --level=all --encounter <enc> --job <job> --acr-dir Output/Release/ACR
```

交付口径：全部 13 份副本轴通过 **L1 + L2 + 独立阶段回放**（阶段顺序一致且误差 `<= 500ms`）；职业对策轴（`.job.json` + `scripts/*.cs`）须通过 **L1 + L2 + L3 + L4**（含 ACR 时运行 **L5** 多路径仿真）。

## 已知限制

- `severity` 由伤害量启发式判定，未逐条人工标注；`Lethal` 条目的减伤覆盖需要人工复核（`unresolved` 中有痕迹）。
- 普攻与部分无读条瞬发技能的时间是统计中位数；极端网络环境下 ±200ms 抖动。
- 历史绝本（UCoB/UWU/TEA）的机制节拍来自 4.x/5.x 版本日志，与现行客户端数值或技能名可能存在差异，已在 `evidence` 中注明采样版本。
- `guides/` 提供各职业减伤/爆发与外部攻略出处；缺失实机帧内对象表与血量边沿观测时，离线回放不替代实机确认。

## 使用

- 部署到游戏时间轴目录：`dotnet exec Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll deploy --encounter <enc> --job <job> --repo _baseline`
- 可视化/编辑：`dotnet exec ... studio`（Timeline Studio）。
- 离线推演：`... validate --level=L5` 或 `eval-acr`（职业轴 + ACR 包）。
