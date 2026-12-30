using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.E06garuda;

/// <summary>
/// Encounter script for Eden's Verse: Furor Normal ('e06garuda', Territory 903, CFC 719).
/// Verified against FFLogs v2 cleared logs (mxg4DyHfPv3zkJcC#1, YpLwaFbgZNzkJXKM#1), Lumina sqpack,
/// and planmap.lgb (Cylinder r=21, player envelope within Circle r=19.5).
/// Clean Omen AoEs (19413 Vacuum Slice, 19426 Explosion, 19440 Spike of Flame, 20025 Irresistible Pull)
/// are intentionally left to AutoHazardSensor.
/// </summary>
public sealed class E06garudaEncounterScript : EcsEncounterModule
{
    public const string Key = "e06garuda";
    public const uint MapTerritoryId = 903u;

    private const uint OidGaruda = 0x2D0Eu;
    private const uint OidIfrit = 0x2D0Fu;
    private const uint OidRaktapaksa = 0x2D10u;

    private const uint AidSuperstorm = 19415u;
    private const uint AidAirBumpStack = 19417u;
    private const uint AidThorns = 19418u;
    private const uint AidDownburstA = 19419u;
    private const uint AidDownburstB = 19420u;
    private const uint AidStormOfFuryA = 19424u;
    private const uint AidStormOfFuryResolveA = 19425u;
    private const uint AidStormOfFuryB = 19430u;
    private const uint AidStormOfFuryResolveB = 19431u;
    private const uint AidTouchdown = 19432u;
    private const uint AidHandsOfFlameResolve = 19433u;
    private const uint AidHandsOfHellResolveBoss = 19434u;
    private const uint AidHandsOfHellResolveAdd = 19435u;
    private const uint AidHeatBurst = 19436u;
    private const uint AidInstantIncinerationTb = 19437u;
    private const uint AidConflagStrike = 19438u;
    private const uint AidInfernoHowl = 19441u;
    private const uint AidRadiantPlume = 19442u;
    private const uint AidEruption = 19444u;
    private const uint AidDownburstKnockback = 19488u;

    private const uint IconHandsOfHellTelegraph = 22u;
    private const uint IconAirBumpStack = 211u;
    private const uint IconInstantIncinerationTb = 218u;

    private const uint TetherHandsOfFlame = 104u;
    private const uint TetherHandsOfHellSecondary = 105u;
    private const uint TetherHandsOfHell = 106u;
    private const uint TetherStormOfFury = 109u;

    // Verified non-hazard cast shells, instant raidwide resolve, and helper-emitted cone resolves.
    private static readonly uint[] ShellActionIds =
    [
        19408u, 19409u, 19410u, 19411u, 19412u, 19414u, 19416u,
        19421u, 19422u, 19423u, 19427u, 19428u, 19429u,
        19439u, 19443u, 19485u, 19486u, 19710u, 19711u, 19797u, 20376u
    ];

    private static readonly uint[] ExtraOwnedIconIds = [IconHandsOfHellTelegraph];
    private static readonly uint[] ExtraOwnedTetherIds = [TetherHandsOfHellSecondary];

    public E06garudaEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 19.5f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Arena bounds verified against planmap.lgb (Cylinder r=21) and FFLogs envelopes (max ~18.17y).
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 19.5f));
        b.Oid(OidGaruda, 10, isBoss: true);
        b.Oid(OidIfrit, 10, isBoss: true);
        b.Oid(OidRaktapaksa, 10, isBoss: true);

        // Explicit Lumina cast durations (fixes 4.0s default truncation/inflation).
        b.SimpleAoe(AidConflagStrike, HazardShape.Cone, 40f, 2.356f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 31f);
        b.SimpleAoe(AidHeatBurst, HazardShape.Rect, 37f, 40f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 4f);
        b.SimpleAoe(AidRadiantPlume, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5f);
        b.SimpleAoe(AidEruption, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3.5f);
        b.SimpleAoe(AidTouchdown, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5f);
        b.SimpleAoe(AidStormOfFuryA, HazardShape.Circle, 11f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5f);
        b.SimpleAoe(AidStormOfFuryB, HazardShape.Circle, 11f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5f);
        b.SimpleAoe(AidDownburstA, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 4f);
        b.SimpleAoe(AidDownburstB, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 4f);
        b.SimpleAoe(AidThorns, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 4f);

        b.CombatHint(CombatHintKind.Raidwide, actionId: AidSuperstorm, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidInfernoHowl, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new GarudaOwnershipComponent(this, ShellActionIds, ExtraOwnedIconIds, ExtraOwnedTetherIds));
        ActivatePersistentComponent(new CombatHintsComponent(this,
        [
            new CombatHintRule
            {
                Kind = CombatHintKind.TankBuster,
                ActionId = AidInstantIncinerationTb,
                HeadmarkerId = IconInstantIncinerationTb,
                Severity = 4,
                HintCode = "tankbuster"
            }
        ]));
        ActivatePersistentComponent(new StackWithCastComponent(
            this, AidAirBumpStack, 4f, isDonutStack: false, donutInnerRadiusYalms: 0f,
            suppressHeadmarkerId: IconAirBumpStack, defaultDurationSec: 5.5f));
        ActivatePersistentComponent(new BaitAwayComponent(
            this, HazardShape.Rect, 40f, 3f, actionId: AidHandsOfFlameResolve, iconId: 0u,
            tetherId: TetherHandsOfFlame, isTankBuster: false, defaultDurationSec: 5.5f));
        ActivatePersistentComponent(new GarudaTetherBaitComponent(
            this, TetherHandsOfHell, HazardShape.Rect, 40f, 3f, 8.5f,
            AidHandsOfHellResolveBoss, AidHandsOfHellResolveAdd));
        ActivatePersistentComponent(new GarudaTetherBaitComponent(
            this, TetherStormOfFury, HazardShape.Cone, 40f, 0.262f, 6.2f,
            AidStormOfFuryResolveA, AidStormOfFuryResolveB));
        ActivatePersistentComponent(new KnockbackComponent(
            this, AidDownburstKnockback, 7f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
    }

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    /// <summary>
    /// Registers verified non-hazard shells, telegraph headmarker 22, and secondary tether 105
    /// so AutoHazardSensor does not emit spurious 5y circles or 2y capsule walls.
    /// </summary>
    private sealed class GarudaOwnershipComponent : EncounterComponent
    {
        private readonly uint[] _actionIds;
        private readonly uint[] _iconIds;
        private readonly uint[] _tetherIds;

        public GarudaOwnershipComponent(EncounterModule module, uint[] actionIds, uint[] iconIds, uint[] tetherIds)
            : base(module)
        {
            _actionIds = actionIds;
            _iconIds = iconIds;
            _tetherIds = tetherIds;
        }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            for (var i = 0; i < _actionIds.Length; i++)
                sink.RegisterOwnedActionId(_actionIds[i]);
            for (var i = 0; i < _iconIds.Length; i++)
                sink.RegisterOwnedHeadmarkerId(_iconIds[i]);
            for (var i = 0; i < _tetherIds.Length; i++)
                sink.RegisterOwnedTetherId(_tetherIds[i]);
        }
    }

    /// <summary>
    /// Zero-allocation tether bait component that clears on either of two resolve ActionIds
    /// regardless of caster EntityId (handles anonymous helper and add entities such as
    /// Storm of Fury 19425/19431 and Hands of Hell 19434/19435).
    /// </summary>
    private sealed class GarudaTetherBaitComponent : EncounterComponent
    {
        private const int MaxEntries = 8;
        private const float SnapshotWindowSec = 0.35f;
        private const float SimultaneousClearWindowSec = 0.6f;

        private struct Entry
        {
            public ulong SourceId;
            public ulong TargetId;
            public float EndSec;
        }

        private readonly uint _tetherId;
        private readonly HazardShape _shape;
        private readonly float _param1;
        private readonly float _param2;
        private readonly float _durationSec;
        private readonly uint _resolveActionA;
        private readonly uint _resolveActionB;
        private readonly Entry[] _entries = new Entry[MaxEntries];
        private int _count;

        public GarudaTetherBaitComponent(
            EncounterModule module,
            uint tetherId,
            HazardShape shape,
            float param1,
            float param2,
            float durationSec,
            uint resolveActionA,
            uint resolveActionB)
            : base(module)
        {
            _tetherId = tetherId;
            _shape = shape;
            _param1 = param1;
            _param2 = param2;
            _durationSec = durationSec;
            _resolveActionA = resolveActionA;
            _resolveActionB = resolveActionB;
        }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            Array.Clear(_entries, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedTetherId(_tetherId);
            if (_resolveActionA != 0u)
                sink.RegisterOwnedActionId(_resolveActionA);
            if (_resolveActionB != 0u)
                sink.RegisterOwnedActionId(_resolveActionB);
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId != _tetherId || tether.TargetEntityId == 0UL)
                return;

            ulong srcId;
            ulong tgtId;
            if (IsPartyLikeActor(in source))
            {
                srcId = tether.TargetEntityId;
                tgtId = source.EntityId;
            }
            else
            {
                srcId = source.EntityId;
                tgtId = tether.TargetEntityId;
            }

            var endSec = nowSec + _durationSec;
            for (var i = 0; i < _count; i++)
            {
                if (_entries[i].TargetId == tgtId)
                {
                    _entries[i].SourceId = srcId;
                    _entries[i].EndSec = endSec;
                    return;
                }
            }
            if (_count >= MaxEntries)
                return;
            _entries[_count++] = new Entry
            {
                SourceId = srcId,
                TargetId = tgtId,
                EndSec = endSec
            };
        }

        public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId != 0u && tether.TetherId != _tetherId)
                return;
            for (var i = _count - 1; i >= 0; i--)
            {
                var direct = _entries[i].SourceId == source.EntityId
                    && (tether.TargetEntityId == 0UL || _entries[i].TargetId == tether.TargetEntityId);
                var reverse = _entries[i].TargetId == source.EntityId
                    && (tether.TargetEntityId == 0UL || _entries[i].SourceId == tether.TargetEntityId);
                if (direct || reverse)
                    RemoveAt(i);
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != _resolveActionA && cast.ActionId != _resolveActionB)
                return;
            for (var i = _count - 1; i >= 0; i--)
            {
                var matches = cast.TargetEntityId == 0UL
                    || _entries[i].TargetId == cast.TargetEntityId
                    || _entries[i].EndSec <= nowSec + SimultaneousClearWindowSec;
                if (matches)
                    RemoveAt(i);
            }
        }

        public override void OnActorDeath(in EncounterActor actor, float nowSec)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (_entries[i].SourceId == actor.EntityId || _entries[i].TargetId == actor.EntityId)
                    RemoveAt(i);
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                ref var e = ref _entries[i];
                if (world.NowSec > e.EndSec + 0.5f)
                {
                    RemoveAt(i);
                    continue;
                }
                if (e.SourceId != 0UL
                    && e.SourceId != e.TargetId
                    && world.TryFindPartySlot(e.SourceId, out _)
                    && !world.TryFindPartySlot(e.TargetId, out _))
                {
                    (e.SourceId, e.TargetId) = (e.TargetId, e.SourceId);
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var selfId = world.Player.EntityId;
            for (var i = 0; i < _count; i++)
            {
                ref readonly var e = ref _entries[i];
                if (e.TargetId == selfId)
                    continue;
                if (!world.TryFindActor(e.SourceId, out var src) || src.IsDead)
                    continue;
                if (!world.TryFindActor(e.TargetId, out var tgt) || tgt.IsDead)
                    continue;

                var delta = tgt.PosXZ - src.PosXZ;
                if (delta.LengthSquared() <= 1e-6f)
                    continue;

                var facing = MechanicsMath.FacingFromDirection(delta);
                var startSec = MathF.Max(world.NowSec, e.EndSec - SnapshotWindowSec);
                var hazardId = _resolveActionA ^ unchecked((uint)e.TargetId);
                var spec = _shape == HazardShape.Rect
                    ? HazardSpec.Rect(src.PosXZ, facing, _param1, _param2, startSec, e.EndSec,
                        certainty: HazardCertainty.AllyOwnedDynamic, ownerEntityId: e.TargetId, id: hazardId, actionId: _resolveActionA)
                    : HazardSpec.Cone(src.PosXZ, facing, _param1, _param2, startSec, e.EndSec,
                        certainty: HazardCertainty.AllyOwnedDynamic, ownerEntityId: e.TargetId, id: hazardId, actionId: _resolveActionA);
                sink.SubmitHazard(in spec);
            }
        }

        private static bool IsPartyLikeActor(in EncounterActor actor) =>
            actor.PartySlot >= 0 || (actor.EntityId != 0UL && actor.EntityId < 0x40000000UL && actor.DataId == 0u);

        private void RemoveAt(int index)
        {
            var remaining = _count - index - 1;
            if (remaining > 0)
                Array.Copy(_entries, index + 1, _entries, index, remaining);
            _entries[--_count] = default;
        }
    }
}
