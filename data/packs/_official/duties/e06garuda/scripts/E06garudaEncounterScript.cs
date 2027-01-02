using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.E06garuda;

/// <summary>
/// Encounter script for Eden's Verse: Furor Normal ('e06garuda', Territory 903, CFC 719).
/// Verified against FFLogs v2 cleared logs (mxg4DyHfPv3zkJcC#1, YpLwaFbgZNzkJXKM#1), Lumina sqpack,
/// and planmap.lgb (Cylinder r=21, player envelope within Circle r=19.5).
/// Clean Omen AoE 19440 (Spike of Flame) is intentionally left to AutoHazardSensor;
/// persistent Vacuum Slice (19413), Irresistible Pull (20025), Tumultuous Nexus Explosion (19426),
/// and Ferostorm (19421..19429) are owned by script components.
/// </summary>
public sealed class E06garudaEncounterScript : EcsEncounterModule
{
    public const string Key = "e06garuda";
    public const uint MapTerritoryId = 903u;

    private const uint OidGaruda = 0x2D0Eu;
    private const uint OidIfrit = 0x2D0Fu;
    private const uint OidRaktapaksa = 0x2D10u;
    private const uint OidTumultuousNexus = 0x2D11u;

    private const uint AidVacuumSlice = 19413u;
    private const uint AidSuperstorm = 19415u;
    private const uint AidAirBumpStack = 19417u;
    private const uint AidThorns = 19418u;
    private const uint AidDownburstA = 19419u;
    private const uint AidDownburstB = 19420u;
    private const uint AidFerostormAoe = 19421u;
    private const uint AidFerostorm = 19422u;
    private const uint AidFerostormVisual2 = 19423u;
    private const uint AidStormOfFuryA = 19424u;
    private const uint AidStormOfFuryResolveA = 19425u;
    private const uint AidExplosion = 19426u;
    private const uint AidFerostormRaktapaksa = 19427u;
    private const uint AidFerostormRaktapaksaRotated = 19428u;
    private const uint AidFerostormRaktapaksaAoe = 19429u;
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
    private const uint AidIrresistiblePullAttract = 20025u;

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
        ActivatePersistentComponent(new VacuumSliceAndPullComponent(this));
        ActivatePersistentComponent(new FerostormComponent(this));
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

    /// <summary>
    /// Tracks persistent Vacuum Slice (19413) wind wall until MapEffect clears it,
    /// emits DrawIn kinematics and pull-guard hazard for Irresistible Pull (20025),
    /// and predicts Tumultuous Nexus (0x2D11) Explosion (19426) landing points.
    /// </summary>
    private sealed class VacuumSliceAndPullComponent : EncounterComponent
    {
        private const int MaxPulls = 4;
        private const int MaxOrbs = 8;
        private const float PullDistanceYalms = 5f;
        private const float WallHalfWidthYalms = 4f;
        private const float PullGuardHalfWidthYalms = 9.2f;
        private const float LineLengthYalms = 42f;
        private const float OrbRadiusYalms = 8f;

        private struct PullEntry
        {
            public ulong CasterId;
            public float StartSec;
            public float EndSec;
        }

        private struct OrbEntry
        {
            public ulong EntityId;
            public Vector2 PosXZ;
            public bool CastingExplosion;
            public float CastEndSec;
            public float SeenSec;
        }

        private readonly PullEntry[] _pulls = new PullEntry[MaxPulls];
        private readonly OrbEntry[] _orbs = new OrbEntry[MaxOrbs];
        private int _pullCount;
        private int _orbCount;
        private bool _lineActive;
        private Vector2 _lineOriginXZ;
        private float _lineRotRad;
        private float _lineCastEndSec;
        private float _lineExpireAtSec;
        private float _lastNowSec;

        public VacuumSliceAndPullComponent(EncounterModule module) : base(module) { }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            Array.Clear(_pulls, 0, _pullCount);
            Array.Clear(_orbs, 0, _orbCount);
            _pullCount = 0;
            _orbCount = 0;
            _lineActive = false;
            _lineOriginXZ = Vector2.Zero;
            _lineRotRad = 0f;
            _lineCastEndSec = 0f;
            _lineExpireAtSec = 0f;
            _lastNowSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidVacuumSlice);
            sink.RegisterOwnedActionId(AidIrresistiblePullAttract);
            sink.RegisterOwnedActionId(AidExplosion);
        }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId == OidTumultuousNexus)
                UpsertOrb(actor.EntityId, actor.PosXZ, nowSec);
        }

        public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
        {
            RemoveOrbById(actor.EntityId);
        }

        public override void OnActorDeath(in EncounterActor actor, float nowSec)
        {
            RemoveOrbById(actor.EntityId);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidVacuumSlice:
                    _lineActive = true;
                    _lineOriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    _lineRotRad = cast.RotationRad;
                    _lineCastEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f;
                    _lineExpireAtSec = nowSec + 45f;
                    break;
                case AidIrresistiblePullAttract:
                    UpsertPull(caster.EntityId, nowSec, cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f);
                    break;
                case AidExplosion:
                {
                    var posXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    var idx = UpsertOrb(caster.EntityId, posXZ, nowSec);
                    if (idx >= 0)
                    {
                        _orbs[idx].CastingExplosion = true;
                        _orbs[idx].CastEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 1.0f;
                    }
                    break;
                }
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidIrresistiblePullAttract:
                    RemovePullByCaster(caster.EntityId);
                    break;
                case AidExplosion:
                    RemoveOrbById(caster.EntityId);
                    break;
            }
        }

        public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidVacuumSlice:
                    _lineActive = false;
                    break;
                case AidIrresistiblePullAttract:
                    RemovePullByCaster(caster.EntityId);
                    break;
                case AidExplosion:
                    RemoveOrbById(caster.EntityId);
                    break;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidExplosion)
                RemoveOrbById(caster.EntityId);
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            if (mapEffect.Index != 1)
                return;
            if (mapEffect.State is 0x02000004u or 0x00080004u)
                _lineActive = false;
            else if (mapEffect.State is 0x00800040u or 0x00020001u && _lineActive)
                _lineExpireAtSec = MathF.Max(_lineExpireAtSec, _lastNowSec + 35f);
        }

        public override void Update(in EncounterWorldView world)
        {
            _lastNowSec = world.NowSec;
            if (_lineActive && world.NowSec > _lineExpireAtSec)
                _lineActive = false;

            for (var i = _pullCount - 1; i >= 0; i--)
            {
                ref var p = ref _pulls[i];
                EncounterActor caster = default;
                var hasLiveCaster = p.CasterId != 0UL && world.TryFindActor(p.CasterId, out caster);
                var stillCastingSame = hasLiveCaster && caster.IsCasting && caster.CastActionId == AidIrresistiblePullAttract;
                if (stillCastingSame)
                {
                    if (caster.CastRemainingSec > 0.05f)
                    {
                        var liveEnd = world.NowSec + caster.CastRemainingSec;
                        if (liveEnd > p.EndSec)
                            p.EndSec = liveEnd;
                    }
                    else if (world.NowSec >= p.EndSec)
                    {
                        p.EndSec = world.NowSec + 0.25f;
                    }
                }
                if (world.NowSec > p.EndSec + 0.35f && !stillCastingSame)
                    RemovePullAt(i);
            }

            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var a = ref world.Actors[i];
                if (a.DataId == OidTumultuousNexus && a.IsAlive)
                    UpsertOrb(a.EntityId, a.PosXZ, world.NowSec);
            }

            for (var i = _orbCount - 1; i >= 0; i--)
            {
                ref var o = ref _orbs[i];
                if (world.TryFindActor(o.EntityId, out var a))
                {
                    if (!a.IsAlive)
                    {
                        RemoveOrbAt(i);
                        continue;
                    }
                    o.PosXZ = a.PosXZ;
                    o.SeenSec = world.NowSec;
                }
                if (o.CastingExplosion && world.NowSec > o.CastEndSec + 0.5f)
                    RemoveOrbAt(i);
                else if (!o.CastingExplosion && world.NowSec - o.SeenSec > 20f)
                    RemoveOrbAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_lineActive)
            {
                float startSec;
                float endSec;
                if (world.NowSec < _lineCastEndSec)
                {
                    startSec = MathF.Max(world.NowSec, _lineCastEndSec - 0.35f);
                    endSec = _lineCastEndSec;
                }
                else
                {
                    startSec = world.NowSec;
                    endSec = world.NowSec + 1.5f;
                }

                var wallSpec = HazardSpec.Rect(
                    _lineOriginXZ, _lineRotRad, LineLengthYalms, WallHalfWidthYalms,
                    startSec, endSec, backLengthYalms: LineLengthYalms,
                    id: AidVacuumSlice, dangerWeight: 4.5f, actionId: AidVacuumSlice) with
                {
                    BlinkBarrier = new BlinkBarrier(startSec, endSec)
                };
                sink.SubmitHazard(in wallSpec);
            }

            var hasPull = _pullCount > 0 && _lineActive;
            var pullStart = 0f;
            var pullEnd = float.MaxValue;
            if (hasPull)
            {
                pullStart = _pulls[0].StartSec;
                pullEnd = _pulls[0].EndSec;
                for (var i = 1; i < _pullCount; i++)
                {
                    if (_pulls[i].EndSec < pullEnd)
                    {
                        pullStart = _pulls[i].StartSec;
                        pullEnd = _pulls[i].EndSec;
                    }
                }

                var nearestOnLine = NearestOnLine(world.Player.PosXZ, _lineOriginXZ, _lineRotRad);
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Knockback,
                    OriginXZ = nearestOnLine,
                    DistanceYalms = -PullDistanceYalms,
                    StartSec = pullStart,
                    EndSec = pullEnd,
                    IsRadial = true,
                    ImmuneCanNegate = true,
                    TargetPartyMask = PartyBitMask.All8,
                    ActionId = AidIrresistiblePullAttract
                });

                var guardStart = MathF.Max(world.NowSec, pullEnd - 0.5f);
                var guardSpec = HazardSpec.Rect(
                    _lineOriginXZ, _lineRotRad, LineLengthYalms, PullGuardHalfWidthYalms,
                    guardStart, pullEnd, backLengthYalms: LineLengthYalms,
                    id: AidIrresistiblePullAttract, dangerWeight: 3.5f, actionId: AidIrresistiblePullAttract) with
                {
                    KnockbackDependent = true
                };
                sink.SubmitHazard(in guardSpec);
            }

            for (var i = 0; i < _orbCount; i++)
            {
                ref readonly var o = ref _orbs[i];
                var orbHazardId = HazardSpec.InstanceId(AidExplosion, o.EntityId);
                if (o.CastingExplosion)
                {
                    var endSec = MathF.Max(world.NowSec + 0.1f, o.CastEndSec);
                    var startSec = MathF.Max(world.NowSec, endSec - 0.35f);
                    var expSpec = HazardSpec.Circle(
                        o.PosXZ, OrbRadiusYalms, startSec, endSec,
                        id: orbHazardId, dangerWeight: 3.0f, actionId: AidExplosion);
                    sink.SubmitHazard(in expSpec);
                }
                else if (hasPull)
                {
                    var predictedPos = PredictPull(o.PosXZ, _lineOriginXZ, _lineRotRad, PullDistanceYalms);
                    var endSec = MathF.Max(world.NowSec + 0.25f, pullEnd + 1.2f);
                    var startSec = MathF.Max(world.NowSec, endSec - 0.5f);
                    var predSpec = HazardSpec.Circle(
                        predictedPos, OrbRadiusYalms, startSec, endSec,
                        id: orbHazardId, dangerWeight: 2.5f, actionId: AidExplosion);
                    sink.SubmitHazard(in predSpec);
                }
            }
        }

        private static Vector2 NearestOnLine(Vector2 p, Vector2 origin, float rotRad)
        {
            var dir = MechanicsMath.DirectionFromFacing(rotRad);
            return origin + (Vector2.Dot(p - origin, dir) * dir);
        }

        private static Vector2 PredictPull(Vector2 p, Vector2 origin, float rotRad, float dist)
        {
            var nearest = NearestOnLine(p, origin, rotRad);
            var offset = nearest - p;
            var len = offset.Length();
            return len > 0.1f ? p + ((offset / len) * MathF.Min(dist, len)) : p;
        }

        private void UpsertPull(ulong casterId, float startSec, float endSec)
        {
            for (var i = 0; i < _pullCount; i++)
            {
                if (_pulls[i].CasterId == casterId)
                {
                    _pulls[i].StartSec = startSec;
                    _pulls[i].EndSec = endSec;
                    return;
                }
            }
            if (_pullCount >= MaxPulls)
                return;
            _pulls[_pullCount++] = new PullEntry
            {
                CasterId = casterId,
                StartSec = startSec,
                EndSec = endSec
            };
        }

        private void RemovePullByCaster(ulong casterId)
        {
            for (var i = _pullCount - 1; i >= 0; i--)
            {
                if (_pulls[i].CasterId == casterId)
                    RemovePullAt(i);
            }
        }

        private void RemovePullAt(int index)
        {
            var remaining = _pullCount - index - 1;
            if (remaining > 0)
                Array.Copy(_pulls, index + 1, _pulls, index, remaining);
            _pulls[--_pullCount] = default;
        }

        private int UpsertOrb(ulong entityId, Vector2 posXZ, float nowSec)
        {
            for (var i = 0; i < _orbCount; i++)
            {
                if (_orbs[i].EntityId == entityId)
                {
                    _orbs[i].PosXZ = posXZ;
                    _orbs[i].SeenSec = nowSec;
                    return i;
                }
            }
            if (_orbCount >= MaxOrbs)
                return -1;
            var idx = _orbCount++;
            _orbs[idx] = new OrbEntry
            {
                EntityId = entityId,
                PosXZ = posXZ,
                SeenSec = nowSec
            };
            return idx;
        }

        private void RemoveOrbById(ulong entityId)
        {
            for (var i = _orbCount - 1; i >= 0; i--)
            {
                if (_orbs[i].EntityId == entityId)
                    RemoveOrbAt(i);
            }
        }

        private void RemoveOrbAt(int index)
        {
            var remaining = _orbCount - index - 1;
            if (remaining > 0)
                Array.Copy(_orbs, index + 1, _orbs, index, remaining);
            _orbs[--_orbCount] = default;
        }
    }

    /// <summary>
    /// Tracks Ferostorm (19422/19423/19427/19428) opposite 90-degree cone pairs
    /// and clears on helper resolve events (19421/19429).
    /// </summary>
    private sealed class FerostormComponent : EncounterComponent
    {
        private const int MaxCones = 8;
        private const float ConeLengthYalms = 40f;
        private const float ConeHalfAngleRad = MathF.PI * 0.25f;

        private struct ConeEntry
        {
            public ulong CasterId;
            public uint ResolveActionId;
            public uint HazardId;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float EndSec;
        }

        private readonly ConeEntry[] _cones = new ConeEntry[MaxCones];
        private int _count;
        private ulong _nextSeq;

        public FerostormComponent(EncounterModule module) : base(module) { }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            Array.Clear(_cones, 0, _count);
            _count = 0;
            _nextSeq = 0UL;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidFerostormAoe);
            sink.RegisterOwnedActionId(AidFerostorm);
            sink.RegisterOwnedActionId(AidFerostormVisual2);
            sink.RegisterOwnedActionId(AidFerostormRaktapaksa);
            sink.RegisterOwnedActionId(AidFerostormRaktapaksaRotated);
            sink.RegisterOwnedActionId(AidFerostormRaktapaksaAoe);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            uint resolveId;
            float offsetA;
            float offsetB;
            switch (cast.ActionId)
            {
                case AidFerostorm:
                    resolveId = AidFerostormAoe;
                    offsetA = -ConeHalfAngleRad;
                    offsetB = 3f * ConeHalfAngleRad;
                    break;
                case AidFerostormVisual2:
                    resolveId = AidFerostormAoe;
                    offsetA = ConeHalfAngleRad;
                    offsetB = -3f * ConeHalfAngleRad;
                    break;
                case AidFerostormRaktapaksa:
                    resolveId = AidFerostormRaktapaksaAoe;
                    offsetA = -ConeHalfAngleRad;
                    offsetB = 3f * ConeHalfAngleRad;
                    break;
                case AidFerostormRaktapaksaRotated:
                    resolveId = AidFerostormRaktapaksaAoe;
                    offsetA = ConeHalfAngleRad;
                    offsetB = -3f * ConeHalfAngleRad;
                    break;
                default:
                    return;
            }

            var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f) + 0.5f;
            AddCone(caster.EntityId, resolveId, origin, MechanicsMath.WrapAngleRad(cast.RotationRad + offsetA), endSec);
            AddCone(caster.EntityId, resolveId, origin, MechanicsMath.WrapAngleRad(cast.RotationRad + offsetB), endSec);
        }

        public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is not (AidFerostorm or AidFerostormVisual2 or AidFerostormRaktapaksa or AidFerostormRaktapaksaRotated))
                return;
            for (var i = _count - 1; i >= 0; i--)
            {
                if (_cones[i].CasterId == caster.EntityId)
                    RemoveAt(i);
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is not (AidFerostormAoe or AidFerostormRaktapaksaAoe))
                return;

            var removed = false;
            for (var i = _count - 1; i >= 0; i--)
            {
                ref readonly var c = ref _cones[i];
                if (c.ResolveActionId != cast.ActionId)
                    continue;
                var sameCaster = c.CasterId == caster.EntityId;
                var sameFacing = MathF.Abs(MechanicsMath.WrapAngleRad(c.FacingRad - cast.RotationRad)) < 0.1f;
                if (sameCaster || sameFacing)
                {
                    RemoveAt(i);
                    removed = true;
                }
            }

            if (!removed)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_cones[i].ResolveActionId == cast.ActionId && nowSec >= _cones[i].EndSec - 0.6f)
                        RemoveAt(i);
                }
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _cones[i].EndSec + 0.5f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _count; i++)
            {
                ref readonly var c = ref _cones[i];
                var startSec = MathF.Max(world.NowSec, c.EndSec - 0.35f);
                var spec = HazardSpec.Cone(
                    c.OriginXZ, c.FacingRad, ConeLengthYalms, ConeHalfAngleRad,
                    startSec, c.EndSec,
                    id: c.HazardId, dangerWeight: 3.0f, actionId: c.ResolveActionId);
                sink.SubmitHazard(in spec);
            }
        }

        private void AddCone(ulong casterId, uint resolveActionId, Vector2 originXZ, float facingRad, float endSec)
        {
            if (_count >= MaxCones)
                return;
            _cones[_count++] = new ConeEntry
            {
                CasterId = casterId,
                ResolveActionId = resolveActionId,
                HazardId = HazardSpec.InstanceId(resolveActionId, ++_nextSeq),
                OriginXZ = originXZ,
                FacingRad = facingRad,
                EndSec = endSec
            };
        }

        private void RemoveAt(int index)
        {
            var remaining = _count - index - 1;
            if (remaining > 0)
                Array.Copy(_cones, index + 1, _cones, index, remaining);
            _cones[--_count] = default;
        }
    }
}
