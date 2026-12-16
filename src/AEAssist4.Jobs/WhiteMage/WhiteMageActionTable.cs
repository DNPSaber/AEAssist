using System.Threading;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.WhiteMage.WhiteMageActions;
using static AEAssist4.Jobs.WhiteMage.WhiteMageJobFacts;
using static AEAssist4.Jobs.SimulatedActionCondition;
using static AEAssist4.Jobs.SimulatedActionSpec;

namespace AEAssist4.Jobs.WhiteMage;

/// <summary>等级同步后的动作、复唱、直伤、持续伤害及职业效果。</summary>
public static class WhiteMageActionTable
{
    public static readonly SimulatedGaugeField HealingLilyField = new(SimulatedGaugeFieldId.HealingLily, "lily");
    public static readonly SimulatedGaugeField BloodLilyField = new(SimulatedGaugeFieldId.BloodLily, "bloodLily");
    public static readonly SimulatedGaugeField LilyRemainingField = new(SimulatedGaugeFieldId.LilyRemainingMs, "lilyRemainingMs");

    private const uint StoneII = 127;
    private const uint StoneIII = 3568;
    private const uint StoneIV = 7431;
    private const uint Glare = 16533;
    private const uint GlareIII = 25859;
    private const uint AeroII = 132;
    private const uint Dia = 16532;
    private const uint HolyIII = 25860;
    private const uint MedicaIII = 37010;
    private const uint Swiftcast = 7561;
    private const uint LucidDreaming = 7562;
    private const uint LucidDreamingStatus = 1204;
    private const long DotDurationMs = 30_000;
    private static readonly IReadOnlyList<SimulatedActionCondition> HasLily = [GaugeAtLeast(HealingLilyField, 1)];
    private static readonly SimulatedGaugeEffect SpendLily = SimulatedGaugeEffect.Add(HealingLilyField, -1);

    private static readonly SimulatedActionSpec[] Rows =
    [
        Spell(Filler, 1, 200, 1500) with { Potency = 140, ReplacementInto = StoneII, ReplacementMinLevel = 18 },
        Spell(Filler, 18, 200, 1500, StoneII) with { Potency = 190, ReplacementInto = StoneIII, ReplacementMinLevel = 54 },
        Spell(Filler, 54, 300, 1500, StoneIII) with { Potency = 220, ReplacementInto = StoneIV, ReplacementMinLevel = 64 },
        Spell(Filler, 64, 400, 1500, StoneIV) with { Potency = 260, ReplacementInto = Glare, ReplacementMinLevel = 72 },
        Spell(Filler, 72, 400, 1500, Glare) with { Potency = 290, ReplacementInto = GlareIII, ReplacementMinLevel = 82 },
        Spell(Filler, 82, 400, 1500, GlareIII) with { Potency = 330 },
        Spell(Dot, 4, 200) with { Potency = 50, AppliedStatuses = DoT(AeroStatus, 30), ReplacementInto = AeroII, ReplacementMinLevel = 46 },
        Spell(Dot, 46, 200, id: AeroII) with { Potency = 50, AppliedStatuses = DoT(AeroIIStatus, 50), ReplacementInto = Dia, ReplacementMinLevel = 72 },
        Spell(Dot, 72, 400, id: Dia) with { Potency = 65, AppliedStatuses = DoT(DiaStatus, 65) },
        Spell(Holy, 45, 400, 1500) with { Potency = 140, AoeRadiusYalms = 8, AoeFromSelf = true, ReplacementInto = HolyIII, ReplacementMinLevel = 82 },
        Spell(Holy, 82, 400, 1500, HolyIII) with { Potency = 150, AoeRadiusYalms = 8, AoeFromSelf = true },
        Spell(GlareIV, SacredSightLevel) with
        {
            Potency = 640, AoeRadiusYalms = 5, AoeSecondaryPotencyMultiplier = 0.6f,
            Preconditions = [OwnsStatus(SacredSightStatus)], ConsumedStatusStack = SacredSightStatus
        },
        Spell(Misery, BloodLilyLevel) with
        {
            Potency = 1240, AoeRadiusYalms = 5, AoeSecondaryPotencyMultiplier = 0.5f,
            Preconditions = [GaugeAtLeast(BloodLilyField, LilyCap)],
            GaugeEffects = [SimulatedGaugeEffect.Set(BloodLilyField, 0)]
        },
        Spell(Cure, 2, 400, 1500),
        Spell(CureII, 30, 1000, 2000),
        Spell(CureIII, 40, 1500, 2000),
        Spell(Regen, 35, 400) with { AppliedStatuses = [new(RegenStatus, 18_000)] },
        Spell(Medica, 10, 900, 2000),
        Spell(MedicaII, 50, 1000, 2000) with
        {
            AppliedStatuses = [SelfStatus(MedicaIIStatus, 15_000)], ReplacementInto = MedicaIII, ReplacementMinLevel = 96
        },
        Spell(MedicaII, 96, 1000, 2000, MedicaIII) with { AppliedStatuses = [SelfStatus(MedicaIIIStatus, 15_000)] },
        Spell(Solace, LilyLevel) with { Preconditions = HasLily, GaugeEffects = [SpendLily] },
        Spell(Rapture, 76) with { Preconditions = HasLily, GaugeEffects = [SpendLily] },
        Gcd(125, rangeYalms: HealRange, castMs: 8000) with
        {
            Level = 12, ResourceCost = 2400, UsesSpellSpeed = true, FreeResourceStatus = ThinAirStatus, InstantCastStatus = SwiftcastStatus,
            RequiresDeadPlayer = true, AppliedStatuses = [new(RaisePendingStatus, 60_000)]
        },
        Spell(Esuna, 10, 400) with { DispelsTargetStatus = true },
        Ability(Presence, 30, 120_000) with { AppliedStatuses = [SelfStatus(PresenceStatus, 15_000)] },
        Ability(Assize, 56, 40_000) with { Potency = 400, AoeRadiusYalms = AssizeRadius, AoeFromSelf = true, RestoreMpPercent = 5 },
        Ability(Benediction, 50, 180_000),
        Ability(Tetra, 60, 60_000),
        Ability(Benison, 66, 30_000) with { AppliedStatuses = [new(BenisonStatus, 15_000)] },
        Ability(Aquaveil, 86, 60_000) with { AppliedStatuses = [new(AquaveilStatus, 8000)] },
        Ability(Asylum, 52, 90_000) with { AppliedStatuses = [SelfStatus(AsylumStatus, 24_000)] },
        Ability(Bell, 90, 180_000) with { AppliedStatuses = [SelfStatus(BellStatus, 20_000, 5)] },
        Ability(Plenary, 70, 60_000) with { AppliedStatuses = [SelfStatus(ConfessionStatus, 10_000)] },
        Ability(Temperance, 80, 120_000) with { AppliedStatuses = [SelfStatus(TemperanceStatus, 20_000)] },
        Ability(AetherialShift, 40, 60_000),
        Ability(Surecast, 44, 120_000) with { AppliedStatuses = [SelfStatus(SurecastStatus, 6_000)] },
        Ability(Caress, 100, 1000) with
        {
            Preconditions = [OwnsStatus(DivineGraceStatus)], ConsumedStatuses = [DivineGraceStatus],
            AppliedStatuses = [SelfStatus(DivineCaressStatus, 10_000)]
        },
        Ogcd(7430, recastMs: 60_000, rangeYalms: 0) with { Level = 58, Charges = 2, AppliedStatuses = [SelfStatus(ThinAirStatus, 12_000)] },
        Ogcd(Swiftcast, recastMs: 60_000, rangeYalms: 0) with { Level = 18, AppliedStatuses = [SelfStatus(SwiftcastStatus, 10_000)] },
        // 框架在模拟器内提交醒梦时，仍由动作表模拟持续回蓝。
        Ogcd(LucidDreaming, recastMs: 60_000, rangeYalms: 0) with
        {
            Level = 14, AppliedStatuses = [SelfStatus(LucidDreamingStatus, 21_000) with { MpPerTick = 550 }]
        }
    ];

    // 按需懒加载各等级动作表缓存：避免真机启动主线程一次性构建 101 份全量表，同时无锁保证并发读取安全。
    private static readonly IReadOnlyList<SimulatedActionSpec>?[] ByLevelCache = new IReadOnlyList<SimulatedActionSpec>?[101];

    public static IReadOnlyList<SimulatedActionSpec> ForLevel(byte level)
    {
        var clamped = Math.Min((int)level, 100);
        if (Volatile.Read(ref ByLevelCache[clamped]) is { } cached)
            return cached;

        var built = BuildForLevel(clamped);
        return Interlocked.CompareExchange(ref ByLevelCache[clamped], built, null) ?? built;
    }

    private static IReadOnlyList<SimulatedActionSpec> BuildForLevel(int level)
    {
        var count = 0;
        for (var index = 0; index < Rows.Length; index++)
        {
            if (Rows[index].Level <= level)
                count++;
        }

        var result = new SimulatedActionSpec[count];
        var cursor = 0;
        for (var index = 0; index < Rows.Length; index++)
        {
            if (Rows[index].Level <= level)
                result[cursor++] = ApplyTraits(Rows[index], level);
        }

        return Array.AsReadOnly(result);
    }

    // 目录与模拟器沿同一条等级替换链走。保留基础行是为了模拟从热键栏原始 id 出发的替换。
    public static SimulatedActionSpec? Resolve(ActionCatalogEntry action, byte level)
    {
        var id = action.CanonicalId;
        var rows = ForLevel(level);
        for (var index = 0; index < rows.Count; index++)
        {
            var spec = rows[index];
            if (spec.ActionId != id)
                continue;
            if (spec.ReplacementInto == 0 || level < spec.ReplacementMinLevel)
                return spec;
            id = spec.ReplacementInto;
        }
        return null;
    }

    private static SimulatedActionSpec ApplyTraits(SimulatedActionSpec row, int level)
    {
        if (level >= BloodLilyLevel && (row.ActionId == Solace.CanonicalId || row.ActionId == Rapture.CanonicalId))
            return row with { GaugeEffects = [SpendLily, SimulatedGaugeEffect.Add(BloodLilyField, 1)] };
        if (row.ActionId == Presence.CanonicalId && level >= SacredSightLevel)
            return row with { AppliedStatuses = [SelfStatus(PresenceStatus, 15_000), SelfStatus(SacredSightStatus, 30_000, 3)] };
        if (level >= 94)
        {
            if (row.ActionId == Dia)
                return row with { Potency = 85, AppliedStatuses = DoT(DiaStatus, 85) };
            if (row.ActionId == GlareIII)
                return row with { Potency = 350 };
            if (row.ActionId == Misery.CanonicalId)
                return row with { Potency = 1400 };
            if (row.ActionId == Swiftcast)
                return row with { RecastMs = 40_000 };
        }
        if ((row.ActionId == Benison.CanonicalId && level >= 88) || (row.ActionId == Tetra.CanonicalId && level >= 98))
            return row with { Charges = 2 };
        if (row.ActionId == Temperance.CanonicalId && level >= 100)
            return row with { AppliedStatuses = [SelfStatus(TemperanceStatus, 20_000), SelfStatus(DivineGraceStatus, 30_000)] };
        return row;
    }

    private static SimulatedActionSpec Spell(ActionCatalogEntry entry, byte level, uint mp = 0, long castMs = 0, uint id = 0) =>
        Gcd(id == 0 ? entry.CanonicalId : id, rangeYalms: Range(entry), castMs: castMs) with
        {
            Level = level, ResourceCost = mp, UsesSpellSpeed = true, FreeResourceStatus = mp > 0 ? ThinAirStatus : 0,
            InstantCastStatus = castMs > 0 ? SwiftcastStatus : 0
        };

    private static SimulatedActionSpec Ability(ActionCatalogEntry entry, byte level, float recastMs) =>
        Ogcd(entry.CanonicalId, recastMs: recastMs, rangeYalms: Range(entry)) with { Level = level };

    private static float Range(ActionCatalogEntry entry) => entry.TargetCompatibility switch
    {
        ActionTargetCompatibility.Self => 0,
        ActionTargetCompatibility.Hostile => AttackRange,
        _ => HealRange
    };

    private static IReadOnlyList<SimulatedAppliedStatus> DoT(uint status, float potency) => [new(status, DotDurationMs, Potency: potency)];

    private static SimulatedAppliedStatus SelfStatus(uint id, long duration, byte stacks = 1) =>
        new(id, duration, Stacks: stacks, Side: SimulatedStatusSide.Self);
}
