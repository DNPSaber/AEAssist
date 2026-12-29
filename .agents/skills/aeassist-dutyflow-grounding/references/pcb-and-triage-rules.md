# FFXIV 静态碰撞格式、DutyFlow 贴地语义与例外判定规则

配合 [../SKILL.md](../SKILL.md) 使用，浓缩自实测 FFXIV `sqpack` 解析规范与 `AEAssist4.DutyFlow` / `AEAssist4.DutyDataGen.Lumina` 源码约束。

## 1. 路径剥离约定（`TerritoryType.Bg`）

给定 `TerritoryType.Bg`（例如 `ex3/01_nvt_n4/dun/n4d3/level/n4d3`）：

| 派生路径 | 剥离规则 | 典型内容 | 备注 |
|---|---|---|---|
| `levelDir` | 剥离末段（`/n4d3`） | `bg/{levelDir}/{bg,planmap,planevent,planlive}.lgb` | 76/76 亲信副本均存在 |
| `zoneDir` | 剥离末两段（`/level/n4d3`） | `bg/{zoneDir}/collision/list.pcb`、`tr*.pcb`、`bgplate/terrain.tera` | **不在** `levelDir` 下；少数纯 LGB/SGB 副本（如 `d05origenics`、`t_x6fa_1200`）缺失 `list.pcb` 与 `terrain.tera` |

## 2. 静态碰撞二进制格式要点

### 2.1 `collision/list.pcb` + Resource PCB（`tr*.pcb` / `.pcb`）

- **`list.pcb`**：固定 32B 头（`EntryCount` + `WorldBounds` + `Padding`）+ `N × 32B` 条目（`Id` -> `tr{Id:D4}.pcb`）。`trilist.pcb` 仅作可选回退。
- **Resource PCB 头（`0x18` = 24B）**：`Magic=0`、`Version=1`、`TotalNodes`、`TotalPolys`、8B 保留；BVH 根节点自 `0x18` 开始。
- **内部 BVH 节点（`Magic != 0`，`0x30`B）**：`+0x00 LeftChildOffset`、`+0x04 RightChildOffset`（均为相对本节点起点的字节偏移）、`+0x08 Bounds[6]`。
- **叶节点（`Magic == 0`，`0x28`B 头）**：`+0x20 u16 NumVertsI16`、`+0x22 u16 NumPolys`、`+0x24 u16 NumVertsF32`。数据区依次为：
  1. `NumVertsF32 × 12B`：`float3` 原始顶点（索引 `0 .. NumVertsF32-1`）；
  2. `NumVertsI16 × 6B`：`uint16[3]` 量化顶点（索引自 `NumVertsF32` 起），反量化公式 `min + (max - min) * (q / 65535f)`；
  3. `NumPolys × 12B`：`u8 i0, i1, i2, pad` + `u32 MaterialFlags` + `u32 Unknown`。
  - 叶节点末尾至 `endLimit` 之间可能存在 4–22B 零填充，不得视为错位。
- **法线与绕序**：默认 `(i0, i1, i2)` 的 `Cross(B - A, C - A)` 得到 `+Y` 朝上地面法线；须在世界空间重算法线，且当变换矩阵 `world.GetDeterminant() < 0` 时交换 `(B, C)` 翻转绕序。

### 2.2 LGB、递归 SGB 与 `CollisionBox`

- **SRT 矩阵顺序**（行主序 `System.Numerics.Matrix4x4`）：
  `local = Scale * RotX * RotY * RotZ * Translation; world = local * parentWorld;`
- **`BGInstanceObject.ModelCollisionType`**：
  - `None (0)`：纯视觉模型，跳过；
  - `Replace (1)`：读取 `CollisionAssetPath` `.pcb` 并按 `world` 变换；
  - `Box (2)`：`CollisionAssetPath` 恒空，使用模型包围盒。
- **`SharedGroupInstanceObject`**：递归遍历 `LayerGroups -> Layers -> InstanceObjects`（带环检测与最大深度 4）。结合 `IsCollisionControllableWithoutEObj` 与窄资产名特征（如 `door`/`gate`/`seal`/`lift`/`elev`/`_dor`）标记动态 SGB，避免运行期开关门/顶棚遮蔽静态地面或误触发贴墙。
- **`CollisionBoxInstanceObject`**：
  - Lumina 中的 `CollisionAssetPath` 为损坏脏数据，**忽略**；
  - 仅使用 `PushPlayerOut != 0` 的碰撞体（`Box`/`Cylinder`/`Sphere`/`Board`/`BoardBothSides`），并区分宽大静态水平地板 Box（如黎明之血副本 `d05origenics` 无 `list.pcb` 时，用 `Scale.X>=8 && Scale.Z>=8 && Scale.Y<=2.5` 物化顶面可走三角面）。

### 2.3 `bgplate/terrain.tera`

- `0x34`（52B）头 + `PlateCount × 4B`（`int16 x, int16 z` 网格坐标）。地形碰撞实际已烘焙进 `collision/tr*.pcb`，`terrain.tera` 仅作完整性校验与元信息记录。

## 3. 审计核心参数（`SpatialCollisionWorld`）

| 常量 | 值 | 用途 |
|---|---|---|
| `DefaultCellSize` | `4.0f` | 二维 XZ 均匀网格单元大小 |
| `WalkableNormalMinY` | `0.65f` | 可走坡度下限（约 49.5°） |
| `CeilingNormalMaxY` | `-0.50f` | 顶棚法线判定（忽略动态 SGB 顶棚） |
| `VerticalToleranceYalms` | `0.50f` | 垂直贴地误差容差 |
| `MinHeadroomYalms` | `1.65f` | 站立净空高度要求 |
| `WallClipRadiusYalms` | `0.70f` | 胶囊贴墙探针半径（对齐 Recast/Navex 侵蚀边距） |
| `LowClearanceRadiusYalms` | `0.90f` | 低净空预警半径 |
| `MaxSmallHorizontalFixRadius` | `3.0f` | 小幅水平避墙/回网最大偏移 |
| `VerticalSearchWindowYalms` | `14.0f` | 多层楼垂向候选搜索窗 |

## 4. `flow.json` 坐标语义与运行时门限

| 字段 / 节点类型 | 贴地与修改规则 |
|---|---|
| `PullAnchor` / `Wait` | `position` 与 `waypoints[]` 均须严格贴合可行走地面 |
| `BossArena` | `position` 贴地且**必须**留在 `arenaBounds` 内（`ArenaContainmentEpsilonYalms = 0.05f`）；不自动水平移动 `arenaBounds.center` / `vertices[]` |
| `Interactable` | `Chest`/`Lever`/`Door`/`Generic`/`Npc` 等可能位于台座或物体内部，禁止盲目水平推离交互物；`Lift`/`Portal` 的 `expectedDestination` 须严格贴合落点（`Lift` 高度容差 `1.2f`） |
| `Transition` / `Shortcut` | 跳过跨节点 `SEGMENT_DISCONTINUITY`；`bypassNavmesh=true` 且 `directMoveDurationSec>0` 的跳落/过图段允许位于触发体或落差边缘；仅 `expectedDestination` 适合垂向贴地 |
| `Script` | 视脚本语义核查，若靠近可交互门/开关则保持人工复核 |

关键运行时与校验阈值：
- `MacroNavexController`：`SameFloorSnapHalfExtents=(3,4,3)`、`MaxArrivalHeightDeltaYalms=5.0f`、`MaxWaypointHeightDeltaYalms=3.0f`、`MaxConnectedSlopeHeightDeltaYalms=25.0f`
- `DutyFlowEngine`：`LiftDestinationHeightToleranceYalms=1.2f`、`CrossFloorDeltaYalms=15.0f`、`WalkThroughTransitionToleranceYalms=0.5f`
- `DutyFlowValidator`：`DF_VERTICAL_WALL_STEP`（`horiz < 5y && |dY| > 5y`）、`DF_LARGE_ELEVATION_STEP`（`15/25/35y` 档位）、`DF_BOSS_POS_OUTSIDE_ARENA`（`0.05y`）

## 5. 异常分级与白名单例外判定

- **`HighConfidenceVertical`**：静态非水面、非动态 SGB 地面，垂向偏差 `> 0.50y`，满足净空、相邻节点 `Y` 连续性与非坡道/桥梁中点守卫。
- **`HighConfidenceSmallHorizontal`**：贴墙或小幅离网，可在 `<= 3.0y` 内经无墙 LOS 校验回到安全可走面；排除 `Lift`/`Portal`/`Transition`/`Shortcut`/动态 SGB/水面。
- **`NeedsManualReview`（必须逐项核验）**：
  - **水面与涉水材质**（如 `0x380D`、`0x2380D`）：确认是涉水站立面还是浅水/深水表面，勿盲吸；
  - **高位特殊材质标志**（如 `0x2002400`、`0x3813`）或与前后节点 `Y` 冲突的远距命中；
  - **坡道/浮桥/云岛中点**：若原始 `Y` 恰好落在前后节点之间（bracketed），可能是斜坡或特殊航点，需核对周边真实斜面；
  - **动态 SGB 门/开关/升降梯**与 `InsidePushOutBox`（柱子/拉杆/机关书本等交互点）；
  - **悬崖跳落与 `Transition` 触发体**：保留触发点位，仅修复明显错位且无支撑的落地 `expectedDestination`。
