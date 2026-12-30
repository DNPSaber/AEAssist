---
name: fflogs-cn-data
description: 下载/分析 FFLogs（国服 cn.fflogs.com / 国际服 www.fflogs.com）v2 数据时使用——战斗施法序列、damage/cast/deaths 与 boss 轴草稿，供模拟器 FightSchedule 与时间轴生成用。
---

# FFLogs v2 数据通道

目标场景：拉取 FFLogs v2（默认国服 `cn.fflogs.com`，亦支持国际服 `www.fflogs.com`）战斗事件，归一成时间轴生成与模拟器可消费的参考序列和 boss 轴草稿。
仅使用 v2 OAuth GraphQL。`artifacts/fflogs/` 为纯本地目录（已由 `.gitignore` 忽略 `artifacts/`），其中的本地文件与分析产物不进版本控制。

## API 事实

- 端点：`https://cn.fflogs.com/api/v2/client`（国际站 `www`）；取票口共用
  `POST https://www.fflogs.com/oauth/token`，`grant_type=client_credentials`，HTTP Basic。
- 凭据是 FFLogs 资料页的 **Web API 客户端**（client id + secret），基于 OAuth client credentials。按 `TimelineCliConfig.ResolveCredentials` 优先级解析：
  1. 环境变量 `FFLOGS_CLIENT_ID` / `FFLOGS_CLIENT_SECRET`；
  2. `--credentials <json>`（本地凭据文件可放在已 gitignore 的 `config/local/fflogs.json`，形如 `{ "clientId": "...", "clientSecret": "..." }`）；
  3. 用户级配置（通过 `init` 写入 `%LocalAppData%\AEAssist4\timeline-cli.json`）。
- 事件查询：`events(fightIDs: [N], startTime, endTime, limit: 10000, includeResources: true, useAbilityIDs: false)`
  → `{data, nextPageTimestamp}`；按 2 分钟切窗、`nextPageTimestamp` 翻页，重叠窗事件要去重。
- v2 提供 `cast` / `damage` / `calculateddamage` / `applybuff` / `gaugeupdate` / `death` 等事件；
  `combatantInfo` 只在开场快照。报告级 actor 表有 `id` / `gameID` / `subType`，其中 `actor.gameID` 即 FFXIV `BNpcBase.DataId`（**不是 `BNpcNameId`**，需经 Lumina 或 `game-dict.json` 补齐 `bnpcNameId` 与双语显示名）。
- 整站返回 HTTP 503（body `Temporarily offline for maintenance.`）表示服务端维护，不是本机网络问题；无需换凭据或按块重试。

## CLI 凭据配置与时间轴生成

```powershell
# 初始化用户级凭据与默认区服（cn|global）
dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll init `
  --client-id <id> --client-secret <secret> --realm cn

# 显式传入凭据 JSON 从 FFLogs 分析或生成副本轴（多阶段副本优先用 analyze-encounter + compose-encounter）
dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll analyze-encounter `
  --encounter <id> --realm cn --credentials config/local/fflogs.json --cache-dir artifacts/timeline-gen/cache --out <out.analysis.json>
dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll generate-encounter `
  --encounter <id> --realm cn --credentials config/local/fflogs.json --out <out.encounter.json>

# 基于副本轴生成职业轴与审查报告
dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll generate-job `
  --encounter-file <in.encounter.json> --profile <name|path> --out <out.job.json>
dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll inspect `
  --encounter-file <in.encounter.json> --job-file <in.job.json>
```

- boss 轴：`test/AEAssist4.Simulation/Schedules/*.json`（schema 4，契约 `docs/contracts/fight-schedule.md`），宿主 `FightSchedules.LoadDirectory` 注册，模拟器 `--schedule=<id>` 直接使用。
- 完整副本轴/职业轴生成与 L1–L5 校验流程见 `aeassist4-encounter-timeline`、`aeassist4-job-timeline`、`aeassist4-timeline-verify` 与 `acr/tools/AEAssist4.Timeline.Validator/`（`generate-encounter` / `generate-job` / `inspect` / `validate`）。
