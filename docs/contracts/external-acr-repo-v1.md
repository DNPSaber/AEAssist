# 外部 ACR 仓库规范（`acr-repo.json` v1）—— 已退役

> **状态：已退役（2026-12，S2 全量迁移）。** 旧 v1 外部 ACR「仓库」模型及其安装器、URL 探测、`acr-repo.json` 清单、界面「外部 ACR」仓库页签、`tools/package-acr-repo.ps1` 均已删除且不再受支持；`templates/ExternalAcr/acr-repo.example.json` 已随之移除。本文件仅保留历史契约信息供参考；现行外部 ACR 的分发/加载见 [combat-routine-package-authoring.md](../combat-routine-package-authoring.md) 与 [templates/ExternalAcr/README.md](../../templates/ExternalAcr/README.md)。

## 1. 现行外部 ACR 加载方式

- **目录加载**：外部 ACR 是放在 `ACR/` 根下的文件夹，每个包一个目录，入口程序集为 `<folder>/<folder>.dll`。没有仓库清单、没有按需下载/更新/安装器。
  - 用户可写根：`pluginConfigs/AEAssist4/ACR/`（运行时 `RuntimePathLayout.AcrRootDirectory`）。
  - 内置只读根：发布包安装目录 `ACR/`（`BundledAcrRootDirectory`；开发布局 `Output/<Config>/ACR/` 与用户根相同，此时 bundled 为 `null`）。
  - 两处同名/同 id 的解析、重载与 break-before-make 生命周期由 `RotationManager`/Rotation loader 处理（`src/AEAssist4/Modules/CombatRoutine/Rotation/`）。
- **作者工作流**（本地构建 → 复制 → 重载）：
  1. 复制 `templates/ExternalAcr/StarterAcr/`，以 `ProjectReference`（`Private=false`）引用宿主工程；4 文件规则链布局与命名/契约版本要求见模板 README。
  2. `dotnet build <Name>.csproj -c Release -p:Platform=x64 -p:AEAssistAcrRoot=.\out\ACR`（仓库外构建加 `-p:AEAssistRepoRoot=<AEAssist4>` 或 `AEASSIST4_REPO_ROOT`）。
  3. 离线校验：`AEAssist4.Timeline.Validator verify-acr --acr-dir .\out\ACR --acr <Name> --export-capabilities <dir>`。
  4. 复制 `.\out\ACR\<Name>\`（`<Name>.dll`、`AEAssist4.ACR.Common.dll`、可选 `.pdb`）到持久化 `ACR\` 目录（生产 `%AppData%\XIVLauncherCN\pluginConfigs\AEAssist4\ACR\`，开发 `Output\<Config>\ACR\`），在「战斗循环 → 开发者」页签点 **Reload All ACR**（无独立仓库页签；Rotations 页签为概览/当前 ACR/开发者 3 个）。
  5. 分发：直接分发 `<Name>/` 文件夹（或自行压缩后让用户解压到 `ACR/`）；宿主不再从 GitHub/Gitee 拉取或安装 ACR 仓库。
- **保留**：`ACR/` 目录加载、`templates/ExternalAcr`、离线 `_bmr_drafts` 与其他作者工具。
- **已删除**（不要再引用）：`Modules/CombatRoutine/Repository/**`（`AcrRepositoryService`/`AcrPackageInstaller`/`AcrRepositoryManifest`/`AcrRepositoryModels`/`AcrRepositoryUrlResolver`）、`ExternalAcrSourceEntry`、`AcrRepositoryTests`/`ExternalAcrRepositoryTests`、`tools/package-acr-repo.ps1`、`templates/ExternalAcr/acr-repo.example.json`。

## 2. 历史契约（仅参考，不再受支持）

以下为 v1 时代规则，保留以便阅读旧文档/旧归档；**任何新代码/文档不得再依赖**。

### 2.1 仓库地址与探测（已删除）

- 界面「战斗循环 → 外部 ACR」页签填写 GitHub/Gitee 仓库地址（`https://github.com/{owner}/{repo}[.git|/tree/{branch}]`、Gitee 同构）或 `acr-repo.json` 直链；`AcrRepositoryUrlResolver` 解析后探测清单。
- GitHub：`/tree/{branch}` 优先，否则依次 `main`/`master` 的 `raw.githubusercontent.com/.../acr-repo.json`，再回退 `releases/latest/download/acr-repo.json`。
- Gitee：`/tree/{branch}` 优先，否则 `main`/`master` 的 `/raw/`，再回退 Gitee Open API 最新 Release 附件。
- 直链：直接请求填入的 `acr-repo.json`。

### 2.2 `acr-repo.json` Schema v1（历史）

```json
{
  "schemaVersion": 1,
  "name": "Example AEAssist4 ACRs",
  "author": "AuthorName",
  "homepage": "https://github.com/example/my-aeassist4-acrs",
  "packages": [
    {
      "folderName": "BardAI",
      "packageId": "AEAssist.ACR.BardAI",
      "displayName": "BardAI",
      "author": "AuthorName",
      "version": "1.2.0",
      "description": "Level 100 PvE Bard routine",
      "jobs": ["BRD"],
      "contractVersion": 3,
      "minContractVersion": 1,
      "release": { "tag": "v1.2.0", "asset": "BardAI-v1.2.0.zip" },
      "downloadUrl": "https://example.com/releases/BardAI-v1.2.0.zip",
      "sha256": "<64-char-lowercase-sha256-of-zip>"
    }
  ]
}
```

字段：根 `schemaVersion`(1)/`name`/`author`/`homepage`/`packages`；包 `folderName`（ASCII `[A-Za-z0-9._-]` 1–64，落盘 `ACR/{folderName}/{folderName}.dll`）、`packageId`、`displayName`、`author`、`version`、`description`、`jobs`、`contractVersion`（宿主校验落在 `[MinSupported, Current]`）、`minContractVersion`，以及三选一的 `release`（`tag`+`asset`）/`downloadUrl`（zip 直链）/`files[]`（散文件 `{path,url,sha256}`），zip 模式必填 `sha256`。清单 `contractVersion` 仅是安装前筛选元数据，不替代程序集内 `CombatRoutinePackageAttribute` 的显式 `ContractVersion` 命名参数。

### 2.3 历史下载优先级与准入（已删除）

- 首选 `release` 资产（GitHub `/releases/{latest|download/{tag}}/{asset}`；Gitee 固定 tag 直链或 Open API 解析 `browser_download_url`）→ 回退 `downloadUrl`（zip）→ 回退 `files[]`（逐个校验相对路径与 SHA-256）。
- Zip 通过 `ProjectReference` 引用宿主 `AEAssist4.Jobs`，职业定义不随包分发；推荐包目录包裹 `BardAI/BardAI.dll`，或扁平根 `BardAI.dll`；解压剥离单个顶层 `{folderName}/` 前缀。
- 安装器落盘前校验：不得携带宿主契约/核心程序集（`AEAssist4.CombatRoutine.Contracts.dll`、`AEAssist4.Jobs.dll`、`AEAssist4.dll`、`AEAssist4.ImGuiEx.dll`、`Dalamud.*`、`Lumina*`、`FFXIVClientStructs*`）；全部路径为合法 ASCII 相对路径；单包解压 ≤64 MB、≤256 条目；根目录存在 `{folderName}.dll`；暂存目录 + `.acr-source.json` 元数据 + 原子替换 + 框架线程 `RotationManager.Reload(folderName)` 热重载（卸载先 `Unload` 释放 ALC）。
- `tools/package-acr-repo.ps1` 生成 `Output/Release/AcrRepo/<Name>-v<Version>.zip` 与 `acr-repo.json`（已删除）。

以上历史能力均不再受支持；现行内容包/ACR 契约以 [content-packs.md](../content-packs.md) 与 [combat-routine-package-authoring.md](../combat-routine-package-authoring.md) 为准。
