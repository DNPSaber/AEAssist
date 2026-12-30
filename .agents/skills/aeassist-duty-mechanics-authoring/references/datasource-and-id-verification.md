# 多源真值通道能力矩阵与 ID 校验规程

本页汇总 Phase 1–3 实测验证的数据源能力边界、`DutyDataGen.Lumina` 查询命令、FFLogs v2 筛选与回退规则、防误判/防串难度红线，以及未验证运行时 ID 的降级登记模板。

---

## 1. 四通道能力矩阵（实测口径）

图例：`✓` 可直接精确获取 ｜ `△` 部分可用/需桥接对齐 ｜ `✗` 结构性缺失

### 1.1 按副本类型覆盖率

| 通道 | 4 人练级迷宫 | 4 人满级迷宫 | 8 人普通讨伐 | 8 人普通团本 | 关键实测约束 |
|---|---|---|---|---|---|
| **本地 Lumina / sqpack**（国服） | ✓ 静态表/地形 | ✓ 静态表/地形 | ✓ 静态表/场地先验 | ✓ 静态表/场地先验 | **仅含 `ChineseSimplified`**（EN/JA 缺失）；**离线 LGB 无 `BattleNpc` 实例**，`BNpcBase` 无 `Action[]`，无法按 `TerritoryId` 枚举 Boss 技能 |
| **FFLogs v2 API**（CN/Global 同库） | ✗ 无独立 Zone | ✓ `Dungeons (Endgame)`（HW–DT 共 44 本，`diff=10`） | ✗ 无 Normal Zone | ✓ 含 `diff=100 Normal`（HW–DT 全排榜） | 无 2.0 ARR 资料片；练级本与普通讨伐仅偶发出现在混合上传的未排榜报告中 |
| **Wiki / 图文攻略** | △ 灰机/GE | △ 灰机/CGW/GE | ✓ 灰机/CGW/GE | ✓ 灰机/CGW/GE | 仅语义与译名，**无任何数字 ID**；NGA 重高难宏整合，不适合普通本自动化 |
| **开源参考：Cactbot / BMR** | △ 新本多、旧本稀疏 | ✓ 近年版本较好 | ✓ 主线讨伐覆盖高 | ✓ 当期及近几代全覆盖 | Cactbot（Apache-2.0）、BMR（BSD-3-Clause）；仅作交叉印证，需留意补丁滞后 |
| **真机 `combat-log-v1`** | ✓ 全真 | ✓ 全真 | ✓ 全真 | ✓ 全真 | 仓库 `ReplayInputLoader` 直读；唯一可稳定补齐 `MapEffect` 与无 Zone 讨伐本的本地通路 |

### 1.2 按关键字段能力矩阵

| 字段 | Lumina (国服) | FFLogs v2 API | Wiki / 攻略 | Cactbot / BMR | 说明 |
|---|---|---|---|---|---|
| **`ActionId`** | △ 查全量表（需先有 ID 或名） | ✓ `begincast`/`cast`/`damage` 的 `abilityGameID` | ✗ | ✓ | 必须至少有一个运行时/交叉源锚定，禁按攻略名盲搜选首条 |
| **几何（`CastType`/`EffectRange`/`XAxis`）** | ✓ 最权威 | ✗ | △ 定性 | ✓ BMR `AOEShape*` | 同名技能常分读条壳与真实判定两条；**不要盲信 Wiki 半场表述**（如 `d07smileton` `26447/26448` 实为 `30×5y`） |
| **`Omen`（预警贴图）** | ✓ `Omen.Path` / `PathAlly` | ✗ | ✗ | △ 隐含 | 扫到路径含 `trap`/`tower`（如 `638/639/640`）须重点核查是否为踩塔 |
| **`CastTime`** | ✓ `Cast100ms × 0.1s` | ✓ `begincast.duration` (ms) | ✗ | △ 近似 | `begincast` 不含坐标/HP；`cast`/`damage` 才含 `sourceResources`/`targetResources` |
| **机制语义** | △ `Status` 部分有中文描述 | ✗ | ✓ 核心优势 | ✓ | 内部机制 Buff（如 `2056/2193/2970`）`Name`/`Desc` 为空，不可因空忽略 |
| **`HeadmarkerId`** | ✗ | **✓ 实返 `headmarker.markerID`（十进制）** | ✗ | ✓ 含偏移逻辑 | FFLogs 将**被点名玩家放在 `sourceID`**、`targetID=-1`；部分副本存在 `firstHeadmarker` 偏移 |
| **`TetherId`** | ✗ | **✓ 实返 `tether.tetherID`（十进制）** | ✗ | ✓ | `CombatReplay.Core` 已补齐 `MarkerId`/`TetherId` 反序列化 |
| **`MapEffect`（`index/state`）** | ✗ | **✗ 实测 0 条 `mapeffect`** | ✗ | ✓ | 仅允许真机 `combat-log-v1` 或 Cactbot/BMR 交叉确证，**绝对不可推测** |
| **场地边界 / 碰撞** | ✓ `extract-deathwall-prior` / `extract-terrain` | △ 坐标包络（`x/y` 均 ×100，`y`→世界 `Z`） | △ 定性 | ✓ `ArenaBounds` | 悬空团本静态 `bgCol=0`（如 `m01nbiackcat`），须用坐标包络或实录覆核 |
| **多语言名（CN/EN/JA）** | △ 仅简体中文 | △ 随上传者客户端语言 | ✓ | ✓ Cactbot 自带 locale | 需 EN/JA 时用 XIVAPI v2（`v2.xivapi.com`，游戏数据归属 SE 条款）或 `game-dict.json` 桥接 |

> **FFLogs Status ID 偏移**：`applybuff`/`applydebuff` 的 `ability.guid` 对真实 `StatusId` 固定施加 **`+1000000`** 偏移（如 `1002763` → Status `2763`）。`collect-dossier.mjs` 已自动扣减。

---

## 2. `DutyDataGen.Lumina` 查询命令（精确已核实参数）

构建输出：`artifacts/bin/DutyDataGen.Lumina/AEAssist4.DutyDataGen.Lumina.dll`。

```powershell
# 批量按 ID 导出 Action 几何与 Omen（--game-dir 省略时自动探测或读 $env:FFXIV_GAME_DIR）
dotnet artifacts/bin/DutyDataGen.Lumina/AEAssist4.DutyDataGen.Lumina.dll dump-actions `
  --ids 26708,37658,37693 `
  --out artifacts/scratch/actions.json

# 按 ID 文件 / 段位 / 中文名筛选（同时传 --name-* 与 --id-min/--id-max 时为 AND 交集）
dotnet artifacts/bin/DutyDataGen.Lumina/AEAssist4.DutyDataGen.Lumina.dll dump-actions `
  --id-min 43060 --id-max 43500 `
  --limit 5000 `
  --out artifacts/scratch/zelenia-range.json

dotnet artifacts/bin/DutyDataGen.Lumina/AEAssist4.DutyDataGen.Lumina.dll dump-actions `
  --name-contains "二连尖甲,捕鼠" `
  --out artifacts/scratch/by-name.json

# 批量导出 Status 中文名、描述与可驱散标志
dotnet artifacts/bin/DutyDataGen.Lumina/AEAssist4.DutyDataGen.Lumina.dll dump-statuses `
  --ids 638,1255,2763,2764 `
  --out artifacts/scratch/statuses.json

# 场地先验与地形碰撞（这两个子命令须显式传 --game）
dotnet artifacts/bin/DutyDataGen.Lumina/AEAssist4.DutyDataGen.Lumina.dll extract-deathwall-prior `
  --game "<ffxiv-game-dir>" --territory <territoryId> --data data/packs/_official --out artifacts/scratch/prior.json
dotnet artifacts/bin/DutyDataGen.Lumina/AEAssist4.DutyDataGen.Lumina.dll extract-terrain `
  --game "<ffxiv-game-dir>" --territory <territoryId> --data data/packs/_official --out artifacts/scratch/terrain.json
```

> 支持的 `dump-actions` / `dump-statuses` 过滤参数：`--ids`、`--ids-file`、`--name-contains`、`--name-exact`、`--id-min`、`--id-max`、`--limit`（默认 `5000`）、`--game` / `--game-dir`、`--out`（省略时输出到 stdout）。

---

## 3. FFLogs v2 严格筛选与 archived 报告回退规程

`collect-dossier.mjs` 已内置以下防污染流程，人工排查 FFLogs 时须同样遵守：

1. **凭据隔离**：只通过 `--credentials <json>` 或环境变量 `FFLOGS_CLIENT_ID` / `FFLOGS_CLIENT_SECRET` 传入；**严禁**将凭据写入脚本、Dossier、证据文档、日志或提交。
2. **Zone/Encounter 匹配**：`cn.fflogs.com` 与 `www.fflogs.com` 共享同一报告库；先用英文名精确匹配 `worldData`（4 人满级本要求 `Dungeons (Endgame)` 且 `difficulty=10`，8 人普通团本要求排除 `Savage`/`Ultimate`/`Alliance`/`Trial`/`Dungeon` 且 `difficulty=100`）。
3. **严格过滤单场战斗**：`reportData.reports(zoneID:)` 会返回**整份混传报告里的全部 fights**（易混入无关副本）；拉取前必须同时校验：
   - `fight.encounterID === expectedEnc`
   - `fight.difficulty === expectedDiff`
   - `fight.kill === true`
   - `duration >= 45s`
4. **自动跳过 archived 报告**：老版本（如 6.0 EW `d07smileton`）排行首页常见 `"This report has been archived"` 错误；策略是先试 `characterRankings` 前数条，遇到 archived 立即跳过，若不足目标场数则自动回退 `reportData.reports(zoneID: ..., limit: 50)` 拉取近期未归档通关样本（`FETCHED_LIVE`）。
5. **坐标与偏移校验**：FFLogs 坐标与朝向均按 `×100` 存储（`y` 对应世界 `Z` 轴），提取后除以 `100` 用于核验 `ArenaBounds` 包络。

---

## 4. 试点沉淀的防误判与防串 ID 规则

| 风险类型 | 真实反例（源自 Phase 1–3） | 强制核验规则 |
|---|---|---|
| **同名多 ID（读条壳 vs 真实判定）** | `免疫反应` ×3、`锁刃敲打` ×3（仅一条有几何且无 Omen）、`神秘二分` ×2（一有一无 Omen）、`悲痛` ×3 | 必须同时核对 `CastType`、`EffectRange`、`XAxisModifier`、`OmenId` 与实录 `begincast/cast/damage` 次数；绝不按名称取首条 |
| **共享引擎辅助动作误删** | **`26708u`**：出现在 7.0 `m01nbiackcat`/`m1s`/`ex70a` 等多本中，Lumina 显示 `nameZh="" / castSec=0 / castType=1 / range=100 / actionCategory=4` | **怀疑旧 ID 为脏数据前必跑 `dump-actions`**；确认属 SE 共用隐形目标选择/直线分摊辅助动作后须保留 |
| **跨难度串 ID** | `m1s`（`0x4329u`, `37942–38038u`）混入 `m01nbiackcat`（`0x429Cu`, `37640–39703u`）；`ex72`（`0x47C6u`, `43166–43241u`）混入 `t04zelenia`（`0x47C3u`） | 动笔前先列出高难对应脚本的 `OID`/`AID`/`Icon`/`Tether` 黑名单；**相邻 ID 段仍可能混杂**（如 `43060–43500` 同含普通本与日文未译极神条目、`43064/43068` 双侧出现），每条新增 ID 必须独立举证 |
| **踩塔 Omen 误判为危险远离** | `t04zelenia` 的 `43066/43068/43106–43108` 使用 `Omen 638/639/640`（`hori_*trap_o1v`），`AutoHazardSensor` 未豁免 | 见到 `OmenPath` 含 `trap`/`tower` 或 `ER <= 4` 且伴随 `大爆炸`/全屏惩罚技能时，优先核查是否为 `TowerComponent` |
| **Wiki 几何表述失真** | `d07smileton` 的 `26447/26448`（左右腕分解炮）Wiki 称“半场刀”，Lumina 实测为 `CastType=12, ER=30, XAxis=10`（`30×5y`） | 几何尺寸一律以 Lumina + 实录命中坐标 / BMR 为准，不盲从 Wiki 定性描述 |
| **双计破格 / 双计事件** | `m01nbiackcat` 的 `37654`（裂纹脉冲）与 `38053`（权威砸地结算）同场各发 19 次、相差 `0.6s` | 多段同名动作须用时间戳与 `damage` 统计确认唯一权威结算 ID，防止耐久/计数翻倍 |
| **过度吞圈** | `m01nbiackcat` 的 `37642–37646`/`37649–37650`、`t04zelenia` 的 `43074/43092` 均带有效 `Omen` | 不需要定制时序/逻辑且 `AutoHazardSensor` 能准确追踪的技能，故意留出三桶 |
| **未知 `MapEffect` / 头标偏移** | `m01nbiackcat` 的 `Mouser` 16 格 `MapEffect`、`d07smileton` 传送带箭头、`t04zelenia` 玫瑰地板 | 无实录或可靠交叉证据时**禁止瞎填十六进制值**，改用可确证的 Action 追踪（如 `MouserTileComponent`）或诚实登记待实录 |

---

## 5. 未验证运行时 ID 降级登记模板

在 `artifacts/handoff/pilot-<dutyKey>-evidence.md` 中单独设立「待实机日志确认」小节，严禁在 `.cs` 脚本内留 `TODO` 或猜测占位常量：

```markdown
## 待实机日志确认（宁缺毋滥，未编造）

| 机制 / 阶段 | 缺失信号类型 | 当前降级策略 | 补齐所需证据 |
|---|---|---|---|
| `<机制名>` | `MapEffect` (`index/state`) | 用已验证 Action 事件追踪或暂不改场地 | 1 场真机 `combat-log-v1` 录制（含该阶段） |
| `<机制名>` | `HeadmarkerId` / `TetherId` | 暂留空（`0u`），不吞传感器默认行为 | `combat-log-v1` 或 FFLogs 报告核实 `markerID`/`tetherID` |
| `<机制名>` | 月环内径 / 持续时长 / 格心偏移 | 按保守几何并注明出处 | 实录玩家受击/安全坐标与结算时间戳 |
```
