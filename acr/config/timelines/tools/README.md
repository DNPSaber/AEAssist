# 时间轴数据再生成脚本

这些脚本把 `acr/config/timelines/` 下的数据从 FFLogs 与国服游戏数据重新生成。**从仓库根目录执行**。

> 迁移后布局：运行时副本轴/职业轴在 `data/packs/_official/duties/<dutyKey>/timeline/{encounter.json,jobs/<acrId>/<dutyKey>.job.json}`（随内容包一起发布）；
> 离线作者资产在 `acr/config/timelines/{plans,guides,reports,fights.*,tools}/`，工具本身仍留在 `tools/` 下。

## 前置

1. 构建校验器：`dotnet build acr/tools/AEAssist4.Timeline.Validator -c Release -p:Platform=x64`（产物 `Output/Tools/Timeline.Validator/`）。
2. FFLogs OAuth 凭据：`config/local/fflogs.json`（`init` 子命令可写）。
3. 可选国服游戏数据：`--lumina-json <path>`（默认读取 `artifacts/timeline-gen/lumina.json`）或 `--lumina-dir <dir>` 传给 `analyze-encounter` / `generate-encounter`，由 `LuminaLookupAdapter` 补全中文技能名与读条元数据。
4. 草稿与缓存目录 `artifacts/timeline-gen/{drafts,final,cache,jobs-work}`（gitignore，脚本自建）。

## 副本轴：AI 分阶段 + 脚本机械合成（当前流程）

阶段划分是**需要理解副本语义的判断**，不能由脚本猜。因此副本轴拆成两步，中间由 AI 撰写一份阶段规格：

| 步骤 | 命令 | 说明 |
|---|---|---|
| 1 | `Timeline.Validator analyze-encounter --encounter <fflogsId> --realm cn --cache-dir artifacts/timeline-gen/cache --id <slug> --title <标题> --territory-id <id> [--lumina-json <path>] [--names specs/<分类>/<slug>.names.json] --out artifacts/timeline-gen/analysis/<slug>.analysis.json` | 纯机械采样：多场日志归一化到本场开场、按演员角色剔除宠物/镜像 NPC、去普攻与镜像重复读条、剔除 FFLogs 合成记账条目（`500000` 合并 DoT、`1000000+` 假 ID）与坏血型，产出血量样本、阶段候选（`boss-hp-depleted` / `ability-cast` / `untargetable`）、事件序列与未决项；`--names` 是可选的名字覆盖表（技能 ID → 显示名），用于游戏 Action 表里没有条目、FFLogs 只能落成 `unknown_<hex>` 占位名的技能 |
| 2 | 人工/AI 写 `specs/<分类>/<slug>.phases.json` | **唯一需要判断的产物**：阶段名、每阶段 rationale、`start` 锚点、`transitions[]` 触发条件。规范见下方「阶段规格 schema」 |
| 3 | `Timeline.Validator compose-encounter --analysis <analysis.json> --phase-spec <phases.json> --out <slug>.encounter.json` | 纯机械合成：按每场日志各自的阶段边界切事件、相对新阶段锚点重排偏移、合成 syncPoints/窗口、跑 L1+L2 后才落盘 |

一般以新阶段开场的真实读条为零点。若旧 Boss 的退场取决于输出，且与下个读条间存在空档，则先用独立转场节点结束旧阶段，保留已经发生的跨段结算。禁止从开战时间或全场击杀速度推断退场。`atMs` 只用于离线定位（默认吸附 5s 内的已有事件）。

先按每场实际边界切段，再按阶段内的技能序号对齐、按局部时长分桶。保留因早退而在部分场次不可见的尾段机制，标记 `skippable`。同步点只选观测到 `begincast` 的稳定事件，`cast`/伤害结算不能替代读条。旧分析缺乏 `castStarts` 和 `targetability`，请重新 analyze。

### 应用校时点覆盖

在 `compose-encounter` 完成后，对 M12S 先用 `merge-encounter-parts.py` 合并两段，再按 [校时点覆盖表](sync-overrides.json) 更新最终副本轴。每项按阶段 ID、阶段内预期偏移和原读条动作 ID 校验。`windowMs` 同时设置校时点前后窗口。`alternateIds` 仅用于同一次校时的真实替代读条，将原读条与替代读条合成一条 `any`。若重新合成改变了目标位置或触发器，先复核日志和覆盖表，再继续归档。

如果生成结果遗漏了已有事件的起读锚点，可以用 `fromEvent` 指定同阶段的事件 ID，并提供该事件的 `offsetMs`、`actionId` 和所需的 `windowMs`。事件必须有正读条时长。`windowMs` 设置迟到容差，提前容差默认相同。只有 `fromEvent` 可以用非负整数 `windowBeforeMs` 单独指定提前容差。新增校时点应晚于该阶段的现有校时点，且窗口互不重叠。

```powershell
python acr/config/timelines/tools/apply-sync-overrides.py --encounter <生成或合并后的副本轴>
python acr/config/timelines/tools/apply-sync-overrides.py --check
```

`--encounter` 可重复指定，并使用各文件内的副本 ID 查找覆盖（覆盖表里没有的副本跳过）。省略该参数时默认处理 `data/packs/_official/duties` 下全部 `*/timeline/encounter.json`，也可用 `--encounters-dir` 指向另一个 Pack v2 `duties/` 根。`--check` 在覆盖缺失或无法应用时以非零退出码报告。`regenerate.sh` 会在校验副本轴前对生成结果逐个应用覆盖，并在收尾以 `--check` 复查。应用后执行校验和独立回放。归档校验通过的副本轴后，先以 `sync-encounter --encounter <已归档副本轴> --dry-run` 验证职业轴绑定，再去掉 `--dry-run` 同步职业清单哈希。

`specs/` 是作者输入，随仓库保存以便复核阶段划分依据；它不参与运行时加载。

机制名覆盖表 `specs/<分类>/<slug>.names.json` 同样属于作者输入，只有确实需要补名时才写（纯对象：数字键为技能 ID，`_source` 之类的说明键会被忽略）：

```json
{
  "_source": "为什么这几个技能需要补名（证据出处）",
  "11475": "家长会·风"
}
```

### 全量独立回放

每个日志段都有同名 `*.replay.json`。将各组报告按 `--reports` 分批缓存为 `<缓存根>/<slug>/<报告码>_<战斗号>.json`（也支持平铺到缓存根）。原始缓存不入库。下面命令只读缓存，缺样本或任一轨迹不符就停止。输出放在 `artifacts/timeline-gen/replays/`。

```powershell
python acr/config/timelines/tools/replay-baselines.py --cache-dir artifacts/timeline-gen/migration
python acr/config/timelines/tools/replay-baselines.py --cache-dir artifacts/timeline-gen/migration --set holdout m9s m12s
```

默认跑所有非空样本组，先原样回放，再逐个屏蔽主读条。`--normal-only` 只跑原样，`--joined-only` 只查 M12S 连续路径。M12S 将 104、105 分别回放以检查前半和检查点重开，再按组内顺序配对、重编号演员、串接两段真实读条以检查连续路径。拼接不是同场击杀，不计入实战样本；不推断中场时长。当前结果和局限见[汇总](../reports/summary.md)。

#### 单本示例（UWU：7 个主阶段 + 3 个退场节点）

作者另写 `specs/ultimate/uwu.replay.json`，从原始日志指定有序的 `boundaries`（开场、真实读条、读条前最后退场、备用读条）和已核实的 `dataIds`。不得从待测轴生成回放输入。`fights` 为合成集；`holdout` 用于检查快慢、延长和异常路径；一旦依其结果调整条件，需用未参与调整的 `confirmation` 再验证。按各组 `报告码_战斗号` 转成 `报告码:战斗号` 用 `analyze-encounter --reports` 分组缓存，禁止把验证集并入合成数据。

```powershell
$cli = 'Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll'
$oracle = 'acr/config/timelines/tools/specs/ultimate/uwu.replay.json'
$enc = 'data/packs/_official/duties/uwu/timeline/encounter.json'
dotnet $cli validate --level=all --encounter $enc
if ($LASTEXITCODE) { throw 'validation failed' }
foreach ($set in 'training','holdout','confirmation') {
    $cache = if ($set -eq 'training') { 'artifacts/timeline-gen/cache' } else { 'artifacts/timeline-gen/uwu-holdout' }
    foreach ($drop in 0,11103,11517,11122,11143,11596,11597) {
        dotnet $cli replay-encounter --encounter $enc --oracle $oracle --cache-dir $cache --set $set `
            --drop-first-cast $drop --json "artifacts/timeline-gen/uwu-$set-$drop.json"
        if ($LASTEXITCODE) { throw "replay failed: $set / $drop" }
    }
}
```

正常与逐一漏读条轨迹都须满足阶段顺序完全一致、入段时间及初始阶段时钟各误差 ≤500ms。`--drop-first-cast` 只屏蔽追踪器输入，不删除判据中的原始锚点；备用读条允许迟入段，但必须恢复正确的时钟。L5 是合成轨迹，回放是事件投影，两者都不能代替实机核查对象表、退场帧 HP 和读条可见性。最后按新哈希重生成并验证配套职业轴。

### 阶段规格 schema（`specs/<分类>/<slug>.phases.json`）

```json
{
  "schemaVersion": 1,
  "encounterId": "uwu",
  "title": "究极神兵绝境战",
  "author": "...",
  "notes": "整份划分的整体说明",
  "phases": [
    { "id": "p1", "name": "P1 风神 迦楼罗", "rationale": "为什么这些内容属于本阶段",
      "transitions": [ { "to": "p2", "trigger": { "kind": "ability-cast", "actionId": 11103 }, "priority": 2 },
                       { "to": "p2", "trigger": { "kind": "ability-cast", "actionId": 11102 }, "entryOffsetMs": 7282 } ] },
    { "id": "p2", "name": "P2 火神 伊弗利特", "rationale": "...",
      "start": { "actionId": 11103, "occurrence": 1 },
      "transitions": [] }
  ]
}
```

- `start`：`{actionId, occurrence}` 或 `{atMs, toleranceMs}`；首阶段可省略（锚点 0）。
- `start.retirementGameId` 配合 `actionId` 定位该读条前的退场，`windowGameId` 从指定 FFLogs 演员的边沿提取阶段内停手窗。运行时使用独立核实的 `entityDataId` 或 `bnpcNameId`，绝不能把 FFLogs gameID 当作名称 ID。`all` 中同过滤器的 `hp-below` 与 `targetable-changed:false` 必须由同一实例满足，低血量本身不切 P。
- 多目标用 `windowGameIds` 取全部指定演员都不可选中的交集，不与 `windowGameId` 混填。`[]` 表示缺少可靠边沿，不推断停手窗。短暂离场也可能是零血（TEA），用外层 `all(time, all(hp-below, targetable-changed))` 限制最早退场，时间到达本身不能切段；保留内层同实例判断。
- `trigger.occurrence` 是当前阶段内第 N 次读条/判定（默认 1），与用于离线定位的 `start.occurrence` 区分；两者都只是阶段内位置，不是机制身份。没有隐式定时兜底；`priority` 高者优先，同优先级按声明顺序。只在已确认的固定转场使用显式 `time`。备用边的 `entryOffsetMs` 是命中时目标阶段已流逝的时间，不是延迟执行；使用新字段需同步升级宿主和校验器。
- 阶段数、`initialPhaseId` 由数组顺序推断（`phases[0]` 为初始阶段）。

## 双轴试点：阶段化 C# 脚本绑定副本机制

副本轴描述发生的事；职业策略只描述本职业何时爆发、何时停手、如何响应，全部写在 `scripts/*.cs`（实现 `ITimelineJobScript`）中，`.job.json` 仅保留清单字段（`acrId`、`encounterId`、`encounterHash`、`scripts[]`）。

```powershell
$tools = 'acr/config/timelines/tools'
$out = 'artifacts/strategy'
$cli = 'Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll'
$enc = 'data/packs/_official/duties/m10s/timeline/encounter.json'
# 可选：只统计本地导出，源数据与报告均不进仓库。默认七个场地，固定数据快照有预期计数。
python -B "$tools/audit-legacy.py" --meta ../AEAssist3.CloudTriggerline.json --links ../AEAssist3.CloudTriggerlineLinkData.json --out "$out/legacy.json"
python -B "$tools/test_audit_legacy.py"
# 只读盘点 m9s/m10s/m11s/m12s-p2/dmad 遗留触发缺口，输出 artifacts/strategy/legacy-gap-evidence.json
python -B "$tools/reconcile-legacy-gaps.py"
dotnet $cli audit-mechanics --encounter-file $enc --out "$out/audits/m10s.json"
foreach ($job in 'mch','bard') {
    dotnet $cli generate-job --encounter-file $enc --profile $job --out "$out/m10s.$job.job.json"
    if ($LASTEXITCODE) { throw 'generate-job failed' }
    dotnet $cli parse-job --encounter $enc --job "$out/m10s.$job.job.json" --acr-dir Output/Debug/ACR --out "$out/$job.plan.json"
    if ($LASTEXITCODE) { throw 'parse-job failed' }
    dotnet $cli validate --level=all --encounter $enc --job "$out/m10s.$job.job.json" --acr-dir Output/Debug/ACR --json "$out/$job.validation.json"
    if ($LASTEXITCODE) { throw 'validation failed' }
}
```

`audit-mechanics` 逐条输出 `references`（`eventId`、`offsetMs`、`isResolvable`、失败分类 `failure`）与 `gaps`；`generate-job` 生成精简 `.job.json` 与 `scripts/P*.cs`（`AllowBurstWindow` / `HoldBurstWindow` / `OnMechanic(..., TimelineAnchor.Impact)`）；`parse-job` 编译脚本并投影为 `JobPlanProjection`（供 Studio 只读甘特、HTML 甘特与 `inspect` 审阅）。

1. **旧需求与新机制分开盘点。** 把旧轴当玩家意图线索：先写清目标与成功标准，再找当前机制、动作与可观测事实的映射。`audit-legacy.py` 只解析数据，不执行脚本、旧正则或自定义类型；按场地比较读条 ID 或名称，重复候选、无候选、复合表达式分别复核；仅名缺口用摘要定位，类型统计保留类型标识；死亡重置、死亡停用和显式团灭分开统计。证据如何定级、未观测信号如何处理见下节「证据等级与报告口径」。`audit-mechanics` 只审查现有副本轴内可引用的事件；它没有缺口不等于覆盖了所有旧需求。
2. **先绑定再编码。** 在 `ITimelineJobScript.Configure(ITimelineJobPlan plan)` 中用 `OnMechanic(phaseId, actionId, occurrence, TimelineAnchor.Impact|Start, leadMs, windowMs)` 绑定机制，重复出现时必须加从 1 起的 `occurrence`。`anchor` 为 `Start` 或 `Impact`；每次副本轴更新都运行 `parse-job` / `inspect` / `validate --level=all` 复核绑定序号、事件、`skippable` 和 `encounterHash`。
3. **按动态阶段时钟与无闭包回调判断。** 阶段爆发窗与监听只在对应 `phaseId` 活跃期间评估，切段时自动失效。条件判断与轮询使用命名 `private static` 方法组传入 `.Run(...)` / `.Poll(...)`（禁止 lambda/闭包），状态使用 `plan.DeclareFlag` / `plan.DeclareInt` 声明并在 `RunGeneration` 切换时自动复位；暂缓爆发使用 `HoldBurst(maxDurationMs, phaseBound)`，不写玩家开关。
4. **确认发生，不推断因果。** `.UseCommand(...).Confirm(actionKey, timeoutMs, phaseBound)` 等待进入后本人同一个 attempt 的 `Submitted → Confirmed` 与指定 `actionKey`，不认旧提交的迟到确认；调度结算晚于时间轴，通常下一帧才可见。没有确认不能重发或当作成功。L5 校验覆盖脚本计划派发的 `ExpectedBurstWindow` 与 `ExpectedMitigation`。

### 证据等级与报告口径

历史轴只是需求线索，不是事实来源。每条候选意图先写清目标（等待什么、放弃什么、响应什么、成功标准），再找当前的机制、动作与可观测事实；映射不成立时改目标或标未支持，不照搬旧时间、旧动作或旧阶段归属。把历史线索转成当前事实时，证据按三级记录：

| 等级 | 来源 | 能支撑 | 不能支撑 |
|---|---|---|---|
| 已核实 | 当前代码、契约、本仓 JSON 与跑通的命令 | 当前行为与格式 | 历史战斗里的具体机制 |
| 类别级聚合 | `audit-legacy.py` 的计数与类型统计（`legacy.json`） | “存在哪类需求”与影响面排序 | 具体机制、时间与条件组合；此类结论一律标为类别级推断 |
| 逐条复核 | 多场原始日志与客户端观测 | 把单条意图绑定到具体事件、时刻与可观测信号 | 未抽样的场次与版本 |

未做逐条复核的条目保持“待验证”，不写成确定动作；来源冲突时保留各来源，人工裁决后才可发布。`audit-mechanics` 只审查当前副本轴内可引用的事件，它没有报缺口也不表示覆盖了所有旧需求。

只有宿主当前帧实际采集并传入的事实才能作为条件。生产帧源目前只发布 `RequestAccepted`；`ActionEffect` 有类型但未接入，`MapEffect`、`TargetIcon`、`Tether` 没有可靠采集源，`WeatherId` 可观测但阶段触发没有对应条件。旧轴出现这些信号时按“未支持/待证据”记录，不新增可执行条件，也不拿 GameLog 文本充当结构化来源。

离线与实战证据分层报告，任一层通过都不能替代另一层：

| 层 | 证据 | 证明 | 不证明 |
|---|---|---|---|
| L1/L2 | 结构与阶段图校验 | 文档形状、阶段图可下沉 | 机制语义与实战时机 |
| L3 | 能力绑定与 CD 推导 | 引用动作在当前 ACR 能力面内 | 策略在真实时间轴上的收益 |
| L4 | 脚本沙箱与帧预算 | `scripts[]` 可加载、不超预算 | 战斗效果 |
| L5 | 合成轨迹仿真 | 派发、确认、超时、阶段换段与抑制计数 | 真实日志路径与实体可见性 |
| 回放 | `replay-encounter` 历史日志投影 | 阶段与事件在样本日志上可复现 | 实战帧内事实与因果 |
| 真机 | 游戏内观测 | 实体 ID、命令来源、增益覆盖与输出收益 | 未采样场次 |

缺少真机证据时标记“实战待验证”，不得把离线全绿写成实战验收；未覆盖的取消、超时、缺失事实与运行复位分支列“未验收”。

### M10S 回归与证据边界

[机工](specs/savage/m10s.mch.strategy.json) / [诗人](specs/savage/m10s.bard.strategy.json)：P1 在 46520 结算前请求职业团减。P3 以 46570 附近的阶段窗、`delayPrison`、本人新超荷或军神歌确认、实体 19292 可选中共同决定是否延后爆发。机工至少等待 10 秒再检查所有匹配实体均明确不可选；缺失不是不可选。诗人等 P4 第六次 44487 的预计起点前 1.5 秒。两者最长抑制 56 秒；外层也有期限。这里只是试点，不是完整战斗排程。

```powershell
# 仅在更新样本时重提取；先与已归档夹具比较，不从待测轴生成输入。
python -B "$tools/extract-m10s-strategy.py" --cache-dir artifacts/timeline-gen/migration/m10s --out "$out/m10s-strategy.json"
powershell -NoProfile -ExecutionPolicy Bypass -File .agents/scripts/verify.ps1 -Scope acr -Class '*M10StrategyTests*'
powershell -NoProfile -ExecutionPolicy Bypass -File .agents/scripts/verify.ps1 -Scope host -Class '*TimelineStrategyScopeTests*'
```

通用 L5 用真实 ACR 做合成轨迹，但不生成水牢；`scopeHoldFrames=0` 不是水牢分支通过的证据。另取 [回放清单](specs/savage/m10s.replay.json) 的 9+15 场真实阶段读条、可选性边沿和玩家施法时间，用合成提交/确认驱动解释器。24 场并非每场都有这两个职业，未观测到动作按无证据处理。另测提前 20 秒、关开关、缺数据、过期、超时和脱战。上述检查不替代真机对实体 ID、命令来源、实际增益覆盖率与输出收益的验证。

## 一键（旧：不分阶段的机械生成）

```bash
bash acr/config/timelines/tools/regenerate.sh
```

该路径下 `finalize.py` 会把所有事件平铺进 `phases[0]`，只适合**确实没有阶段区分**的副本；有阶段轴的副本请走上面的 `analyze-encounter` + `compose-encounter`。

## 旧流程分步

不要对动态阶段基准执行下表的一键归档或报表生成。旧报表按静态轴排版，会覆盖逐本回放结果；旧复检也不包含真实日志回放。M12S 合并步骤可独立用于上方 `compose-encounter` 的两份分段产物。

| 步骤 | 脚本 | 说明 |
|---|---|---|
| 1 | `gen-encounters.sh <tag> <slug...>` | FFLogs 采样生成副本草稿；可多 tag 并行；读 `../fights.tsv` |
| 2 | `finalize.py <out> <fights.json> <lumina.json> <slug> <draft>` | 剔除普攻、250ms 同技能去重、同名 1s 合并、中文名/读条补全；**结果平铺进 `phases[0]`** |
| — | `merge-encounter-parts.py --part a.encounter.json --part b.encounter.json --link-action 46376 --restart-action 46376 --recovery-action 46296 --recovery-offset-ms 14569 --out m12s.encounter.json` | 合并 104/105。重编号阶段与事件，只有 `schedule.segments` 平移，阶段内偏移不变。连续、检查点重开均以 46376 起算；漏读时由 46296 恢复到后半 14.569 秒。合并后跑 `validate --level=all` 和两段回放。 |
| — | `merge-m12s.py` | 合并旧流程产出的扁平草稿 `m12s.encounter.json` 与 `m12s-p2.encounter.json`（仅用于单阶段扁平稿；多阶段副本用上方 `merge-encounter-parts.py`）。 |
| 3 | `stage.py` | 校验通过的副本轴归档到 `data/packs/_official/duties/<slug>/timeline/encounter.json` |
| 4 | `genjobs.py <enc...>` | 按 `job-profiles/*.json` 调用 `generate-job` 生成精简 `.job.json` + `scripts/P*.cs` 并校验归档 |
| 5 | `apply_guides.py` | 把 `guides/*.md` 的来源 URL 回填到各 `.job.json` 的 `evidence` |
| 6 | `render_jobs.py` | 渲染每个副本的 `reports/<slug>.md` 可读报告 |
| 7 | `verify_archive.py` | 全量复检（副本 L1/L2、职业轴 L1–L3） |

`fixjob.py` 是 `genjobs.py` 内部的 L3 回修器：以校验器的 `L3-CD-CONFLICT` / `L3-DAMAGE-TYPE-MISMATCH` / `L3-EFFECTIVE-AGAINST-MISMATCH` 作为口径，删除冲突的减伤条目直到通过。
