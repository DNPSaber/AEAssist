namespace AEAssist4.Config;

/// <summary>Display condition for an enabled overlay.</summary>
public enum OverlayVisibilityMode
{
    Always = 0,
    CombatOnly = 1,
    DutyOnly = 2,
    CombatOrDuty = 3,
}

/// <summary>Applies temporary visibility rules without changing saved window state.</summary>
internal static class OverlayVisibilityModeExtensions
{
    internal static bool Allows(this OverlayVisibilityMode mode, bool inCombat, bool inDuty, bool hudEditing, bool hideForQuestEvent = false)
        => hudEditing || (!hideForQuestEvent && mode switch
        {
            OverlayVisibilityMode.CombatOnly => inCombat,
            OverlayVisibilityMode.DutyOnly => inDuty,
            OverlayVisibilityMode.CombatOrDuty => inCombat || inDuty,
            _ => true,
        });

    internal static OverlayVisibilityMode Normalize(this OverlayVisibilityMode mode)
        => Enum.IsDefined(mode) ? mode : OverlayVisibilityMode.Always;
}
