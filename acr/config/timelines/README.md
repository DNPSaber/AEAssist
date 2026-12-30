# 时间轴作者资产（`acr/config/timelines/`）

本目录仅存放离线作者资产与再生成脚本，不参与插件运行时读取。运行时时间轴与副本内容统一位于官方内容包（Pack v2）：`data/packs/_official/`（发布后位于 `Packs/_official/`）。参见 [docs/content-packs.md](../../../docs/content-packs.md)。

```text
acr/config/timelines/          # 离线作者资产（不参与运行时读取）
  guides/ai.<job>.md           # 职业攻略（8）
  plans/<slug>.pos-plan.{md,json}   # 八位置主计划（13 对）
  reports/                     # 可读报告与 summary.md（14）
  fights.json  fights.tsv      # 副本目录（13 场）
  _bmr_drafts/                 # BMR StateMachine 草稿（160 份，隔离）
  tools/                       # 再生成/审计/回放/阶段合成脚本（见 tools/README.md）
  BASELINE-README.md           # 覆盖范围、数据来源、八位置约定、L1–L5 校验与限制
  README.md                    # 本文件
```

运行时内容（官方内容包 Pack v2，只读）：

```text
data/packs/_official/
  pack.json                    # schema: aeassist4-content-pack-v2（schemaVersion: 2）
  index/                       # 分片索引（含 index/timeline/<dutyKey>/<acrId>.shard.json）
  global/
    i18n/game-dict.json        # 多语言游戏词典（zh-CN / en）
  duties/
    <dutyKey>/
      timeline/
        encounter.json         # 副本轴（schema v4）
        forecast.json          # 可选预报伴随文件（forecast v1）
        jobs/<acrId>/<dutyKey>.job.json
        jobs/<acrId>/P*.cs     # 平铺阶段脚本（ITimelineJobScript）
```

本地开发与打包：`tools/stage-dev-timelines.ps1` 将 `data/packs/_official` 镜像到 `Output/<Config>/Packs/_official`；`build-release.bat` 与 `tools/package-dalamud-release.ps1` 随包打包 `Packs/_official`。宿主运行时只读 `Packs/_official`。

## 修改数据后的工作流

1. 编辑 `data/packs/_official/duties/<dutyKey>/timeline/` 中的运行时文件。
2. 重建与校验内容包索引（`--pack` 指向含 `pack.json` 的包目录）：

```powershell
dotnet Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll index --pack data/packs/_official
dotnet Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll validate-pack --pack data/packs/_official
dotnet exec Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll validate --level=all --pack data/packs/_official
```

3. 单轴与单职业轴校验、推演：

```powershell
dotnet exec Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll validate --level=L2 --encounter data/packs/_official/duties/m9s/timeline/encounter.json
dotnet exec Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll parse-job --encounter <enc> --job <job> --acr-dir Output/Release/ACR
dotnet exec Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll validate --level=all --encounter <enc> --job <job> --acr-dir Output/Release/ACR
```

4. 部署到用户内容包（默认 `local`；`_official` 与内置包只读）：

```powershell
dotnet exec Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll deploy --packs-dir <packsDir> --pack-id local --encounter <enc> --job <job>
```

5. 可视化与编辑：`... studio --packs-dir <packsDir> --bundled-packs-dir <bundledPacksDir>`。Studio 指针 `runtime-paths.json`（`schemaVersion: 2`，含 `installDir`/`dataRootDir`/`packsDir`/`bundledPacksDir`/`bundledAcrDir`/`acrDir`/`logDir`）发现 `<packsRoot>/<packId>/duties/<dutyKey>/timeline/{encounter.json,jobs/<acrId>/<dutyKey>.job.json}`；`_official` 与内置目录只读（原位保存返回 403 `STUDIO-READONLY-PACK`），部署默认写 `<packsDir>/local/`。

6. 作者规划源（`plans/`、`tools/`）的同步与审计由 `tools/` 下脚本处理（`apply-sync-overrides.py --check`、`test_apply_sync_overrides.py`、`test_audit_legacy.py`、`audit_pos_matrix.py --slug m10s`）。覆盖范围、来源、八位置约定与限制见 [BASELINE-README.md](BASELINE-README.md)。

## 校验边界

- `DutyDataGen validate-pack --pack data/packs/_official` 校验包清单、分片索引与文件哈希。
- `Timeline.Validator validate --level=all --pack data/packs/_official` 校验 L1–L3 微索引/清单、encounter L1–L2、jobAxis L1 与 forecast v1 绑定（不批量编译 1,576 份 job 脚本、不跑 job L4–L5；`--pack` 与 `--encounter`/`--job`/`--file` 互斥）。单职业轴的 L3–L5 校验使用 `--encounter <enc> --job <job> --acr-dir ...`。
