using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Jobs;

/// <summary>内置战斗职业默认队内站位偏好（用户未配置某职业偏好时使用）。</summary>
public static class PartyPositionDefaults
{
    /// <summary>按职能排序的全部 23 个战斗职业列表（含青魔与驯兽师），供设置界面统一展示。</summary>
    public static IReadOnlyList<JobId> AllCombatJobs { get; } = Array.AsReadOnly(
    [
        // 坦克
        JobId.Paladin,
        JobId.Warrior,
        JobId.DarkKnight,
        JobId.Gunbreaker,
        // 治疗
        JobId.WhiteMage,
        JobId.Scholar,
        JobId.Astrologian,
        JobId.Sage,
        // 近战
        JobId.Monk,
        JobId.Dragoon,
        JobId.Ninja,
        JobId.Samurai,
        JobId.Reaper,
        JobId.Viper,
        // 远程物理
        JobId.Bard,
        JobId.Machinist,
        JobId.Dancer,
        // 远程魔法与限定职业
        JobId.BlackMage,
        JobId.Summoner,
        JobId.RedMage,
        JobId.Pictomancer,
        JobId.BlueMage,
        JobId.Beastmaster,
    ]);

    /// <summary>返回指定职业的内置默认队内位置；未命中具体职业时按 <paramref name="role"/> 回退，非战斗职业返回 <see cref="PartyPosition.None"/>。</summary>
    public static PartyPosition For(JobId? jobId, JobRole? role = null) => jobId switch
    {
        JobId.Warrior or JobId.Marauder or JobId.DarkKnight => PartyPosition.MT,
        JobId.Paladin or JobId.Gladiator or JobId.Gunbreaker => PartyPosition.ST,
        JobId.WhiteMage or JobId.Conjurer or JobId.Astrologian => PartyPosition.H1,
        JobId.Scholar or JobId.Sage => PartyPosition.H2,
        JobId.Monk or JobId.Pugilist or JobId.Samurai or JobId.Viper => PartyPosition.D1,
        JobId.Dragoon or JobId.Lancer or JobId.Ninja or JobId.Rogue or JobId.Reaper => PartyPosition.D2,
        JobId.Bard or JobId.Archer or JobId.Machinist or JobId.Dancer => PartyPosition.D3,
        JobId.BlackMage or JobId.Thaumaturge or JobId.Summoner or JobId.Arcanist or JobId.RedMage or JobId.Pictomancer or JobId.BlueMage or JobId.Beastmaster => PartyPosition.D4,
        _ => role switch
        {
            JobRole.Tank => PartyPosition.MT,
            JobRole.Healer => PartyPosition.H1,
            JobRole.MeleeDps => PartyPosition.D1,
            JobRole.RangedDps => PartyPosition.D3,
            JobRole.MagicDps => PartyPosition.D4,
            _ => PartyPosition.None,
        },
    };
}
