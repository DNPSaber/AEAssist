using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Jobs;

/// <summary>
/// 按职业推出战斗职能的事实表。游戏的 <c>ClassJob.Role</c> 把远程物理与法系都记为 3，
/// 单看表值分不出两者，所以帧快照以职业身份为准，再回退到表值。
/// </summary>
public static class JobRoleFacts
{
    /// <summary>取该职业的职能；非战斗职业与未知职业返回 <see cref="JobRole.None"/>。</summary>
    public static JobRole RoleOf(JobId? jobId) => jobId switch
    {
        JobId.Gladiator or JobId.Paladin or JobId.Marauder or JobId.Warrior
            or JobId.DarkKnight or JobId.Gunbreaker => JobRole.Tank,
        JobId.Conjurer or JobId.WhiteMage or JobId.Scholar or JobId.Astrologian or JobId.Sage => JobRole.Healer,
        JobId.Pugilist or JobId.Monk or JobId.Lancer or JobId.Dragoon or JobId.Rogue or JobId.Ninja
            or JobId.Samurai or JobId.Reaper or JobId.Viper or JobId.Beastmaster => JobRole.MeleeDps,
        JobId.Archer or JobId.Bard or JobId.Machinist or JobId.Dancer => JobRole.RangedDps,
        JobId.Thaumaturge or JobId.BlackMage or JobId.Arcanist or JobId.Summoner or JobId.RedMage
            or JobId.BlueMage or JobId.Pictomancer => JobRole.MagicDps,
        _ => JobRole.None
    };
}
