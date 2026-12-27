# 机工士（ai.mch）高难应对指南

> 配套阅读：`acr/config/timelines/jobs/<难度>/ai.mch/<副本>.job.json`。职业轴回答「第几秒按哪个 `command`」，本指南解释每条命令为什么排在那里、以及必须临时改动时的取舍。数值按 7.5 官方职业指南（Lv100）核对；爆发周期 **120000ms**。

## 定位与职责

- 远程物理 DPS（Ranged），GCD 全瞬发、无读条；Hypercharge 期间压到 1.5s GCD，机动性极强，但没有任何自身位移技能。
- 输出结构是「资源换爆发」：Heat 换 Hypercharge，Battery 换 Automaton Queen，两者都在 120000ms 周期上被 Wildfire 与 Barrel Stabilizer 收束。
- 减伤职责是本职业在高难里的另一半价值：策动（15% / 15s / 90000ms）是远敏场地减，武装解除（目标降伤 10% / 10s / 120000ms）是唯一能给「目标输出」打折的技能，两者拼起来正好是一套远敏减伤。
- 机工没有 Battle Voice 那类团队增伤，所以时间轴里它常被当作「减伤工具人 + 稳定 DPS」：90s 减伤按最疼的事件排，120s 目标减按需要压伤害的读条排。
- `mitigationPlan` 默认 `leadMs: 3000` 表示提前 3s 按下；策动的 15s 与武装解除的 10s 覆盖长度不同，不要用同一个提前量硬套。
- 与另外两个远敏相比：机工没有团辅、但减伤牌最多（90s 场地减 + 120s 目标减 + 自身 Arm's Length），适合被排去「补第二个减伤」的位置。
- 代价是 APM 高：1.5s GCD 段要求稳定延迟，高延迟下宁可少插 oGCD，也不要丢 Blazing Shot 次数——丢一发就是 240 威力，还给后续全部对齐带来抖动。

## 减伤 / 辅助技能表

| 命令 | 游戏技能 | CD | 持续 | 范围 | 适用机制 | 使用要点 |
|---|---|---|---|---|---|---|
| `mit.party.tactician` | 策动/Tactician | 90000 | 15000 | party | 团减（Raidwide/MultiHit/Bleed/Stack/Spread） | 15% 减伤，覆盖自身与 30m 内队员；与诗人行吟、舞者防守之桑巴互斥；15s 持续足以卡住间隔 10s 内的两段伤害（如连发炮击），是可「卡时间双覆盖」的那一个 |
| `mit.party.dismantle` | 武装解除/Dismantle | 120000 | 10000 | party | 团减（Raidwide/MultiHit/Bleed/Stack/Spread） | 给目标挂 10% 降伤 debuff（25m 内单体目标），覆盖全团对该目标的承伤；持续只有 10s，读条给即可、不必卡帧，适合补第二次减伤或压单次大伤害 |
| `util.anti_kb` | 亲疏自行/Arm's Length | 120000 | 6000 | self | 击退 | 只保自身、窗口 6s：判定前 0.5–1s 按；对「特定攻击」（强制位移类机制）无效；与武装解除同为 120s，注意别在同一秒争键位 |

命令表里 `mit.party.dismantle` 记作「拆解」，国服正式名为「武装解除」（日文 ウェポンブレイク，英文 Dismantle）；`mit.party.tactician` 记作「战术士」，国服正式名为「策动」。两者均以捕获到的中文维基与官方技改译文为准，表内 CD / 持续一律用毫秒，与 `.job.json` 的 `offsetMs` / `leadMs` 同单位。

覆盖算术：90s 的策动在 10 分钟里最多 7 次，120s 的武装解除只有 5 次。常见的错误是把两者捆在同一事件上「一起交」，结果 90s 技能被迫跟着 120s 走，6 分钟就少一次——正确做法是各自按自己的轴走，只在真的缺减伤时才叠。

## 爆发与药水

### 120s 骨架

- Wildfire：120s CD，10s 内每发自身武器技能 +240 威力、最多 6 层；它在挂上目标的瞬间快照团辅（和 DoT 一样），所以要在团辅铺好之后再按。
- Barrel Stabilizer：120s CD，给 30s Hypercharged 与 30s Full Metal Machinist（后者开出 900 威力的 Full Metal Field，且不吃 Reassemble）。
- Hypercharge：10s / 5 层 / 50 Heat；每发 Blazing Shot 还会把 Double Check 与 Checkmate 的 CD 各推 15s。
- Automaton Queen：12s，Battery ≥50 才能召唤；Battery 越高倍率越高（50 → 归一化 1184，100 → 2368）。

### 双 Hypercharge 与工具对齐

- 每个 120s 窗口有两次 Hypercharge：一次来自 Barrel Stabilizer 的免费额度，一次来自攒够的 50 Heat，两段都要塞进队友团辅。
- 工具优先级：Drill（20s，2 充能）/ Air Anchor（40s）/ Chain Saw（60s，接 Excavator）永远优先，Reassemble 给其中一发。
- Reassemble：55s CD、2 充能、5s 窗口，让下一发武器技能必为暴击直击；只喂给上面三个工具，不要浪费在连击上。
- 通用对齐序：Air Anchor → Drill → Barrel Stabilizer → Chain Saw → Excavator → Full Metal Field，让所有工具背靠背进团辅。
- 每个 2 分钟循环约产 200–210 Battery：最优是爆发窗口用 100 Battery 的 Queen、窗口之间用 50–60 泄一次，既不溢出又把高倍率 Queen 压在团辅里。
- Queen 的伤害不计入 Wildfire 层数；只有自己的 GCD 才叠层，AoE GCD（Full Metal Field / Chain Saw / Excavator）不消耗 Hypercharge 层数。
- 多目标：2 目标起 Flamethrower 已是正收益，3 目标把 Drill 换成 Bioblaster、填充换 Scattergun，6 目标以上 Hypercharge 用 Auto Crossbow。

### Wildfire 的六层细节

- 安全序一：Wildfire → GCD → Hypercharge → Blazing Shot ×5。
- 安全序二：Hypercharge → Wildfire → Blazing Shot ×5 → GCD。
- 安全序三（晚插）：Hypercharge → Blazing Shot → Wildfire → Blazing Shot ×4 → GCD → GCD。
- 双插 Hypercharge 与 Wildfire 的容错最大；高延迟下不要追求更花的排法，掉一层就亏 240 威力。

### 药水

- 品级：当前版本最高品级敏捷药（7.4 攻略记为 Grade 1 Gemdraught of Dexterity）。
- 最优解是放在第一次 2 分钟爆发，用「10×HB」手法（以 Heated Clean Shot 进爆发，AoE GCD 不消耗 Hypercharge 层数）把更多威力塞进药水。
- 该手法要求低延迟与稳定窗口；做不到就老实开场喝一瓶，收益差远小于手忙脚乱打乱 Heat 映射。
- 判断标准：药水窗口内能稳定打出 10 发 Blazing Shot 才做，否则放弃。

### GCD 档位

- 技速落在 2.50 / 2.44 / 2.38 这类 0.06s 档位时，每 2 分钟要插一个填充连击 GCD。
- 不插会让工具 GCD 反超并和 Wildfire 窗口错位，之后整个 Heat 映射都要重排。

## 高难应对要点

1. **90s 与 120s 分开排**：策动 90s、武装解除 120s，6 分钟里分别是 4 次与 3 次。
   - 不要把策动拖到和武装解除同帧，否则 90s 技能直接少一次。
2. **互斥组要认**：策动、行吟、防守之桑巴三者只能存在一个，同一事件不要排两个远敏减。
   - 落点：职业轴的 `exclusivityGroup: ranged-party-mit`；改轴前先看同组还有谁。
3. **策动可以卡两段**：15s 持续对间隔 10s 以内的连续两段伤害能双覆盖，读条进度 70% 左右按是常见手法。
   - 单段大伤害则按判定帧前 1–2s 给，不要提前太多。
4. **武装解除不要卡帧**：10s 持续 + 25m 单体目标，读条一开始给就能覆盖整段。
   - 它更适合补「第二次伤害」或压一次高倍率单体技能，而不是当主减伤。
5. **移动战是强项，别浪费**：机工没有位移技能，但 Hypercharge 期间 1.5s GCD 也不需要站定。
   - 被点名的分散 / 引导机制照常输出，只把 oGCD（策动、武装解除、Reassemble）安排进跑动帧。
6. **击退**：Arm's Length 只保自己、只有 6s，判定前 0.5–1s 按；强制位移类「特定攻击」要靠站位与机制理解，不要指望按键解决。
7. **分摊 / 分散取舍**：Stack 型分摊在判定前 3s 给策动即可；Spread 型多段伤害更吃 15% 场地减，优先保它，把武装解除挪去压紧随其后的单体高伤。
8. **DPS check 取舍**：宁可少一次武装解除，也不要让 Wildfire 与 Barrel Stabilizer 掉出 120s 对齐。
   - 这两个技能一乱，整个 2 分钟 Heat 映射都要重排，损失远大于一次 10% 目标减。
9. **打嗝 / 死亡之后**：先把 Drill、Air Anchor、Chain Saw 挂回冷却，再重建 Heat。
   - 死亡会清空 Heat 与 Battery；复活别立刻按 Wildfire，先补资源再对齐下一次爆发。
10. **长转场不慌，但要防溢出**：机工没有需要维持的 buff，转场期间长 CD 都在走表；回来只确认资源没溢出、工具按时归位。

## 参考来源

- [Job Guide: Machinist — FINAL FANTASY XIV](https://na.finalfantasyxiv.com/jobguide/machinist/) — 策动 90s/15s/15%、武装解除 120s/10s/10% 目标降伤/25m、亲疏自行 120s/6s、Wildfire 与 Barrel Stabilizer 的 CD 与持续。
- [Machinist DPS Rotation, Openers, and Abilities — Dawntrail 7.4 (Icy Veins)](https://www.icy-veins.com/ffxiv/machinist-pve-dps-rotation-openers-abilities) — 双 Hypercharge、Wildfire 快照与六层对齐、工具对齐序、Queen 的 Battery 分配、10×HB 药水手法。
- [Machinist Advanced Optimization Guide — Dawntrail 7.4 (Icy Veins)](https://www.icy-veins.com/ffxiv/machinist-advanced) — 技速档位（2.50/2.44/2.38）与每 2 分钟插一个填充 GCD 的规则。
- [策动 — 最终幻想XIV中文维基](https://ff14.huijiwiki.com/wiki/Action:16889) — 中文技能名、88 级特性把 CD 压到 90s、98 级特性把减伤提到 15%。
- [武装解除 — 最终幻想XIV中文维基](https://ff14.huijiwiki.com/wiki/Action:2887) — 中文技能名（Dismantle）、62 级习得、120s / 10s / 10% / 25m。
- [6.3 官方正式技改（NGA）](https://ngabbs.com/read.php?tid=34981123&rand=621) — 「武装解除」回归时的官方译文与数值：降低目标 10% 伤害、持续 10 秒、120 秒冷却、范围 25 米。
- [M4S 黄蓝炮减伤排布讨论（NGA）](https://ngabbs.com/read.php?tid=42949439&rand=747) — 机工在连续多段高伤里「15s 减伤卡两炮、10s 目标减无需卡时间」的实战共识。
