# 究极神兵绝境战 (UWU) · 八位置总计划

- **Encounter Hash**: `7829759fb3377dcc`
- **数据来源**: 40 份国服 FFLogs v2 实测日志 ([uwu.evidence.md](../../../../artifacts/pos-evidence/uwu.evidence.md)) + The Balance / LPDU / Icy Veins + NGA / 灰机Wiki
- **70 级同步说明**: 游戏内为 70 级同步（L5 以 100 级模拟）；高于 70 级的技能命令已在各脚本 `.Note()` 标注 `(LvXX+)` 或降级映射。
- **P8 三蛮神乱序池隔离**:
  - `MT` 雪仇仅绑 `p8-wind_11093_1`；`ST` 雪仇仅绑 `p8-fire_11102_1`（无重叠、无 L3 乱序冲突）。
  - `ST` 90s 团减仅绑 `p8-wind_11093_1`；`ST` 骑士武装戍卫仅绑 `p8-fire_11102_1`。
  - 单槽位 `D4` 昏乱与 `AST` 大宇宙沿用单调 `rouletteMitUsed` 标志，确保首轮蛮神触发一次。
- **无敌策略**: 所有脚本严禁无条件 `UseCommand` 调用无敌技能；可选无敌时机（如 P2 烈焰焚烧、P5/P6 追踪射线）仅在 `.Note()` 中注明。

## 换T 计划（全部受 `tank_swap` 选项控制，默认 `on`）

| 阶段 / 事件 | 技能 | 方向 | 挑衅者 | 退避者 | Anchor / leadMs | shirkOptional | FFLogs 实测 (P/S/Pair) |
|---|---|---|---|---|---|---|---|
| `p2` / `p2_11094_2` | 烈焰焚烧 #2（火神顺劈死刑） | tank-swap | `ST` | `MT` | Impact P-2500ms / S-1500ms | `False` | 90%/40%/32% |
| `p3` / `p3_11106_2` | 碎岩 #2（泰坦二轮物理死刑连击） | tank-swap | `MT` | `ST` | Impact P-2500ms / S-1500ms | `False` | 47%/24%/18% |
| `p5` / `p5_11129_1` | 吸附式以太炸弹 #1（开场二仇控制） | provoke-only-swap | `ST` | `-` | Impact P-1500ms | `True` | 48%/5%/0% |
| `p5` / `p5_11129_2` | 吸附式以太炸弹 #2（一运后必换T） | tank-swap | `MT` | `ST` | Impact P-2500ms / S-1500ms | `False` | 98%/68%/65% |
| `p6` / `p6_11131_1` | 追踪射线（二运收尾换T） | tank-swap | `ST` | `MT` | Impact P-3500ms / S-2500ms | `False` | 70%/42%/38% |

## 防击退窗口 (`util.anti_kb`, 120s CD)

- `p2_11095_1` 火神爆裂 (Vulcan Burst): `leadMs=2500`, FFLogs 62%
- `p7_11144_1` 以太波动 (Aetheric Boom): `leadMs=2500`, FFLogs 78%

## 错峰团减总览

- **Reprisal (60s)**:
  - `MT`: `p1_11074_1, p1_11093_1, p2_11102_2, p3_11288_1, p5_11143_1, p5_11092_1, p7_11101_1, p8-wind_11093_1`
  - `ST`: `p1_11092_1, p2_11102_1, p3_11152_1, p3_11288_2, p5_11130_1, p6_11143_1, p8-fire_11102_1`
- **Tank 90s Party Mit**:
  - `MT`: `p1_11074_1, p2_11102_1, p3_11288_1, p4_11147_1, p5_11092_1, p7_11147_1`
  - `ST`: `p1_11093_1, p2_11102_2, p3_11110_1, p5_11143_1, p6_11143_1, p8-wind_11093_1`
- **Feint (90s, Physical ONLY)**:
  - `D1`: `p1_11088_1, p3_11106_1`
  - `D2`: `p1_11088_2, p3_11106_2`
- **Ranged 90s (`D3`)**: `p1_11074_1, p2_11102_1, p3_11288_1, p4_11147_1, p5_11092_1, p7_11145_1`
- **Addle (`D4`, Magical ONLY)**: `p1_11074_1, p2_11102_1, p3_11288_1, p5_11143_1, p6_11143_1` + P8 首轮蛮神 (`rouletteMitUsed`)

## 逐阶段 8 位置矩阵（摘要）

完整事件级机器可读矩阵见 [uwu.pos-plan.json](uwu.pos-plan.json)。

| 阶段 | 事件 | 伤害/等级 | MT | ST | H1 | H2 | D1 | D2 | D3 | D4 |
|---|---|---|---|---|---|---|---|---|---|---|
| `p1` | `p1_11074_1` 寒风之歌 | Magical/Lethal | reprisal, party90s | - | plenary/collective_unconscious | sacred_soil/kerachole | - | - | ranged90s | addle(Magical), blm:manaward(AoE), smn:radiant_aegis(AoE) |
| `p1` | `p1_11088_1` 下行突风 | Physical/Medium | self-mit | ally(cotank) | - | - | feint(Physical) | - | - | - |
| `p1` | `p1_11077_1` 气旋 | Magical/High | self-mit | ally(cotank) | ally(mt) | ally(mt) | - | - | - | - |
| `p1` | `p1_11077_2` 气旋 | Magical/High | self-mit | ally(cotank) | - | - | - | - | - | - |
| `p1` | `p1_11092_1` 寒风之啸 | Magical/High | - | reprisal | temperance/neutral_sect | seraph/holos | - | - | dnc:curing_waltz | - |
| `p1` | `p1_11080_1` 烈风刃 | Magical/High | pld:passage_of_arms | - | whm:liturgy, ast:macrocosmos | expedient/panhaima | - | - | - | - |
| `p1` | `p1_11093_1` 大气爆发 | Magical/Lethal | reprisal | party90s, pld:passage_of_arms | plenary/collective_unconscious | sacred_soil/kerachole | - | - | minne/dismantle/improvisation | magick_barrier/tempera_grassa, smn:radiant_aegis(AoE) |
| `p1` | `p1_11083_1` 寒风之歌 | Magical/High | - | - | - | sge:philosophia | - | - | - | - |
| `p1` | `p1_11088_2` 下行突风 | Physical/High | self-mit | ally(cotank) | - | - | - | feint(Physical) | - | - |
| `p2` | `p2_11102_1` 地狱之火炎 | Magical/High | party90s | reprisal | - | sacred_soil/kerachole | - | - | ranged90s | addle(Magical) |
| `p2` | `p2_11095_1` 火神爆裂 | Magical/Medium | util.anti_kb | util.anti_kb | util.anti_kb | util.anti_kb | util.anti_kb | util.anti_kb | util.anti_kb | util.anti_kb |
| `p2` | `p2_11094_1` 烈焰焚烧 | Magical/High | self-mit | ally(cotank) | ally(mt) | ally(mt) | - | - | - | - |
| `p2` | `p2_11094_2` 烈焰焚烧 | Magical/High | ShirkOtherTank(tank_swap), ally(cotank) | util.provoke(tank_swap), self-mit | - | - | - | - | - | - |
| `p2` | `p2_11289_1` 火狱之锁 | Magical/Low | ally(cotank) | self-mit | - | - | - | - | - | - |
| `p2` | `p2_11096_1` 火狱之炎 | Magical/Medium | - | - | - | - | - | - | dnc:curing_waltz | - |
| `p2` | `p2_11102_2` 地狱之火炎 | Magical/Lethal | reprisal | party90s | plenary/collective_unconscious | sacred_soil/kerachole | - | - | - | blm:manaward(AoE), smn:radiant_aegis(AoE) |
| `p2` | `p2_11099_2` 灼热咆哮 | Magical/Low | ally(cotank) | self-mit | - | - | - | - | - | - |
| `p2` | `p2_11099_3` 灼热咆哮 | Magical/Low | ally(cotank) | self-mit | - | - | - | - | - | - |
| `p3` | `p3_11152_1` 大地之怒 | Magical/Lethal | pld:passage_of_arms | reprisal | temperance/neutral_sect | seraph/holos | - | - | minne/dismantle/improvisation | magick_barrier/tempera_grassa |
| `p3` | `p3_11106_1` 碎岩 | Physical/Medium | self-mit | ally(cotank) | - | - | feint(Physical) | - | - | - |
| `p3` | `p3_11107_1` 山崩 | Physical/Lethal | self-mit | ally(cotank) | ally(mt) | ally(mt) | - | - | - | - |
| `p3` | `p3_11111_1` 大怒震 | Magical/Medium | - | - | - | sacred_soil/kerachole | - | - | - | - |
| `p3` | `p3_11288_1` 怒震 | Magical/Medium | reprisal, party90s | - | plenary/collective_unconscious, whm:liturgy, ast:macrocosmos | expedient/panhaima | - | - | ranged90s | addle(Magical), smn:radiant_aegis(AoE) |
| `p3` | `p3_11110_1` 大地粉碎 | Magical/Medium | - | party90s, pld:passage_of_arms | - | - | - | - | - | - |
| `p3` | `p3_11288_2` 怒震 | Magical/Low | - | reprisal | - | sacred_soil/kerachole, sge:philosophia | - | - | - | - |
| `p3` | `p3_11106_2` 碎岩 | Physical/Medium | util.provoke(tank_swap), self-mit | ShirkOtherTank(tank_swap), ally(cotank) | - | - | - | feint(Physical) | - | - |
| `p3` | `p3_11107_2` 山崩 | Physical/Lethal | self-mit | ally(cotank) | ally(mt) | ally(mt) | - | - | - | - |
| `p3` | `p3_11106_3` 碎岩 | Physical/High | self-mit | ally(cotank) | - | - | - | - | - | - |
| `p4` | `p4_11147_1` 究极 | Magical/Lethal | party90s, pld:passage_of_arms | - | plenary/collective_unconscious, temperance/neutral_sect | sacred_soil/kerachole, seraph/holos | - | - | ranged90s | magick_barrier/tempera_grassa, blm:manaward(AoE), smn:radiant_aegis(AoE) |
| `p5` | `p5_11143_1` 魔导核爆 | Magical/High | reprisal | party90s | - | sacred_soil/kerachole, expedient/panhaima | - | - | minne/dismantle/improvisation | addle(Magical) |
| `p5` | `p5_11129_1` 吸附式以太炸弹 | Magical/High | ally(cotank) | util.provoke(tank_swap), self-mit | - | - | - | - | - | - |
| `p5` | `p5_11131_1` 追踪射线 | Magical/Lethal | self-mit | ally(cotank) | ally(mt) | ally(mt) | - | - | - | - |
| `p5` | `p5_11130_1` 引爆吸附式炸弹 | Magical/Medium | - | reprisal | - | - | - | - | dnc:curing_waltz | - |
| `p5` | `p5_11289_1` 火狱之锁 | Magical/Low | ally(cotank) | self-mit | - | - | - | - | - | - |
| `p5` | `p5_11129_2` 吸附式以太炸弹 | Magical/High | util.provoke(tank_swap), self-mit | ShirkOtherTank(tank_swap), ally(cotank) | ally(mt) | ally(mt) | - | - | - | - |
| `p5` | `p5_11092_1` 寒风之啸 | Magical/Lethal | reprisal, party90s | pld:passage_of_arms | plenary/collective_unconscious | sacred_soil/kerachole | - | - | ranged90s | smn:radiant_aegis(AoE) |
| `p5` | `p5_11131_2` 追踪射线 | Magical/Lethal | ally(cotank) | self-mit | - | - | - | - | - | - |
| `p5` | `p5_11130_2` 引爆吸附式炸弹 | Magical/Lethal | ally(cotank) | self-mit | - | - | - | - | - | - |
| `p6` | `p6_11137_1` 以太炸弹 | Magical/High | - | - | - | - | - | - | dnc:curing_waltz | - |
| `p6` | `p6_11137_2` 以太炸弹 | Magical/High | self-mit | ally(cotank) | - | - | - | - | - | - |
| `p6` | `p6_11137_3` 以太炸弹 | Magical/High | self-mit | ally(cotank) | - | - | - | - | - | - |
| `p6` | `p6_11143_1` 魔导核爆 | Magical/High | - | reprisal, party90s | - | sacred_soil/kerachole, sge:philosophia | - | - | - | addle(Magical) |
| `p6` | `p6_11081_2` 中高压 | Magical/Medium | self-mit | ally(cotank) | - | - | - | - | - | - |
| `p6` | `p6_11131_1` 追踪射线 | Magical/Low | ShirkOtherTank(tank_swap), ally(cotank) | util.provoke(tank_swap), self-mit | - | - | - | - | - | - |
| `p7` | `p7_11081_1` 中高压 | Magical/Low | ally(cotank) | self-mit | - | - | - | - | - | - |
| `p7` | `p7_11101_1` 烈焰碎击 | Magical/High | reprisal | - | plenary/collective_unconscious | - | - | - | - | - |
| `p7` | `p7_11075_1` 羽枪 | Magical/High | ally(cotank) | self-mit | ally(st) | ally(st) | - | - | - | - |
| `p7` | `p7_11147_1` 究极 | Magical/Lethal | party90s | - | temperance/neutral_sect | sacred_soil/kerachole, expedient/panhaima | - | - | minne/dismantle/improvisation | magick_barrier/tempera_grassa, blm:manaward(AoE), smn:radiant_aegis(AoE) |
| `p7` | `p7_11144_1` 以太波动 | Magical/Medium | util.anti_kb | util.anti_kb | util.anti_kb | util.anti_kb | util.anti_kb | util.anti_kb | util.anti_kb | util.anti_kb |
| `p7` | `p7_11145_1` 以太炸弹 | Magical/Lethal | pld:passage_of_arms | - | whm:liturgy | seraph/holos | - | - | ranged90s, dnc:curing_waltz | - |
| `p8-wind` | `p8-wind_11093_1` 大气爆发 | Magical/Lethal | reprisal | party90s | plenary/collective_unconscious, ast:macrocosmos(rouletteMitUsed) | sacred_soil/kerachole | - | - | - | addle(rouletteMitUsed) |
| `p8-fire` | `p8-fire_11102_1` 地狱之火炎 | Magical/Lethal | - | reprisal, pld:passage_of_arms | ast:macrocosmos(rouletteMitUsed) | - | - | - | - | addle(rouletteMitUsed) |
| `p8-earth` | `p8-earth_11152_1` 大地之怒 | Magical/Low | - | - | ast:macrocosmos(rouletteMitUsed) | - | - | - | - | addle(rouletteMitUsed) |
