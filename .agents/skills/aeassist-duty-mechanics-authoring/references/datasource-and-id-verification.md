# 多源真值通道能力矩阵与 ID 校验规程

本页汇总数据源能力边界、`DutyDataGen.Lumina` 查询命令、FFLogs v2 筛选与回退规则、防误判/防串难度红线，以及未验证运行时 ID 的降级登记模板。

---

## 1. 四通道能力矩阵

图例：`✓` 可直接精确获取 ｜ `△` 部分可用/需桥接对齐 ｜ `✗` 结构性缺失

### 1.1 按副本类型覆盖率

| 通道 | 4 人练级迷宫 | 4 人满级迷宫 | 8 人普通讨伐 | 8 人普通团本 | 关键约束 |
|---|---|---|---|---|---|
| **本地 Lumina / sqpack**（国服） | ✓ 静态表/地形 | ✓ 静态表/地形 | ✓ 静态表/场地先验 | ✓ 静态表/场地先验 | 国服客户端仅含 `ChineseSimplified`；离线 LGB 无 `BattleNpc` 实例，`BNpcBase` 无 `Action[]`，无法按 `TerritoryId` 枚举 Boss 技能 |
| **FFLogs v2 API**（CN/Global 同库） | ✗ 无独立 Zone | ✓ `Dungeons (Endgame)`（`diff=10`） | ✗ 无 Normal Zone | ✓ 含 `diff=100 Normal` | 无 2.0 ARR 资料片；练级本与普通讨伐仅偶发出现在混合上传的未排榜报告中 |
| **Wiki / 图文攻略** | △ | △ | ✓ | ✓ | 仅语义与译名，**无数字 ID** |
| **开源参考（Cactbot / BMR）** | △ 新本多、旧本稀疏 | ✓ 近年版本较全 | ✓ 主线讨伐覆盖高 | ✓ 当期及近几代全覆盖 | 仅作交叉印证，需核对版本与补丁差异 |
| **真机 `combat-log-v1`** | ✓ 全真 | ✓ 全真 | ✓ 全真 | ✓ 全真 | 仓库 `ReplayInputLoader` 直读；可稳定获取 `MapEffect` 与无 FFLogs Zone 副本的全量事件 |

### 1.2 按关键字段能力矩阵

| 字段 | Lumina (国服) | FFLogs v2 API | Wiki / 攻略 | Cactbot / BMR | 说明 |
|---|---|---|---|---|---|
| **`ActionId`** | △ 查全量表（需先有 ID 或名） | ✓ `begincast`/`cast`/`damage` 的 `abilityGameID` | ✗ | ✓ | 必须至少有一个运行时/交叉源锚定，禁按攻略名盲搜选首条 |
| **几何（`CastType`/`EffectRange`/`XAxis`）** | ✓ 最权威 | ✗ | △ 定性 | ✓ `AOEShape*` | 同名技能常分读条壳与真实判定两条；以 Lumina 与实录坐标为准，不盲信 Wiki 定性表述 |
| **`Omen`（预警贴图）** | ✓ `Omen.Path` / `PathAlly` | ✗ | ✗ | △ 隐含 | 扫到路径含 `trap`/`tower`（如 `558/638/639/640`）须核查是否为踩塔 |
| **`CastTime`** | ✓ `Cast100ms × 0.1s` | ✓ `begincast.duration` (ms) | ✗ | △ 近似 | `begincast` 不含坐标/HP；`cast`/`damage` 含 `sourceResources`/`targetResources` |
| **机制语义** | △ `Status` 部分有中文描述 | ✗ | ✓ 核心优势 | ✓ | 内部机制 Buff（如 `2056/2193/2970`）`Name`/`Desc` 为空，不可因空忽略 |
| **`HeadmarkerId`** | ✗ | ✓ `headmarker.markerID`（十进制） | ✗ | ✓ 含偏移逻辑 | FFLogs 将**被点名玩家放在 `sourceID`**、`targetID=-1`；部分副本存在 `firstHeadmarker` 偏移 |
| **`TetherId`** | ✗ | ✓ `tether.tetherID`（十进制） | ✗ | ✓ | `CombatReplay.Core` 支持 `MarkerId`/`TetherId` 反序列化 |
| **`MapEffect`（`index/state`）** | ✗ | ✗ 不记录 `mapeffect` | ✗ | ✓ | 仅允许真机 `combat-log-v1` 或可靠交叉源确证，**不可推测** |
| **场地边界 / 碰撞** | ✓ `extract-deathwall-prior` / `extract-terrain` | △ 坐标包络（`x/y` 均 ×100，`y`→世界 `Z`） | △ 定性 | ✓ `ArenaBounds` | 悬空场地静态 `bgCol=0` 时，须用坐标包络或实录覆核 |
| **多语言名（CN/EN/JA）** | △ 仅简体中文 | △ 随上传者客户端语言 | ✓ | ✓ 自带 locale | 需 EN/JA 时用 XIVAPI v2（`v2.xivapi.com`）或 `game-dict.json` 桥接 |

> **FFLogs Status ID 偏移**：`applybuff`/`applydebuff` 的 `ability.guid` 对真实 `StatusId` 固定施加 **`+1000000`** 偏移（如 `1002763` → Status `2763`）。`collect-dossier.mjs` 自动扣减。

---

## 2. `DutyDataGen.Lumina` 查询命令

构建输出：`artifacts/bin/DutyDataGen.Lumina/AEAssist4.DutyDataGen.Lumina.dll`。

```powershell
# 批量按 ID 导出 Action 几何与 Omen（--game-dir 省略时自动探测或读 $env:FFXIV_GAME_DIR）
dotnet artifacts/bin/DutyDataGen.Lumina/AEAssist4.DutyDataGen.Lumina.dll dump-actions `
  --ids <id1,id2,...> `
  --out artifacts/scratch/actions.json

# 按 ID 段位或中文名筛选（同时传 --name-* 与 --id-min/--id-max 时为 AND 交集）
dotnet artifacts/bin/DutyDataGen.Lumina/AEAssist4.DutyDataGen.Lumina.dll dump-actions `
  --id-min <min> --id-max <max> `
  --limit 5000 `
  --out artifacts/scratch/range.json

dotnet artifacts/bin/DutyDataGen.Lumina/AEAssist4.DutyDataGen.Lumina.dll dump-actions `
  --name-contains "<名1>,<名2>" `
  --out artifacts/scratch/by-name.json

# 批量导出 Status 中文名、描述与可驱散标志
dotnet artifacts/bin/DutyDataGen.Lumina/AEAssist4.DutyDataGen.Lumina.dll dump-statuses `
  --ids <id1,id2,...> `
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

`collect-dossier.mjs` 内置以下防污染流程，人工排查 FFLogs 时须同样遵守：

1. **凭据隔离**：只通过 `--credentials <json>` 或环境变量 `FFLOGS_CLIENT_ID` / `FFLOGS_CLIENT_SECRET` 传入；**严禁**将凭据写入脚本、Dossier、证据文档、日志或提交。
2. **Zone/Encounter 匹配**：`cn.fflogs.com` 与 `www.fflogs.com` 共享同一报告库；先用英文名精确匹配 `worldData`（4 人满级本要求 `Dungeons (Endgame)` 且 `difficulty=10`，8 人普通团本要求排除 `Savage`/`Ultimate`/`Alliance`/`Trial`/`Dungeon` 且 `difficulty=100`）。
3. **严格过滤单场战斗**：`reportData.reports(zoneID:)` 会返回整份混传报告里的全部 fights；拉取前必须同时校验：
   - `fight.encounterID === expectedEnc`
   - `fight.difficulty === expectedDiff`
   - `fight.kill === true`
   - `duration >= 45s`
4. **自动跳过 archived 报告**：老版本排行首页常见 `"This report has been archived"` 错误；先试 `characterRankings` 前数条，遇到 archived 立即跳过，若不足目标场数则自动回退 `reportData.reports(zoneID: ..., limit: 50)` 拉取近期未归档通关样本。
5. **坐标与偏移校验**：FFLogs 坐标与朝向均按 `×100` 存储（`y` 对应世界 `Z` 轴），提取后除以 `100` 用于核验 `ArenaBounds` 包络。

---

## 4. 防误判与防串 ID 强制规则

| 风险类型 | 典型特征 | 强制核验规则 |
|---|---|---|
| **同名多 ID（读条壳 vs 真实判定）** | 同名技能有 2–3 条记录，仅其中一条带有效几何或无 Omen | 必须同时核对 `CastType`、`EffectRange`、`XAxisModifier`、`OmenId` 与实录 `begincast/cast/damage` 次数；绝不按名称取首条 |
| **共享引擎辅助动作误删** | 如 `26708u`（`nameZh="" / castSec=0 / castType=1 / range=100 / actionCategory=4`）跨多本复用 | 怀疑旧 ID 为脏数据前必跑 `dump-actions`；确认属共用隐形目标选择/直线分摊辅助动作后须保留 |
| **跨难度串 ID** | 普通本与零式/极神存在不同 `OID`/`ActionId`/`Icon`/`Tether`，且相邻 ID 段可能混杂不同难度条目 | 动笔前先列出高难对应脚本的 ID 黑名单；每条新增 ID 必须独立举证 |
| **踩塔 Omen 辨识** | `OmenPath` 含 `trap`/`tower`（如 `558/638/639/640`）或 `ER <= 4` 且伴随全屏惩罚技能 | `AutoHazardSensor` 豁免这些 Omen 不作避让圆，需主动踩塔时须显式建模 `TowerComponent` |
| **攻略定性几何失真** | 攻略称“半场刀”而实际为窄矩形（如 `30×5y`） | 几何尺寸一律以 Lumina + 实录命中坐标 / 交叉源为准 |
| **多段结算双计** | 预告脉冲与权威结算同场成对触发、间隔不足 1 秒 | 多段同名动作须用时间戳与 `damage` 统计确认唯一权威结算 ID，防止耐久/计数翻倍 |
| **过度吞圈** | 技能带有效 `Omen` 且无特殊时序/交互逻辑 | 故意留出三桶，交由 `AutoHazardSensor` 自动跟踪 |
| **未知 `MapEffect` / 头标偏移** | 地板机关状态码或动态头标偏移缺少实录证据 | 禁止猜测十六进制值；改用可确证的 Action 追踪或登记待实录 |

---

## 5. 未验证运行时 ID 降级登记模板

在 `artifacts/handoff/<dutyKey>-evidence.md` 中单独设立「待实机日志确认」小节，严禁在 `.cs` 脚本内留 `TODO` 或猜测占位常量：

```markdown
## 待实机日志确认（宁缺毋滥，未编造）

| 机制 / 阶段 | 缺失信号类型 | 当前降级策略 | 补齐所需证据 |
|---|---|---|---|
| `<机制名>` | `MapEffect` (`index/state`) | 用已验证 Action 事件追踪或暂不改场地 | 1 场真机 `combat-log-v1` 录制（含该阶段） |
| `<机制名>` | `HeadmarkerId` / `TetherId` | 暂留空（`0u`），不吞传感器默认行为 | `combat-log-v1` 或 FFLogs 报告核实 `markerID`/`tetherID` |
| `<机制名>` | 月环内径 / 持续时长 / 格心偏移 | 按保守几何并注明出处 | 实录玩家受击/安全坐标与结算时间戳 |
```
