# 外部 ACR 仓库规范（`acr-repo.json` v1）

外部 ACR 独立于随插件打包的内置 ACR，由用户在运行时「战斗循环 → 外部 ACR」页签填写外部 ACR 仓库地址（GitHub / Gitee / 直链清单），按需探查、校验并下载安装到持久化目录 `pluginConfigs/AEAssist4/ACR/<folderName>/`（开发布局为 `Output/<Config>/ACR/<folderName>/`）。

本文档定义外部 ACR 仓库必须遵守的清单格式、Release 发布规范、下载回退机制与安全/契约约束。

---

## 1. 支持的仓库地址格式

用户在界面输入仓库地址时，宿主（`AcrRepositoryUrlResolver`）支持以下三类地址：

1. **GitHub 仓库地址**
   - `https://github.com/{owner}/{repo}`
   - `https://github.com/{owner}/{repo}.git`
   - `https://github.com/{owner}/{repo}/tree/{branch}`
2. **Gitee 仓库地址**
   - `https://gitee.com/{owner}/{repo}`
   - `https://gitee.com/{owner}/{repo}.git`
   - `https://gitee.com/{owner}/{repo}/tree/{branch}`
3. **直链清单地址**
   - 任意指向 `acr-repo.json` 的 `https://...` 地址（本地调试允许 `http://127.0.0.1` 或 `http://localhost`）。

---

## 2. 清单探测顺序（`acr-repo.json`）

- **GitHub**：
  1. 若地址包含 `/tree/{branch}`，先请求 `https://raw.githubusercontent.com/{owner}/{repo}/{branch}/acr-repo.json`；否则依次探测 `main` 与 `master` 分支根路径下的 `acr-repo.json`。
  2. 若仓库分支根目录不存在清单，回退请求最新 Release 资产：`https://github.com/{owner}/{repo}/releases/latest/download/acr-repo.json`。
- **Gitee**：
  1. 若地址包含 `/tree/{branch}`，先请求 `https://gitee.com/{owner}/{repo}/raw/{branch}/acr-repo.json`；否则依次探测 `main` 与 `master` 分支。
  2. 若分支根目录不存在清单，回退查询 Gitee Open API 最新 Release（`https://gitee.com/api/v5/repos/{owner}/{repo}/releases/latest`）中名为 `acr-repo.json` 的附件。
- **直链地址**：直接请求用户填入的 `acr-repo.json` URL。

---

## 3. `acr-repo.json` Schema v1

文件须为 **UTF-8（无 BOM）JSON**：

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
      "contractVersion": 2,
      "minContractVersion": 1,
      "release": {
        "tag": "v1.2.0",
        "asset": "BardAI-v1.2.0.zip"
      },
      "downloadUrl": "https://example.com/releases/BardAI-v1.2.0.zip",
      "sha256": "<64-char-lowercase-sha256-of-zip>"
    }
  ]
}
```

### 字段说明

| 字段 | 位置 | 必填 | 说明 |
|---|---|---|---|
| `schemaVersion` | 根 | 是 | 固定为 `1` |
| `name` | 根 | 否 | 仓库显示名 |
| `author` | 根 | 否 | 仓库维护者名称 |
| `homepage` | 根 | 否 | 仓库主页 URL |
| `packages` | 根 | 是 | ACR 包条目数组 |
| `folderName` | 包 | 是 | 安装目录名与入口程序集名（仅允许 ASCII `[A-Za-z0-9._-]`，长度 1–64，不得为 `.` 或 `..`）。安装后必须存在 `ACR/{folderName}/{folderName}.dll` |
| `packageId` | 包 | 否 | `[assembly: CombatRoutinePackage("...")]` 标识 |
| `displayName` | 包 | 否 | 界面展示名（缺省回退 `folderName`） |
| `author` | 包 | 否 | 包作者名 |
| `version` | 包 | 否 | 版本号字符串（如 `"1.2.0"`），用于界面显示与更新提示 |
| `description` | 包 | 否 | 一句话简介 |
| `jobs` | 包 | 否 | 适用职业简称列表（如 `["BRD", "MCH"]`） |
| `contractVersion` | 包 | 否 | 包编译所用的 `CombatRoutineContractVersion`（缺省为 `1`）。宿主会校验其落在 `[MinSupported, Current]` 范围内 |
| `minContractVersion` | 包 | 否 | 可选最低兼容契约声明 |
| `release` | 包 | 三选一 | 首选 Release 下载引用：`tag`（如 `"v1.2.0"` 或 `"latest"`）与 `asset`（zip 文件名） |
| `downloadUrl` | 包 | 三选一 | Zip 直链（支持绝对 URL 或相对于 `acr-repo.json` 所在路径的相对路径），当 `release` 缺失或不可达时回退使用 |
| `files` | 包 | 三选一 | 散文件列表 fallback，每项为 `{ "path": "BardAI.dll", "url": "...", "sha256": "..." }`（`url` 缺省按 `acr-repo.json` 相对路径拼接，每项 `sha256` 均为必填） |
| `sha256` | 包 | 是（zip 模式） | 对应 zip 包的 64 位十六进制 SHA-256 校验和；下载期强制核验，缺失或格式非法将中止安装 |

> 每条 `package` 必须至少声明 `release`、`downloadUrl` 或非空 `files` 之一。

---

## 4. 下载与安装优先级

1. **首选 GitHub / Gitee Release 资产（`release`）**：
   - GitHub：`tag == "latest"` 时走 `/releases/latest/download/{asset}`；否则走 `/releases/download/{tag}/{asset}`。
   - Gitee：指定固定 `tag` 时走 `/releases/download/{tag}/{asset}`；`tag == "latest"` 时通过 `GET https://gitee.com/api/v5/repos/{owner}/{repo}/releases/latest` 解析附件 `browser_download_url`。
2. **回退 `downloadUrl`（zip 包）**：若未配置 `release` 或 Release 下载失败（如未发布对应 tag），自动回退到 `downloadUrl`。
3. **回退 `files[]`（散文件列表）**：逐个下载并校验相对路径与 SHA-256。

### Zip 归档目录结构兼容

策略通过 `ProjectReference`（`Private=false`）引用宿主的 `AEAssist4.Jobs`。职业定义随宿主发布，不放入 zip 或 `files[]`。以下以使用 `AEAssist4.ACR.Common` 的策略为例，两种根目录布局均可：
- **推荐（包目录包裹）**：`BardAI/BardAI.dll`、`BardAI/AEAssist4.ACR.Common.dll`
- **扁平根目录**：`BardAI.dll`、`AEAssist4.ACR.Common.dll`

宿主解压时会自动剥离单个顶层 `{folderName}/` 前缀（若存在），确保最终落盘为 `ACR/{folderName}/{folderName}.dll`。

---

## 5. 安全与契约准入规则

安装器（`AcrPackageInstaller`）在落盘前强制执行以下校验，任一不通过即中止且不破坏已有目录：

1. **禁止覆盖/携带宿主契约与核心程序集**：包内不得包含 `AEAssist4.CombatRoutine.Contracts.dll`、`AEAssist4.Jobs.dll`、`AEAssist4.dll`、`AEAssist4.ImGuiEx.dll`、`Dalamud.*`、`Lumina*`、`FFXIVClientStructs*`。
2. **路径与字符集约束**：所有解压路径必须为合法相对路径（禁止 `..`、盘符或绝对路径），且仅允许 ASCII 字符。
3. **尺寸上限**：单包解压上限 64 MB、最多 256 个条目。
4. **入口程序集存在性**：解包后根目录下必须存在 `{folderName}.dll`。
5. **原子替换与热重载**：先写入暂存目录并写 `.acr-source.json` 元数据，随后执行目录替换，最后在框架线程调用 `RotationManager.Reload(folderName)` 完成热重载（卸载时先 `RotationManager.Unload(folderName)` 释放 ALC 再删目录）。

---

## 6. 一键打包外部仓库产物

本仓库内置了生成工具脚本 `tools/package-acr-repo.ps1`，可将 `Output/<Configuration>/ACR/` 下的编译产物直接打包为符合本规范的发布资产：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools/package-acr-repo.ps1 `
  -Configuration Release `
  -Version 1.0.0 `
  -RepoName "AEAssist4 Official ACRs" `
  -Author "AEAssistDev"
```

产出目录 `Output/Release/AcrRepo/` 包含：
- 每个 ACR 的 `<Name>-v1.0.0.zip`（可直接上传至 GitHub/Gitee Release 附件）
- `acr-repo.json`（可直接提交到仓库根目录，或一并上传至 Release 附件）
