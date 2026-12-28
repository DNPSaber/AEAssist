using AEAssist4.CombatRoutine;
using AEAssist4.Framework.Modules;
using AEAssist4.Jobs;
using AEAssist4.Simulation;

namespace AEAssist4.Simulator;

// --combat-smoke 的职业无关步骤表：切到战斗模块，校验 ACR 面板渲染与 rotation 切换链。
// 可通过 --folder=<名称> 指定目标包目录；未指定时默认检验首个已加载的 rotation。
internal sealed class CombatSmokeCheck(SimulatedCombatWorld world, string? targetFolder = null, byte? levelOverride = null)
{
    private int _step;
    private string? _switchTargetKey;

    /// <summary>每帧调一次（在画完这一帧之后）。返回 true 表示流程跑完，可以关窗口。</summary>
    public bool Advance(ModuleManager modules, RotationManager rotations, IReadOnlyList<string>? frameworkErrors = null)
    {
        if (frameworkErrors is { Count: > 0 })
            throw new InvalidOperationException($"--combat-smoke: framework update error(s): {frameworkErrors[0]}");

        switch (_step++)
        {
            case 0:
                SelectCombatModule(modules);
                return false;

            case 1:
                Require(modules.SelectedModule is CombatRoutineModule,
                    "the combat module was never selected, so the ACR panel was never drawn");

                var snapshot = rotations.Snapshot;
                var target = RequireRotation(snapshot, targetFolder);
                if (!rotations.IsCompatible(target, world.Player.Job))
                {
                    Require(target.SupportedJobs.Count > 0, $"rotation '{target.Key}' declares no supported jobs");
                    var job = target.SupportedJobs[0];
                    var level = levelOverride ?? checked((byte)Math.Clamp((int)world.Player.Level, target.MinLevel, target.MaxLevel));
                    world.SetPlayer(world.Player with { Job = job, Role = JobRoleFacts.RoleOf(job), Level = level });
                }

                _switchTargetKey = target.Key;
                Require(rotations.SelectRotationByKey(target.Key),
                    $"selecting rotation '{target.Key}' was rejected by RotationManager");
                return false;

            case 2:
                Require(string.Equals(rotations.Snapshot.CurrentRotationKey, _switchTargetKey, StringComparison.OrdinalIgnoreCase),
                    $"expected the panel to follow the switch to '{_switchTargetKey}', got '{rotations.Snapshot.CurrentRotationKey ?? "<none>"}'");
                return true;

            default:
                return true;
        }
    }

    private static void SelectCombatModule(ModuleManager modules)
    {
        for (var i = 0; i < modules.Modules.Count; i++)
        {
            if (modules.Modules[i] is not CombatRoutineModule)
                continue;
            modules.SelectModule(i);
            return;
        }
        throw new InvalidOperationException("--combat-smoke: ModuleManager has no CombatRoutineModule registered.");
    }

    private static LoadedRotation RequireRotation(RotationManagerSnapshot snapshot, string? folderName)
    {
        if (string.IsNullOrWhiteSpace(folderName))
        {
            if (snapshot.LoadedRotations.Count > 0)
                return snapshot.LoadedRotations[0];
        }
        else
        {
            foreach (var rotation in snapshot.LoadedRotations)
                if (string.Equals(rotation.FolderName, folderName, StringComparison.OrdinalIgnoreCase))
                    return rotation;
        }

        var loaded = string.Join(", ", snapshot.LoadedRotations.Select(rotation => rotation.FolderName));
        var records = string.Join("; ", snapshot.Records.Select(record => $"{record.FolderName}={record.State}/{record.Message}"));
        var targetLabel = string.IsNullOrWhiteSpace(folderName) ? "<any>" : folderName;
        throw new InvalidOperationException(
            $"--combat-smoke: package '{targetLabel}' is not loaded from '{snapshot.AcrRootDirectory}'. " +
            $"Loaded: {(loaded.Length == 0 ? "<none>" : loaded)}. Records: {(records.Length == 0 ? "<none>" : records)}");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException($"--combat-smoke: {message}");
    }
}
