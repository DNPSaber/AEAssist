# 坦克自动减伤：强制 1 血技能识别清单

自动减伤的低血量无敌兜底（HP ≤ 12%，绝枪 ≤ 15%）无法区分「被打到低血量」和「被机制强制压到 1 血」。佐迪亚克开场「悲痛」把全队压到 1 血时，四坦会把神圣领域 / 死斗 / 行尸走肉 / 超火流星当成濒死兜底直接开掉，后续真正的死刑反而没有无敌。

`AEAssist4.ACR.Common.TankHpToOneTracker` 用「已知强制 1 血技能 ActionEffect 事件 + HP 恰为 1」两条路径识别这种状态，在识别后暂缓**自动无敌**，直到血量回到 12% 以上；圣盾阵、泰然自若、至黑之夜、极光等非无敌个人自保仍可使用。

## 名单来源

- **Action ID / 中文名**：FFXIV 7.58 客户端数据（Lumina `Action` 表，`Language.ChineseSimplified`）。
- **行为（哪些技能会把 HP 压到 1）**：FFXIV Console Games Wiki 各副本攻略页 + Final Fantasy Wiki 的「HP to one ability」页。
- **重要限制**：Action/Status 表没有「强制 1 血」标记（悲痛与普通全员 AoE 的 Action 行字段完全一致），所以这是按 wiki/资料整理的人工名单，而不是从客户端表里筛出来的；客户端只会在结算时把 `HP - 1` 作为伤害值下发。

## 已纳入名单

| 技能（英 / 中） | Action ID | 使用敌人 / 副本 | 效果 |
| --- | --- | --- | --- |
| Kokytos / 悲痛 | 27687, 27743, 27744 | Zodiark (The Dark Inside / The Minstrel's Ballad: Zodiark's Fall) | 全员 HP 压到 1 |
| Charybdis / 大漩涡 | 7891 | Alte Roite (Deltascape V1.0) | 全员 HP 压到 1，紧接 Roar |
| Charybdis / 大漩涡 | 9179, 9251 | Exdeath (Deltascape V4.0 Savage) | 全员 HP 压到 1 |
| Charybdis / 大漩涡 | 12910, 12936 | Omega (Alphascape V3.0) | 全员 HP 压到 1 |
| Heartless Angel / 无心天使 | 10490 | Kefka (Sigmascape V4.0 Savage) | 全员 HP 压到 1 |
| Heartless Archangel / 无心大天使 | 10491 | Kefka (Sigmascape V4.0 Savage) | 全员 HP 压到 1，并附带 Incurable |
| Hell Wind / 地狱之风 | 6091 | Forgall (The Weeping City of Mhach) | 全员 HP 压到 1 |
| Hell Wind / 地狱之风 | 15973, 15974, 15975, 16563, 16564, 16565 | Voidwalker (Eden's Gate: Descent) | 被点名的 DPS HP 压到 1 |
| Photon / 光子炮 | 6742, 6743, 6771, 6772 | Cruise Chaser (Alexander - The Heart of the Creator) | 副坦 + 1 治疗 + 2 DPS HP 压到 1（副坦倒下时改为主坦） |
| Bowels of Agony / 深层痛楚 | 12649, 12682, 12822 | Chaos (Alphascape V1.0) | HP 压到 1，并附带 Dynamic Fluid / Entropy |
| Cleansing Strike / 乱命割杀打 | 14161, 14420 | Thunder God (The Orbonne Monastery) | 全员 HP 压到 1，并附带死宣 |
| Zanma Zanmai / 斩魔三昧 | 12788, 14404 | Gilgamesh (Kugane Ohashi) | 全员 HP 压到 1 |
| Terror Unleashed / 恐惧释放 | 20233, 20263 | Warrior of Light (The Seat of Sacrifice) | 全员 HP 压到 1，并附带 True Walking Dead |
| Abyssal Nox / 深渊之夜 | 35575, 35647 | Zeromus (The Abyssal Fracture) | 全员 HP 压到 1，并附带 Doom |
| Hell's Judgment / 地狱审判 | 22767, 40265 | Oracle of Darkness (Eden's Promise: Eternity Savage / Futures Rewritten Ultimate) | 全员 HP 压到 1（伤害为当前 HP - 1） |
| Cryptcall / 死灭诅咒 | 17847, 43265 | Ixtab (The Drowned City of Skalla / Rank S mark) | 全员 HP 压到 1，并附带 Doom |
| Conception / 概念生成 | 31152 | Hephaistos (Abyssos: The Eighth Circle Savage) | 造成 99.9% 最大 HP 伤害（约剩 1%） |
| Navigator's Dagger / 海洋女神的小刀 | 34875 | Llymlaen (Thaleia) | 单体 HP 压到 1（被做表情点名时） |
| Charybdistopia / 霸王大漩涡 | 46039, 46117 | The Tyrant / 大霸王 (AAC Heavyweight M3) | 全员 HP 压到 1 |
| Cataclysmic Blade / 灾变之刃 | 49161, 49162, 49163 | Windurst: The Third Walk | 机制失败时单体 HP 压到 1 |
| Cataclysmic Vortex / 灾变涡旋 | 49121, 49122, 49123 | Windurst: The Third Walk | 机制失败时单体 HP 压到 1 |
| Earthquake / 地震 | 47866, 50545, 50546 | Chaos (Dancing Mad Ultimate) | 全员 HP 压到 1，并附带 Primordial Crust / Accretion；ID 为隐藏保留行，cactbot 以 BAFA 指代 |

## 未纳入 / 刻意排除

- **Karlabos（沙之家 Hard）的 Tail Screw**：只压到 1%（不是 1），且只点非坦克玩家，不影响坦克自动无敌。
- **同名的普通 Charybdis（其它 Action ID）**：多数只是水属性 AoE，不会压到 1 血，不能按名字批量加入。
- **蓝魔法师玩家技能**（如 Tail Screw、Wild Rage）：不是敌方机制，不参与坦克自动减伤判断。
- **被怪打剩 1 HP 的偶然情况**：通用「HP 恰为 1」路径同样会暂缓自动无敌；这是有意的保守处理（1 HP 时自动无敌通常也是浪费），但 `TankBusterMitigation` 的死刑兜底不受影响。

## 判定逻辑（`TankHpToOneTracker`）

1. 本帧 `CombatEvent` 中有 `ActionEffect` / `CastFinished` 且 `ActionId` 命中已知名单（且施法者不是玩家）→ 设置/续期 6 秒抑制窗；`ActionEffect` 明确命中其他玩家时忽略。
2. 玩家 `CurrentHp == 1` → 直接抑制并续期抑制窗（覆盖未知/未来机制与上面未锁定 ID 的 Earthquake）。
3. 事件后的血量快照可能晚多帧才落地；在真正观测到低血量并恢复之前，高血量空帧不会清窗。玩家 HP 百分比 > 12% 且本帧没有命中名单的技能且窗口已经见过低血量 → 清除抑制窗（命中名单的当帧即使血量还高也不清）。
4. HP 百分比在 12% 以内且抑制窗有效 → 只暂停 `Personal` / `EmergencyInvuln` 中的自动无敌分支（不交无敌）；圣盾阵、泰然自若、至黑之夜、极光、血气、刚玉之心等非无敌个人自保仍可使用。
5. 手动开启的无敌状态 / 刚提交的无敌仍按原有逻辑互斥，不受抑制影响；`mit.self.*` 手动命令与热键始终可用。
6. 死刑无其他减伤可用时的 `SelectSelfTankBuster` 无敌兜底不受抑制（避免真死刑时见死不救）；宿主识别的 Boss 死刑 / 团伤回调也照常执行。
7. 追踪器在每个循环实例的 `Policy.Observe`（每帧 `OnUpdate`）里观测一次事件与血量，不依赖 oGCD 规则是否求值到 `Personal`。

## 已知限制与可优化点

- 名单是版本静态的；后续新副本若加入新的强制 1 血 / 1% 技能，需要补 Action ID。精确 1 HP 的机制由 `CurrentHp == 1` 兜底，但 1% 类机制未收录时会退回原有低血量逻辑。DMU 的隐藏 Action 行（如 47866/50545/50546）已补入，但仍可能在后续版本变更。
- `SuppressWindowMs = 6s` 仍是常量；抑制解除线已按职业对齐自身无敌阈值（骑士/战士/暗骑 12%，绝枪 15%）。
- 抑制期间只暂停自动无敌，不阻塞个人抬血 / 减伤；若希望自动无敌完全手动，可关闭 `auto-invuln`。
- 该追踪只在四坦 ACR 生效；其它职业没有坦克无敌。

## 参考

- Final Fantasy Wiki — HP to one ability：<https://finalfantasy.fandom.com/wiki/HP_to_one_ability>
- FFXIV Console Games Wiki — Kokytos / The Dark Inside、The Minstrel's Ballad: Zodiark's Fall、Deltascape V1.0、Alphascape V1.0/V3.0、Sigmascape V4.0 (Savage)、The Weeping City of Mhach、Eden's Gate: Descent (Savage)、Alexander - The Heart of the Creator (Savage)、The Orbonne Monastery、Kugane Ohashi、The Seat of Sacrifice、The Abyssal Fracture、Eden's Promise: Eternity (Savage)、Futures Rewritten (Ultimate)、The Drowned City of Skalla、Abyssos: The Eighth Circle (Savage)、Thaleia、AAC Heavyweight M3、Windurst: The Third Walk、Dancing Mad (Ultimate)
- 游戏数据：FFXIV 7.58 客户端 Lumina `Action` 表（CN）用于解析 Action ID 与中文名。
