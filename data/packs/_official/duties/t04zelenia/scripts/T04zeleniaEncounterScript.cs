using System;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T04zelenia;

/// <summary>
/// Recollection (Normal) / T04Zelenia (t04zelenia, Territory 1270, CFC 1030).
/// Covers only Lumina-verified normal-mode actions (43056-43129 plus knockback 43479):
/// Power Break, Thunder Slash pair, Alexandrian Thunder IV in/out (CastType 6),
/// Alexandrian Thunder III ground circles (CastType 6), Explosion towers (Omen 638/639/640),
/// Shock instant puddles (43058-43063), Holy Hazard, Specter of the Lost, Knockback, and Raidwide/Enrage hints.
/// Unverified runtime signals (Roseblood MapEffect tiles, Headmarkers, Tethers, untranslated rows)
/// are intentionally omitted to prevent Extreme (ex72) cross-contamination.
/// </summary>
public sealed class T04zeleniaEncounterScript : EcsEncounterModule
{
    public const string Key = "t04zelenia";
    public const uint MapTerritoryId = 1270u;
    public static readonly Vector2 ArenaCenterXZ = new(100f, 100f);
    public const float ArenaRadiusYalms = 16f;

    // Primary boss actor OID (verified against metadata.json primaryActorOid=18371).
    public const uint OidBoss = 0x47C3u;

    // Verified normal-mode Action IDs (Lumina cn sqpack 2026.11.25).
    public const uint AidShockVisual = 43056u;
    public const uint AidShockLock = 43057u;
    public const uint AidShock1 = 43058u;
    public const uint AidShock2 = 43059u;
    public const uint AidShock3 = 43060u;
    public const uint AidShock4 = 43061u;
    public const uint AidShock5 = 43062u;
    public const uint AidShock6 = 43063u;

    public const uint AidExplosionShort2 = 43066u;     // Omen 639: hori_2trap_o1v (6s, ER=3)
    public const uint AidExplosionShort3 = 43068u;     // Omen 640: hori_3trap_o1v (6s, ER=3; also reused by ex72)
    public const uint AidValorousAscension = 43071u;   // Raidwide (3.7s, ER=50)
    public const uint AidThunderSlashA = 43082u;       // Omen 3: gl_fan060_1bf (6.7s, ER=24)
    public const uint AidThunderSlashB = 43083u;       // Omen 3: gl_fan060_1bf (6.7s, ER=24)
    public const uint AidThunderIVCircle = 43084u;     // CastType 6, no Omen (6.7s, ER=8)
    public const uint AidThunderIVDonut = 43085u;      // CastType 6, no Omen (6.7s, ER=24)
    public const uint AidStockBreakVisual = 43086u;    // 7s multi-hit stack telegraph
    public const uint AidRosebloodBloom = 43093u;      // Raidwide (3.9s, ER=50)
    public const uint AidPerfumedQuietusEnrage = 43095u; // Enrage (25.1s, ER=50)
    public const uint AidThunderIIILarge = 43101u;     // CastType 6, Omen 647 (5s, ER=6, targetArea)
    public const uint AidThunderIIISmall = 43102u;     // CastType 6, Omen 647 (7s, ER=4, targetArea)
    public const uint AidExplosion1 = 43106u;          // Omen 638: hori_trap_o1v (7s, ER=3)
    public const uint AidExplosion2 = 43107u;          // Omen 639: hori_2trap_o1v (7s, ER=3)
    public const uint AidExplosion3 = 43108u;          // Omen 640: hori_3trap_o1v (7s, ER=3)
    public const uint AidPowerBreakA = 43112u;         // Rect 24x32 half-room cleave (6s, Omen 2)
    public const uint AidPowerBreakB = 43113u;         // Rect 24x32 half-room cleave (6s, Omen 2)
    public const uint AidHolyHazard = 43126u;          // CastType 13, no Omen, 120-deg cone (7.7s, ER=24)
    public const uint AidThornedCatharsis = 43127u;    // Raidwide (5s, ER=50)
    public const uint AidSpecterOfTheLost = 43129u;    // CastType 13, no Omen, tankbuster cone (5.7s, ER=50)
    public const uint AidPhaseKnockback = 43479u;      // Omen 393: nockback_ex_omen01k1 (5s, ER=50)

    private const float ThirtyDegRad = 0.5235988f;
    private const float SixtyDegRad = 1.0471976f;
    private const float TankBusterHalfAngleRad = 0.3926991f;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T04zeleniaEncounterScript()
        : base(ArenaBoundsSpec.Circle(ArenaCenterXZ, ArenaRadiusYalms))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(ArenaBoundsSpec.Circle(ArenaCenterXZ, ArenaRadiusYalms));
        b.Oid(OidBoss, 10, isBoss: true);

        // Power Break half-room cleaves (Omen 2, XA=64 -> half-width 32y, length 24y).
        b.SimpleAoe(AidPowerBreakA, HazardShape.Rect, 24f, 32f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(AidPowerBreakB, HazardShape.Rect, 24f, 32f, 0f, AoeOriginSource.CastLocation, isCharge: false);

        // Non-destructive combat hints (do not register or suppress unverified stack/spread headmarkers).
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidThornedCatharsis, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidValorousAscension, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidRosebloodBloom, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidPhaseKnockback, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidStockBreakVisual, statusId: 0u, severity: 3, hintCode: "stack_multi");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidPerfumedQuietusEnrage, statusId: 0u, severity: 5, hintCode: "enrage");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // Phase transition radial knockback (ignores knockback immunity).
        ActivatePersistentComponent(new KnockbackComponent(this, AidPhaseKnockback, 10f, isRadial: true, ignoreImmunity: true, isDrawIn: false));

        // Thunder Slash 60-deg cone pair (ER=24, half-angle 30 deg).
        ActivatePersistentComponent(new SimpleAoeComponent(this, AidThunderSlashA, HazardShape.Cone, 24f, ThirtyDegRad, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 4));
        ActivatePersistentComponent(new SimpleAoeComponent(this, AidThunderSlashB, HazardShape.Cone, 24f, ThirtyDegRad, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 4));

        // Alexandrian Thunder IV (CastType 6 blind spot in AutoHazardSensor): 8y circle and 8..24y donut.
        ActivatePersistentComponent(new SimpleAoeComponent(this, AidThunderIVCircle, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 6.7f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, AidThunderIVDonut, HazardShape.Donut, 24f, 8f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 6.7f));

        // Alexandrian Thunder III (CastType 6 targetArea, Omen 647 blind spot in AutoHazardSensor).
        ActivatePersistentComponent(new SimpleAoeComponent(this, AidThunderIIILarge, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, AidThunderIIISmall, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 7.0f));

        // Explosion towers (Omen 638/639/640): AutoHazardSensor would treat these as avoidable circles without TowerComponent ownership.
        ActivatePersistentComponent(new TowerComponent(this, AidExplosion1, defaultRadiusYalms: 3f, defaultMinSoakers: 1, defaultMaxSoakers: 1));
        ActivatePersistentComponent(new TowerComponent(this, AidExplosion2, defaultRadiusYalms: 3f, defaultMinSoakers: 2, defaultMaxSoakers: 2));
        ActivatePersistentComponent(new TowerComponent(this, AidExplosion3, defaultRadiusYalms: 3f, defaultMinSoakers: 3, defaultMaxSoakers: 3));
        ActivatePersistentComponent(new TowerComponent(this, AidExplosionShort2, defaultRadiusYalms: 3f, defaultMinSoakers: 2, defaultMaxSoakers: 2));
        ActivatePersistentComponent(new TowerComponent(this, AidExplosionShort3, defaultRadiusYalms: 3f, defaultMinSoakers: 3, defaultMaxSoakers: 3));

        // Shock instant ground puddles (43058-43063, castSec=0, ER=4, no Omen, no unverified Icon IDs).
        ActivatePersistentComponent(new ShockPuddleComponent(this));

        // Holy Hazard 120-deg cone (no Omen, half-angle 60 deg) and Specter of the Lost tankbuster cone (no Omen).
        ActivatePersistentComponent(new SimpleAoeComponent(this, AidHolyHazard, HazardShape.Cone, 24f, SixtyDegRad, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 2));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 50f, TankBusterHalfAngleRad, actionId: AidSpecterOfTheLost, iconId: 0u, tetherId: 0u, isTankBuster: true));
    }

    /// <summary>
    /// Tracks normal-mode Shock instant ground puddles (43058-43063, radius 4y) without relying on unverified headmarker IDs.
    /// </summary>
    private sealed class ShockPuddleComponent : EncounterComponent
    {
        private const int MaxPuddles = 16;
        private const float PuddleRadiusYalms = 4f;
        private const float PuddleDurationSec = 5.5f;
        private const float DedupDistSq = 1.0f;

        private struct PuddleEntry
        {
            public Vector2 CenterXZ;
            public float StartSec;
            public float EndSec;
            public uint HazardId;
        }

        private readonly PuddleEntry[] _puddles = new PuddleEntry[MaxPuddles];
        private int _count;
        private uint _nextSeq = 1u;

        public ShockPuddleComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_puddles, 0, _count);
            _count = 0;
            _nextSeq = 1u;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidShockVisual);
            sink.RegisterOwnedActionId(AidShockLock);
            sink.RegisterOwnedActionId(AidShock1);
            sink.RegisterOwnedActionId(AidShock2);
            sink.RegisterOwnedActionId(AidShock3);
            sink.RegisterOwnedActionId(AidShock4);
            sink.RegisterOwnedActionId(AidShock5);
            sink.RegisterOwnedActionId(AidShock6);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidShock1 or AidShock2 or AidShock3 or AidShock4 or AidShock5)
            {
                var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                UpsertPuddle(pos, nowSec);
            }
            else if (cast.ActionId == AidShock6)
            {
                var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                RemoveNearestPuddle(pos);
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _puddles[i].EndSec + 0.15f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _count; i++)
            {
                ref readonly var p = ref _puddles[i];
                sink.SubmitHazard(HazardSpec.Circle(
                    p.CenterXZ,
                    PuddleRadiusYalms,
                    p.StartSec,
                    p.EndSec,
                    certainty: HazardCertainty.DeterministicStatic,
                    id: p.HazardId,
                    dangerWeight: 4f,
                    actionId: AidShock1));
            }
        }

        private void UpsertPuddle(Vector2 centerXZ, float nowSec)
        {
            for (var i = 0; i < _count; i++)
            {
                if (Vector2.DistanceSquared(_puddles[i].CenterXZ, centerXZ) <= DedupDistSq)
                {
                    if (nowSec + PuddleDurationSec > _puddles[i].EndSec)
                        _puddles[i].EndSec = nowSec + PuddleDurationSec;
                    return;
                }
            }

            if (_count >= MaxPuddles)
                return;

            _puddles[_count++] = new PuddleEntry
            {
                CenterXZ = centerXZ,
                StartSec = nowSec,
                EndSec = nowSec + PuddleDurationSec,
                HazardId = AidShock1 ^ (_nextSeq++ * 2654435761u)
            };
        }

        private void RemoveNearestPuddle(Vector2 centerXZ)
        {
            var bestIdx = -1;
            var bestDistSq = DedupDistSq;
            for (var i = 0; i < _count; i++)
            {
                var dSq = Vector2.DistanceSquared(_puddles[i].CenterXZ, centerXZ);
                if (dSq <= bestDistSq)
                {
                    bestDistSq = dSq;
                    bestIdx = i;
                }
            }

            if (bestIdx >= 0)
                RemoveAt(bestIdx);
        }

        private void RemoveAt(int index)
        {
            var remaining = _count - index - 1;
            if (remaining > 0)
                Array.Copy(_puddles, index + 1, _puddles, index, remaining);
            _puddles[--_count] = default;
        }
    }
}
