using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Astrologian.AstrologianJobFacts;

namespace AEAssist.ACR.AstrologianAI;

/// <summary>
/// 占星术士进攻卡（太阳神之衡 / 战争神之枪）目标选择：在近战组与远程组（法系与远敏合并满收益池）内，
/// 优先避开已持同卡与衰弱/濒死队友，并按扣除职业固有基础血量偏移及临时最大血量增益后的等效装等 MaxHp
/// （辅以不超过 1.5% 的职业输出微调）零分配选出最佳队友。
/// </summary>
internal static class AstrologianCardTargeting
{
    private const uint WeaknessStatus = 43u; // 衰弱：主属性降低 25%
    private const uint BrinkOfDeathStatus = 44u; // 濒死：主属性降低 50%
    private const uint ThrillOfBattleStatus = 87u; // 战栗：最大体力提高 20%
    private const uint ProtractionStatus = 2710u; // 生命回生法：最大体力提高 10%

    private const double ProtractionFactor = 1.10;
    private const double ThrillOfBattleFactor = 1.20;

    /// <summary>
    /// 选择太阳神之衡（近战/坦克满收益，preferRanged = false）或战争神之枪（远程/法系满收益，preferRanged = true）的目标；
    /// 无可达队友时回退自身。
    /// </summary>
    public static ActionTarget SelectOffensiveCardTarget(ICombatFrame frame, bool preferRanged, uint buffStatusId)
    {
        ulong bestId = 0;
        var bestScore = default(CandidateScore);
        var hasBest = false;

        foreach (ref readonly var member in frame.Party.Span)
        {
            if (!HealerPartySnapshot.InReach(frame, member, HealRange))
                continue;

            var role = ResolveRole(in member);
            var notAlreadyBuffed = !AstrologianPolicy.HasStatus(frame, member.ObjectId, buffStatusId);
            var roleTier = ComputeRoleTier(role, preferRanged);
            var healthTier = ReadHealthTier(frame, member.ObjectId);
            // 主位置最高档 DPS 处于 -50% 濒死时降一档，让健康坦克/近战接管进攻卡。
            var effectiveRoleTier = roleTier == 4 && healthTier == 0 ? 3 : roleTier;
            var gearScore = ComputeGearScore(frame, in member, role);
            var jobTieBreaker = JobTieBreaker(member.JobId, role);

            var candidate = new CandidateScore(
                notAlreadyBuffed,
                effectiveRoleTier,
                healthTier,
                gearScore,
                jobTieBreaker,
                member.Slot);

            if (!hasBest || candidate.IsBetterThan(in bestScore))
            {
                hasBest = true;
                bestScore = candidate;
                bestId = member.ObjectId;
            }
        }

        return bestId != 0 ? ActionTarget.ForObjectId(bestId) : ActionTarget.Self;
    }

    private static JobRole ResolveRole(in PartyMemberSnapshot member)
    {
        if (member.Role is { } role && role != JobRole.None)
            return role;

        return member.JobId switch
        {
            JobId.Gladiator or JobId.Marauder
                or JobId.Paladin or JobId.Warrior or JobId.DarkKnight or JobId.Gunbreaker => JobRole.Tank,
            JobId.Conjurer
                or JobId.WhiteMage or JobId.Scholar or JobId.Astrologian or JobId.Sage => JobRole.Healer,
            JobId.Pugilist or JobId.Lancer or JobId.Rogue
                or JobId.Monk or JobId.Dragoon or JobId.Ninja or JobId.Samurai or JobId.Reaper or JobId.Viper
                or JobId.Beastmaster => JobRole.MeleeDps,
            JobId.Archer
                or JobId.Bard or JobId.Machinist or JobId.Dancer => JobRole.RangedDps,
            JobId.Thaumaturge or JobId.Arcanist
                or JobId.BlackMage or JobId.Summoner or JobId.RedMage or JobId.Pictomancer
                or JobId.BlueMage => JobRole.MagicDps,
            _ => JobRole.None
        };
    }

    private static int ComputeRoleTier(JobRole role, bool preferRanged) =>
        preferRanged
            ? role switch
            {
                JobRole.MagicDps or JobRole.RangedDps => 4,
                JobRole.MeleeDps => 3,
                JobRole.Tank => 2,
                JobRole.Healer => 1,
                _ => 0
            }
            : role switch
            {
                JobRole.MeleeDps => 4,
                JobRole.Tank => 3,
                JobRole.MagicDps or JobRole.RangedDps => 2,
                JobRole.Healer => 1,
                _ => 0
            };

    private static int ReadHealthTier(ICombatFrame frame, ulong objectId)
    {
        if (AstrologianPolicy.HasStatus(frame, objectId, BrinkOfDeathStatus))
            return 0;
        if (AstrologianPolicy.HasStatus(frame, objectId, WeaknessStatus))
            return 1;
        return 2;
    }

    private static double ComputeGearScore(ICombatFrame frame, in PartyMemberSnapshot member, JobRole role)
    {
        var rawMaxHp = ReadRawMaxHp(frame, in member);
        if (rawMaxHp == 0)
            return 0.0;

        double baseHp = rawMaxHp;
        if (AstrologianPolicy.HasStatus(frame, member.ObjectId, ProtractionStatus))
            baseHp /= ProtractionFactor;
        if (AstrologianPolicy.HasStatus(frame, member.ObjectId, ThrillOfBattleStatus))
            baseHp /= ThrillOfBattleFactor;

        var level = member.Level ?? frame.Player.Level ?? 100;
        var jobOffset = EstimateJobInherentHpOffset(member.JobId, role, level);
        // 安全门控：低血量夹具或异常采样时跳过偏移扣减，防止变成负值。
        if (baseHp > Math.Abs(jobOffset) * 4.0)
            baseHp -= jobOffset;

        return baseHp * JobOutputMultiplier(member.JobId, role);
    }

    private static uint ReadRawMaxHp(ICombatFrame frame, in PartyMemberSnapshot member)
    {
        if (member.MaxHp is > 0 and var memberMaxHp)
            return memberMaxHp;

        if (FrameQuery.TryPartyEntity(frame, in member, out var entity) && entity.MaxHp is > 0 and var entityMaxHp)
            return entityMaxHp;

        return 0;
    }

    private static double EstimateJobInherentHpOffset(JobId? jobId, JobRole role, byte level)
    {
        var (baseModHp, baseModVit) = role switch
        {
            JobRole.MeleeDps => (108, 100),
            JobRole.RangedDps or JobRole.MagicDps => (105, 100),
            JobRole.Tank => (140, 110),
            JobRole.Healer => (105, 100),
            _ => (100, 100)
        };

        var (modHp, modVit) = jobId switch
        {
            // 近战
            JobId.Dragoon or JobId.Reaper => (115, 105),
            JobId.Viper => (111, 100),
            JobId.Monk or JobId.Beastmaster or JobId.Lancer => (110, 100),
            JobId.Samurai => (109, 100),
            JobId.Ninja => (108, 100),
            JobId.Pugilist => (105, 95),
            JobId.Rogue => (103, 95),
            // 远程物理与魔法
            JobId.Bard or JobId.Machinist or JobId.Dancer
                or JobId.BlackMage or JobId.Summoner or JobId.RedMage
                or JobId.Pictomancer or JobId.BlueMage => (105, 100),
            JobId.Archer or JobId.Thaumaturge or JobId.Arcanist => (100, 95),
            // 坦克
            JobId.Warrior => (145, 110),
            JobId.Paladin or JobId.DarkKnight or JobId.Gunbreaker => (140, 110),
            JobId.Marauder => (135, 100),
            JobId.Gladiator => (130, 100),
            // 治疗
            JobId.WhiteMage or JobId.Scholar or JobId.Astrologian or JobId.Sage => (105, 100),
            JobId.Conjurer => (100, 95),
            _ => (baseModHp, baseModVit)
        };

        if (modHp == baseModHp && modVit == baseModVit)
            return 0.0;

        var hpMod = InterpolateHpMod(level);
        var vitOnePercentHp = InterpolateVitOnePercentHp(level, role == JobRole.Tank);
        return hpMod * (modHp - baseModHp) / 100.0 + vitOnePercentHp * (modVit - baseModVit);
    }

    private static double InterpolateHpMod(byte level) =>
        level switch
        {
            <= 1 => 86.0,
            < 50 => Lerp(level, 1, 86.0, 50, 927.0),
            < 60 => Lerp(level, 50, 927.0, 60, 1767.0),
            < 70 => Lerp(level, 60, 1767.0, 70, 2275.0),
            < 80 => Lerp(level, 70, 2275.0, 80, 3121.0),
            < 90 => Lerp(level, 80, 3121.0, 90, 3661.0),
            < 100 => Lerp(level, 90, 3661.0, 100, 4205.0),
            _ => 4205.0
        };

    private static double InterpolateVitOnePercentHp(byte level, bool isTank)
    {
        var baseScale = level switch
        {
            <= 1 => 1.5,
            < 50 => Lerp(level, 1, 1.5, 50, 28.0),
            < 60 => Lerp(level, 50, 28.0, 60, 43.0),
            < 70 => Lerp(level, 60, 43.0, 70, 55.0),
            < 80 => Lerp(level, 70, 55.0, 80, 70.0),
            < 90 => Lerp(level, 80, 70.0, 90, 80.0),
            < 100 => Lerp(level, 90, 80.0, 100, 97.2),
            _ => 97.2
        };

        return isTank ? baseScale * (138.6 / 97.2) : baseScale;
    }

    private static double Lerp(int value, int minX, double minY, int maxX, double maxY) =>
        minY + (maxY - minY) * (value - minX) / (maxX - minX);

    private static double JobOutputMultiplier(JobId? jobId, JobRole role) =>
        jobId switch
        {
            // 远程组（跨度 <= 1.5%，确保高装等/吃食物稳定压过同装等职业差）
            JobId.BlackMage or JobId.Pictomancer => 1.015,
            JobId.RedMage or JobId.Summoner or JobId.Machinist or JobId.BlueMage => 1.008,
            JobId.Bard => 1.002,
            JobId.Dancer => 1.000,
            // 近战组
            JobId.Samurai or JobId.Viper => 1.008,
            JobId.Monk or JobId.Ninja or JobId.Reaper => 1.004,
            JobId.Dragoon or JobId.Beastmaster => 1.000,
            // 坦克组
            JobId.DarkKnight or JobId.Gunbreaker => 1.005,
            JobId.Paladin or JobId.Warrior => 1.000,
            null => role switch
            {
                JobRole.MagicDps => 1.008,
                JobRole.RangedDps => 1.002,
                _ => 1.000
            },
            _ => 1.000
        };

    private static int JobTieBreaker(JobId? jobId, JobRole role) =>
        jobId switch
        {
            // 远程组
            JobId.BlackMage or JobId.Pictomancer => 30,
            JobId.RedMage or JobId.Summoner or JobId.Machinist or JobId.BlueMage => 20,
            JobId.Bard => 10,
            JobId.Dancer => 0,
            // 近战组
            JobId.Samurai or JobId.Viper => 20,
            JobId.Monk or JobId.Ninja or JobId.Reaper => 10,
            JobId.Dragoon or JobId.Beastmaster => 0,
            // 坦克组
            JobId.DarkKnight or JobId.Gunbreaker => 10,
            JobId.Paladin or JobId.Warrior => 0,
            null => role switch
            {
                JobRole.MagicDps => 20,
                JobRole.RangedDps => 10,
                _ => 0
            },
            _ => 0
        };

    private readonly record struct CandidateScore(
        bool NotAlreadyBuffed,
        int EffectiveRoleTier,
        int HealthTier,
        double GearScore,
        int JobTieBreaker,
        byte Slot)
    {
        public bool IsBetterThan(in CandidateScore other)
        {
            if (NotAlreadyBuffed != other.NotAlreadyBuffed)
                return NotAlreadyBuffed;
            if (EffectiveRoleTier != other.EffectiveRoleTier)
                return EffectiveRoleTier > other.EffectiveRoleTier;
            if (HealthTier != other.HealthTier)
                return HealthTier > other.HealthTier;
            if (GearScore != other.GearScore)
                return GearScore > other.GearScore;
            if (JobTieBreaker != other.JobTieBreaker)
                return JobTieBreaker > other.JobTieBreaker;
            return Slot < other.Slot;
        }
    }
}
