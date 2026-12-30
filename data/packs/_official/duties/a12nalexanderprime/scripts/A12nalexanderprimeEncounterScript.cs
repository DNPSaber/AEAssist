using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.A12nalexanderprime;

/// <summary>
/// Encounter script for Alexander - The Soul of the Creator (a12nalexanderprime, Territory 583, CFC 189).
/// Cross-checked against 3 live FFLogs v2 Normal kills (Zone 12 Enc 33 diff=100: 3TVZAGXyBMp68f9d#1,
/// JvWck9XzN6fxT7Bp#1, FHtzR63T1ZjmDWxV#66), CN client Lumina tables, planmap.lgb,
/// A12S blacklist (Zone 13 Enc 37: f7tPnWFy3cqALwTN#5), and TEA script exclusion.
/// No unverified runtime MapEffect IDs are added.
/// </summary>
public sealed class A12nalexanderprimeEncounterScript : EcsEncounterModule
{
    public const string Key = "a12nalexanderprime";
    public const uint MapTerritoryId = 583u;

    // Actor OIDs (verified in all 3 A12N FFLogs kills; A12S 0x17BC..0x17C7 strictly excluded).
    public const uint OidAlexanderPrime = 0x180Eu;       // 6158 Boss
    public const uint OidLanner1 = 0x180Fu;              // 6159 Arrhidaeus's Lanner
    public const uint OidGeneralsMight = 0x1810u;        // 6160 The General's Might
    public const uint OidGeneralsWing = 0x1811u;         // 6161 The General's Wing
    public const uint OidLanner2 = 0x1812u;              // 6162 Arrhidaeus's Lanner (second wave)
    public const uint OidAlexanderHelper = 0x1813u;      // 6163 Alexander Prime helper caster

    // Action IDs (verified in all 3 A12N FFLogs kills and CN Lumina; A12S-only and TEA IDs strictly excluded).
    public const uint AidChronofoil = 6650u;             // 3.0s, CT=1 (shared transition cast)
    public const uint AidTimegate = 6659u;               // 4.0s, CT=1 (shared phase transition)
    public const uint AidSummonAlexander = 6666u;        // 3.0s, CT=1 (shared transition cast)
    public const uint AidDivineJudgmentVisual = 6680u;   // 0.0s, CT=1 (shared visual resolve)
    public const uint AidDivineSpear = 6883u;            // 0.0s, CT=3, er=17, Omen=0 (boss frontal cone cleave)
    public const uint AidPunishingHeat = 6884u;          // 4.0s, CT=2, r=100, er=5, Omen=0 (TB circle bait)
    public const uint AidSacramentCast = 6885u;          // 5.0s, CT=1 (triggers 4-way cross 6886u)
    public const uint AidSacramentResolve = 6886u;       // 0.0s, CT=4, er=60, xa=16, Omen=0
    public const uint AidMegaHoly = 6887u;               // 4.0s, CT=5, er=80 (Raidwide)
    public const uint AidBlazingScourgeCast = 6888u;     // 3.0s, CT=1 (cast shell for HM 30u)
    public const uint AidBlazingScourgeResolve = 6889u;  // 0.0s, CT=2, r=100, er=4 (resolves HM 30u)
    public const uint AidGravitationalAnomalyShell = 6890u; // 3.0s, CT=1 (boss trigger shell)
    public const uint AidGravitationalAnomaly = 6891u;   // 5.0s, CT=2, r=100, er=8, Omen=92, ta=true
    public const uint AidSmash = 6892u;                  // 0.0s, CT=1, r=5 (General's Might hit)
    public const uint AidAlmostHoly = 6893u;             // 3.0s, CT=5, er=80 (Raidwide)
    public const uint AidWillOfTheCreator = 6894u;       // 0.0s, CT=1 (add buff cast)
    public const uint AidDivineJudgment = 6895u;         // 0.0s, CT=5, er=80 (instant phase raidwide)
    public const uint AidTemporalStasis = 6896u;         // 5.0s, CT=1 (time stop trigger)
    public const uint AidPlaintOfSeverity = 6897u;       // 0.0s, CT=1, r=100 (resolves HM 16u)
    public const uint AidPlaintOfSolidarity = 6898u;     // 0.0s, CT=2, r=100, er=4 (resolves HM 62u)
    public const uint AidCommunion = 6908u;              // 0.0s, CT=2, r=120, er=4 (resolves Tether 54u)

    // Headmarker & Tether IDs (verified in all 3 A12N FFLogs kills; A12S HM 23u and Tethers 28u/29u excluded).
    public const uint IconAggravatedAssault = 16u;       // 0x10 -> 6897u (11.01-13.78s after marker)
    public const uint IconBlazingScourge = 30u;          // 0x1E -> 6889u (5.09-5.71s after marker)
    public const uint IconSolidarityStack = 62u;         // 0x3E -> 6898u (9.17-9.19s after marker)
    public const uint TetherCommunion = 54u;             // 0x36 -> 6908u (+5.13s / +6.70s)

    // Voidzone puddle EventObj DataId preserved from existing BMR CFC 189 stub.
    public const uint VoidzoneCommunionDataId = 2007499u;

    // Main circular arena confirmed by FFLogs (r<=26: 5,667 pts, maxR=25.97; west edge reaches -26.2)
    // and planmap.lgb LVD_maprange_01 (0,0) hw=28, hl=29.3. Timegate room lies separately around Z=+52..+96.
    private static readonly ArenaBoundsSpec BaseBounds = ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 26f);

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public A12nalexanderprimeEncounterScript()
        : base(BaseBounds)
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(BaseBounds);
        b.Oid(OidAlexanderPrime, 10, isBoss: true);
        // Raidwide hints are registered in OwnedActionIds by CombatHintsComponent.
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidAlmostHoly, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidMegaHoly, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // Explicit SimpleAoeComponent fixes legacy b.SimpleAoe default 4.0s truncation (Lumina castSec = 5.0s).
        ActivatePersistentComponent(new SimpleAoeComponent(
            this,
            AidGravitationalAnomaly,
            HazardShape.Circle,
            8f,
            0f,
            0f,
            AoeOriginSource.CastLocation,
            isChargeRect: false,
            defaultDurationSec: 5.0f));
        // Sacrament (6885u, 5.0s) resolves as 4 orthogonal Omen=0 beams (6886u, ER=60, XA=16 -> halfWidth=8f).
        ActivatePersistentComponent(new SimpleAoeComponent(
            this,
            AidSacramentCast,
            HazardShape.Cross,
            60f,
            8f,
            0f,
            AoeOriginSource.SourceActor,
            isChargeRect: false,
            defaultDurationSec: 5.0f));
        ActivatePersistentComponent(new VoidzoneComponent(this, 4f, entityDataId: VoidzoneCommunionDataId, dropActionId: 0u));
        // FFLogs: Tether 54u -> 6908u resolves at +5.13s and +6.70s; default 5.0f expired before the first puddle.
        ActivatePersistentComponent(new BaitAwayComponent(
            this,
            HazardShape.Circle,
            4f,
            0f,
            actionId: AidCommunion,
            iconId: 0u,
            tetherId: TetherCommunion,
            isTankBuster: false,
            defaultDurationSec: 7.0f));
        // FFLogs 3-kill timing: HM 62u -> 6898u takes 9.17-9.19s (was 9.1f).
        ActivatePersistentComponent(new StackWithIconComponent(this, IconSolidarityStack, AidPlaintOfSolidarity, 4f, durationSec: 9.3f));
        // FFLogs 3-kill timing: HM 30u -> 6889u takes 5.09-5.71s (was 5.1f).
        ActivatePersistentComponent(new SpreadFromIconComponent(this, IconBlazingScourge, 4f, durationSec: 5.8f, clearActionId: AidBlazingScourgeResolve));
        // FFLogs: HM 16u (Aggravated Assault, status 1121) resolves via 6897u at +11.01-13.78s (was unowned).
        ActivatePersistentComponent(new SpreadFromIconComponent(this, IconAggravatedAssault, 4f, durationSec: 13.8f, clearActionId: AidPlaintOfSeverity));
        // Punishing Heat (6884u): Lumina castSec = 4.0s (was default 5.0f).
        ActivatePersistentComponent(new BaitAwayComponent(
            this,
            HazardShape.Circle,
            5f,
            0f,
            actionId: AidPunishingHeat,
            iconId: 0u,
            tetherId: 0u,
            isTankBuster: true,
            defaultDurationSec: 4.0f));
        // Scope Divine Spear (6883u) to boss OID so add-phase enemies do not emit fake 25y cones.
        ActivatePersistentComponent(new CleaveComponent(
            this,
            AidDivineSpear,
            HazardShape.Cone,
            25f,
            0.785f,
            activeOnlyDuringCast: false,
            enemyOids: [OidAlexanderPrime],
            originAtTarget: false));
        ActivatePersistentComponent(new A12nOwnershipComponent(this));
    }

    /// <summary>
    /// Owns verified A12N transition/shell/resolved actions observed in all 3 FFLogs v2 kills and CN Lumina.
    /// Generic auto-attacks (872, 6499, 6882) remain unowned.
    /// </summary>
    private sealed class A12nOwnershipComponent : EncounterComponent
    {
        private static readonly uint[] OwnedActionIds =
        [
            AidChronofoil,
            AidTimegate,
            AidSummonAlexander,
            AidDivineJudgmentVisual,
            AidSacramentResolve,
            AidBlazingScourgeCast,
            AidGravitationalAnomalyShell,
            AidSmash,
            AidWillOfTheCreator,
            AidDivineJudgment,
            AidTemporalStasis
        ];

        public A12nOwnershipComponent(EncounterModule module)
            : base(module)
        {
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            for (var i = 0; i < OwnedActionIds.Length; i++)
                sink.RegisterOwnedActionId(OwnedActionIds[i]);
        }
    }
}
