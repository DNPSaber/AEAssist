using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T05nidhogg;

/// <summary>
/// Encounter script for The Final Steps of Faith (Normal, t05nidhogg, Territory 559 / CFC 169).
/// Verified against local Lumina Action tables (6298-6320), planmap.lgb/bg.lgb (r1fe_bos01 +/-22y walls),
/// and 1-to-1 cross-check against Ex5nidhogg (Territory 566, strictly blacklisted).
/// </summary>
public sealed class T05nidhoggEncounterScript : EcsEncounterModule
{
    public const string Key = "t05nidhogg";
    public const uint MapTerritoryId = 559u;

    private const uint OidBoss = 0x16DFu;           // Nidhogg
    private const uint OidAddBrobinyak = 0x16E4u;   // Shadow Brobinyak add
    private const uint OidAddFalak = 0x16E5u;       // Shadow Falak add
    private const uint OidAddHask = 0x16E6u;        // Shadow Hask add

    private const uint AidScarletWhisper = 6298u;   // Boss cleave (CT=3, ER=10, 0s)
    private const uint AidDeafeningBellow = 6299u;  // Raidwide instant (CT=2, ER=80)
    private const uint AidCauterize = 6300u;        // Dive line (CT=4, ER=80, XA=22, 3.5s, Omen=88)
    private const uint AidTouchdown = 6301u;        // Landing raidwide instant (CT=2, ER=80)
    private const uint AidHorridRoar = 6302u;       // Ground circle (CT=2, ER=6, 3.5s, Omen=47)
    private const uint AidHotWing = 6303u;          // Flank rects (CT=4, ER=28, XA=62, 4.0s, Omen=2)
    private const uint AidHotTail = 6304u;          // Center line (CT=4, ER=62, XA=16, 4.0s, Omen=2)
    private const uint AidElectricBreath = 6305u;   // Falak cleave (CT=3, ER=8, 0s)
    private const uint AidRipperSnake = 6306u;      // Brobinyak cleave (CT=3, ER=8, 0s)
    private const uint AidRipperClaw = 6307u;       // Cone cast (CT=3, ER=5, 3.5s, Omen=0)
    private const uint AidFinalChorus = 6308u;      // Phase transition raidwide (CT=5, ER=80)
    private const uint AidStardust = 6309u;         // Instant mechanic hit (CT=5, ER=5)
    private const uint AidEyeOfTheTyrant = 6310u;   // P2 stack cast (CT=2, ER=6, 5.0s, Omen=0)
    private const uint AidHighJump = 6311u;         // Spread resolve (CT=2, ER=8, HM 76)
    private const uint AidGeirskogul = 6312u;       // Line AoE (CT=4, ER=62, XA=8, 3.0s, Omen=115)
    private const uint AidAlaMornTb = 6313u;        // TankBuster cast (CT=1, R=100, 4.0s)
    private const uint AidDrachenlance = 6314u;     // Boss cleave (CT=3, ER=10, 0s)
    private const uint AidAkhMorn = 6315u;          // Multi-hit stack cast (CT=2, ER=6, 5.0s)
    private const uint AidAkhMornRepeat = 6316u;    // Akh Morn repeat hit (CT=2, ER=6, 0s)
    private const uint AidFlameBlast = 6317u;       // Bomb line (CT=4, ER=50, XA=17, 10.5s, Omen=0)
    private const uint AidSuperJump = 6318u;        // Proximity AoE (CT=2, ER=64, 9.0s, Omen=27)
    private const uint AidTransitionMist = 6319u;   // Phase transition instant (CT=1, R=100)
    private const uint AidEnrageChant = 6320u;      // Instant raidwide/enrage (CT=5, ER=60)

    private const uint IconHighJump = 76u;
    private const uint EobjFirePuddle = 2007132u;

    private static readonly uint[] PriorityAddOids = [OidAddHask, OidAddFalak, OidAddBrobinyak];
    private static readonly uint[] BrobinyakOids = [OidAddBrobinyak];
    private static readonly uint[] FalakOids = [OidAddFalak];

    private static readonly CombatHintRule[] HintRules =
    [
        new CombatHintRule
        {
            Kind = CombatHintKind.TankBuster,
            ActionId = AidAlaMornTb,
            StatusId = 0u,
            Severity = 4,
            HintCode = "tankbuster_alamorn"
        }
    ];

    private static readonly uint[] VerifiedAuxiliaryActionIds =
    [
        AidDeafeningBellow,
        AidTouchdown,
        AidFinalChorus,
        AidStardust,
        AidTransitionMist,
        AidEnrageChant
    ];

    // Verified real origin-centered arena: bg.lgb r1fe_bos01 pushPlayerOut walls at +/-22.0y
    // and planmap.lgb LVD_MapRange_01 (0.04, -0.06) hw=22.85, hl=22.80.
    private static ArenaBoundsSpec CreateArenaBounds() =>
        ArenaBoundsSpec.Rect(new Vector2(0f, 0f), 21f, 21f);

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T05nidhoggEncounterScript()
        : base(CreateArenaBounds())
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(CreateArenaBounds());
        b.Oid(OidBoss, 10, isBoss: true);
        b.Oid(OidAddBrobinyak, 10, isBoss: false);
        b.Oid(OidAddFalak, 10, isBoss: false);
        b.Oid(OidAddHask, 10, isBoss: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // Explicit Lumina durations (fixes default 4.0s truncation/inflation on 6 of 8 casts).
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidSuperJump, HazardShape.Circle, 15f, originSource: AoeOriginSource.CastLocation, defaultDurationSec: 9.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidFlameBlast, HazardShape.Rect, 50.5f, 8.5f, originSource: AoeOriginSource.CastLocation, defaultDurationSec: 10.5f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidGeirskogul, HazardShape.Rect, 64.7f, 4f, originSource: AoeOriginSource.CastLocation, defaultDurationSec: 3.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidRipperClaw, HazardShape.Cone, 8.4f, 0.785f, originSource: AoeOriginSource.CastLocation, defaultDurationSec: 3.5f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidHotTail, HazardShape.Rect, 62.5f, 8f, originSource: AoeOriginSource.CastLocation, defaultDurationSec: 4.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidHotWing, HazardShape.Rect, 28.5f, 31f, originSource: AoeOriginSource.CastLocation, defaultDurationSec: 4.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidHorridRoar, HazardShape.Circle, 6f, originSource: AoeOriginSource.CastLocation, defaultDurationSec: 3.5f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidCauterize, HazardShape.Rect, 92f, 11f, originSource: AoeOriginSource.CastLocation, defaultDurationSec: 3.5f));

        // Phase 2 Eye of the Tyrant (6310, 5.0s, ER=6) and final-phase Akh Morn (6315 + 6316, 5.0s, ER=6).
        ActivatePersistentComponent(new StackWithCastComponent(
            this, AidEyeOfTheTyrant, 6f, defaultDurationSec: 5.0f));
        ActivatePersistentComponent(new StackWithCastComponent(
            this, AidAkhMorn, 6f, repeatActionId: AidAkhMornRepeat, repeatCount: 1, defaultDurationSec: 5.0f));

        ActivatePersistentComponent(new VoidzoneComponent(this, 8f, entityDataId: EobjFirePuddle, dropActionId: 0u));
        ActivatePersistentComponent(new SpreadFromIconComponent(this, IconHighJump, 8f, durationSec: 5.1f, clearActionId: AidHighJump));
        ActivatePersistentComponent(new AddsPriorityComponent(this, PriorityAddOids, priority: 10));

        ActivatePersistentComponent(new CleaveComponent(this, AidDrachenlance, HazardShape.Cone, 12.7f, 0.785f, activeOnlyDuringCast: false, originAtTarget: false));
        ActivatePersistentComponent(new CleaveComponent(this, AidRipperSnake, HazardShape.Cone, 12f, 0.785f, activeOnlyDuringCast: false, enemyOids: BrobinyakOids, originAtTarget: false));
        ActivatePersistentComponent(new CleaveComponent(this, AidElectricBreath, HazardShape.Cone, 12.9f, 1.047f, activeOnlyDuringCast: false, enemyOids: FalakOids, originAtTarget: false));
        ActivatePersistentComponent(new CleaveComponent(this, AidScarletWhisper, HazardShape.Cone, 22f, 1.047f, activeOnlyDuringCast: false, originAtTarget: false));

        ActivatePersistentComponent(new CombatHintsComponent(this, HintRules));
        ActivatePersistentComponent(new NidhoggOwnershipComponent(this, VerifiedAuxiliaryActionIds));
    }

    /// <summary>Registers verified T05N instant raidwide and transition action IDs in the sink ownership bucket.</summary>
    private sealed class NidhoggOwnershipComponent : EncounterComponent
    {
        private readonly uint[] _actionIds;

        public NidhoggOwnershipComponent(EncounterModule module, uint[] actionIds)
            : base(module)
        {
            _actionIds = actionIds;
        }

        public override void Reset()
        {
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            for (var i = 0; i < _actionIds.Length; i++)
                sink.RegisterOwnedActionId(_actionIds[i]);
        }
    }
}
