# External ACR Source Template (`templates/ExternalAcr`)

AEAssist4 is open-source: external ACR authors reference the AEAssist4 source tree directly via `<ProjectReference>` instead of copying binary SDK assemblies.

## Quickstart

1. **Clone AEAssist4** (or add it as a git submodule):
   ```powershell
   git clone https://github.com/AEAssistDev/AEAssist4.git
   ```
2. **Copy `StarterAcr/`** into your own repository or workspace (e.g. `MyAcrRepo/MyBardAcr/`):
   - Set `-p:AEAssistRepoRoot=..\AEAssist4` (or set the `AEASSIST4_REPO_ROOT` environment variable) when building outside the AEAssist4 repo.
   - Align folder name, `<AssemblyName>`, `[assembly: CombatRoutinePackage("<PackageId>", ContractVersion = CombatRoutineContractVersion.Current)]`, and `IRoutinePackage.PackageId`. Keep the explicit `ContractVersion` named argument: omitting it loads the package as v1 even though the attribute property initializer equals `Current`.
   - The starter follows the 4-file rule-chain layout (`StarterContext.cs`, `StarterGcdRules.cs`, `StarterOgcdRules.cs`, `StarterPackage.cs`) built on `AEAssist4.ACR.Common` primitives (`PriorityChain`, `AcrStandardUiBuilder`, `AcrCommonCommands`, `AcrDebugMonitor<TMetrics>`, `RoutineGuard`, `TargetQuery`, `SettingQuery`, `ActionReadyQuery`).
3. **Build & stage into `ACR/<Name>/`**:
   ```powershell
   dotnet build MyBardAcr\MyBardAcr.csproj -c Release -p:Platform=x64 -p:AEAssistAcrRoot=.\out\ACR
   ```
   Compile-time analyzers `AEAS0001`–`AEAS0004`, `AEAS0006`–`AEAS0015` run automatically during build.
4. **Optional extra host project references** (for custom ImGui tabs or offline simulation tests):
   - UI helpers: `<ProjectReference Include="$(AEAssistRepoRoot)src\AEAssist4.ImGuiEx\AEAssist4.ImGuiEx.csproj" Private="false" />`
   - Offline tests / harness: `test\AEAssist4.HostTestKit\AEAssist4.HostTestKit.csproj` and `test\AEAssist4.Simulation\AEAssist4.Simulation.csproj`
5. **Verify offline**:
   ```powershell
   dotnet <TimelineSkills>\cli\AEAssist4.Timeline.Validator.dll verify-acr --acr-dir .\out\ACR --acr MyBardAcr --export-capabilities .\out\caps
   ```
6. **Distribute as an `ACR/` folder**:
   - Copy the build output `.\out\ACR\<Name>\` (`<Name>.dll`, `AEAssist4.ACR.Common.dll`, optional `.pdb`) into `ACR/<Name>/` — `%AppData%\XIVLauncherCN\pluginConfigs\AEAssist4\ACR\` in production or `Output\<Config>\ACR\` in dev builds — then click **Reload All ACR** in **Combat Routine → Developer**. Users can also unpack your folder into that `ACR\` directory.
   - The old in-game download flow (`acr-repo.json` v1 repository installer, `tools/package-acr-repo.ps1`, **External ACRs** repository tab) has been retired and is no longer supported; see [docs/contracts/external-acr-repo-v1.md](../../docs/contracts/external-acr-repo-v1.md) for historical reference only.
