# 基础职业 ACR（1–30 级）

独立 `BaseClassAI` 包在一个包内提供九个基础职业的 1–30 级纯优先级循环。该包**不依赖任何特职 ACR 包**，不复制特职 DLL，不生成时间轴 API 文档（`GenerateTimelineApiDocs=false`），也不透传特职 100 级 `Facts`；各特职包保持原样。离线 `export-api --acr-dir ...` 导出 `timeline-api*` 时跳过 `BaseClassAI` 文件夹（`export-capabilities` 不变），避免在输出目录生成与包声明不符的文档；`PackageOutputHygieneTests` 守卫该口径。

| 基础职业 | RotationId | 显示名 | 控件与热键 |
| --- | --- | --- | --- |
| 剑术师（GLA） | `ai.gla` | Gladiator | 自动拉怪；铁壁 / 雪仇 / 插言 |
| 格斗家（PGL） | `ai.pgl` | Pugilist | 牵制 / 内丹 / 浴血 |
| 斧术师（MRD） | `ai.mrd` | Marauder | 自动拉怪；铁壁 / 雪仇 / 插言 / 战栗 |
| 枪术师（LNC） | `ai.lnc` | Lancer | 牵制 / 内丹 / 浴血 |
| 弓箭手（ARC） | `ai.arc` | Archer | 伤头 / 内丹 |
| 幻术师（CNJ） | `ai.cnj` | Conjurer | 自动治疗；即刻咏唱 / 醒梦 |
| 咒术师（THM） | `ai.thm` | Thaumaturge | 昏乱 / 即刻咏唱 / 魔罩 |
| 秘术师（ACN） | `ai.acn` | Arcanist | 昏乱 / 即刻咏唱 / 守护之光 |
| 双剑士（ROG） | `ai.rog` | Rogue | 牵制 / 内丹 / 浴血 / 残影 |

## 行为约束

- 九个基础职业直接消费原始基础职业 `ICombatFrame`（零帧包装、零热路径堆分配），有效等级上限截断到 30（31+ 级未带职业水晶仍按 30 级运行）。
- 宿主仅对游戏内原生具备量谱的基础职业（格斗家、咒术师、秘术师）读取真实量谱，秘术师仅在有真实量谱且缺失宝石兽时补召，咒术师直接依据真实星极火/灵极冰状态在火/冰间切换，格斗家直接依据真实斗气施放坐禅/铁山靠。
- 动作目录仅包含 30 级前可用技能与药水占位，所有热键图标均可在对应目录中解析。
- 浮层窗格按需声明，不生成空 `controls` 窗格，也不挂载空白调试面板。
- 宿主存在基础职业专用 rotation 时，只把该 rotation 作为该基础职业的候选并只读写基础职业偏好键；没有专用 rotation 时才回退到特职映射，且只用于界面/偏好，不会在基础职业帧上执行特职 ACR 回调。
