# 真机训练假人测试：部署检查与取数流程

真机测 ACR 时有三类互补读数：

| 目的 | 工具 | 落点 |
|---|---|---|
| 查询当前状态与最近裁决 | 调试接口（只读回环 HTTP RPC） | 发现文件 `Log/debug-rpc.json` |
| 单场战斗结构化事件复盘 | `tools/combat-log-analyzer.mjs`（支持 `.jsonl` / 目录 / `.zip`） | `Log/combats/*.jsonl` |
| 回看近几秒完整动作与帧变化 | 世界探针（`WORLD` 日志）+ 主日志 | `Log/Log-*.log` |
| 离线对照相同字段 | 模拟器离线跑道 | `Output/<Config>/Log/Simulator/Log-*.log` |

字段级排查见 [.agents/skills/aeassist-diagnose/SKILL.md](../.agents/skills/aeassist-diagnose/SKILL.md)、[.agents/skills/aeassist-combat-log/SKILL.md](../.agents/skills/aeassist-combat-log/SKILL.md)、[combat-log-schema-v1.md](combat-log-schema-v1.md) 与 [world-probe.md](world-probe.md)。

## 1. 构建与产物核对

```powershell
dotnet build AEAssist4.sln -c Release -p:Platform=x64
dotnet build acr/AEAssist.ACR.sln -c Release -p:Platform=x64
```

- 启动日志首行 `AEAssist4 initialized ... buildUtc:` 与 `logDir:` 对应实际加载的构建时间与目录；核对部署目录中 `AEAssist4.dll` 修改时间晚于最新源码修改。
- 若修改了职业动作表（如 `src/AEAssist4.Jobs/Bard/BardActionTable.cs`），须跑 `acr/test/AEAssist4.CombatRoutine.AcrTests` 验证事实哈希与模拟行为一致。

## 2. 真机开关

| 开关 | UI 位置（`ConfigWindow.cs`） | 默认值 | 生效时机 |
|---|---|---|---|
| 调试接口 | 设置窗口「调试接口」→「启用调试接口」 | 关（端口 `27183`，不扫端口） | 当帧调用 `Start()`/`Stop()` |
| 世界探针 | 设置窗口「世界探针」→「记录世界探针日志」 | 关 | 当帧重读 `ProbeSettings` |

环境变量 `AEASSIST_PROBE=0` 会优先于配置关闭探针；真机测试前确认未设置该变量。发现文件不存在即表示端点未启动，不做端口扫描。

## 3. 调试接口预检

在宿主运行中执行 `tools/debug-rpc-preflight.ps1`（除 `POST /loglevel` 切到 debug 后还原外全部只读）：

```powershell
# 自动查找真机或模拟器发现文件
powershell -NoProfile -ExecutionPolicy Bypass -File tools/debug-rpc-preflight.ps1

# 指定插件目录
powershell -NoProfile -ExecutionPolicy Bypass -File tools/debug-rpc-preflight.ps1 -BaseDir "$env:APPDATA\XIVLauncherCN\plugin\AEAssist4"
```

退出码：`0` = 全部通过（末行输出 `ALL OK`），`1` = 存在失败项，`3` = 未找到有效发现文件（脚本按 `pid` 忽略残留文件）。

核心检查项：

| 请求 | 期望 | 说明 |
|---|---|---|
| `GET /where`（无令牌） | `401` | 令牌校验生效 |
| `GET /where`（`Authorization: Bearer` 或 `?token=`） | `200` | 返回已注册的 13 个 section：`actions`、`identity`、`frame`、`state`、`window`、`scheduler`、`verdicts`、`targetSelection`、`config`、`stats`、`runtime`、`duty-flow`、`mechanics` |
| `POST /where` | `405` | 方法校验生效 |
| `GET /query?path=identity` | `200` | 含 `rotationKey`、`jobId`、`diagnosticsEnabled` |
| `GET /query?path=verdicts` | 诊断开时 `200`；关时 `404` | 关时 `/snapshot` 的 `failures` 记 `verdicts = NotPublished` |
| `GET /query?path=stats` | `200` | 含 `gcdBaseMs`、`gcdDurationMs`、`skillSpeed` 等属性 |
| `GET /query?path=frame.noSuchField` | `404` + `availableKeys` | 投影层键枚举正常 |
| `GET /snapshot` | `200` | 含 `failures` 与 `truncatedSections` |
| `Host: evil.example` | `403` `forbidden-host` | DNS rebinding 防护生效 |

`runtime.boundaryFailures.sites` 按最近发生时间倒序列出边界兜底次数 `count`、异常类型 `exception` 和最近发生距今毫秒数 `ageMs`。默认最多返回 32 个位置，同一毫秒优先列出累计次数较多的位置。`totalSites` 是已记录的位置总数，列表未完整返回时带 `sitesTruncated: true`。同一位置每分钟最多输出一个 `combat.boundary_fallback` 样本。`overflow` 统计超过 512 个不同位置后的额外异常。

## 4. 开测前自检清单

1. 部署目录的 `AEAssist4.dll` 与 `AEAssist4 initialized ... buildUtc:` 对应最新一次构建。
2. 日志中无 `World probe is not registered` 警告，且出现 `ACR heartbeat`。
3. 勾选「启用调试接口」后 `Log/debug-rpc.json` 出现（含 `url` / `token` / `pid`），运行 `tools/debug-rpc-preflight.ps1` 返回 `ALL OK`。
4. 进入战斗状态后 `/query?path=identity.diagnosticsEnabled` 为 `true`，且每次出招 `/query?path=verdicts` 的 `sequence` 递增。

## 5. 采集与分析

1. 攻击训练假人 2–3 分钟，覆盖常规循环、断歌、切目标、出射程与开关切换。
2. 先读 `/snapshot` 的 `failures`，确认 `verdicts` 已发布；再查 `verdicts.lastSubmitFailure.code`（想动未动）与 `verdicts.lastNoDecision`（无决策）。
3. 使用 `tools/combat-log-analyzer.mjs` 分析 `Log/combats/` 或 `pack-combat-logs.bat` 打包出的 `.zip`，或用 `tools/probe-report.ps1` 汇总主日志与离线日志对照：

```powershell
# 结构化战斗日志：列出场次、总览与自动诊断（支持 .jsonl / 目录 / .zip）
node tools/combat-log-analyzer.mjs list "$env:APPDATA\XIVLauncherCN\plugin\AEAssist4\Log"
node tools/combat-log-analyzer.mjs summary "$env:APPDATA\XIVLauncherCN\plugin\AEAssist4\Log" --fight 1
node tools/combat-log-analyzer.mjs diagnose "$env:APPDATA\XIVLauncherCN\plugin\AEAssist4\Log" --fight 1 --focus all

powershell -NoProfile -ExecutionPolicy Bypass -File tools/probe-report.ps1 `
  -LogPath "$env:APPDATA\XIVLauncherCN\plugin\AEAssist4\Log\Log-<timestamp>.log"

powershell -NoProfile -ExecutionPolicy Bypass -File tools/probe-report.ps1 `
  -LogPath '<真机日志>' -Compare 'Output\Release\Log\Simulator'
```

## 6. 正常边界现象

- **无 `debug-rpc.json`**：端点未开启或已正常退出（退出时自动删除；强杀残留文件由预检脚本按 `pid` 跳过）。
- **`503 framework-thread-timeout`**：框架线程阻塞超过 2000 ms（`DebugRpcServer.RequestTimeout`），检查 `verdicts.frameSequence` 与 `lastFrameAtMs` 是否推进。
- **`429 busy`**：并发请求超过 4 个（`DebugRpcServer.MaxConcurrentRequests = 4`），超出请求直接拒绝不入队。
- **主日志缺失个别行**：Serilog 异步 sink 满时静默丢行，实时最终态以调试接口 `verdicts` 为准。
- **`stats.skillSpeed` 为 `null`**：当前帧未能读到属性，`gcdDurationMs` 仍反映客户端复唱结果。
