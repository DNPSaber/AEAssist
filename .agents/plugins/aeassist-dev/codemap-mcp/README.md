# codemap MCP 服务

给 agent 用的「先看地图、再按 `file:line` 读」工具：标准 **MCP stdio 服务**，只依赖 Node 标准库（Node ≥ 20）。

- **加载方式**：作为工作区插件 `.agents/plugins/aeassist-dev/` 的一部分，由 `.agents/plugins/aeassist-dev/mcp_config.json` 声明，Antigravity 打开本仓库时自动拉起（`node ${PLUGIN_ROOT}/codemap-mcp/server.mjs --root ${PLUGIN_ROOT}/../../..`）；仓库根 `.mcp.json` 同时为其他 MCP 客户端提供兼容声明（`node .agents/plugins/aeassist-dev/codemap-mcp/server.mjs`）。
- **改代码后自动增量更新**：进程内 `fs.watch` 盯住仓库，防抖后按 `mtime + size` 只重解析变了的文件。
- **缓存位置**：`.agents/cache/codemap/`（`index.json`、`CODE_MAP.md`、`config.json`，已 gitignore）。
- **工具名**：MCP 原始工具名为 `codemap`（8 个 op）；不同客户端暴露名不同：
  - Antigravity：`aeassist-dev_codemap` / `codemap`
  - Claude Code：`mcp__codemap__codemap`
  - 无 MCP 挂载时的 CLI 兜底：`node .agents/scripts/codemap.mjs <op> [arg]`

## 自动加载与自动刷新

启动链路：

1. 客户端启动 → 按 `mcp_config.json` 或 `.mcp.json` 的 `command/args` 拉起 `server.mjs`；
2. MCP 客户端先做版本协商探测（只发 `server/discover`）。本服务对它回 `METHOD_NOT_FOUND`（`dispatch` 未知方法分支），SDK 自动回退到 2025-era 的 `initialize`；探测进程**不会**建索引（`initialize` 才调用 `startService`）；
3. 正式进程收到 `initialize` 后挂 `fs.watch`，并在后台对齐全量一次（补上停机期间的改动）；
4. 之后文件事件 → 防抖 → 增量重建 → 重写 `.agents/cache/codemap/CODE_MAP.md`。

刷新细节：

- **增量**：`mtime + size` 没变的文件直接复用上次解析结果（`buildIndex`）；
- **防抖 + 合并**：默认 3000 ms，连续保存合成一次；重建期间再来事件会在本轮结束后补一轮（`createIndexer` 内 `schedule` / `build`）；
- **不自激**：`IGNORED` 名单包含 `.git` / `.vs` / `.idea` / `bin` / `obj` / `node_modules` / `Output` / `artifacts` / `.superpowers` / `.dsh` / `.agents` / `.claude` / `.tmp` / `packages`，配合 `TEMP_SUFFIX` 临时文件后缀过滤，`dotnet build` 与写索引不会触发重建（`lib/watch.js`）；
- **工具调用兜底**：`maxAgeMs` 默认 0，每次工具调用都经 `ensureFresh` 做一次增量校验（扫目录 + `stat`，没变的文件不重解析），所以即使 `fs.watch` 漏事件也不会读到旧索引；想跳过每次校验的 `stat` 开销可把 `maxAgeMs` 调到 `120000`；
- **地图不白写**：只有解析过新文件、文件数变化、首次启动或配置重载时才重写 `CODE_MAP.md`（`createIndexer` 内 `build` 的 `changed` 判定），普通的无变化查询不会重写文件；
- **单进程**：watch 挂在 MCP 服务进程上，进程退出（客户端关闭、插件重载、崩溃重连）即释放。

## 工具的 8 个 op

调用方式是 MCP 的 `tools/call`（工具定义见 `server.mjs` 的 `TOOL`）：

| op | 用途 | 典型参数 |
|---|---|---|
| `map` | 目录结构 + 文件量 + 该目录的顶层类型 | `{op:"map", path:"src/AEAssist4", depth:2}` |
| `outline` | 单文件符号树（行号 + 签名） | `{op:"outline", path:"src/AEAssist4/App.cs"}` |
| `find` | 按名字找定义，可 `/正则/` | `{op:"find", query:"Scheduler", kind:"type"}` |
| `read` | 按符号取源码（用索引里的起止行切） | `{op:"read", name:"AEAssist4.App.Loc"}` |
| `refs` | 标识符出现位置（词法级，按文件聚合） | `{op:"refs", name:"ServiceRegistrar"}` |
| `stats` | 仓库规模、最大文件、工程引用图 | `{op:"stats"}` |
| `index` | 增量校验；`force:true` 全量重解析并重写 `CODE_MAP.md` | `{op:"index", force:true}` |
| `config` | 读/改服务参数 | `{op:"config", action:"set", key:"debounceMs", value:"5000"}` |

`root` 参数可以临时换一个仓库；不传就用服务配置的 `root`。

需要**完整重建**（索引格式升级、怀疑缓存坏了、或者就是想从头来一遍）时调用 `{op:"index", force:true}`：全部文件重新解析（`reused=0`）并重写 `CODE_MAP.md`；不带 `force` 的 `op=index` 只是做一次增量校验。无 MCP 时可用 CLI 兜底：

```powershell
node .agents/scripts/codemap.mjs outline src/AEAssist4/App.cs
node .agents/scripts/codemap.mjs find CombatScheduler
node .agents/scripts/codemap.mjs index --force
```

## 静态地图

`.agents/cache/codemap/CODE_MAP.md` 只有一份，内容是**总览**：工程表、顶层目录、语言分布、最大的 12 个文件。
逐文件/逐目录的符号不再落到静态文件——那部分正是 MCP 工具按需回答的东西：

- `op=map path=<目录>`：目录结构、文件量、顶层类型；
- `op=outline path=<文件>`：单文件符号与起止行；
- `op=read name=<符号>`：直接取源码。

旧的按目录拆页（`.agents/cache/codemap/map/**/_index.md`）会被 `removeOldPages` 自动清掉，连同变空的目录。

## 参数

配置文件是 `<root>/.agents/cache/codemap/config.json`（生成物，已 gitignore）。优先级：`DEFAULTS` < CLI/env（安装时的默认值）< 配置文件里显式写下的键（`lib/config.js` 的 `DEFAULTS`、`loadConfig`）。

| 键 | 默认 | 说明 |
|---|---|---|
| `root` | CLI/cwd | 要索引/监视的仓库根 |
| `watch` | `true` | 关掉就只按需索引 |
| `debounceMs` | `3000` | 变动后静默多久再重建 |
| `dirs` | `[]` | 只监视这些子目录（相对 `root`）；空 = 整个仓库 |
| `autoExport` | `true` | 重建后是否重写 `CODE_MAP.md` |
| `exportDir` | `.agents/cache/codemap` | `CODE_MAP.md` 输出目录（相对 `root`） |
| `maxAgeMs` | `0` | 工具调用前允许复用内存索引的时长；0 = 每次都做增量校验 |

改参数有三种方式：

1. 跟 agent 说，让它调 `{op:"config", action:"set", key:"debounceMs", value:"5000"}`；
2. 直接改 `.agents/cache/codemap/config.json`，服务监听该文件，保存后自动重读并重挂监听；
3. 改 `../mcp_config.json` 或仓库根 `.mcp.json` 里的 `args`（`--debounce-ms`、`--no-watch`、`--export-dir`、`--max-age-ms`、`--dirs a,b` 等），重启客户端（新会话）。

`handleConfig` 会把值写回 `.agents/cache/codemap/config.json` 并立即应用。

## 协议与排查

- 走 MCP 2025-era 的 `initialize` 握手；客户端给 `2024-11-05` / `2025-03-26` / `2025-06-18` / `2025-11-25` 就原样回，否则回 `DEFAULT_PROTOCOL_VERSION`（`2025-11-25`）（`server.mjs` 的 `LEGACY_VERSIONS`、`initialize`）。
- 客户端先探测 2026-07-28 的 `server/discover` 时，本服务在 `dispatch` 回 `-32601 Method not found`，SDK 会按“旧版服务”回退。
- 工具执行失败走 `isError: true` 的文本结果，模型看得到原因；协议/参数错误才走 JSON-RPC error。
- **stdout 只写 JSON-RPC**；日志一律走 stderr（`[codemap] ...`），排查时看客户端的 MCP 日志。

离线自检：

```powershell
node .agents/plugins/aeassist-dev/codemap-mcp/selftest.mjs
```

它会在真实仓库和临时目录里分别启动服务，覆盖 `server/discover` 回退、`initialize`、`tools/list`、`find`/`stats`/`config`、以及“改文件后不调工具、只靠 watcher 重建索引（含删除）”。

> 改 `.agents/plugins/aeassist-dev/codemap-mcp/` 自己的代码不会热更新：MCP 进程已经加载了旧模块。改完先跑自检，再在客户端里停用/启用 `aeassist-dev` 插件（或开新会话）让进程重连。

## 目录与源码

```
.agents/plugins/aeassist-dev/codemap-mcp/
├── server.mjs        # MCP stdio 入口：JSON-RPC 分派、工具定义、配置热重载
├── lib/config.js     # 默认值、CLI/env、配置文件读写
├── lib/watch.js      # fs.watch + 防抖 + 串行重建 + 地图导出
├── lib/indexer.js    # C#/Markdown/JS 解析、增量索引、各 op 查询
├── lib/export.js     # 索引 → 单文件 CODE_MAP.md 总览
├── selftest.mjs      # 协议 + 索引 + watch 自检
└── package.json
```

| 位置 | 核心符号 | 职责 |
|---|---|---|
| `server.mjs` | `TOOL` / `initialize` / `runTool` / `handleConfig` / `dispatch` | 工具 schema（8 个 op）、协议协商、请求分派与配置热重载 |
| `lib/config.js` | `DEFAULTS` / `parseArgs` / `normalizeValues` / `loadConfig` | 参数默认值、CLI 解析与配置文件读写 |
| `lib/watch.js` | `IGNORED` / `createIndexer` (`build` / `refresh` / `startWatcher` / `ensureFresh`) | `fs.watch` 过滤与挂载、防抖串行重建与按需导出 |
| `lib/indexer.js` | `buildIndex` / `ensureIndex` / `runOp` | `mtime + size` 增量索引、内存缓存与 8 个 op 查询实现 |
| `lib/export.js` | `exportCodeMap` / `removeOldPages` | 单文件 `CODE_MAP.md` 总览导出与旧目录分页清理 |
