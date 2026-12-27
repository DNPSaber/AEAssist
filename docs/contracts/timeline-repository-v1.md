# 时间轴仓库规范（Timeline repository v1）—— 已退役

> **状态：已退役（2026-12，S2 全量迁移）。** 旧 v1 时间轴「仓库」模型及其安装器、`Timelines/<repo>/` 运行时根、`timeline-repo.json` 安装清单、界面「时间轴仓库」页签、GitHub/Gitee 地址探测/下载/更新、`--repo`/`--allow-baseline` 部署参数均已删除且不再受支持。本文件仅保留历史契约信息供参考；现行机制见 [content-packs.md](../content-packs.md)、[combat-routine-timeline-format.md](../combat-routine-timeline-format.md) 与 [acr/config/timelines/README.md](../../acr/config/timelines/README.md)。

## 1. 现行替代

| 旧 v1 | 现行 |
|---|---|
| 官方时间轴 `acr/config/timelines/_baseline/` → 运行时 `Timelines/_baseline/` | 官方内容包 `data/packs/_official/timeline/`（+ `duties/`）→ 运行时 `Packs/_official/timeline/` |
| `<root>/Timelines/<repo>/` + `timeline-repo.json`（第三方仓库） | 无用户/第三方时间轴仓库扫描；运行时只读官方内容包 `Packs/_official`；作者/受管包改用内容包目录 `Packs/<packId>/{duties,timeline}`（见 [content-packs.md](../content-packs.md) §4） |
| 界面「时间轴仓库」页签、下载/更新/安装器 | 已删除；`Modules/CombatRoutine/Repository/**`、`TimelineRepositoryService`/`TimelineRepositoryInstaller`、`TimelineRepositorySourceEntry`、`CombatRoutineSettings.TimelineRepositorySources`、`TimelineRepositoryTests`/`EncounterTimelineRepositoryTests` 均不存在 |
| `Timeline.Validator deploy --repo <id> [--allow-baseline]` | `deploy --packs-dir <packsDir> --pack-id <packId>`（默认 `local`；`_official` 与内置包只读拒绝）；见 [content-packs.md](../content-packs.md) §5.2 |
| Studio 以 `Timelines/<repo>` 为根 | Studio 以 Packs 为根：指针 `runtime-paths.json` schemaVersion=2（`packsDir`/`bundledPacksDir` 等），发现 `<packsRoot>/<packId>/timeline/{encounters,jobs}`，部署默认写 `<packsDir>/local/timeline/...` |
| 旧式扁平 `Timelines/encounters/**`、`Timelines/jobs/**` | 不再读取；`Timelines/` 运行时根与旧目录布局不存在 |
| `_baseline` 作为仓库 id/展示键 | `_baseline` 仅保留为内部显示键/`RepositoryId` 标识字符串与 `timeline-repo.json` 的展示元数据；不再是可安装仓库或运行时目录 |

- 索引：`data/packs/_official/pack.json` 当前 **2446 条全部 `root=bundle`**（`path=duties|timeline/...`），`packId=_official`、`sourceId=_official`。`bundle` 是唯一允许的根别名（包自身物理根）；`duties`/`timeline` 只是包内物理子目录，不是条目根别名。`data/duties/` 与 `acr/config/timelines/_baseline/` 旧根已删除，**无旧根回退、无 `LegacyFallback`/`LegacyOnly`**。
- 解析：`ContentPackResolutionKind` 仅 `Pack`/`NotFound`；`NotFound` 原因含 `not-found`、`pack-entry-invalid:*`、`ambiguous-sources`、`overworld-legacy-only`。`EncounterTimelineLoader` 只从官方包列候选：`jobAxis` 条目 + 未被职业轴覆盖的独立 `encounterAxis` 条目（encounter-only），副本轴/jobScript 从同一官方包解析；无用户/第三方仓库/旧根扫描；`EffectiveTimelinesDirectory = OfficialTimelineDirectory`，`EffectiveBundledTimelinesDirectory` 恒 `null`，`SetTimelinesDirectory` 不再改变生效根。
- ``data/packs/_official/timeline/timeline-repo.json`` 仅保留版本/展示元数据（`schema: aeassist4-timeline-repo-v1`、`id: _baseline`、`displayName*`、`version`、`updatedAt`），**不是安装清单**，不参与安装/更新/候选发现。
- 离线作者资产（`guides/`、`plans/`、`reports/`、`fights.json`/`fights.tsv`、`tools/`、`_bmr_drafts/`、`BASELINE-README.md`）留在 `acr/config/timelines/`，不参与运行时读取。
- 内容包受管包/本地稿的安装、授权、回滚、临时回放由 `ContentPackLifecycleService` 提供可测试核心（尚未接入 UI/远端下载器）。

## 2. 历史契约（仅参考，不再受支持）

以下为 v1 时代规则，保留以便阅读旧文档/旧归档；**任何新代码/文档不得再依赖**。

### 2.1 目录布局

```text
Timelines/
  _baseline/                    官方仓库（随插件包分发）
    timeline-repo.json
    i18n/game-dict.json
    encounters/<zone>/<slug>.encounter.json
    jobs/<zone>/<acrId>/<slug>.job.json
    guides/ reports/
  <third-party-id>/             第三方仓库（pluginConfigs/AEAssist4/Timelines/）
    timeline-repo.json
    encounters/ jobs/ ...
```

旧式扁平布局（`Timelines/encounters/**`、`Timelines/jobs/**`）在 v1 末期仍可读并隐含按 `_baseline` 处理；S2 起一并删除。

### 2.2 清单 `timeline-repo.json` 字段

| 字段 | 必填 | 说明 |
|---|---|---|
| `schema` | 是 | 固定 `aeassist4-timeline-repo-v1` |
| `id` | 是 | 与目录名一致 |
| `displayName` / `displayNameI18n` | 否 | 展示名与多语言展示名 |
| `official` | 是 | 仅官方仓库 `true` |
| `version` / `updatedAt` / `homepage` | 否 | 版本、更新日期、主页 |

命名：id 合法 `[A-Za-z0-9][A-Za-z0-9._-]{0,63}`；保留名 `_baseline`、`encounters`、`jobs`、`default`、`tools`；`_baseline` 仅官方且 `official: true`；`.` 开头目录跳过。内容包 `packId` 另保留 `_official`（官方、只读）与 `local`（本地稿）。

### 2.3 v1 分发/安装（已删除）

- 界面粘贴 GitHub/Gitee 仓库地址 → 探测 `timeline-repo.json`（GitHub `raw.githubusercontent.com`/jsDelivr `main`、`master` 或指定分支，回退最新 Release；Gitee `/raw/` 或指定分支，回退 Gitee Open API 最新 Release）→ 校验 → 版本比对 → 下载整仓归档 → 原子替换 `Timelines/<id>/`。
- 安全边界：仅 HTTPS（本地回环允许 HTTP）；拒绝绝对路径、`..`、符号链接；归档 ≤4096 条目、单文件 ≤64 MB、整仓 ≤256 MB。
- 加载：官方 `_baseline` 优先，其余按 id 排序；第三方候选显示 `<文件名>@<仓库id>`；同场景下拉临时选择不落盘；同仓库内先 `<territoryId>/` 再 `default/`；职业轴优先同仓库 encounter 再回退 `_baseline`。
- 校验：`TimelineDocumentValidator`；`TimelineDeployer --repo` 校验仓库 id 并拒绝未加 `--allow-baseline` 写入；离线 `validate --level=all` 跑 L1–L5 与同目录 `<slug>.forecast.json` 的 `L1-FORECAST-*`。

## 3. 现行校验入口

- 内容包索引/校验：`DutyDataGen validate-pack --pack data/packs/_official`；`Timeline.Validator validate --level=all --pack data/packs/_official`（L1–L3 微索引/manifest、encounter L1–L2、jobAxis L1 与 forecast v1 绑定；不编译 1576 份职业脚本、不跑 job L4–L5；`--pack` 与 `--encounter/--job/--file` 互斥）。
- 轴文件直接校验：`Timeline.Validator validate --level=all --encounter <enc> --job <job> --capabilities <dir>`（路径落在 `data/packs/_official/timeline/...`）。
- 所有当前命令、路由与边界以 [content-packs.md](../content-packs.md) 为准。
