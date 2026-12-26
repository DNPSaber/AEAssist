# UCoB (巴哈姆特绝境战 · The Unending Coil of Bahamut) 八位置时间轴主计划

- **Encounter**: `ucob` (`territoryId=733`, `encounterHash=de678a8424f30faf`, `lengthMs=1059000`, 7 phases: `p1`, `p1-end`, `p2`, `p2-end`, `p3`, `p4`, `p5`)
- **等级同步说明**: 游戏内为 **70 级同步**，L5 离线模拟以 100 级运行。超出 70 级的技能（如 `nascent_flash` Lv76、`dark_missionary` Lv76、`oblation` Lv82、`temperance` Lv80、`aquaveil` Lv86、`liturgy` Lv90、`neutral_sect` Lv80、`exaltation` Lv86、`celestial_intersection` Lv74、`macrocosmos` Lv90、`summon_seraph` Lv80、`protraction` Lv86、`expedient` Lv90、`holos` Lv76、`panhaima` Lv80、`krasis` Lv86、`philosophia` Lv100、`improvisation` Lv80、`magick_barrier` Lv86、`tempera_grassa` Lv88）已在 `.Note()` 中标注 `LvXX+`，全部致命 AOE 均另有 Lv70 可用团减兜底。
- **证据来源**:
  - FFLogs v2 本地缓存统计: `artifacts/pos-evidence/ucob.evidence.md` (**n=9**)
  - 主流攻略交叉核对: The Balance UCoB Guide、Icy Veins / Materia Raiding UCoB Guide、灰机 Wiki / NGA 巴哈姆特绝境战攻略

## 1. 伤害属性与机制核验

- **Physical**: `Plummet`(垂直下落)、`Death Sentence`(死刑)、`Bahamut's Claw`(巴哈姆特之爪)、`Ravensbeak`(凶鸟尖喙)、`Flatten`(夷为平地)、`Raven Dive`(凶鸟冲)、`Meteor Stream`(陨石流)、`Earth Shaker`(大地摇动)、`Twisting Dive`(旋风冲)。
  - `feint` (D1/D2)、`bulwark` (PLD)、`camouflage` (GNB) **严格仅**绑定 Physical 事件。
- **Magical**: 全部 `Fireball`/`Thermionic Beam`/`Calamitous Flame/Blaze`/`Gigaflare`/`Megaflare`/`Teraflare`/`Flare Breath`/`Tempest Wing` 与 **P5 全部技能**（`Morn Afah`、`Akh Morn`）。
  - `dark_missionary`、`heart_of_light`、`dark_mind`、`addle`、`magick_barrier` **严格仅**绑定 Magical 事件。
- **防击退**: P4 `p4_9906_1` (旋风冲 / Twisting Dive, FFLogs Anti-KB **78%**) 为全 8 位点派发 `util.anti_kb`。
- **无敌说明**: 严禁脚本无条件调用 `mit.self.{hallowed_ground,holmgang,superbolide,living_dead}`；仅在 `.Note()` 标注可选无敌（如 `p1-end_9909_1` 89%、`p5_9962_2` 100%、`p5_9962_3` 100%）。

## 2. 换T总表（`plan.DeclareOption("tank_swap", "自动换T (挑衅/退避)", "on", "on", "off")`）

| 阶段/事件 | 机制 | 类型 | 挑衅 | 退避 | 触发(相对Impact) | shirkOptional | FFLogs (P/S/Pair) | 说明 |
|---|---|---|---|---|---|---|---|---|
| `p1/p1_9897_1` | 死刑 #1 (Death Sentence #1) | `debuff-swap` | **ST** (`-2200ms`) | MT (`-200ms`) | Impact | `False` | `100%/50%/50%` | MT 吃死刑 #1；ST 读条中段挑衅(-2200ms)，MT 命中前退避(-200ms)。 |
| `p1/p1_9897_2` | 死刑 #2 (Death Sentence #2) | `debuff-swap` | **MT** (`-2200ms`) | ST (`-200ms`) | Impact | `False` | `100%/44%/44%` | ST 吃死刑 #2；MT 挑衅(-2200ms)，ST 退避(-200ms)。 |
| `p1/p1_9897_3` | 死刑 #3 (Death Sentence #3) | `debuff-swap` | **ST** (`-2500ms`) | MT (`-`) | Impact | `True` | `100%/22%/22%` | MT 吃死刑 #3；ST 挑衅(-2500ms)。MT 退避尚在 120s CD（至 ~144s），故标记 shirkOptional。 |
| `p2/p2_9910_1` | 凶鸟尖喙 (Ravensbeak) | `debuff-swap` | **MT** (`-2400ms`) | ST (`-200ms`) | Impact | `False` | `100%/56%/56%` | 凶鸟尖喙附加突刺耐性降低，接巴哈姆特之爪 5 连击；ST 承受尖喙后 MT 挑衅(-2400ms)、ST 退避(-200ms)。 |
| `p3/p3_9941_2` | 夷为平地 #2 (Flatten #2) | `buster-swap` | **ST** (`-2000ms`) | MT (`-200ms`) | Impact | `False` | `89%/33%/33%` | 进军后夷为平地 #2（接核爆吐息）；MT 承受后 ST 挑衅(-2000ms)、MT 退避(-200ms)。 |
| `p3/p3_9941_3` | 夷为平地 #3 (Flatten #3) | `buster-swap` | **MT** (`-2000ms`) | ST (`-200ms`) | Impact | `True` | `44%/33%/11%` | 黑炎后夷为平地 #3；可选换回 MT（ST 退避此时已就绪）。 |
| `p4/p4_9897_1` | 双体死刑 (Twin Death Sentence) | `cross-swap` | **ST** (`-2400ms`) | - (`-`) | Impact | `True` | `100%/0%/0%` | P4 双体同步死刑交叉换T：ST 挑衅双塔尼亚(-2400ms)，交叉换T无需退避。 |
| `p4/p4_9910_1` | 双体凶鸟尖喙 (Nael Ravensbeak) | `cross-swap` | **MT** (`-2300ms`) | - (`-`) | Impact | `True` | `100%/0%/0%` | P4 双体同步死刑交叉换T：MT 挑衅奈尔(-2300ms)，交叉换T无需退避。 |
| `p5/p5_9964_2` | 死亡轮回 #2 后换T (Post-Akh Morn #2 swap, anchored before Morn Afah #2) | `post-akh-morn-swap` | **ST** (`-8500ms`) | MT (`-6500ms`) | Impact | `False` | `78%/33%/33% (p5_9963_2); 44%/78%/33% (p5_9964_2)` | 切忌在死亡轮回连击期间换T！锚定在无尽顿悟 #2 命中前 8.5s/6.5s（AM#2 结束 ~4s 后）：ST 挑衅，MT 退避。 |

## 3. 核心错峰团减总表（兼容 `p1->p2` / `p2->p3` 捷径转移 CD）

| 技能 | CD | 位次 | 绑定事件 |
|---|---:|---|---|
| 雪仇 `reprisal` | 60s | **MT** | `p1_9900_1`, `p1_9900_2`, `p2_9917_1`, `p3_9942_1`, `p3_9942_3`, `p4_9914_1`, `p5_9964_1`, `p5_9964_3` |
| 雪仇 `reprisal` | 60s | **ST** | `p2_9925_1`, `p2-end_9939_1`, `p3_9942_2`, `p3_9942_4`, `p4_9917_1`, `p4_9961_1`, `p5_9964_2`, `p5_9964_4` |
| 坦克 90s 团减 | 90s | **MT** | `p1_9900_2`, `p2_9925_4`, `p3_9942_2`, `p4_9950_1`, `p4_9961_1`, `p5_9964_2` |
| 坦克 90s 团减 | 90s | **ST** | `p1_9900_1`, `p1-end_9912_1`, `p2-end_9939_1`, `p3_9912_1`, `p4_9914_1`, `p5_9964_1`, `p5_9964_4` |
| 牵制 `feint` (Physical) | 90s | **D1** | `p1_9896_1`, `p1_9897_3`, `p2_9910_1`, `p3_9941_3`, `p3_9941_4`, `p4_9897_1` |
| 牵制 `feint` (Physical) | 90s | **D2** | `p1_9897_1`, `p2_9909_1`, `p3_9941_2`, `p3_9946_1`, `p4_9910_1` |
| 远敏 90s 团减 (Lv56) | 90s | **D3** | `p1_9900_1`, `p1-end_9912_1`, `p2-end_9939_1`, `p3_9942_1`, `p3_9912_1`, `p4_9950_1`, `p4_9961_1`, `p5_9964_2` |
| 昏乱 `addle` (Magical) | 90s | **D4** | `p1_9900_2`, `p2_9925_4`, `p3_9942_1`, `p3_9942_3`, `p4_9914_1`, `p5_9964_1`, `p5_9964_4` |

## 4. 八位点覆盖策略

- **坦克 (`ai.war`/`ai.pld`/`ai.drk`/`ai.gnb`)**：同时包含 `MT` 与 `ST` 分支；换T脚本声明 `tank_swap` 选项并用具名 `private static` 回调触发 `util.provoke` / `ShirkOtherTank`；搭档支援显式传 `"cotank"`；DRK 保留 `.Poll(TryBlackestNight)`（MP>=3000）。
- **治疗 (`ai.whm`/`ai.ast`/`ai.sch`/`ai.sge`)**：同时包含 `H1` 与 `H2` 分支；单体 `mit.ally.*` 显式传 `"mt"` / `"st"`；保留 AST `DisableAutoHealAndStar` 与 SCH `mut.heal.off`。
- **近战 (`ai.mnk`/`ai.drg`/`ai.nin`/`ai.sam`/`ai.rpr`/`ai.vpr`)**：同时包含 `D1` 与 `D2` 错峰牵制（仅 Physical）；个人减伤仅绑定 AOE，严禁绑纯 `TankBuster`；NIN 保留避开结印 `.Poll(TryUseShadeShift)`；RPR `AutoArcaneCrest` 由 ACR 内置自动触发，脚本不再重复派发。
- **远敏 (`ai.bard`/`ai.mch`/`ai.dnc`)**：绑定 `D3`，含 90s 团减（Lv56）及各职业辅助减伤/增疗（DNC `AutoImprovisation` 由 ACR 内置自动触发，脚本不再重复派发）。
- **法系 (`ai.blm`/`ai.smn`/`ai.rdm`/`ai.pct`)**：绑定 `D4`，含 90s `addle`（BLM/SMN 保留 P3 `Gigaflare` 目标可选中检查）及 AOE 个人护盾/魔法减伤。
- **爆发窗**：完整保留各职业原有 `AllowBurstWindow` 与 `HoldBurstWindow`。
