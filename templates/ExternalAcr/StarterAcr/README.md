# StarterAcr

Minimal external Bard (`JobId.Bard`) ACR template referencing AEAssist4 source projects (`<ProjectReference>`).

## 4-File Rule-Chain Layout

| File | Responsibility |
|---|---|
| `StarterContext.cs` | Zero-allocation `readonly ref struct` holding the frame snapshot, `IResolverContext`, selected target, `ActionTarget`, and settings. |
| `StarterGcdRules.cs` | Static `PriorityPhase<StarterContext>[]` (`Rule` + `Table`) evaluated top-down by `PriorityChain.EvaluatePhases` (`AEAssist4.ACR.Common`) for GCD selection. |
| `StarterOgcdRules.cs` | Symmetric static `PriorityPhase<StarterContext>[]` evaluated by `PriorityChain.EvaluatePhases` for oGCD weaves. |
| `StarterPackage.cs` | `IRoutinePackage` entry assembling `ActionCatalog`, `AcrStandardUiBuilder`, `AcrCommonCommands`, `AcrDebugMonitor<TMetrics>`, pre-pull guard (`RoutineGuard` / `TargetQuery` / `SettingQuery` / `ActionReadyQuery`), and `ResolverLane.Pull` / `Gcd` / `Ogcd`. |

## 3-Step Quickstart

1. **Build** (analyzers `AEAS0001`–`AEAS0004`, `AEAS0006`–`AEAS0015` run automatically; also deploys if `-p:AEAssistAcrRoot=...` is passed):

   ```powershell
   dotnet build StarterAcr.csproj -c Release -p:Platform=x64 -p:AEAssistAcrRoot=.\out\ACR
   ```

   If building outside the AEAssist4 repository, pass `-p:AEAssistRepoRoot=C:\path\to\AEAssist4` (or set `AEASSIST4_REPO_ROOT`).

2. **Verify offline** with `Timeline.Validator`:

   ```powershell
   dotnet <AEAssistRepoRoot>\Output\Tools\Timeline.Validator\AEAssist4.Timeline.Validator.dll verify-acr --acr-dir .\out\ACR --acr StarterAcr --export-capabilities .\out\caps
   ```

3. **Deploy or publish**:

   - Local testing: copy `.\out\ACR\StarterAcr\` (`StarterAcr.dll`, `AEAssist4.ACR.Common.dll`, optional `StarterAcr.pdb`) into AEAssist4's persistent `ACR\` directory (`%AppData%\XIVLauncherCN\pluginConfigs\AEAssist4\ACR\` in production or `Output\Release\ACR\` in dev builds) and click **Reload All ACR** in **Combat Routine → Developer**.
   - Distribution: share the `ACR\<Name>\` folder (or a zip of it) for users to copy into their `ACR\` directory and reload. See [docs/combat-routine-package-authoring.md](../../../docs/combat-routine-package-authoring.md) for full ABI and packaging details.

> **Renaming:** Update `<AssemblyName>` in `StarterAcr.csproj`, `[assembly: CombatRoutinePackage("...", ContractVersion = CombatRoutineContractVersion.Current)]` / `PackageId` in `StarterPackage.cs`, and the deployed folder name together so `ACR/<Name>/<Name>.dll` matches. Keep the explicit `ContractVersion` named argument: omitting it loads the package as v1.
