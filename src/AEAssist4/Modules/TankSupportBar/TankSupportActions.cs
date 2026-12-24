using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.TankSupportBar;

/// <summary>将四坦的支援模式映射到基础技能。</summary>
public static class TankSupportActions
{
    public static bool IsTank(JobId job) => DefaultBaseActionId(job) != 0;

    public static uint DefaultBaseActionId(JobId job) => job switch
    {
        JobId.Paladin => 7382,
        JobId.Warrior => 16464,
        JobId.DarkKnight => 7393,
        JobId.Gunbreaker => 16161,
        _ => 0,
    };

    public static bool TryResolve(JobId job, TankSupportMode mode, out TankSupportActionSelection selection)
    {
        var primary = DefaultBaseActionId(job);
        if (primary == 0)
        {
            selection = default;
            return false;
        }

        var supportsCover = job == JobId.Paladin;
        var cover = supportsCover && mode == TankSupportMode.Cover;
        selection = new(job, cover ? 27u : primary, cover ? TankSupportMode.Cover : TankSupportMode.Primary, supportsCover);
        return true;
    }
}
