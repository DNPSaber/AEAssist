# 诗人（ai.bard）高难应对指南

> 配套阅读：`acr/config/timelines/_baseline/jobs/<难度>/ai.bard/<副本>.job.json`。职业轴回答「第几秒按哪个 `command`」，本指南解释每条命令为什么排在那里、以及必须临时改动时的取舍。数值按 7.5 官方职业指南（Lv100）核对；爆发周期 **120000ms**。

## 定位与职责

- 远程物理 DPS（Ranged），GCD 全瞬发，除切换歌曲外没有读条，移动战几乎零损失——这是诗人被排去处理「边跑边打」机制的底气。
- 团辅职责：Battle Voice（自身与 30m 内队员 +20% 直击率，20s）与 Radiant Finale（按 Coda 数 +2%/4%/6% 增伤，20s）都压在 120000ms 周期上，是队伍 2 分钟爆发的发令枪之一。
- 输出形态是「双 DoT + 歌曲 proc」：Stormbite / Caustic Bite 各 45s，靠 Iron Jaws 续；Minuet 期攒 Repertoire 打 Pitch Perfect，Ballad 期攒 Heartbreak Shot。
- 减伤职责：行吟是远敏唯一的百分比场地减（15%，15s，90000ms）；大地神的抒情恋歌（120000ms）提供的是「受到的治疗量 +15%」，属增疗，不能当减伤算。
- 时间轴里诗人通常只被排 1 次 90s 场地减 + 1 次 120s 增疗，其余 Raidwide 交给坦克血仇、近战牵制、法系昏乱；`mitigationPlan` 的 `leadMs: 3000` 就是「判定前 3 秒按」的默认提前量。
- 与另外两个远敏相比：诗人团辅最强、减伤覆盖率最弱（90s 一次、只 15%），所以排轴时给它的位置应该是「团辅必到、减伤挑最疼的那次」，而不是「每个机制都要有」。
- 队伍里同时有舞者或机工时，行吟 / 防守之桑巴 / 策动三者互斥，同一时刻只能有一个：这时应让覆盖率更高的那个职业承担场地减，诗人专心把 Battle Voice 与 Radiant Finale 卡准。

## 减伤 / 辅助技能表

| 命令 | 游戏技能 | CD | 持续 | 范围 | 适用机制 | 使用要点 |
|---|---|---|---|---|---|---|
| `mit.party.troubadour` | 行吟/Troubadour | 90000 | 15000 | party | 团减（Raidwide/MultiHit/Bleed/Stack/Spread） | 15% 减伤，覆盖自身与 30m 内队员；与机工「策动」、舞者「防守之桑巴」互斥，后按的会顶掉先按的；90s 轴 6 分钟只有 4 次，只保最疼的几次 |
| `mit.party.natures_minne` | 大地神的抒情恋歌/Nature's Minne | 120000 | 15000 | party | 团减（Bleed/MultiHit/Raidwide） | 实际是「受到的治疗量 +15%」而非百分比减伤：对齐 Bleed 与连环 MultiHit 的掉血窗口，让奶妈每口奶变厚；开场不要交，留给第一次真正的持续掉血 |
| `util.anti_kb` | 亲疏自行/Arm's Length | 120000 | 6000 | self | 击退 | 只保自身、窗口仅 6s：判定前 0.5–1s 按；对「特定攻击」（强制位移类机制）无效；120s 与 Minne 同值，注意别和需要按 Minne 的窗口抢同一帧 |

命令表里 `mit.party.natures_minne` 的别名写作「大自然之敏」，国服正式名为「大地神的抒情恋歌」（灰机维基 Action:7408）；表内 CD / 持续一律用毫秒，与 `.job.json` 的 `offsetMs` / `leadMs` 同单位。

覆盖算术：一件 120s 减伤在 10 分钟战斗里最多 5 次，90s 的行吟能到 6–7 次。若队伍把行吟排在第 1、4、7 分钟的 Raidwide 上，中间那几次就必须由坦克/近战/法系的 30s–90s 减伤填满，否则会出现「整段没减伤」的空窗。

## 爆发与药水

### 120s 窗口的三件套

- Raging Strikes：自身 +15% 伤害，20s，120s CD——只能给自己，但决定了自己那 20s 的绝对上限。
- Battle Voice：30m 内队员 +20% 直击率，20s，120s CD——全团增益，必须和队友的爆发同帧。
- Radiant Finale：按 Coda 数给全团 +2%/4%/6% 增伤，20s，110s CD，需至少 1 个 Coda；紧跟其后的 Radiant Encore 威力按 1/2/3 Coda 为 700/800/1100。
- Coda 管理：三首歌各给一色 Coda，唱满一轮才有 3 档；跳过任何一首都会少一色，直接让 Radiant Finale 降档——这是诗人最容易被忽视的团辅损失。

### 歌循环

- Wanderer's Minuet 42s：Repertoire 攒到 3 层打 Pitch Perfect，离歌前把剩余层数打空。
- Mage's Ballad 42s：Repertoire 减 Heartbreak Shot / Rain of Death 的 CD，是攒 3 充能的主场。
- Army's Paeon 33s：Repertoire 提供 4% 攻速/读条（最多 4 层），保证下一个 Minuet 的前 10s GCD 更快。
- 三首合计约 120s，正好一个爆发周期；proc 判定按 42/39/36… 的秒点走，最后 3 秒不会出 proc，所以宁可提前 3s 换歌。

### 开场序列

1. Heartbreak Shot 起手拉怪（此时还没有 Minuet，先用手上的充能）。
2. Stormbite → Caustic Bite，双 DoT 先铺满 45s。
3. Burst Shot 或 Refulgent Arrow 进入第一个 GCD。
4. 等一个 oGCD 空隙后按 Wanderer's Minuet（越晚越好，让 Paeon 的加速覆盖更多 GCD）。
5. Empyreal Arrow + 第二个 GCD。
6. Radiant Finale → Battle Voice（两发 oGCD 连插）。
7. 药水 → Raging Strikes，进入满增益段。
8. 之后按爆发 8 GCD 打满，再用 Pitch Perfect 的剩余层数收尾。

### 爆发 8 GCD 与 oGCD 清单

- GCD：Radiant Encore、Apex Arrow、Blast Arrow、Resonant Arrow、被 Barrage 强化的 Refulgent Arrow、Iron Jaws、2× Burst Shot/Refulgent Arrow。
- oGCD：Sidewinder、Barrage、Empyreal Arrow、3–4× Heartbreak Shot、三层 Pitch Perfect；两层 Pitch Perfect 只在需要保住 Empyreal Arrow 的 proc 时才提前打。
- 收尾：Raging Strikes 结束前把所有 Pitch Perfect 层数打掉，别留到歌外。
- 多目标：2 目标以上 Burst Shot / Refulgent Arrow 换成 Ladonsbite / Shadowbite，Heartbreak Shot 换成 Rain of Death；Apex Arrow 与 Blast Arrow 在 80–100 gauge 就能打，多目标场景是纯赚。

### 药水

- 品级：当前版本最高品级敏捷药（7.4 攻略记为 Grade 1 Gemdraught of Dexterity），开场是否喝取决于战斗时长。
- 8:20–10:20 的轴：用在 2 分钟与 8 分钟爆发，开场不喝。
- 6:20–8:20 的轴：开场喝一次，6 分钟再喝一次。
- 更长（12:20+）：开场 / 6 分 / 12 分，或开场 / 5 分 / 10 分，按实际结束时间二选一。
- 药水不进开场时不要用别的技能填那个空档；把 Battle Voice 挪到这段 oGCD 窗口的末尾即可。

## 高难应对要点

1. **团减与团辅错开**：Battle Voice / Radiant Finale 是增益、行吟是减伤，同帧连按会互相挤掉 oGCD 窗口。
   - 做法：先增益、隔 1 个 GCD 再行吟；两者都要覆盖判定帧时以增益优先。
2. **互斥组要认**：行吟、策动、防守之桑巴三者只能存在一个，同一事件不要排两个远敏减。
   - 落点：职业轴的 `exclusivityGroup: ranged-party-mit`；改轴时先看同组还有谁。
3. **90s 不要拖成 120s**：行吟每拖 30s 就少一次，不要为了「和 Minne 一起按」把 90s 技能往后挪。
   - 两者次数本来就不一样（6 分钟 4 次 vs 3 次），强行对齐等于自己砍掉一次。
4. **别卡扩散判定**：行吟是自身中心 30m 光环，跟着大团走即可；需要提前分散的 Spread 机制要在分散前按。
5. **增疗对齐持续伤害**：Bleed / DoT 型 MultiHit 用 Minne + 治疗 HOT 收益最高。
   - 反例：一次性大伤害 Raidwide 上按 Minne 几乎等于没交，那里要的是百分比减伤。
6. **移动战零成本，但别浪费 GCD**：诗人全程瞬发，走位只损失 oGCD 的插入位置。
   - 技巧：把行吟 / Minne 安排在跑动 GCD 上，等于白赚一次减伤。
7. **击退**：Arm's Length 只保自己、只有 6s，判定前 0.5–1s 按；对强制位移类「特定攻击」无效。
8. **分摊 / 分散取舍**：Stack 型分摊可预判，行吟提前 3s 按覆盖判定帧；Spread 型多段伤害更吃 15% 场地减，优先保它而不是保单次死刑。
9. **DPS check 取舍**：宁可少一次 Minne，也不要让 Raging Strikes / Battle Voice 掉出 120s 对齐；错开 1 个 GCD，2 分钟窗口就少一发高威力技能。
10. **死亡或长转场之后**：先补 Stormbite + Caustic Bite 与当前歌曲（跳过一首歌就少一色 Coda），再谈爆发。
    - 死亡会清空 Coda，复活后的第一轮团辅不要急着交 Radiant Finale；先把三首歌重新唱一轮，拿回 3 档再按。

## 参考来源

- [Job Guide: Bard — FINAL FANTASY XIV](https://na.finalfantasyxiv.com/jobguide/bard/) — 行吟 90s/15s/15%、大地神的抒情恋歌 120s/15s/+15% 受疗、亲疏自行 120s/6s、Battle Voice 与 Radiant Finale 的 CD 与持续。
- [Bard DPS Rotation, Openers, and Abilities — Dawntrail 7.4 (Icy Veins)](https://www.icy-veins.com/ffxiv/bard-pve-dps-rotation-openers-abilities) — 歌循环 42/42/33、开场与 2 分钟爆发序列、8 GCD 清单、AoE 替换关系。
- [Bard DPS Frequently Asked Questions — Dawntrail 7.4 (Icy Veins)](https://www.icy-veins.com/ffxiv/bard-pve-dps-faq) — 药水时间表、Apex Arrow 留存规则、用 Heartbreak Shot 起手。
- [行吟 — 最终幻想XIV中文维基](https://ff14.huijiwiki.com/wiki/Action:7405) — 中文技能名、88 级特性把 CD 压到 90s、与策动/防守之桑巴互斥。
- [大地神的抒情恋歌 — 最终幻想XIV中文维基](https://ff14.huijiwiki.com/wiki/Action:7408) — 中文名与「所受体力恢复效果提高 15%」的准确表述。
- [妖星乱舞绝境战 时间轴+TD 减伤参考（NGA）](https://ngabbs.com/read.php?forder_by=postdatedesc&page=e&tid=46910116&rand=393) — 远敏 90s/120s 减伤在绝本里的分配共识，以及「有扩散判定的团减不建议卡时间」。
