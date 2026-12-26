# 时间轴仓库

本目录存放 AEAssist4 的**高难时间轴数据**，并按「仓库」分目录发布：每个直接子目录就是一个时间轴仓库，各自包含副本轴、职业对策轴与相关文档。

```
acr/config/timelines/          # 源码侧（本仓库）
  _baseline/                   # 官方基线仓库，固定名，只由 AEAssist4 发布流程维护
    timeline-repo.json         # 仓库清单（schema v1）
    encounters/<zone>/<slug>.encounter.json
    jobs/<zone>/<acrId>/<slug>.job.json
    jobs/<zone>/<acrId>/scripts/*.cs
    plans/<slug>.pos-plan.{md,json}
    guides/  reports/  fights.json  fights.tsv
  tools/                       # 再生成与校验脚本（不属于任何仓库）
  README.md                    # 本文件
```

运行时落到玩家的 `Timelines/` 目录，布局同构：

```
Timelines/
  _baseline/                   # 官方基线仓库（随插件包分发，位于安装目录 Timelines/_baseline/）
  <third-party-id>/            # 第三方仓库（持久化保存在 pluginConfigs/AEAssist4/Timelines/）
```

本地开发同样由构建流程铺好这份数据：`build-release.bat` 会通过 `tools/stage-dev-timelines.ps1` 把官方 `_baseline` 复制到 `Output/<Config>/Timelines/_baseline/`，从 `Output/<Config>/` 启动的宿主与模拟器因此能直接读到官方时间轴；该步骤只重建 `_baseline`，旁边的第三方仓库目录不会被删除。

## 仓库命名规则

| 规则 | 说明 |
|---|---|
| 目录名即仓库 id | `[A-Za-z0-9][A-Za-z0-9._-]{0,63}`，不允许空、空白、路径分隔符与 Windows 设备名 |
| `_baseline` 保留 | 仅官方发布包可使用（清单 `official: true`）；第三方仓库使用该名一律被拒绝加载，清单声明 `official: false` 或 id 与目录名不符也视为无效仓库 |
| 保留目录名 | `encounters`、`jobs`、`default`、`tools` 与旧式扁平布局冲突，不能作为仓库 id |

仓库清单 `timeline-repo.json`：

```json
{
  "schema": "aeassist4-timeline-repo-v1",
  "id": "my-raid-timelines",
  "displayName": "示例第三方时间轴",
  "official": false,
  "version": "1.0.0",
  "updatedAt": "2026-12-12"
}
```

`id` 必须与所在目录名一致（大小写不敏感）；清单缺失时按目录名识别，但 `_baseline` 必须带 `official: true` 的清单才算官方仓库。

## 第三方仓库

1. 在自己的仓库里按 `encounters/`、`jobs/` 布局产出时间轴（可参考 `_baseline/` 的 schema v4 文件）。
2. 放置 `timeline-repo.json`，`official` 必须为 `false`，`id` 不得为 `_baseline`。
3. 把整个目录拷到 `Timelines/<id>/`；宿主「战斗循环 → 时间轴仓库」页签可直接填 GitHub / Gitee 地址，自动检测合法性、比对版本、下载安装并用编辑器打开。
4. 宿主启动时按仓库扫描：官方 `_baseline` 优先，其余仓库按目录名排序；同一副本/职业出现多份候选时以仓库前缀区分，由玩家在界面选择。

旧式扁平布局（`Timelines/encounters/...`、`Timelines/jobs/...`）仍可读取，按隐含的 `_baseline` 处理，仅作为向后兼容；新数据一律写进仓库子目录。

## 官方基线数据

官方数据（13 份副本轴 + 13 对八位置主计划 `plans/<slug>.pos-plan.{md,json}` + 8 份职业攻略 + 13 份可读报告；职业对策轴采用精简 `.job.json` + 阶段化 `scripts/*.cs` `ITimelineJobScript` 架构）的覆盖范围、数据来源、生成流程、校验口径与已知限制见 [`_baseline/README.md`](_baseline/README.md)。再生成与回放脚本见 [`tools/`](tools/README.md)（含八位置证据分析 `tools/analyze_pos_evidence.py` 与 4 组八人阵容审计 `tools/audit_pos_matrix.py`）。

校验与解析：

```powershell
dotnet exec Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll validate --level=L2 --encounter acr/config/timelines/_baseline/encounters/savage/m9s.encounter.json
dotnet exec Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll parse-job --encounter <enc> --job <job> --capabilities Output/Release/TimelineSkills/capabilities
dotnet exec Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll validate --level=all --encounter <enc> --job <job> --capabilities Output/Release/TimelineSkills/capabilities
```
