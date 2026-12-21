# 运行时自动更新

Debug 构建始终直接加载本地 Core。Release 构建启用自动更新时，Loader 启动时先读取 COS 上的 `versions.json` 与默认版本（`latest`）的 `manifest.json`，巡检本地内容后停在管理窗口里，**默认选中最新版但不自动加载**；Core（必需组件 + 内置 ACR）与每个可选内容包（如官方时间轴数据 `Timelines/`、时间轴创作 CLI `TimelineSkills/`）各自独立展示状态、独立安装/更新/卸载，用户确认启动后再加载 Core。已安装最新版时窗口仍会保留，用户可以选择旧版本回退或单独维护可选包。更新失败时窗口保留，可重试或改用已安装版本。

## 主界面版本号

- Core 在构建时基于仓库根的 `version.json`（及可选 `AEAssistReleaseBump` / `AEAssistReleaseVersion`）推导目标版本并写入 `AssemblyInformationalVersion`，构建日期写入 `BuildDate`。发布脚本指定 `-VersionFile` 时，构建和打包使用同一份版本文件。Loader 仍独立维护自己的程序集版本。
- Debug 显示构建版本和 `Debug` 标识。Release 在线加载优先显示实际安装的版本；直接加载本地内容或回滚后，只有运行目录和 Core 的 SHA-256 匹配安装记录时才采用记录中的版本。无匹配记录、旧 Loader 或模拟器使用 Core 自带的构建版本。构建日期不受下载和解压时间影响。

## 主窗口更新日志

- Release 升级后首次打开主窗口，右侧按版本从新到旧显示「上次已读版本 < 版本 ≤ 实际运行版本」的条目。只打开设置、只显示悬浮图标或未打开窗口就退出不会标为已读；从左侧「更新日志」可以回看全部历史。它与职业面板里各 ACR 自己的日志独立。
- 配置字段 `LastSeenReleaseVersion` 只在首次建立基线和实际绘制日志后保存。没有记录时，Core 在 Loader 确认前读取匹配本次版本的 `runtime-state.json → pendingApply.previousReleaseVersion`；新装或无法确定旧版本时从当前版本开始，不主动显示历史。回退不降低已读版本，Debug 仅允许手动查看。
- 构建 Core 时，`tools/generate-release-notes.mjs`（Node.js 20+）从 `tools/release-notes.seed.json` 的历史基线继续，按主线 `version.json` 的变更划分发布区间（`schemaVersion: 1` 记录下一版，递增前版本号标记刚发布的内容；`schemaVersion: 2` 记录已发布版本，提交本身即边界；`v1 → v2` 迁移提交不生成发布区间）。本地/发布构建分别包含上次发布后至 HEAD 的非合并提交，包括合入分支的改动。发布前先提交功能代码，发布成功后单独提交版本号更新，使用一键发布脚本时后者自动完成。未提交的工作区改动不进入日志。
- [提交规范](../CONTRIBUTING.md)由本地 Hook、PR 检查和发布日志提取共用。公开条目按「新增功能」「功能优化」「职业调整」「问题修复」分组，同版中文文案去重。职业范围优先归入职业调整，内部类型或范围默认不展示；Git 生成的 `Revert "..."` 提交默认不展示（可在正文写 `Release-Note:` 显式说明）。可在正文用多条 `Release-Note: 中文说明` 覆盖标题，`Release-Note-en: English text` 按顺序全部配对或全部省略；缺少英文时保留中文。`Release-Note: skip` 单独使用。无公开条目的版本显示维护提示。
- 运行 `node tools/generate-release-notes.mjs version.json --check` 预览常规版本（`y+1, z=0`），加 `--bump patch` 预览小版本（`z+1`），加 `--markdown <路径或->` 导出 Discord 适用的 Markdown 更新日志（搭配 `--version <x.y.z>` 也可重新导出已发布版本），省略 `--check`/`--markdown` 输出完整 JSON。开发构建缺少 Git 历史时回退到已有基线。一键发布要求完整历史（浅克隆仍报错），若未发布区间存在已合入的不规范提交仅输出警告、不阻断发版；旧版本宽松解析，不改写历史。结果嵌入 Core，用户无需 Git、Node 或联网读取日志。

## 触发与加载顺序

`Plugin` 构造时订阅 `UiBuilder.Draw` 并调用 `RuntimeUpdateService.Start()`，网络与文件操作在后台任务执行；`CoreBridge.Load` 与 Dalamud 服务注入仍由 `IFramework.RunOnFrameworkThread` 回到宿主框架线程：

```
Load config + runtime state
  → apply pending rollback (pendingModuleApply / stale pendingApply)
  → GET versions.json + GET <selected>/manifest.json
  → inspect Core & optional modules independently → show Ready manager window
  → user may install/update/uninstall optional modules or update Core only (stays in Ready)
  → user launches ("Update & Launch" / "Launch AEAssist4" / "Launch Installed")
  → if Core changed: plan (Core scope) → backup → download (chunked progress) → verify & move → delete stale → pendingApply
  → CoreBridge.Load(runtimeRoot) + CoreEntry.Initialize(..., runtimeRoot)
  → success: ConfirmCoreLoaded (set Completed, clear pendingApply, cleanup backups/temp)
  → failure: rollback & retry once or return to Ready with error banner
```

- **启用更新时先管理再加载**：`Start()` 探测索引与清单，若检测到 `latest` 携带更高版本的 `loader` 自举包且 `autoUpdateLoader=true`，会自动完成 Loader 文件替换（Windows 锁盘时走同目录改名旁路 `*.loader-old-*` 并于下次启动清理），随后停在管理窗口；用户可在 `/xlplugins` 重载插件使新 Loader 生效。可选包操作就地完成并停在窗口；只有用户触发启动动作才加载 Core。
- **Loader 单向自举**：`AEAssist4.Loader` 保持 `AssemblyVersion=0.0.0.1`，构建期将 `version.json` 写入 `AssemblyMetadata("LoaderReleaseVersion")`。自举更新只从 `latest` 升级、永不随回退旧版 Core 而降级。
- **单包独立作用域**：更新或卸载可选包使用独立事务槽 `pendingModuleApply`，只更新 `moduleVersions[id]` 与该包的受管文件，不触碰 Core 版本与 `pendingApply`；`UpdateCoreOnly` 同样保留已有可选包的受管文件与版本记录。
- **就地更新**：目标是当前解析出的运行时根（Loader 目录或 `{ConfigDir}/Runtime`），不创建 `Runtime/Staging`。
- **目录布局与发布包一致**：新版本不再分发独立的 `Resources/`；Loader 仍兼容旧清单中的该目录。清单里的 `Core/`、`TimelineSkills/`、`Timelines/`、`ACR/` 一律落到运行时根下的同名子目录；`CoreDirectory` 在全新安装时就是 `{root}/Core`，`Core/*` 不会再平铺到 Loader 旁边。读取侧仍兼容平铺与旧 `AEAssist4/` 布局，更新成功后安装器把这些平铺受管文件迁入 `Core/`。
- **只删受管文件**：state 记录上次成功发布的 `managedFiles`；版本切换时只删除「上次受管、本次清单没有」的文件，且限定 `Core/`、`Resources/`、`TimelineSkills/`、`Timelines/_baseline/` 与本次清单中 ACR 包目录。用户配置 `Config/`、日志 `Log/` 与第三方时间轴仓库 `Timelines/<其它仓库>/` 不受影响。
- **ACR**：清单里 `ACR/<包名>/...` 按整包受管。含 `.acr-source.json` 的目录由外部 ACR 仓库管理，Loader 跳过该包（不下载、不删除）。
- **官方时间轴随包更新**：`Timelines/_baseline/**` 由清单 `module: timelines` 受管（官方仓库），随版本增删；清单只接受该前缀，其它 `Timelines/*` 路径被拒绝，第三方仓库永远不进入受管集合。

## 版本索引与版本目录

- 默认索引 URL：`https://aeassist-4-1257185819.cos.ap-hongkong.myqcloud.com/AEAssist4/Release/versions.json`。
- 每个主版本一个完整目录：`<prefix>/<version>/`，其中包含该版本的 `manifest.json` 与主程序/内置 ACR 文件；切换主版本只切换 Core 与内置 ACR，不强制牵连独立可选包。
- 每个独立发布的可选内容包（`timelines`、`timeline-skills`）使用独立频道目录：`<prefix>/modules/<id>/<modVersion>/`，由 `versions.json → modules.<id>` 索引，与主版本生命周期完全解耦（单独更新时无需修改 `version.json` 或发布新 Core）。若索引未列出 `modules.<id>`，Loader 自动回退到所选 Core 清单内的旧式 `optionalModules`。
- `versions.json` 只列最近的三个主版本（发布工具滚动保留），`latest` 是最高版本；每个独立模块同样保留最近三个版本；索引格式见 [contracts/auto-update-manifest-v1.md](contracts/auto-update-manifest-v1.md)。
- 版本号是严格的 `major.minor.patch`（`x.y.z`，如 `1.0.8`、`1.1.0`、`1.1.1`）：`x` 为架构大版本，`y` 为常规发布（自增 `y` 并将 `z` 归 `0`），`z` 为小改动发布（仅自增 `z`）。仓库根 `version.json`（`schemaVersion: 2`）记录「最近一次已发布的 Core 版本」（兼容 `schemaVersion: 1` 记录下一版本）；独立模块版本由发布工具读取远端 `versions.json → modules.<id>` 后按内容指纹（`releaseId`）自动判定是否递增。
- 下载 URL = 对应清单目录 + `files[].path`；只允许 `https://`（本机测试允许 `http://localhost`）。
- 单文件上限 512 MiB，全量上限 4 GiB；`sha256` 缺失或非法即拒绝。

## 安全与恢复

- 所有下载先写同目录 `*.tmp-<guid>`，校验大小与 SHA-256 后再 `File.Move(overwrite)`；任一文件失败则清理临时文件、回滚本次已替换文件并保持 `runtime-state.json` 旧值。
- `pendingApply` 在移动/删除文件前落盘，包含被替换文件、**被删除的旧版本文件**的备份路径，以及切换前的 `releaseVersion`/`releaseId`/`managedFiles`。进程在更新中途被终止时，下次启动先回滚再探测版本。
- 备份目录 `{ConfigDir}/RuntimeBackup/<releaseId>`；成功后按 `keepBackupsDays` 保留最近若干天。关闭 `backupBeforeUpdate` 后，被替换/删除的文件在回滚时没有可恢复副本，Loader 会保留当前状态并继续启动。
- 更新失败不自动加载旧版：窗口保留并显示错误，用户可「重试」或「使用已安装版本」；「使用已安装版本」会先回滚未完成的 `pendingApply`。
- HTTP 索引/清单上限分别为 256 KiB / 8 MiB；`Content-Length` 与读入字节不一致视为失败。

## 配置

`{ConfigDir}/loader.config.json`（`PluginConfigDir` 即 Dalamud 插件配置目录）：

```json
{
  "autoUpdate": false,
  "autoUpdateLoader": true,
  "indexUrl": "https://aeassist-4-1257185819.cos.ap-hongkong.myqcloud.com/AEAssist4/Release/versions.json",
  "selectedVersion": "1.0.1",
  "backupBeforeUpdate": true,
  "keepBackupsDays": 7
}
```

- Debug 构建忽略 `autoUpdate`，不创建或改写共享配置。Release 构建默认 `autoUpdate=true`，可通过配置关闭。跳过更新时不显示检查或版本选择窗口；本地 Core 加载失败仍会显示错误。
- `selectedVersion` 记录用户上次选择的版本；每次启动仍默认选中 `latest`，用户手动切换时才写回。
- 环境变量覆盖：`AEASSIST4_INDEX_URL`（索引地址，便于测试前缀）、`AEASSIST4_SKIP_UPDATE=1`（本次强制跳过版本选择）；旧变量 `AEASSIST4_MANIFEST_URL` 会迁移为索引地址。
- 运行期状态：`{ConfigDir}/runtime-state.json`，记录 `runtimeRoot`、`releaseVersion`、`moduleVersions`、`managedFiles`、`pendingApply`、`pendingModuleApply`。
- 日志：`{ConfigDir}/Updater.log`（超过 2 MB 自动裁剪）；失败的详细信息同时写入 Dalamud 日志。

## 更新窗口

启动管理窗口（独立 `LoaderTheme` 浮岛风格，纯 `ImGui` + `ImRaii`，不依赖 Core / `ImGuiEx`）：

- **主程序 (Core) 卡片**：显示当前已装版本、状态胶囊（已是最新 / 可更新 / 可回退 / 待启动 / 需修复 / 未安装）、目标版本下拉框与仅 Core 差量大小；支持「仅更新主程序」停留在窗口，或底部直接「更新并启动」。
- **可选内容包列表**：每个 `optionalModules` 条目独立成卡，展示各自已装版本、体积与差量，提供独立的「安装 / 更新 / 修复」与「卸载」按钮，操作后停留在窗口。
- **批量更新**：当主程序与已安装可选包中有 2 项及以上存在更新时，底部显示「全部更新」（仅更新已安装组件，不自动安装未装包）。
- **活动进度与回执**：准备/备份/下载/写入/清理阶段展示实时字节进度与当前文件，下载阶段支持取消并安全回到面板；任何错误均以红色提示卡片保留窗口，可重试或改用已安装版本继续。
- Core 本身加载失败时保留窗口；若刚应用过更新，Loader 自动回滚并重试一次。
- 文案键与中英文案见 `src/AEAssist4.Loader/Updater/LoaderLocalization.cs` 与 `Updater/loader-loc.json`。

## 发布工具

`tools/AEAssist4.ReleaseTool`（GUI / CLI）与 `tools/AEAssist4.ReleaseTool.Core`（纯逻辑，供测试）。

### 一键打包 + 发布

```powershell
# 只做一次：复制配置模板并填写 bucket / region / secretId / secretKey
New-Item -ItemType Directory -Force config/local | Out-Null
Copy-Item tools/AEAssist4.ReleaseTool/release.config.example.json config/local/release.json
.\publish-release.bat                # 常规发布：y+1、z 归 0（如 1.0.8 → 1.1.0），成功后写回并推送 version.json
.\publish-small.bat                  # 小版本发布：仅 z+1（如 1.1.0 → 1.1.1），成功后写回并推送 version.json
```

`publish-release.bat` 只是启动器（`powershell -NoProfile -ExecutionPolicy Bypass -File tools/publish-release.ps1 %*`），`publish-small.bat` 则委托 `tools/publish-small.ps1` 以 `-Bump patch -LogPrefix publish-small` 调用同一流程：提交检查与更新日志预览（同步导出 Discord Markdown 到 `Output/Release/ReleaseNotes-<version>.md`）→ `build-release.bat`（Release/x64 宿主 + ACR + TimelineSkills + OssRelease + 本地分发 zip）→ 构建发布工具 → `Output/Tools/ReleaseTool/AEAssist4.ReleaseTool.dll --publish --version-file version.json --bump <mode>` → 提交并推送 `version.json`。每个阶段的完整输出写进 `artifacts/agent-logs/<publish-release|publish-small>.{notes,build,tool,publish,git}.log`；发布成功后 CLI 把实际发布的版本写回 `version.json`，脚本以 `chore(release): 更新发布版本号为 <version>` 单独提交（需大版本迭代可传 `-Bump major`）。

脚本结束时会用 Windows 消息框汇报结果：成功（信息）、完成但有警告（警告，例如 COS 已发布但 `git push` 失败）、失败（错误，弹窗里直接给出阶段名、原因、该阶段日志末 25 行与完整日志路径）。交互模式下发布完成后会自动将本次导出的 `Output/Release/ReleaseNotes-<version>.md` 复制到剪贴板并在弹窗中注明路径。CI 或自动化调用加 `-NoPrompt`（或设 `AEASSIST4_RELEASE_NOPROMPT=1`）跳过弹窗与剪贴板写入，只把相同结论打印到控制台；退出码非 0 表示「发布未完成」。发布失败时 `version.json` 不变，可直接重试。

配置默认 `config/local/release.json`（已被 `.gitignore` 的 `config/local/` 忽略），也可用 `AEASSIST4_RELEASE_CONFIG` 或 CLI `--config <file>` 指定。首次发布或删除/重命名过资源文件后，先跑一次 `.\build-release.bat clean`，避免增量输出里残留旧文件。

### 独立发布可选包（`timelines` / `timeline-skills`）

如果只更新官方时间轴数据（`acr/config/timelines/_baseline`）或时间轴创作工具（`TimelineSkills`），无需发布新的 Core 版本，也无需改动或提交 `version.json`：

```powershell
.\publish-module.bat timelines           # 只校验并发布官方时间轴（不编译 Core / ACR）
.\publish-module.bat timeline-skills     # 按需打包 TimelineSkills 冒烟并发布
.\publish-module.bat all                 # 同时检查并发布变更的可选包
.\publish-module.bat timelines -DryRun   # 仅对比云端差异，不上传
```

`publish-module.bat` 实际调用 `tools/publish-module.ps1`：跳过提交信息检查与 `version.json` 自增，按远端 `versions.json → modules.<id>` 比对内容 `releaseId`——内容无变化自动跳过，有变化则递增该模块的 patch 版本并上传到 `<prefix>/modules/<id>/<modVersion>/`，随后原子更新 `versions.json`（保留最近 3 个模块版本）。可用 `-ModuleVersion <x.y.z>` 显式指定版本号、`-Force` 强制发布、`-SkipBuild` 复用已有构建产物。

全量发布（`publish-release.bat`）默认将主程序与可选包拆开：主版本 `<version>/manifest.json` 只含 Core + ACR（+ Loader 自举包），同时自动检查 `OssRelease/Timelines/_baseline` 与 `OssRelease/TimelineSkills` 是否相对云端有变更，仅在有变更时同步到 `modules/<id>/` 并随同一份 `versions.json` 生效；加 `-SkipModules`（或 CLI `--skip-modules`）可跳过自动同步，仅发布主程序。WPF GUI 顶部的「发布目标」下拉框同样支持在完整版、仅主程序与独立可选包之间切换。

### 本地分发 zip

`build-release.bat` 最后一步会调用 `tools/package-local-bundle.ps1`，生成 `Output/<Configuration>/AEAssist4-<version>-win-x64.zip`（通常约 31 MB）：

- 根目录为 `AEAssist4/`，含 Loader 根文件、`Core/`、`TimelineSkills/`、`Timelines/` 和全部 23 个 ACR 包；已排除 `.pdb`、`.xml`、`Log/`、`*.log`、`*.tmp-*`。
- 版本号按目标版本解析（`version.json` 为 `schemaVersion: 2` 时按 `AEAssistReleaseBump` 推算，默认常规版 `y+1, z=0`）；zip 只用于分发，不会上传到 COS。
- 单独重跑：`powershell -NoProfile -ExecutionPolicy Bypass -File tools/package-local-bundle.ps1 -Configuration Release`。
- 接收方解压到 Dalamud 插件目录后即可使用；若要完全避免联网下载，在 Loader 版本窗口点「使用已安装版本」，或把 `{PluginConfigDir}/loader.config.json` 的 `autoUpdate` 设为 `false`。

配置字段（camelCase）：

| 字段 | 说明 |
|---|---|
| `bucket` / `region` / `prefix` | COS 目标；默认 `aeassist-4-1257185819` / `ap-hongkong` / `AEAssist4/Release` |
| `secretId` / `secretKey` | COS 凭据；文件含明文密钥，禁止提交 |
| `source` / `acr` | 相对仓库根的输入目录；默认 `Output/Release/OssRelease` / `Output/Release/ACR` |
| `packages` | 要发布的 ACR 包目录名；空列表表示全部非外部包 |
| `includePdb` / `keepStale` | 是否带 `.pdb`、是否跳过版本目录内的陈旧文件删除 |

版本号不在配置里：CLI 读取 `version.json` 并按 `--bump`（默认 `minor`，可选 `patch`/`major`）计算目标版本（可用 `--version-file` / `--version` 覆盖），GUI 在「发布版本」下拉框切换常规/小版本/大版本预览。

### 手动 CLI

```powershell
dotnet Output/Tools/ReleaseTool/AEAssist4.ReleaseTool.dll                      # GUI
dotnet Output/Tools/ReleaseTool/AEAssist4.ReleaseTool.dll --validate-only      # 只生成清单
dotnet Output/Tools/ReleaseTool/AEAssist4.ReleaseTool.dll --dry-run            # 只对比云端
dotnet Output/Tools/ReleaseTool/AEAssist4.ReleaseTool.dll --publish            # 常规发布（y+1, z=0）并写回 version.json
dotnet Output/Tools/ReleaseTool/AEAssist4.ReleaseTool.dll --publish --bump patch  # 小版本发布（z+1）并写回 version.json
dotnet Output/Tools/ReleaseTool/AEAssist4.ReleaseTool.dll --publish --config config/local/release.json
dotnet Output/Tools/ReleaseTool/AEAssist4.ReleaseTool.dll --publish --skip-modules                  # 仅发布主程序与 ACR，不同步可选包
dotnet Output/Tools/ReleaseTool/AEAssist4.ReleaseTool.dll --validate-only --module timelines        # 单独校验官方时间轴清单
dotnet Output/Tools/ReleaseTool/AEAssist4.ReleaseTool.dll --dry-run --module timeline-skills        # 仅对比时间轴工具云端差异
dotnet Output/Tools/ReleaseTool/AEAssist4.ReleaseTool.dll --publish --module timelines              # 单独发布官方时间轴（不动 version.json）
dotnet Output/Tools/ReleaseTool/AEAssist4.ReleaseTool.dll --delete-version 1.0.0 --config config/local/release.json  # 删除远端版本目录并从 versions.json 移除
```

优先级：命令行参数 > 配置文件 > 环境变量（`TENCENTCLOUD_SECRET_ID` / `TENCENTCLOUD_SECRET_KEY`）> 默认值。

- 清单写到 `Output/Release/ReleaseManifest.json`（本地对照用，不直接上传为云端 `manifest.json`）。
- 发布顺序：版本目录普通文件（4 并发）→ `<version>/manifest.json` → `versions.json`（最后切换索引）→ 删除过期版本目录（保留最近 3 个）→ 删除本版本目录内陈旧文件（`--keep-stale` 跳过）。
- 发布前用 `exists` + `HEAD` 校验云端对象；清单 JSON 的字段名与 Loader 反序列化一致（camelCase）。
- 日志：`%LOCALAPPDATA%/AEAssist4/release-tool.log`；GUI「打开日志」按钮可直接打开。

## 验证

```powershell
dotnet build src/AEAssist4.Loader -c Debug -p:Platform=x64
dotnet build tools/AEAssist4.ReleaseTool -c Debug -p:Platform=x64
powershell -NoProfile -ExecutionPolicy Bypass -File .agents/scripts/verify.ps1 -Scope host
```

单元测试：`test/AEAssist4.CombatRoutine.Tests/Loader/`（路径规则、索引/清单解析、计划、状态、安装器回滚）；发布工具侧在 `ReleaseTool/`（版本号/索引、配置、清单构建）。

手动端到端：COS 上传一个测试前缀 → 修改 `loader.config.json` 的 `indexUrl` 指向它（或设置 `AEASSIST4_INDEX_URL`）→ 启动游戏观察 `{ConfigDir}/Updater.log` → 选择版本并确认 `Core/` 与 `runtime-state.json` 已更新；再模拟断网确认窗口可重试、可改用已安装版本。
