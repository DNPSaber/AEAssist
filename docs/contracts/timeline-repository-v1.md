# 时间轴仓库规范（Timeline repository v1）

`Timelines/` 目录按**仓库**分目录管理：每个直接子目录就是一个时间轴仓库，目录名即仓库 id。官方发布包固定写入 `_baseline`，第三方作者用自己的仓库 id 发布副本轴与职业对策轴，互不覆盖。

```
Timelines/
  _baseline/                    官方仓库（随插件包分发，位于安装目录 Timelines/_baseline/）
    timeline-repo.json
    i18n/game-dict.json         可选：官方多语言游戏词典（zh-CN / en）
    encounters/<territoryId>/<slug>.encounter.json
    jobs/<territoryId>/<acrId>/<slug>.job.json
    guides/ reports/            可选：攻略与报告（不参与加载）
  <third-party-id>/             第三方仓库（玩家或工具安装在持久化配置目录 pluginConfigs/AEAssist4/Timelines/）
    timeline-repo.json
    encounters/ jobs/ ...
```

旧式扁平布局（`Timelines/encounters/**`、`Timelines/jobs/**`、`Timelines/<territoryId>/*.json`）仍然可读，按官方仓库对待；同名前缀下若已存在 `_baseline/` 目录，则不再扫描扁平布局。

## 仓库清单 `timeline-repo.json`

每个仓库根目录必须放置清单文件，否则整个目录被忽略（宿主记一条告警）。

```json
{
  "schema": "aeassist4-timeline-repo-v1",
  "id": "my-raid-timelines",
  "displayName": "示例第三方时间轴",
  "displayNameI18n": {
    "zh-CN": "示例第三方时间轴",
    "en": "Example Third-Party Timelines"
  },
  "official": false,
  "version": "1.0.0",
  "updatedAt": "2026-12-12",
  "homepage": "https://example.com/timelines"
}
```

| 字段 | 必填 | 说明 |
|---|---|---|
| `schema` | 是 | 固定 `aeassist4-timeline-repo-v1` |
| `id` | 是 | 必须与目录名逐字一致（区分大小写之外的比较均按序数） |
| `displayName` | 否 | 展示名；缺省用 `id` |
| `displayNameI18n` | 否 | 多语言展示名映射（如 `{ "zh-CN": "...", "en": "..." }`），按 `TimelineLocale.Resolve` 优先匹配当前界面语言 |
| `official` | 是 | 仅官方仓库可声明 `true`；第三方一律 `false` |
| `version` | 否 | 仓库自身版本号，供作者迭代 |
| `updatedAt` | 否 | 内容更新日期（`yyyy-MM-dd`） |
| `homepage` | 否 | 仓库主页 |

读取时允许 UTF-8 BOM；未知字段忽略，字段类型错误则整仓拒绝。

## 命名规则

- 合法 id：`[A-Za-z0-9][A-Za-z0-9._-]{0,63}`（首字符字母或数字，不含空白、路径分隔符、非 ASCII）。
- 保留名：`_baseline`、`encounters`、`jobs`、`default`、`tools`；其中 `_baseline` 只允许官方仓库使用。
- 比较按 OrdinalIgnoreCase 判重：两个目录名仅大小写不同视为冲突，先扫描到的生效。
- 以 `.` 开头的目录（如 `.cache`）不是仓库，直接跳过。

## `_baseline` 的独占性

- 目录名 `_baseline` 的仓库必须同时满足 `official: true` 且清单 `id == "_baseline"`，否则**整仓拒绝加载**并记告警。
- 第三方仓库使用 `_baseline` 作为 id 或目录名同样被拒绝，不允许静默覆盖官方数据。
- 生产运行期官方 `_baseline` 随只读安装目录分发（`BundledTimelinesDirectory`），用户与第三方时间轴仓库持久化保存在 `pluginConfigs/AEAssist4/Timelines/`（`TimelinesDirectory`），插件升级不会删除第三方仓库。

## 加载与选中

- 宿主扫描 `{TimelinesRoot}/` 下全部合法仓库，官方 `_baseline` 排在最前，其余按 id 序数排序。
- 职业轴（`.job.json`）优先解析**同仓库**内按 `encounterId` 引用的副本轴，其次回退官方 `_baseline`，最后回退扁平布局；同一仓库内先找 `<territoryId>/`，再找 `default/`。
- 候选展示名：官方与扁平布局用文件名（`m9s`），第三方仓库用 `<文件名>@<仓库id>`（`m9s@my-raid-timelines`），保证下拉列表与 UI ID 唯一。
- 同场景多份候选在 rotation 面板下拉临时选择，**不落盘**；同一文件名在官方与第三方同时存在时按「官方优先」排列。
- 仓库之间不做自动合并、不做同 id 文件去重：作者应保证自己仓库内文件名唯一。

## 分发与安装

- 第三方仓库分发物 = 仓库目录的 zip（根目录含 `timeline-repo.json`），玩家解压到 `Timelines/<id>/` 即生效。
- 宿主在「战斗循环 → 时间轴仓库」页签支持**界面安装**：粘贴 GitHub / Gitee 仓库地址后，宿主自动完成
  1. 地址解析（GitHub `https://github.com/<owner>/<repo>[/tree/<branch>]`、Gitee 同构地址、`timeline-repo.json` 直链）；
  2. 清单探测（GitHub：`raw.githubusercontent.com` 与 jsDelivr 镜像的 `main`、`master`；Gitee：`/raw/`；指定分支时只探测该分支）；
  3. 合法性校验（`schema`、`id`、`_baseline` 独占、至少含 `encounters/` 或 `jobs/`）；
  4. 版本比对（远端 `version` 与本地清单 `version`，两者都能解析为 SemVer 时按数值比较，否则按字符串差异判定「可更新」）；
  5. 下载整仓归档（GitHub `codeload.github.com/<owner>/<repo>/zip/refs/heads/<branch>`，Gitee `…/repository/archive/<branch>.zip`）并原子替换 `Timelines/<id>/`（旧目录备份后删除，失败回滚）。
- 归档内允许 GitHub/Gitee 自动生成的一层 `<repo>-<branch>/` 外层目录；`timeline-repo.json` 必须在仓库根（或该单层目录内），`id` 必须与目标目录名一致。
- 安全边界：只接受 HTTPS（本地回环允许 HTTP）；拒绝绝对路径、`..`、符号链接与超过 4096 条目 / 单文件 64 MB / 整仓 256 MB 的归档；失败时清理暂存目录。
- 官方仓库 `_baseline` 不能通过界面安装或被卸载；`_baseline` 的内容由 `acr/config/timelines/_baseline/` 经发布流程原样打包，`archive` 侧的文件名、`encounterId`、`encounterHash` 与职业轴 `acrId` 必须自洽。
- 界面每行提供「编辑器打开」：以仓库目录作为时间轴根启动 Timeline Studio，并优先载入该仓库第一个副本轴，便于作者/玩家直接查看与修改。
- 归档安装只校验清单与目录结构；`.encounter.json` / `.job.json` 的结构校验发生在加载期（`TimelineDocumentValidator`），非法文档被拒绝并记诊断，不影响其它仓库。安装/更新在下一次进入副本时生效。

## 校验

- 宿主编译期/发布期校验：`TimelineDocumentValidator` 校验文档结构；`TimelineDeployer --repo <id>` 校验仓库 id、拒绝未加 `--allow-baseline` 的 `_baseline` 写入。
- 离线校验：`AEAssist4.Timeline.Validator validate --level all` 对 `.encounter.json` + `.job.json` 跑 L1–L5；仓库 id 只影响路径，不改变文档格式。
