# 时间轴作者资产（`acr/config/timelines/`）

**运行时时间轴/副本内容已全量迁入官方内容包**：`data/packs/_official/{duties,timeline}/`（运行时 `Packs/_official/`）。本目录不再存放运行时数据，也不再有「时间轴仓库」模型（`Timelines/<repo>/`、`_baseline`、`timeline-repo.json` 安装清单、界面下载/更新页签）——旧 v1 仓库与安装器已退役。参见 [docs/content-packs.md](../../../docs/content-packs.md) 与 [docs/contracts/timeline-repository-v1.md](../../../docs/contracts/timeline-repository-v1.md)。

```
acr/config/timelines/          # 离线作者资产（不参与运行时读取）
  guides/ai.<job>.md           # 职业攻略（8）
  plans/<slug>.pos-plan.{md,json}   # 八位置主计划（13 对）
  reports/                     # 可读报告与 summary.md（14）
  fights.json  fights.tsv      # 副本目录
  _bmr_drafts/                 # BMR StateMachine 草稿（隔离）
  tools/                       # 再生成/审计/回放/阶段合成脚本（见 tools/README.md）
  BASELINE-README.md           # 覆盖范围、数据来源、八位置约定、L1–L5 校验与限制
  README.md                    # 本文件
```

运行时内容（官方内容包，只读）：

```
data/packs/_official/
  pack.json                    # 逻辑索引（2446 条全部 root=bundle，path=duties|timeline/...）
  duties/                      # manifest.json metadata/ strategies/ waymarks/ flows/ scripts/ flow-scripts/ 等
  timeline/
    timeline-repo.json         # 仅版本/展示元数据（非 v1 安装清单）
    encounters/<savage|extreme|ultimate>/<slug>.encounter.json
    jobs/<savage|extreme|ultimate>/<acrId>/<slug>.job.json
    jobs/<savage|extreme|ultimate>/<acrId>/scripts/<slug>/P*.cs
    i18n/game-dict.json
```

本地开发/发布：`tools/stage-dev-timelines.ps1` 只把 `data/packs/_official` 镜像到 `Output/<Config>/Packs/_official`；`build-release.bat` 与 `package-dalamud-release.ps1` 只打包 `Packs/_official`（ZIP 不再有 `Duties/`、`Timelines/`）。宿主运行时只读 `Packs/_official`（`OfficialDutiesDirectory`/`OfficialTimelineDirectory`），无用户/第三方时间轴仓库扫描、无旧根回退。

## 修改数据后的工作流

1. 编辑 `data/packs/_official/timeline/...`（及 `duties/...`）中的运行时文件。
2. 重建/校验索引（`--pack` 指向含 `pack.json` 的包目录）：

```powershell
dotnet Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll index --pack data/packs/_official
dotnet Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll validate-pack --pack data/packs/_official
dotnet exec Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll validate --level=all --pack data/packs/_official
```

3. 单轴/单职业轴校验与推演：

```powershell
dotnet exec Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll validate --level=L2 --encounter data/packs/_official/timeline/encounters/savage/m9s.encounter.json
dotnet exec Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll parse-job --encounter <enc> --job <job> --capabilities Output/Release/TimelineSkills/capabilities
dotnet exec Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll validate --level=all --encounter <enc> --job <job> --capabilities Output/Release/TimelineSkills/capabilities
```

4. 部署到用户内容包（默认 `local`；`_official` 与内置包只读）：

```powershell
dotnet exec Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll deploy --packs-dir <packsDir> --pack-id local --encounter <enc> --job <job>
```

5. 可视化/编辑：`... studio --packs-dir <packsDir> --bundled-packs-dir <bundledPacksDir>`。Studio 指针 `runtime-paths.json` 为 schemaVersion=2（`installDir`/`dataRootDir`/`packsDir`/`bundledPacksDir`/`bundledAcrDir`/`acrDir`/`logDir`），发现 `<packsRoot>/<packId>/timeline/{encounters,jobs}`；`_official`/内置目录只读（原位保存 403 `STUDIO-READONLY-PACK`），部署默认写 `<packsDir>/local/timeline/...`。v1 指针会被忽略并回退磁盘探测。

6. 作者规划源（`plans/`、`tools/` 等）的同步/审计与 `fights.*` 校验仍由 `tools/` 下脚本处理（`apply-sync-overrides.py --check`、`test_apply_sync_overrides.py`、`test_audit_legacy.py`、`audit_pos_matrix.py --slug m10s` 等）；`verify`/`gate` 对 `acr/config/timelines/{tools,plans}` 走 `timeline-only`/规划源审计。覆盖范围、来源、八位置约定与已知限制见 [BASELINE-README.md](BASELINE-README.md)。

## 校验入口与边界

- 内容包索引：`DutyDataGen validate-pack --pack data/packs/_official`；`Timeline.Validator validate --level=all --pack data/packs/_official`（L1–L3 微索引/manifest、encounter L1–L2、jobAxis L1、forecast v1 绑定；不编译 1576 份 job 脚本、不跑 job L4–L5；`--pack` 与 `--encounter/--job/--file` 互斥）。
- 旧 `Timeline.Validator deploy --repo _baseline`、`--allow-baseline`、`--timelines-dir` 与 `TimelineRepositoryInstaller` 已删除；不要在新脚本/文档中引用。
- 边界：overworld 激活未验证；Linux/CI 与真机未运行；Studio 无真机/浏览器冒烟；用户内容包授权/加载 UI 未接（`ContentPackLifecycleService` 仅核心）；bundle 全量严格 Roslyn/L4–L5 未跑。
