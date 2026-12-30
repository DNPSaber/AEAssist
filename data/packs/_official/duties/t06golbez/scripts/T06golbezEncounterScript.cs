using System;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T06golbez;

/// <summary>
/// Encounter script for The Voidcast Dais Normal (t06golbez, CFC 949, Territory 1140).
/// Fixes impossible tower soaker counts (33946: 2/2, 33947: 3/3), replaces BaitAwayComponent
/// with VoidMeteorTankbusterComponent (Icon 344 + 33964/33967, helper-safe clear), fixes
/// cast durations for Phases of the Blade/Shadow (7.2s), Double Meteor (6.0s, Omen 27),
/// Heavy Black Flame (6.0s), Cauterize (3.0s), and Arctic Assault (4.0s).
/// Clean standard-Omen AoEs (33876-33879, 33893, 33897, 33899, 33927) stay with AutoHazardSensor.
/// </summary>
public sealed class T06golbezEncounterScript : EcsEncounterModule
{
    public const string Key = "t06golbez";
    public const uint MapTerritoryId = 1140u;

    public static readonly Vector2 ArenaCenterXZ = new(100f, 100f);
    public const float ArenaHalfExtent = 15f;

    internal const uint OidBoss = 0x3F54u; // Golbez (Normal)

    // Verified from Lumina CN (33875-33974, 34699) + existing BMR CFC 949, strictly excluding ex6golbez IDs.
    internal const uint AidArcticAssault = 33888u;
    internal const uint AidBlackFang = 33907u;
    internal const uint AidPhasesOfTheBlade = 33935u;
    internal const uint AidPhasesOfTheShadow = 33936u;
    internal const uint AidBlackFlameSpread = 33939u;
    internal const uint AidHeavyBlackFlameStack = 33941u;
    internal const uint AidTower1 = 33945u; // Omen 120 m0119_trap_01t (1-man)
    internal const uint AidTower2 = 33946u; // Omen 335 general_trap_o2x (2-man)
    internal const uint AidTower3 = 33947u; // Omen 336 general_trap_o3x (3-man)
    internal const uint AidCauterize = 33953u;
    internal const uint AidVoidMeteorShell = 33964u;
    internal const uint AidVoidMeteor = 33967u;
    internal const uint AidBindingCold = 33970u;
    internal const uint AidDoubleMeteorA = 33974u; // Omen 27 proximity (skipped by AutoHazardSensor)
    internal const uint AidDoubleMeteorB = 34699u; // Omen 27 proximity (skipped by AutoHazardSensor)

    internal const uint IconVoidMeteor = 344u; // Existing BMR CFC 949 verified tankbuster marker

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T06golbezEncounterScript()
        : base(ArenaBoundsSpec.Rect(ArenaCenterXZ, ArenaHalfExtent, ArenaHalfExtent))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(ArenaBoundsSpec.Rect(ArenaCenterXZ, ArenaHalfExtent, ArenaHalfExtent));
        b.Oid(OidBoss, 10, isBoss: true);

        // No-Omen ER=40 raidwides.
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidBlackFang, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidBindingCold, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // Clean standard-Omen AoEs (33876-33879, 33893, 33897, 33899, 33927) are intentionally
        // left outside the three ownership buckets for AutoHazardSensor.

        // Explicit SimpleAoeComponent instances match Lumina cast durations (b.SimpleAoe defaults to 4.0s).
        ActivatePersistentComponent(new SimpleAoeComponent(this, AidArcticAssault, HazardShape.Rect, 15f, 7.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, AidCauterize, HazardShape.Rect, 50f, 6f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, AidDoubleMeteorA, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 6.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, AidDoubleMeteorB, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 6.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, AidPhasesOfTheBlade, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 7.2f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, AidPhasesOfTheShadow, HazardShape.Donut, 22f, 6f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 7.2f));

        // Towers (Omen 120/335/336 trap markers are not exempted by AutoHazardSensor).
        // Fixed P0 bug: 33946 had min=2, max=1 and 33947 had min=3, max=1.
        ActivatePersistentComponent(new TowerComponent(this, AidTower3, defaultRadiusYalms: 4f, defaultMinSoakers: 3, defaultMaxSoakers: 3));
        ActivatePersistentComponent(new TowerComponent(this, AidTower2, defaultRadiusYalms: 4f, defaultMinSoakers: 2, defaultMaxSoakers: 2));
        ActivatePersistentComponent(new TowerComponent(this, AidTower1, defaultRadiusYalms: 4f, defaultMinSoakers: 1, defaultMaxSoakers: 1));

        ActivatePersistentComponent(new VoidMeteorTankbusterComponent(this));
        ActivatePersistentComponent(new StackWithCastComponent(this, AidHeavyBlackFlameStack, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f, defaultDurationSec: 6.0f));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, AidBlackFlameSpread, 5f, defaultDurationSec: 5.0f));
    }

    /// <summary>
    /// Tracks Void Meteor tankbuster (Icon 344 + shell 33964 resolving as 33967, 6y circle).
    /// Replaces BaitAwayComponent so helper-cast EventCast(33967) clears immediately without
    /// getting blocked by PrimaryBoss SourceId binding.
    /// </summary>
    private sealed class VoidMeteorTankbusterComponent(EncounterModule module) : EncounterComponent(module)
    {
        private const int MaxEntries = 2;
        private const float RadiusYalms = 6f;
        private const float DefaultDurationSec = 5.5f;
        private const float SnapshotWindowSec = 0.35f;

        private struct Entry
        {
            public bool Active;
            public ulong TargetId;
            public ulong SourceId;
            public float EndSec;
        }

        private readonly Entry[] _entries = new Entry[MaxEntries];

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            Array.Clear(_entries, 0, MaxEntries);
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidVoidMeteorShell);
            sink.RegisterOwnedActionId(AidVoidMeteor);
            sink.RegisterOwnedHeadmarkerId(IconVoidMeteor);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId != IconVoidMeteor || targetEntityId == 0UL)
                return;

            var idx = FindOrAllocate(targetEntityId);
            if (idx < 0)
                return;

            _entries[idx].Active = true;
            _entries[idx].TargetId = targetEntityId;
            _entries[idx].SourceId = actor.EntityId == targetEntityId || !actor.IsHostile ? 0UL : actor.EntityId;
            _entries[idx].EndSec = nowSec + DefaultDurationSec;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidVoidMeteorShell && cast.ActionId != AidVoidMeteor)
                return;

            var targetId = cast.TargetEntityId != 0UL ? cast.TargetEntityId : caster.CastTargetId;
            if (targetId == 0UL)
                return;

            var idx = FindOrAllocate(targetId);
            if (idx < 0)
                return;

            _entries[idx].Active = true;
            _entries[idx].TargetId = targetId;
            _entries[idx].SourceId = caster.EntityId;
            _entries[idx].EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + DefaultDurationSec;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidVoidMeteor)
                return;

            if (cast.TargetEntityId != 0UL)
            {
                for (var i = 0; i < MaxEntries; i++)
                {
                    if (_entries[i].Active && _entries[i].TargetId == cast.TargetEntityId)
                        _entries[i] = default;
                }
                return;
            }

            Array.Clear(_entries, 0, MaxEntries);
        }

        public override void OnActorDeath(in EncounterActor actor, float nowSec)
        {
            for (var i = 0; i < MaxEntries; i++)
            {
                if (_entries[i].Active && _entries[i].TargetId == actor.EntityId)
                    _entries[i] = default;
            }
        }

        public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
        {
            for (var i = 0; i < MaxEntries; i++)
            {
                if (_entries[i].Active && _entries[i].TargetId == actor.EntityId)
                    _entries[i] = default;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = 0; i < MaxEntries; i++)
            {
                if (!_entries[i].Active)
                    continue;
                if (world.NowSec > _entries[i].EndSec + 0.15f)
                {
                    _entries[i] = default;
                    continue;
                }
                if (_entries[i].SourceId == 0UL && world.HasPrimaryBoss && world.PrimaryBoss.IsAlive)
                    _entries[i].SourceId = world.PrimaryBoss.EntityId;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < MaxEntries; i++)
            {
                ref readonly var e = ref _entries[i];
                if (!e.Active || e.TargetId == 0UL || !world.TryFindActor(e.TargetId, out var target) || target.IsDead)
                    continue;

                var mask = world.TryFindPartySlot(e.TargetId, out var slot) ? PartyBitMask.FromSlot(slot) : PartyBitMask.Empty;
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.TankBuster,
                    SourceEntityId = e.SourceId,
                    TargetEntityId = e.TargetId,
                    TargetPartyMask = mask,
                    ActionOrStatusId = AidVoidMeteor,
                    TriggerAtSec = e.EndSec,
                    Severity = 4,
                    HintCode = "void_meteor_tb"
                });

                if (world.Player.EntityId == e.TargetId)
                    continue;

                var startSec = MathF.Max(world.NowSec, e.EndSec - SnapshotWindowSec);
                sink.SubmitHazard(HazardSpec.Circle(
                    target.PosXZ,
                    RadiusYalms,
                    startSec,
                    e.EndSec,
                    HazardCertainty.AllyOwnedDynamic,
                    e.TargetId,
                    AidVoidMeteor,
                    dangerWeight: 4f,
                    actionId: AidVoidMeteor));
            }
        }

        private int FindOrAllocate(ulong targetId)
        {
            for (var i = 0; i < MaxEntries; i++)
            {
                if (_entries[i].Active && _entries[i].TargetId == targetId)
                    return i;
            }
            for (var i = 0; i < MaxEntries; i++)
            {
                if (!_entries[i].Active)
                    return i;
            }
            return -1;
        }
    }
}
