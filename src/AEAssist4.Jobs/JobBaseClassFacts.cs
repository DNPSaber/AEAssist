using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Jobs;

/// <summary>基础战斗职业与其固定特职的对应关系。</summary>
public static class JobBaseClassFacts
{
    /// <summary>将基础职业解析为特职，其余职业标识原样返回。秘术师固定解析为召唤师。</summary>
    public static JobId Resolve(JobId job) => job switch
    {
        JobId.Gladiator => JobId.Paladin,
        JobId.Pugilist => JobId.Monk,
        JobId.Marauder => JobId.Warrior,
        JobId.Lancer => JobId.Dragoon,
        JobId.Archer => JobId.Bard,
        JobId.Conjurer => JobId.WhiteMage,
        JobId.Thaumaturge => JobId.BlackMage,
        JobId.Arcanist => JobId.Summoner,
        JobId.Rogue => JobId.Ninja,
        _ => job,
    };

    /// <summary>判断指定职业是否为有固定特职映射的基础职业。</summary>
    public static bool IsBaseClass(JobId job) => Resolve(job) != job;
}
