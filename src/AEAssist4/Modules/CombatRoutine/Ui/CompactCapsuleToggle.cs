using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;

namespace AEAssist4.CombatRoutine.Ui;

/// <summary>Resolve the saved toggle within its owning rotation only.</summary>
internal static class CompactCapsuleToggle
{
    internal static FrameworkCombatToggle? Framework(CapsuleToggleChoice? choice)
    {
        if (choice is not { PackageId: null, RotationId: null })
            return null;
        var available = FrameworkCombatToggle.All;
        for (var i = 0; i < available.Count; i++)
            if (available[i].Key == choice.Key)
                return available[i];
        return null;
    }

    internal static CapsuleToggleChoice ForControl(SettingsOwner owner, UiControl control)
        => new(control.Key, owner.Rotation.PackageId.Value, owner.Rotation.RotationId.Value);

    internal static UiControl? Rotation(CapsuleToggleChoice? choice, SettingsOwner owner, IReadOnlyList<UiControl> controls)
    {
        if (choice is not { PackageId: not null, RotationId: not null }
            || owner.Rotation.PackageId.Value != choice.PackageId || owner.Rotation.RotationId.Value != choice.RotationId)
            return null;
        for (var i = 0; i < controls.Count; i++)
            if (controls[i].Key == choice.Key && controls[i].Kind == UiControlKind.Toggle)
                return controls[i];
        return null;
    }
}
