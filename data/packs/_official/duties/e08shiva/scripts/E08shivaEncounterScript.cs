using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.E08shiva;

/// <summary>
/// Encounter script for Eden's Verse: Refulgence (e08shiva, Territory 905, CFC 728).
/// Verified against 3 CN FFLogs v2 clears (Zone 33 / Enc 72 / diff=100), Lumina action tables, and planmap.lgb.
/// </summary>
public sealed class E08shivaEncounterScript : EcsEncounterModule
{
    public const string Key = "e08shiva";
    public const uint MapTerritoryId = 905u;

    // Actor OIDs (verified in FFLogs npcActors / BMR CFC 728).
    public const uint OidBoss = 0x2D73u;             // 11635 Shiva
    public const uint OidElectricAether = 0x2D76u;   // 11638 electric aether
    public const uint OidAqueousAether = 0x2D77u;    // 11639 aqueous aether
    public const uint OidEarthenAether = 0x2D78u;    // 11640 earthen aether
    public const uint OidIceVeil = 0x2D83u;          // 11651 ice veil (casts 19991)
    public const uint OidMothercrystal = 0x2D86u;    // 11654 Mothercrystal
    public const uint OidGaia = 0x2D96u;             // 11670 Gaia
    public const uint OidFrozenMirror = 0x2DA0u;     // 11680 frozen mirror
    public const uint OidLuminousAether = 0x2E13u;   // 11795 luminous aether

    // Action IDs (strictly E8N; E8S 19940-19943/19946-19947/19954/19956-19965/19970-19975/19982-19983/19988-19990 excluded).
    public const uint AidAbsoluteZero = 19927u;             // 5.0s, CT=2, ER=40 raidwide
    public const uint AidHeavenlyStrike = 19928u;           // 5.0s, CT=2, ER=40 radial KB (~12y)
    public const uint AidPathOfLightShell = 19929u;         // 5.0s, CT=1, boss cast shell before 19979
    public const uint AidDoubleSlap = 19930u;               // 5.0s, CT=1, tankbuster
    public const uint AidBitingFrost = 19931u;              // 5.0s, CT=13, ER=30, 270 deg cone
    public const uint AidDrivingFrost = 19932u;             // 5.0s, CT=13, ER=40, 90 deg cone
    public const uint AidDiamondFrost = 19937u;             // 5.0s, CT=2, ER=40 raidwide
    public const uint AidAxeKick = 19938u;                  // 5.0s, CT=2, ER=16 circle
    public const uint AidScytheKick = 19939u;               // 5.0s, CT=10, ER=20/4 donut
    public const uint AidLightRampant = 19944u;             // 5.0s, CT=2, ER=40 raidwide
    public const uint AidAkhMornShatter = 19945u;           // 10.0s, CT=2, ER=40 raidwide
    public const uint AidHolyProximity = 19948u;            // 8.0s, CT=2, ER=40, Omen=27 (conservative 15y circle)
    public const uint AidStoneskin = 19951u;                // 4.0s, CT=1 interruptible
    public const uint AidReflectedBitingFrost = 19966u;     // 5.0s, CT=13, ER=30, 270 deg cone
    public const uint AidReflectedDrivingFrost = 19967u;    // 5.0s, CT=13, ER=40, 90 deg cone
    public const uint AidReflectedAxeKick = 19968u;         // 5.0s, CT=2, ER=16 circle
    public const uint AidFrigidWater = 19976u;              // instant, CT=2, ER=40 (HM 87 spread clear)
    public const uint AidFrigidEruption = 19977u;           // 2.0s, CT=2, ER=5 circle
    public const uint AidIcicleImpact = 19978u;             // 8.0s, CT=2, ER=10 circle
    public const uint AidPathOfLightHit = 19979u;           // instant, CT=13, ER=40 cone (anonymous helper)
    public const uint AidEndlessIceAge = 19991u;            // 45.0s, CT=2, ER=40 mitigation (must register manually)
    public const uint AidFreezeFloor = 19992u;              // 5.0s, CT=2, ER=40 raidwide

    // Headmarker IDs (all 5 verified in 3/3 FFLogs clears).
    public const uint IconPathOfLight = 23u;                // 0x0017 (~5.96s before 19979 cone)
    public const uint IconFrigidWater = 87u;                // 0x0057 (~5.13s before 19976 spread)
    public const uint IconDiamondFrostOther = 96u;          // 0x0060 concurrent 4-player marker (suppress fake 5y spread)
    public const uint IconDiamondFrostSecond = 197u;        // 0x00C5 delayed 4-player marker (suppress fake 5y spread)
    public const uint IconRedressBoss = 214u;               // 0x00D6 boss Redress telegraph (suppress fake 5y circle)

    // Tether IDs (both verified in 3/3 FFLogs clears).
    public const uint TetherAether = 84u;                   // 0x0054 luminous aether -> Mothercrystal / players
    public const uint TetherGaia = 112u;                    // 0x0070 Gaia -> ice veil

    // Arena verified via planmap.lgb LVD_maprange_01 Cylinder r=22 and FFLogs player bounds X=[84.55,114.34] Z=[83.84,116.41].
    private static readonly ArenaBoundsSpec BaseBounds = ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f);

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public E08shivaEncounterScript()
        : base(BaseBounds)
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(BaseBounds);
        b.Oid(OidBoss, 10, isBoss: true);
        b.Oid(OidFrozenMirror, 11, isBoss: false);
        b.Oid(OidIceVeil, 12, isBoss: false);
        b.Oid(OidMothercrystal, 13, isBoss: false);
        b.Oid(OidGaia, 14, isBoss: false);

        // Explicit Lumina cast durations (fixes previous default 4.0s truncation/inflation).
        // Clean Omen actions 19933/19949/19955/19969 are intentionally left to AutoHazardSensor.
        b.SimpleAoe(AidHolyProximity, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 8.0f);
        b.SimpleAoe(AidAxeKick, HazardShape.Circle, 16f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5.0f);
        b.SimpleAoe(AidReflectedAxeKick, HazardShape.Circle, 16f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5.0f);
        b.SimpleAoe(AidBitingFrost, HazardShape.Cone, 30f, 2.356f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5.0f);
        b.SimpleAoe(AidReflectedBitingFrost, HazardShape.Cone, 30f, 2.356f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5.0f);
        b.SimpleAoe(AidFrigidEruption, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 2.0f);
        b.SimpleAoe(AidIcicleImpact, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 8.0f);
        b.SimpleAoe(AidDrivingFrost, HazardShape.Cone, 40f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5.0f);
        b.SimpleAoe(AidReflectedDrivingFrost, HazardShape.Cone, 40f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5.0f);
        b.SimpleAoe(AidScytheKick, HazardShape.Donut, 20f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5.0f);

        b.CombatHint(CombatHintKind.Interrupt, actionId: AidStoneskin, statusId: 0u, severity: 4, hintCode: "interrupt");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidAkhMornShatter, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Mitigation, actionId: AidEndlessIceAge, statusId: 0u, severity: 3, hintCode: "mitigation");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidLightRampant, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidDiamondFrost, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.TankBuster, actionId: AidDoubleSlap, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidFreezeFloor, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidAbsoluteZero, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new AddsPriorityComponent(this, [OidEarthenAether, OidAqueousAether, OidElectricAether, OidLuminousAether], priority: 10));
        ActivatePersistentComponent(new KnockbackComponent(this, AidHeavenlyStrike, 12f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        // Duration raised from 5.2s to 5.5s to cover observed 5.13s HM 87 -> 19976 delta cleanly.
        ActivatePersistentComponent(new SpreadFromIconComponent(this, IconFrigidWater, 15f, durationSec: 5.5f, clearActionId: AidFrigidWater));
        ActivatePersistentComponent(new PathOfLightBaitComponent(this));
        ActivatePersistentComponent(new ShivaOwnershipComponent(this));
    }

    /// <summary>
    /// Tracks The Path of Light cone baits (HM 23 -> 19979, ~5.96s delta) and clears on 19979 EventCast
    /// regardless of helper entity ID (in FFLogs, 19979 is cast by anonymous helper NPC 2000015).
    /// </summary>
    private sealed class PathOfLightBaitComponent : EncounterComponent
    {
        private const int MaxEntries = 4;
        private const float DurationSec = 6.2f;
        private const float ConeRadiusYalms = 40f;
        private const float ConeHalfAngleRad = 0.524f;
        private const float SnapshotWindowSec = 0.35f;
        private const float ClearWindowSec = 1.0f;

        private struct Entry
        {
            public ulong TargetId;
            public float EndSec;
        }

        private readonly Entry[] _entries = new Entry[MaxEntries];
        private int _count;

        public PathOfLightBaitComponent(EncounterModule module)
            : base(module)
        {
        }

        public override void Reset()
        {
            Array.Clear(_entries, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidPathOfLightShell);
            sink.RegisterOwnedActionId(AidPathOfLightHit);
            sink.RegisterOwnedHeadmarkerId(IconPathOfLight);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId != IconPathOfLight || targetEntityId == 0UL)
                return;
            for (var i = 0; i < _count; i++)
            {
                if (_entries[i].TargetId == targetEntityId)
                {
                    _entries[i].EndSec = nowSec + DurationSec;
                    return;
                }
            }
            if (_count < MaxEntries)
                _entries[_count++] = new Entry { TargetId = targetEntityId, EndSec = nowSec + DurationSec };
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidPathOfLightHit)
                return;
            for (var i = _count - 1; i >= 0; i--)
            {
                if (cast.TargetEntityId != 0UL && _entries[i].TargetId == cast.TargetEntityId)
                    RemoveAt(i);
                else if (_entries[i].EndSec <= nowSec + ClearWindowSec)
                    RemoveAt(i);
            }
        }

        public override void OnActorDeath(in EncounterActor actor, float nowSec)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (_entries[i].TargetId == actor.EntityId)
                    RemoveAt(i);
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _entries[i].EndSec + 0.5f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0)
                return;

            Vector2 origin = Module.CurrentBounds.CenterXZ;
            if (world.HasPrimaryBoss && !world.PrimaryBoss.IsDead)
                origin = world.PrimaryBoss.PosXZ;

            for (var i = 0; i < _count; i++)
            {
                ref readonly var e = ref _entries[i];
                if (e.TargetId == 0UL)
                    continue;
                if (!TryResolveAlivePos(in world, e.TargetId, out var targetPos))
                    continue;

                var delta = targetPos - origin;
                var facing = delta.LengthSquared() > 1e-4f ? MathF.Atan2(delta.X, delta.Y) : 0f;
                var startSec = MathF.Max(world.NowSec, e.EndSec - SnapshotWindowSec);
                var hazardId = AidPathOfLightHit ^ unchecked((uint)e.TargetId) ^ unchecked((uint)(e.TargetId >> 32));
                sink.SubmitHazard(HazardSpec.Cone(
                    origin,
                    facing,
                    ConeRadiusYalms,
                    ConeHalfAngleRad,
                    startSec,
                    e.EndSec,
                    HazardCertainty.AllyOwnedDynamic,
                    e.TargetId,
                    hazardId,
                    dangerWeight: 2f,
                    actionId: AidPathOfLightHit));
            }
        }

        private static bool TryResolveAlivePos(in EncounterWorldView world, ulong entityId, out Vector2 posXZ)
        {
            if (entityId == world.Player.EntityId)
            {
                if (world.Player.IsDead)
                {
                    posXZ = default;
                    return false;
                }
                posXZ = world.Player.PosXZ;
                return true;
            }
            if (world.TryFindActor(entityId, out var actor) && !actor.IsDead)
            {
                posXZ = actor.PosXZ;
                return true;
            }
            posXZ = default;
            return false;
        }

        private void RemoveAt(int index)
        {
            var remaining = _count - index - 1;
            if (remaining > 0)
                Array.Copy(_entries, index + 1, _entries, index, remaining);
            _entries[--_count] = default;
        }
    }

    /// <summary>
    /// Manually registers Mitigation visual ID 19991 (CombatHintsComponent skips Mitigation),
    /// verified non-hazard E8N cast shells/instant echoes, headmarkers 96/197/214, and tethers 84/112.
    /// </summary>
    private sealed class ShivaOwnershipComponent : EncounterComponent
    {
        private static readonly uint[] OwnedActionIds =
        [
            AidEndlessIceAge,
            19800u, 19924u, 19950u, 19952u, 19953u, 19980u, 19981u, 19984u, 19985u,
            19986u, 19987u, 20008u, 20009u, 20070u, 20302u, 20303u, 20424u, 20425u, 20426u
        ];

        public ShivaOwnershipComponent(EncounterModule module)
            : base(module)
        {
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            for (var i = 0; i < OwnedActionIds.Length; i++)
                sink.RegisterOwnedActionId(OwnedActionIds[i]);
            sink.RegisterOwnedHeadmarkerId(IconDiamondFrostOther);
            sink.RegisterOwnedHeadmarkerId(IconDiamondFrostSecond);
            sink.RegisterOwnedHeadmarkerId(IconRedressBoss);
            sink.RegisterOwnedTetherId(TetherAether);
            sink.RegisterOwnedTetherId(TetherGaia);
        }
    }
}
