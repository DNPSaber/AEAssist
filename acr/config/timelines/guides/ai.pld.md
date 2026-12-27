# 骑士（ai.pld）高难应对指南

> 本指南配合时间轴「职业轴」（`ai.pld` 的 `.job.json`）阅读：职业轴负责在固定时间点下发命令，本文说明这些命令在实战里为什么这样排、什么情况下要改。
> 命令名、CD、持续、范围与真值表一致；单位 ms。

## 定位与职责

骑士是 Tank，MT 与 ST 两个位置都能打：MT 时靠圣盾阵 + 警戒/守护者吃死刑，ST 时用干预、幕帘、武装戍卫把减伤贴到 MT 与全队身上。
它是四个坦克里团减与单体支援最多的一档——雪仇、神圣幕帘、武装戍卫三件团减，加上可囤的 50 点忠义可以转成给搭档的干预；能力技窗口多，发干预几乎不影响输出（NGA 口径：一把能发十几个干预出去）。
与战士的差异：战士靠 25s 血气的低 CD 自回「薄而密」，骑士靠可囤的忠义与更硬的大减「厚而可分配」；代价是无敌神圣领域 420s，远长于死斗的 240s，无敌轴要提前一整个副本规划。
92 级后警戒升级为守护者（40% + 1000 潜力盾），82 级后盾阵升级为圣盾阵、干预同步变强力版，这两条升级决定了 7.x 骑士的实际强度。

## 减伤 / 辅助技能表

下表按真值表逐条列出（CD / 持续为 ms 口径），「使用要点」写实战取舍。

| 命令 | 游戏技能 | CD | 持续 | 范围 | 适用机制 | 使用要点 |
| --- | --- | --- | --- | --- | --- | --- |
| mit.party.reprisal | 雪仇/Reprisal | 60s（60000） | 15s（15000） | party | 团减（Raidwide/MultiHit/Bleed/Stack/Spread） | 使目标造成伤害降低 10%，覆盖团血与 DoT 段的第一顺位；两个坦克的雪仇不叠加，固定队约好奇偶。15s 持续来自 98 级特性，读条过半前给即可吃到尾段。 |
| mit.party.divine_veil | 神圣幕帘/Divine Veil | 90s（90000） | 30s（30000） | party | 团减（Raidwide/MultiHit/Bleed/Stack/Spread） | 30y 内全队获得 10% 最大 HP 护盾 30s，并附带 400 潜力治疗（88 级特性）。盾按施放者最大 HP 计算，所以要在血量健康、且 BOSS 大伤害前 1–2 个 GCD 给。 |
| mit.party.passage_of_arms | 武装戍卫/Passage of Arms | 120s（120000） | 18s（18000） | party | 团减（Raidwide/MultiHit/Bleed/Stack/Spread） | 自身格挡率 100%，身后 8y 锥形内队友只受 85% 伤害。停止引导后 buff 还留 5s，所以团血只需「闪一下」，不必全程引导；引导期间不能移动、不能攻击，且自身格挡收益会随引导结束消失。 |
| mit.self.sheltron | 盾阵/Sheltron（82 级升级为圣盾阵/Holy Sheltron，8s） | 30s（30000） | 8s（8000） | self | 死刑 | 圣盾阵：15% 减伤 8s + Knight's Resolve 追加 15%（4s）+ 250 潜力回复（12s），消耗 50 忠义。游戏内 recast 只有 5s，真正的限制是忠义（约 23s 攒满 50 点），所以「30s」是职业轴的规划口径，实战忠义够就能提前补。 |
| mit.self.sentinel | 警戒/Sentinel（100 级升级为守护者/Guardian） | 120s（120000） | 15s（15000） | self | 死刑 | 守护者：40% 减伤 15s，并附加 1000 潜力护盾（15s）。这是骑士最硬的一张牌，非无敌吃死刑必留；也是给干预加成的触发条件之一（开守护者后干预 10% → 20%）。 |
| mit.self.rampart | 铁壁/Rampart | 90s（90000） | 20s（20000） | self | 死刑 | 20% 减伤 + 15% 受治疗量（94 级特性），20s 长窗口，适合「AOE + 数下平 A + 死刑」的连续段；平 A 特别痛的副本（如 m4s 类）要把它排进平 A 覆盖，而不只是死刑。 |
| mit.self.bulwark | 壁垒/Bulwark | 90s（90000） | 10s（10000） | self | 物理死刑 | 10s 内格挡来袭攻击，通常口径下对物理死刑收益最高、对纯魔法伤害收益低（格挡按物理判定）；90s CD 灵活，作为铁壁/守护者之外的第三张牌补位（NGA 口径：壁垒灵活安排）。 |
| mit.self.hallowed_ground | 神圣领域/Hallowed Ground | 420s（420000） | 10s（10000） | self | 无敌 | 10s 免疫绝大多数攻击，420s CD 全坦克最长。一个副本通常只排 1–2 次，用在多段死刑、双 T 轮换或顶踩塔；因为太久，判断失误就没有第二次，宁可早规划不要临时开。 |
| mit.ally.intervention | 干预/Intervention | 30s（30000） | 8s（8000） | ally | 死刑 | 给队友 10% 减伤 8s，若自身有铁壁/守护者则额外 +10%（合计 20%），并附 Knight's Resolve 10%（4s）与 250 潜力回复；消耗 50 忠义。游戏内 recast 10s，30s 为职业轴规划口径；标准连招是「先开铁壁/守护者，再按干预」。 |
| mit.ally.cover | 掩护/Cover | 120s（120000） | 12s（12000） | ally | 死刑 | 12s 内替 20y 内队友承受其全部伤害，消耗 50 忠义，对部分攻击无效。代价是伤害与 debuff 全落到自己头上，且替队友吃的伤害穿无敌，只做救场用途，不要当常规支援减。 |
| util.anti_kb | 亲疏自行/Arm's Length | 120s（120000） | 6s（6000） | self | 击退 | 6s 窗口短，击退读条过半前 1 个 GCD 开；附带物理攻击者减速 20%（15s），四人本群拉也是减伤。被击退后用 Intervene（2 充能）回位，别用冲刺硬跑。 |

> 说明：`mit.self.sheltron` 与 `mit.ally.intervention` 的 30s 是职业轴的规划口径（真值表数值），游戏内实际 recast 为 5s / 10s，真正的瓶颈是 50 点忠义；排轴按 30s 预留，实战忠义富裕时可提前补一手。

骑士的减伤是乘算叠加（两个 30% 一起开只剩 49% 承伤），但死刑场合「叠两张」是常规操作：单张 40% 的守护者 + 圣盾阵，比只开一张更符合高难的一击线要求。
团减三件（雪仇 60s / 幕帘 90s / 武装戍卫 120s）相位不同，正好可以错开覆盖不同的大伤害节点，不要三件一起砸在同一发上。

按伤害类型选牌（组合原则）：

- 单发死刑：守护者 + 圣盾阵（+ 铁壁按平 A 压力），干预留给搭档。
- 多段带易伤死刑：神圣领域吃掉整段，或守护者 + 圣盾阵 + 壁垒逐段覆盖；不要靠单张 15s 硬撑两段。
- 团血大伤害：雪仇 + 幕帘双件；武装戍卫留给「必须减伤但雪仇/幕帘都在转」的那一发。
- 支援搭档：先开铁壁或守护者，再按干预，把 10% 拉到 20%。

## 爆发与药水

爆发周期 60000ms：Fight or Flight（战逃反应）60s CD、20s 持续、+25% 伤害并给 Goring Blade Ready；Imperator 60s 提供 4 层 Requiescat，是每分钟爆发的发条。
骑士的爆发窗口比战士长（20s vs 15s），但需要提前把 Atonement / Supplication / Sepulchre 与 Divine Might 的 Holy Spirit 存好，否则窗口里会打填充。

- 起手：倒计时 ~1.75s 预读 Holy Spirit → 到位后 Fast Blade 起手，Fast Blade 之后喝药 → Royal Authority 后接 Fight or Flight + Imperator → Confiteor → Circle of Scorn / Expiacion → Blade of Faith / Truth（中间插 Intervene）→ Blade of Valor → Blade of Honor → Goring Blade → Atonement 三连。
- 药水：2 分钟一瓶，与 120s 团辅同相位，卡在 Fight or Flight 的 20s 窗口内；因为 FoF 每 60s 一次，奇数分钟那次不喝药，只保证爆发打满。
- 60s 相位（奇数分钟）：Fight or Flight + Imperator + Confiteor 连段，Atonement 链与强化 Holy Spirit 全部在 FoF 内消耗。
- 120s 相位（偶数分钟）：药水 + 团辅 + FoF + Imperator 四对齐；Intervene 两充能留到这里，别在填充期随手打光。
- 与团减对齐：雪仇 60s 与 FoF 同相，跟手给；幕帘 90s / 武装戍卫 120s 会与团辅相位错开，按 BOSS 机制排，120s 的武装戍卫天然与偶数分钟团辅同相。
- 反向原则：不要为了等 FoF 把圣盾阵捏死——忠义会溢出，减伤空转比少打一个 GCD 亏得多。

起手逐 GCD（对齐团队 120s 团辅落地）：

1. 倒计时 ~1.75s：预读 Holy Spirit，让 GCD 在开怪瞬间已经在转。
2. 开怪：Fast Blade 起手 → 喝药 → Riot Blade → Royal Authority（拿到 Atonement 与 Divine Might）。
3. 团辅落地：Fight or Flight + Imperator → Confiteor → Circle of Scorn / Expiacion。
4. 连段：Blade of Faith / Truth（各插一个 Intervene）→ Blade of Valor → Blade of Honor → Goring Blade。
5. 收尾：Atonement → Supplication → Sepulchre，再用 Divine Might 的 Holy Spirit 关窗。

每 60s 的固定节拍（通用模板，具体时间以副本轴为准）：

- 0:00 开场：预读 Holy Spirit + 起手爆发；减伤侧只留圣盾阵应对开场平 A。
- 0:30 前后第一个死刑：守护者 + 圣盾阵；若平 A 也痛，把铁壁排进平 A 段。
- 1:00：Fight or Flight 第二发；不喝药，但 Atonement 链与 Confiteor 连段要打满。
- 1:30 第二个死刑：铁壁 + 圣盾阵（守护者若在转好可用）；壁垒按物理/魔法补。
- 2:00：药水 + 团辅 + FoF + Imperator 四对齐；武装戍卫若与 120s 大伤害同相可直接给。
- 3:00 起进入 4 分钟循环；神圣领域按整场规划插在 2:00–4:00 之间最痛的那一段。

## 高难应对要点

- **死刑轮转**：非无敌吃死刑必留警戒/守护者（40%）；平 A 特别痛就把铁壁排进平 A 覆盖，壁垒按物理/魔法灵活补位（NGA 骑士 MT 思路）。
- **圣盾阵**：MT 时 50 忠义进死刑就够；它实际只有 5s recast，忠义够就能连开，别按 30s 的节奏省着用。
- **干预给搭档**：先开铁壁/守护者再按干预（10% → 20%），这是双 T 死刑的标准连招；不开大减直接干预只有 10%，收益差一半。
- **忠义管理**：上限 100 可囤，双 T 死刑能做到「给自己一个、给搭档一个」；MT 位不必惦记给 ST 发干预，优先自保（NGA 干预/忠义分配帖）。
- **无敌轴**：神圣领域 420s，一个副本通常只排 1–2 次，用在多段死刑或顶踩塔；因为转不好，骑士的无敌要按整场规划，不能像死斗那样随手开。
- **武装戍卫**：开一下就有 5s 残留 buff，团血只需闪一下；引导时不能动也不能攻击，注意面向——BOSS 读条不转身，所以对准人群比想象中容易，但仍需练。
- **幕帘**：90s / 30s、10% 最大 HP 盾 + 400 潜力治疗，是骑士团减主力；和雪仇错开相位，别在同一发大伤害上叠两张功能重复的盾。
- **雪仇不叠加**：与 ST 约定奇偶；7.5 持续 15s，读条过半前给即可覆盖尾段。
- **掩护**：12s，替队友吃伤害且穿无敌、debuff 转到自己身上，只做救场；加了距离后很难拉断，用之前先想清楚自己会不会死。
- **击退与位移**：亲疏自行 6s 窗口要提前；Intervene 2 充能用于回位；拉怪注意面向，近战要打身位，别拉着 BOSS 转圈。

## 参考来源

- [Final Fantasy XIV Job Guide: Paladin](https://na.finalfantasyxiv.com/jobguide/paladin) — 7.5 官方技能表，本文 CD / 持续 / 范围与全部数值的核对基准（守护者 40%+1000 潜力盾、圣盾阵 15%+15%、干预 10%+10%、神圣领域 420s）。
- [Paladin Tank Rotation, Openers, and Abilities — Dawntrail 7.4 (Icy Veins)](https://www.icy-veins.com/ffxiv/paladin-pve-tank-rotation-openers-abilities) — 起手与 FoF 爆发结构、每发死刑排铁壁/守护者/壁垒、武装戍卫「闪一下」与 5s 残留、忠义约 23s 攒 50 点、雪仇不叠加需与搭档协调；页面 2025-12-16 复核于 7.4。
- [［新人提问］求骑士mt零式减伤思路（NGA）](https://bbs.nga.cn/read.php?tid=43923956) — 死刑留警戒、平 A 痛就排铁壁、壁垒灵活、大干预需先开大减、忠义可囤到双 T 死刑「一人一个」、神圣领域规划与保护的风险。
- [［已解决］［不懂就问］关于骑士的干预以及忠义值分配（NGA）](https://bbs.nga.cn/read.php?tid=44352855) — MT 用圣盾阵覆盖平 A 与死刑、ST 干预的优先级、掩护穿无敌且 debuff 转移、双 T 死刑前攒 100 忠义再卡读条给干预+圣盾阵。

> 版本说明：7.5 的骑士数值以官方 Job Guide（2026-10-13 更新）为准；社区深度攻略本次只找到 7.4 复核版本（Icy Veins）与 2025 年的 NGA 讨论，未检索到 7.5 版本的新攻略，故 7.5 相关表述均按「官方技能表 + 7.4 结论外推」处理。
