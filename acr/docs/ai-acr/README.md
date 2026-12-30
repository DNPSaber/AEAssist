# ACR 职业循环文档索引

`acr/src/` 下各 PvE 策略包均采用轻量化、零堆分配的纯优先级架构，依托 `AEAssist4.ACR.Common` 共享查询与 `PriorityChain` 原语实现。行为契约见 `../../openspec/specs/`，发布门禁见 `../combat-routine-release-baseline.md`。

内丹、浴血、醒梦和自动康复由宿主「共通技能」页统一控制（内丹/浴血/醒梦按 HP/MP 阈值，设为 0 关闭；自动康复默认开启，H1 从上到下、H2 从下到上）。职业循环可以读取技能状态，不会自行施放这四项技能。「自动减伤」开关不控制内丹和浴血。

## 各职业基线与参考文档

下表列出全 23 个特职策略基线、基础职业包、通用方法论与对照的外部攻略版本；外部攻略与国服客户端数据存在版本差异时，动作威力、解锁等级与状态以国服客户端及宿主 `src/AEAssist4.Jobs/` 为准。

| 文档 | 外部攻略基线 | 职责 |
|---|---|---|
| [level-sync-coverage.md](level-sync-coverage.md) | — | 全职业 1–满级等级同步矩阵测试、动作表等级不变量与低等级覆盖口径 |
| [base-classes.md](base-classes.md) | — | 独立 `BaseClassAI` 包中的九个基础职业 1–30 级循环与宿主选择约束 |
| [strategy-optimization-playbook.md](strategy-optimization-playbook.md) | — | 跨职业纯优先级策略优化方法论、核心 API 工具箱与多轴 A/B 消融实验手册 |
| [oracle-driven-optimization.md](oracle-driven-optimization.md) | — | 1~3 层预言机驱动策略推导与 Route A/B 闭环体系（`audit-acr` / 微前瞻 / `--grid` / `eval-worker` / `optimize-acr`） |
| [acr-pitfalls.md](acr-pitfalls.md) | — | ACR 实战与工程错题集及横向巡检清单 |
| [negative-results.md](negative-results.md) | — | 架构约束、已确认机制硬边界与排除方向 |
| [tank-hp-to-one-actions.md](tank-hp-to-one-actions.md) | — | 坦克强制 1 血技能清单、自动减伤抑制逻辑与边界 |
| [bard-baseline.md](bard-baseline.md) | [The Balance 7.4](https://www.thebalanceffxiv.com/jobs/ranged/bard/basic-guide/) | 吟游诗人 1–100 级 PvE 纯优先级循环、战歌 43/43/34 轴、爆发对齐、时间轴联动与死亡恢复 |
| [machinist-baseline.md](machinist-baseline.md) | [The Balance 7.3](https://www.thebalanceffxiv.com/jobs/ranged/machinist/basic-guide/) | 机工士 1–100 级 PvE 单体/AoE 循环、工具优先级与野火超荷对齐 |
| [dancer-baseline.md](dancer-baseline.md) | [The Balance 7.40](https://www.thebalanceffxiv.com/jobs/ranged/dancer/basic-guide/) | 舞者 1–100 级 PvE 舞伴/标准舞步/技巧舞步爆发循环 |
| [monk-baseline.md](monk-baseline.md) | [The Balance 7.4](https://www.thebalanceffxiv.com/jobs/melee/monk/basic-guide/) | 武僧 1–100 级 PvE 功力/必杀技/红莲桃园爆发循环 |
| [dragoon-baseline.md](dragoon-baseline.md) | [The Balance 7.5](https://www.thebalanceffxiv.com/jobs/melee/dragoon/basic-guide/) | 龙骑士 1–100 级 PvE 连击、红龙血与双爆发窗口对齐 |
| [ninja-baseline.md](ninja-baseline.md) | [The Balance 7.05](https://www.thebalanceffxiv.com/jobs/melee/ninja/basic-guide/) | 忍者 1–100 级 PvE 结印忍术、天地人、忍气与百雷铳爆发循环 |
| [samurai-baseline.md](samurai-baseline.md) | [The Balance 7.4](https://www.thebalanceffxiv.com/jobs/melee/samurai/basic-guide/) · [FFXIV 职业指南](https://na.finalfantasyxiv.com/jobguide/samurai/) | 武士 1–100 级 PvE 闪剑气、明镜雪月花与彼岸花循环、v3 纯前瞻、读条/射程门控与默认关闭私有实验 |
| [reaper-baseline.md](reaper-baseline.md) | [The Balance 7.5](https://www.thebalanceffxiv.com/jobs/melee/reaper/basic-guide/) | 钐镰客 1–100 级 PvE 死之烙印、夜游魂与双/三附体爆发循环 |
| [viper-baseline.md](viper-baseline.md) | [The Balance 7.55](https://www.thebalanceffxiv.com/jobs/melee/viper/basic-guide/) | 蝰蛇剑士 1–100 级 PvE 双刀身法、祖灵降临与蛇魂爆发循环 |
| [warrior-baseline.md](warrior-baseline.md) | [The Balance 7.4](https://www.thebalanceffxiv.com/jobs/tanks/warrior/basic-guide/) | 战士 1–100 级 PvE 循环、兽魂倾泻、仇恨与减伤 |
| [paladin-baseline.md](paladin-baseline.md) | [The Balance 7.4](https://www.thebalanceffxiv.com/jobs/tanks/paladin/basic-guide/) | 骑士 1–100 级 PvE 循环、忠义/安魂圣灵、仇恨与减伤 |
| [dark-knight-baseline.md](dark-knight-baseline.md) | [The Balance 7.5](https://www.thebalanceffxiv.com/jobs/tanks/dark-knight/basic-guide/) | 暗黑骑士 1–100 级 PvE 循环、暗血/暗影、仇恨与减伤 |
| [gunbreaker-baseline.md](gunbreaker-baseline.md) | [The Balance 7.4](https://www.thebalanceffxiv.com/jobs/tanks/gunbreaker/basic-guide/) | 绝枪战士 1–100 级 PvE 循环、晶壤子弹、续剑与减伤 |
| [white-mage-baseline.md](white-mage-baseline.md) | [The Balance 7.3](https://www.thebalanceffxiv.com/jobs/healers/white-mage/basic-guide/) | 白魔法师 1–100 级 PvE 治疗、团减与输出 |
| [scholar-baseline.md](scholar-baseline.md) | [The Balance 7.4](https://www.thebalanceffxiv.com/jobs/healers/scholar/skills-overview/) | 学者 1–100 级 PvE 治疗、以太/妖精量谱、连环计与输出 |
| [astrologian-baseline.md](astrologian-baseline.md) | [The Balance 7.3](https://www.thebalanceffxiv.com/jobs/healers/astrologian/basic-guide/) | 占星术士 1–100 级 PvE 治疗、奥秘卡抽发、团辅与输出 |
| [sage-baseline.md](sage-baseline.md) | [The Balance 7.3](https://www.thebalanceffxiv.com/jobs/healers/sage/basic-guide/) | 贤者 1–100 级 PvE 治疗、蛇胆/均衡、团减与输出 |
| [pictomancer-baseline.md](pictomancer-baseline.md) | [The Balance 7.4](https://www.thebalanceffxiv.com/jobs/casters/pictomancer/basic-guide/) | 绘灵法师 1–100 级 PvE 循环与画作调度 |
| [black-mage-baseline.md](black-mage-baseline.md) | [The Balance 7.4](https://www.thebalanceffxiv.com/jobs/casters/black-mage/basic-guide/) | 黑魔法师 1–100 级 PvE 冰火循环、耀星与黑魔纹调度、同源停手/读条预算、v3 受限窗口候选/纯前瞻、离线续演与默认关闭私有实验 |
| [summoner-baseline.md](summoner-baseline.md) | [The Balance 7.55](https://www.thebalanceffxiv.com/jobs/casters/summoner/basic-guide/) | 召唤师 1–100 级 PvE 亚灵神与三蛮神循环 |
| [red-mage-baseline.md](red-mage-baseline.md) | [The Balance 7.4](https://www.thebalanceffxiv.com/jobs/casters/red-mage/basic-guide/) | 赤魔法师 1–100 级 PvE 连续咏唱与魔元近战连击 |
| [blue-mage-baseline.md](blue-mage-baseline.md) | [Icy Veins 80 级循环](https://www.icy-veins.com/ffxiv/blue-mage-pve-dps-rotation-openers-abilities) | 青魔法师 1–80 级动态装配技能池、月笛爆发与以太复制策略 |
| [beastmaster-baseline.md](beastmaster-baseline.md) | [国服职业说明](https://actff1.web.sdo.com/project/20260901beastmaster/zc12rldu694r/index.html) · [Icy Veins 7.56](https://www.icy-veins.com/ffxiv/beastmaster-pve-dps-rotation-openers-abilities) | 驯兽师 1–50 级兽笛召唤、兽心技协作与技力管理 |
