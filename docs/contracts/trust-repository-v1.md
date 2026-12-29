# 第三方亲信/副本流程配置仓库规范（`trust-repo.json` v1）

本规范定义 AEAssist4 副本流程（DutyFlow / 亲信战友 / 剧情辅助器）第三方配置仓库的清单格式、地址探测规则、本地存储布局、安装期安全校验以及四层加载优先级。

## 1. 仓库地址与清单探测

在「副本流程 → 配置仓库」页签填写仓库地址，由 `DutyFlowRepositoryUrlResolver` 解析，仅允许 `https://`（仅本地测试允许 `http://localhost` / `http://127.0.0.1`）：

| 来源 | 输入形态 | `trust-repo.json` 探测优先级 |
|---|---|---|
| **GitHub** | `https://github.com/{owner}/{repo}[.git\|/tree/{branch}]` | 指定分支优先，否则依次 `main` → `master`：<br>1. `https://raw.githubusercontent.com/{owner}/{repo}/{branch}/trust-repo.json`<br>2. `https://cdn.jsdelivr.net/gh/{owner}/{repo}@{branch}/trust-repo.json`<br>3. `https://github.com/{owner}/{repo}/releases/latest/download/trust-repo.json` |
| **Gitee** | `https://gitee.com/{owner}/{repo}[.git\|/tree/{branch}]` | 指定分支优先，否则依次 `main` → `master`：<br>1. `https://gitee.com/{owner}/{repo}/raw/{branch}/trust-repo.json`<br>2. `https://gitee.com/api/v5/repos/{owner}/{repo}/releases/latest`（匹配名为 `trust-repo.json` 的 Release 附件） |
| **直链** | `https://.../trust-repo.json` | 直接请求该地址 |

## 2. 清单格式（`trust-repo.json` Schema v1）

```json
{
  "schemaVersion": 1,
  "name": "Community Trust Flows",
  "author": "AuthorName",
  "homepage": "https://github.com/example/ae4-trust-flows",
  "packages": [
    {
      "packageId": "dt-trust-pack",
      "displayName": "7.0 Trust Bundle",
      "author": "AuthorName",
      "version": "1.2.0",
      "description": "Dawntrail 91-100 Trust flows",
      "duties": ["d91ihuykatumu", "d93worqorzormor"],
      "expansion": "7.0",
      "minFlowSchemaVersion": 1,
      "flowSchemaVersion": 1,
      "containsScripts": false,
      "release": { "tag": "v1.2.0", "asset": "dt-trust-pack-v1.2.0.zip" },
      "downloadUrl": "https://example.com/releases/dt-trust-pack-v1.2.0.zip",
      "sha256": "<64-char-hex-sha256>",
      "files": [
        { "path": "duties/d91ihuykatumu/flow.json", "url": "duties/d91ihuykatumu/flow.json" }
      ]
    }
  ]
}
```

### 字段约束

- 根字段：`schemaVersion` 固定 `1`；`packages` 必填数组；`name`/`author`/`homepage` 可选。
- `packageId`：1–64 位 ASCII `[A-Za-z0-9._-]`，不得以 `.` 开头，不得为 `.`/`..`/`_official`/`local`，且同一清单内不重复。
- `flowSchemaVersion` / `minFlowSchemaVersion`：默认 `1`，须兼容当前宿主 `DutyFlowDocument.CurrentSchemaVersion`。
- 资产声明：每包至少声明 `release`（`tag`+`asset`，`tag: "latest"` 自动解析最新 Release）、`downloadUrl`（zip 地址，可相对清单地址解析）或非空 `files[]` 之一。
- 下载优先级：`release` 资产 → `downloadUrl` 压缩包 → `files[]` 散文件（相对 `url` 或缺省 `url` 基于 `resolvedManifestUri` 解析）。

## 3. 包内布局与本地持久化路径

配置包独立存放于数据根下的 `DutyFlowRepos/`，与官方只读包（`Packs/_official/`）、受管内容包/本地稿（`Packs/`，经 `IContentPackRuntime` 按角色授权）和默认录制/编辑器工作区（`StudioWorkspace/`）严格隔离：

- 生产默认：`pluginConfigs/AEAssist4/DutyFlowRepos/<packageId>/`（跟随 `Configuration.DataRootOverride`）
- 开发布局：`Output/<Config>/DutyFlowRepos/<packageId>/`

包内支持两种流程布局（解压 zip 时自动剥离可选的单层 `<packageId>/` 外包目录）：

```text
DutyFlowRepos/<packageId>/
  .trust-source.json                # 宿主生成的安装来源与 O(1) 流程/脚本索引元数据
  duties/<dutyKey>/
    flow.json                       # 规范流程文件（或根目录 <dutyKey>.flow.json）
    flow-script.cs                  # 可选隔离流程脚本（或 flow-scripts/<scriptKey>.cs）
```

## 4. 安装期安全与校验规则

安装器（`DutyFlowPackageInstaller`）在 `.staging/` 暂存目录执行全套检查，任一项不通过即拒绝提交并清理暂存目录：

1. **完整性校验（SHA-256）**：
   - Zip 下载（`release` / `downloadUrl`）：**必须**提供并匹配 64 位十六进制 `sha256`。
   - 散文件 `files[]` 中的 `.cs` 脚本：**必须**提供并匹配 `sha256`。
   - 散文件 `files[]` 中的 `.json` / `.md` / `.txt`：提供 `sha256` 时强制校验（不匹配即拒绝）；省略时允许通过（便于 GitHub 直接维护纯 JSON 流程）。
2. **归档与路径安全**：拒绝根路径、符号链接（Unix `0xA000`）、`..` 穿越、非 ASCII/控制字符、驱动器盘符或 NTFS ADS（`:`）、保留文件 `.trust-source.json`；上限 512 个文件、总解压体积 ≤ 32 MiB。
3. **扩展名白名单**：仅允许 `.json`、`.cs`、`.md`、`.txt`；**严格拒绝** `.dll`、`.exe`、`.pdb` 等一切二进制与可执行扩展名。
4. **流程静态校验**：包内须至少含 1 份 `flow.json` / `*.flow.json`；逐份反序列化并通过 `DutyFlowValidator.Validate`，拒绝任何 Error 级问题及同包内重复 `TerritoryId` / `DutyKey` / `ContentFinderConditionId`。
5. **流程脚本沙箱校验**：包内所有 `.cs` 文件须 ≤ 1 MiB，安装前即在后台线程经 `RoslynScriptCompiler` + `ScriptSafetyPolicy.CreateDutyFlowPolicy()`（禁用 `unsafe`/`dynamic`/`extern`/IO/网络/反射）完整编译、校验导出具体 `IDutyFlowScript` 类型及合法且唯一的 `ScriptKey`，并立即卸载临时 `CollectibleScriptLoadContext`。
6. **原子提交与回滚**：校验通过后写 `.trust-source.json`，将旧包移至 `.<packageId>.bak.<guid>` 后原子移入新包，失败自动回滚；启动时 `PruneStaleFolders` 清理超时临时目录。

## 5. 四层加载优先级与热重载

`DutyFlowService` 与 `DutyFlowScriptHost` 按以下确定性优先级解析流程与脚本：

1. **自定义目录覆盖**（`CustomFlowsDirectory` / `CustomDutiesDirectory` 非空时完全替代下方三层）
2. **已授权的内容包叠加层**（当前角色经 `IContentPackRuntime` 显式授权的临时回放覆写、本地稿 `Packs/local/<draftId>/` 或受管内容包；旧版未授权 `Packs/local/duties/` 目录不再自动叠加，录制器默认写入 `StudioWorkspace/recordings/duties/flows/`）
3. **已启用的第三方配置包**（`DutyFlowRepos/<packageId>/`，按 `packageId` 序数升序确定性优先；可在 UI 逐包停用或卸载）
4. **官方内容包**（`Packs/_official/`）

安装、更新、启停或卸载后，`DutyFlowRepositoryService` 通过 `FrameworkDispatcher` 派发至框架线程调用 `DutyFlowService.NotifyRepositoriesChanged()`：清空脚本负缓存并卸载旧脚本 ALC、异步刷新 UI 预览目录，并在非副本进行中时立即使运行目录失效以便下次运行直接生效（卸载或停用覆盖包时自动回退至官方包）。
