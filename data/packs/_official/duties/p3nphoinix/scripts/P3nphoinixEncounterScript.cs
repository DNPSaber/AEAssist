using System;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.P3nphoinix;

/// <summary>
/// Hand-verified encounter script for Asphodelos: The Third Circle Normal ('p3nphoinix', T1006 / CFC 806).
/// Built from Lumina geometry and two FFLogs v2 normal kill logs (diff=100: YCKcbL6g9qvDjNpm#5, BApfjkDFwx2vW9ZK#2).
/// Pairs all 6 verified headmarkers (139/218/268-271), adds Brightened Fire staggered order tracking (28381),
/// fixes Heat of Condemnation tankbuster (Icon 218 / 26291, 6.0s), fixes Darkened Fireplume spread suppression (Icon 139 / 26269),
/// adds Sunbird add priority (0x353E), raidwide hints (26274/26275), and leaves Omen-backed casts to AutoHazardSensor.
/// Zero P3S-exclusive IDs.
/// </summary>
public sealed class P3nphoinixEncounterScript : EcsEncounterModule
{
    public const string Key = "p3nphoinix";
    public const uint MapTerritoryId = 1006u;
    public static readonly Vector2 ArenaCenterXZ = new(100f, 100f);
    public const float ArenaRadiusYalms = 20f;

    // Verified P3N object IDs (from FFLogs YCKcbL6g9qvDjNpm#5; zero P3S OIDs).
    public const uint OidBoss = 0x353Bu;            // 13627 Phoinix
    public const uint OidSunbird = 0x353Eu;         // 13630 Sunbird add
    public const uint OidDarkenedFire = 0x3858u;    // 14424 Darkened Fire (invuln until neutralized by 28381)

    // Verified P3N action IDs (from both FFLogs v2 normal kill logs + Lumina).
    public const uint AidFireplumeShell1 = 26262u;
    public const uint AidFireplumeShell2 = 26264u;
    public const uint AidDarkFireplumeShell = 26268u;
    public const uint AidDarkFireplumeSpread = 26269u; // 8-player 6y spread (5s cast, Omen=0)
    public const uint AidDevouringBrandShell = 26270u;
    public const uint AidDevouringBrandTile = 26272u;  // Instant expanding flame tile (0s, Omen=0)
    public const uint AidDevouringBrandCross = 26273u; // Instant cross hit (0s, Omen=0)
    public const uint AidFlamesOfUndeathHit = 26274u;  // Intermission raidwide pulses (ER=60, 0s)
    public const uint AidFirestormsOfAsphodelos = 26275u; // Rebirth raidwide hit (ER=60, 0s)
    public const uint AidBlazingRain = 26277u;         // Instant 9y hit (owned for hygiene; pending live pos check)
    public const uint AidDeadRebirth = 26281u;         // Raidwide (10s, ER=60)
    public const uint AidFlockOfBirdsShell = 26282u;
    public const uint AidUnknown66AC = 26284u;
    public const uint AidTrailSpread = 26288u;         // 6y spread (5s cast, Omen=0)
    public const uint AidCondemnationShell = 26290u;   // Dual tankbuster shell (5s)
    public const uint AidCondemnationTb = 26291u;      // Dual 6y tankbuster (6s cast, Omen=0)
    public const uint AidHeatwaveShell = 26294u;
    public const uint AidScorchedExaltation = 26296u;  // Raidwide (5s, ER=60)
    public const uint AidDarkenedFireShell = 28378u;
    public const uint AidDarkenedFireEnrage = 28379u;  // Raidwide / wipe if Darkened Fire not cleared
    public const uint AidBrightenedFireShell = 28380u;
    public const uint AidBrightenedFireHit = 28381u;   // Instant 7y staggered AoE (+5.5/6.5/7.6/8.7s after HM 268-271)
    public const uint AidDeadRebirthAlt = 28382u;      // Raidwide (10s, ER=60)

    // Verified P3N headmarker IDs (from both FFLogs v2 normal kill logs).
    public const uint IconDarkFireplumeSpread = 139u;  // 0x008B (8 players -> 26269, +5.0s)
    public const uint IconCondemnationTb = 218u;       // 0x00DA (2 tanks -> 26291, +6.0s)
    public const uint IconBrightenedFire1 = 268u;      // 0x010C (order 1 -> 28381, +5.5s)
    public const uint IconBrightenedFire2 = 269u;      // 0x010D (order 2 -> 28381, +6.5s)
    public const uint IconBrightenedFire3 = 270u;      // 0x010E (order 3 -> 28381, +7.6s)
    public const uint IconBrightenedFire4 = 271u;      // 0x010F (order 4 -> 28381, +8.7s)

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public P3nphoinixEncounterScript()
        : base(ArenaBoundsSpec.Circle(ArenaCenterXZ, ArenaRadiusYalms))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Omen-backed casts (26263, 26265, 26271, 26279, 26280, 26283, 26287, 26292, 26293, 26295, 28034)
        // are intentionally left to AutoHazardSensor for native geometry tracking.
        b.BaseArena(ArenaBoundsSpec.Circle(ArenaCenterXZ, ArenaRadiusYalms));
        b.Oid(OidBoss, 10, isBoss: true);

        b.CombatHint(CombatHintKind.TankBuster, actionId: AidCondemnationShell, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidFlamesOfUndeathHit, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidFirestormsOfAsphodelos, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidDeadRebirth, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidDeadRebirthAlt, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidScorchedExaltation, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidDarkenedFireEnrage, statusId: 0u, severity: 4, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // Dual tankbuster (HM 218 -> 26291 at +6.0s; 6y circle).
        ActivatePersistentComponent(new BaitAwayComponent(
            this, HazardShape.Circle, 6f, 0f,
            actionId: AidCondemnationTb, iconId: IconCondemnationTb, tetherId: 0u,
            isTankBuster: true, defaultDurationSec: 6.0f));

        // Darkened Experimental Fireplume: 8-player 6y spread (suppresses HM 139).
        ActivatePersistentComponent(new SpreadFromCastComponent(
            this, AidDarkFireplumeSpread, 6f,
            suppressHeadmarkerId: IconDarkFireplumeSpread, defaultDurationSec: 5.0f));

        // Trail 6y spread (no Omen).
        ActivatePersistentComponent(new SpreadFromCastComponent(
            this, AidTrailSpread, 6f, defaultDurationSec: 5.0f));

        // Brightened Fire ordered markers (HM 268-271 -> 28381 7y AoE at +5.5/+6.5/+7.6/+8.7s).
        ActivatePersistentComponent(new BrightenedFireOrderComponent(this));

        // Intermission Sunbird add focus (Darkened Fire is invulnerable under status 2761).
        ActivatePersistentComponent(new AddsPriorityComponent(this, [OidSunbird], priority: 10));

        // Own verified cast shells and instant secondary hits for clean logs.
        ActivatePersistentComponent(new PhoinixOwnershipComponent(this));
    }

    /// <summary>
    /// Tracks Brightened Fire headmarkers 268-271 (orders 1-4) and emits delayed-snapshot 7y circle
    /// hazards attributed to 28381 on non-self carriers, clearing each entry as 28381 resolves.
    /// </summary>
    private sealed class BrightenedFireOrderComponent : EncounterComponent
    {
        private const int MaxEntries = 4;
        private const float RadiusYalms = 7f;
        private const float SnapshotWindowSec = 0.35f;

        private struct Entry
        {
            public bool Active;
            public int Order;
            public ulong TargetEntityId;
            public float EndSec;
        }

        private readonly Entry[] _entries = new Entry[MaxEntries];

        public BrightenedFireOrderComponent(EncounterModule module) : base(module) { }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            Array.Clear(_entries, 0, _entries.Length);
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedHeadmarkerId(IconBrightenedFire1);
            sink.RegisterOwnedHeadmarkerId(IconBrightenedFire2);
            sink.RegisterOwnedHeadmarkerId(IconBrightenedFire3);
            sink.RegisterOwnedHeadmarkerId(IconBrightenedFire4);
            sink.RegisterOwnedActionId(AidBrightenedFireShell);
            sink.RegisterOwnedActionId(AidBrightenedFireHit);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            var order = iconId switch
            {
                IconBrightenedFire1 => 1,
                IconBrightenedFire2 => 2,
                IconBrightenedFire3 => 3,
                IconBrightenedFire4 => 4,
                _ => 0
            };
            if (order == 0)
                return;

            var targetId = targetEntityId != 0UL ? targetEntityId : actor.EntityId;
            if (targetId == 0UL)
                return;

            var durationSec = order switch
            {
                1 => 5.5f,
                2 => 6.5f,
                3 => 7.6f,
                _ => 8.7f
            };
            _entries[order - 1] = new Entry
            {
                Active = true,
                Order = order,
                TargetEntityId = targetId,
                EndSec = nowSec + durationSec
            };
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidBrightenedFireHit)
                return;

            // Clear the matching target if provided; otherwise pop the earliest active order.
            if (cast.TargetEntityId != 0UL)
            {
                for (var i = 0; i < MaxEntries; i++)
                {
                    if (_entries[i].Active && _entries[i].TargetEntityId == cast.TargetEntityId)
                    {
                        _entries[i].Active = false;
                        return;
                    }
                }
            }

            var earliestIdx = -1;
            var earliestOrder = int.MaxValue;
            for (var i = 0; i < MaxEntries; i++)
            {
                if (_entries[i].Active && _entries[i].Order < earliestOrder)
                {
                    earliestOrder = _entries[i].Order;
                    earliestIdx = i;
                }
            }
            if (earliestIdx >= 0)
                _entries[earliestIdx].Active = false;
        }

        public override void OnActorDeath(in EncounterActor actor, float nowSec)
        {
            for (var i = 0; i < MaxEntries; i++)
            {
                if (_entries[i].Active && _entries[i].TargetEntityId == actor.EntityId)
                    _entries[i].Active = false;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = 0; i < MaxEntries; i++)
            {
                if (_entries[i].Active && world.NowSec > _entries[i].EndSec + 0.5f)
                    _entries[i].Active = false;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < MaxEntries; i++)
            {
                if (!_entries[i].Active)
                    continue;
                ref readonly var e = ref _entries[i];
                if (e.TargetEntityId == world.Player.EntityId)
                    continue;
                if (!world.TryFindActor(e.TargetEntityId, out var target) || target.IsDead)
                    continue;

                var startSec = MathF.Max(world.NowSec, e.EndSec - SnapshotWindowSec);
                var endSec = MathF.Max(startSec + 0.1f, e.EndSec);
                sink.SubmitHazard(HazardSpec.Circle(
                    target.PosXZ,
                    RadiusYalms,
                    startSec,
                    endSec,
                    HazardCertainty.AllyOwnedDynamic,
                    target.EntityId,
                    AidBrightenedFireHit,
                    dangerWeight: 1f,
                    actionId: AidBrightenedFireHit));
            }
        }
    }

    private sealed class PhoinixOwnershipComponent : EncounterComponent
    {
        public PhoinixOwnershipComponent(EncounterModule module) : base(module) { }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidFireplumeShell1);
            sink.RegisterOwnedActionId(AidFireplumeShell2);
            sink.RegisterOwnedActionId(AidDarkFireplumeShell);
            sink.RegisterOwnedActionId(AidDevouringBrandShell);
            sink.RegisterOwnedActionId(AidDevouringBrandTile);
            sink.RegisterOwnedActionId(AidDevouringBrandCross);
            sink.RegisterOwnedActionId(AidBlazingRain);
            sink.RegisterOwnedActionId(AidFlockOfBirdsShell);
            sink.RegisterOwnedActionId(AidUnknown66AC);
            sink.RegisterOwnedActionId(AidHeatwaveShell);
            sink.RegisterOwnedActionId(AidDarkenedFireShell);
        }
    }
}
