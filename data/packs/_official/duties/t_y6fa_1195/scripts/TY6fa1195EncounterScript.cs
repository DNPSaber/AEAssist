using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.TY6fa1195;

/// <summary>
/// Encounter script for Worqor Lar Dor / Valigarmanda (Territory 1195, CFC 832).
/// Verified against BossModReborn Dawntrail/Trial/T01Valigarmanda/*.cs.
/// </summary>
public sealed class TY6fa1195EncounterScript : EncounterModule, IEncounterScript
{
    public const string Key = "t_y6fa_1195";
    public const uint MapTerritoryId = 1195u;

    private const float DegToRad = MathF.PI / 180f;
    private static readonly Vector2 ArenaCenterXZ = new(100f, 100f);

    public string DutyKey => Key;
    public uint TerritoryId => MapTerritoryId;

    public TY6fa1195EncounterScript()
        : base(ArenaBoundsSpec.Rect(ArenaCenterXZ, 20f, 15f, 0f))
    {
        RegisterComponents();
    }

    public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);
    public new void ResetRun() => base.ResetRun();
    protected override void OnInitializeComponents() => RegisterComponents();

    private void RegisterComponents()
    {
        // Source: Dawntrail/Trial/T01Valigarmanda/*.cs
        var arcane = ActivatePersistentComponent(new ArcaneLightningComponent(this));
        ActivatePersistentComponent(new StranglingCoilSusurrantBreathComponent(this, arcane));
        ActivatePersistentComponent(new ChillingCataclysmComponent(this));
        ActivatePersistentComponent(new NorthernCrossComponent(this));
        ActivatePersistentComponent(new ThunderPlatformComponent(this));
        ActivatePersistentComponent(new FreezingDustComponent(this));
        ActivatePersistentComponent(new CalamitousCryComponent(this, 26708u));
        ActivatePersistentComponent(new CalamitousCryComponent(this, 34722u));
        ActivatePersistentComponent(new RuinfallTowerAndKbComponent(this));
        ActivatePersistentComponent(new TulidisasterComponent(this));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 36174u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.TargetActor, isChargeRect: false, defaultDurationSec: 7.8f, followSourceActor: true));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 6f, 0f, actionId: 36185u, iconId: 344u, tetherId: 0u, isTankBuster: true, defaultDurationSec: 5f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 36191u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 36195u, HazardShape.Cone, 40f, 10f * DegToRad, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 39129u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 9.7f));
        ActivatePersistentComponent(new KnockbackComponent(this, 36189u, 21f, isRadial: false, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 36158u, HazardShape.Cone, 24f, 90f * DegToRad, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 7.3f));
        ActivatePersistentComponent(new CombatHintsComponent(this, [
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 36162u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 36163u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 36361u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 36165u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 36167u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 38545u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
        ]));
    }

    private sealed class ArcaneLightningComponent : EncounterComponent
    {
        private const uint OidArcaneSphere1 = 0x4181u;
        private const uint AidArcaneLightning = 39001u;
        private const int MaxEntries = 32;

        private struct Entry
        {
            public ulong CasterId;
            public uint HazardId;
            public Vector2 PosXZ;
            public float RotRad;
            public float EndSec;
            public float TimeoutSec;
        }

        private readonly Entry[] _entries = new Entry[MaxEntries];
        private int _count;
        private uint _seq = 1u;

        public ArcaneLightningComponent(EncounterModule module) : base(module) { }

        public int ActiveCount => _count;

        public override void Reset()
        {
            Array.Clear(_entries, 0, _count);
            _count = 0;
            _seq = 1u;
        }

        public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(AidArcaneLightning);

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId != OidArcaneSphere1 || _count >= MaxEntries)
                return;
            var endSec = nowSec + 8.6f;
            _entries[_count++] = new Entry
            {
                CasterId = actor.EntityId,
                HazardId = 0x119500u + _seq++,
                PosXZ = actor.PosXZ,
                RotRad = actor.FacingRad,
                EndSec = endSec,
                TimeoutSec = endSec + 2.0f
            };
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidArcaneLightning)
                return;
            var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 1.0f;
            for (var i = 0; i < _count; i++)
            {
                if (_entries[i].CasterId == caster.EntityId)
                {
                    _entries[i].PosXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    _entries[i].RotRad = cast.RotationRad;
                    _entries[i].EndSec = endSec;
                    _entries[i].TimeoutSec = endSec + 1.5f;
                    return;
                }
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidArcaneLightning || _count <= 0)
                return;
            for (var i = _count - 1; i >= 0; i--)
            {
                if (_entries[i].CasterId == caster.EntityId)
                {
                    RemoveAt(i);
                    return;
                }
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _entries[i].TimeoutSec)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _count; i++)
            {
                ref readonly var e = ref _entries[i];
                var endSec = MathF.Max(e.EndSec, world.NowSec + 0.25f);
                var startSec = MathF.Max(world.NowSec, endSec - 0.35f);
                sink.SubmitHazard(HazardSpec.Rect(e.PosXZ, e.RotRad, 50f, 2.5f, startSec, endSec, ownerEntityId: e.CasterId, id: e.HazardId, dangerWeight: 2f, actionId: AidArcaneLightning));
            }
        }

        private void RemoveAt(int index)
        {
            var rem = _count - index - 1;
            if (rem > 0)
                Array.Copy(_entries, index + 1, _entries, index, rem);
            _entries[--_count] = default;
        }
    }

    private sealed class StranglingCoilSusurrantBreathComponent : EncounterComponent
    {
        private const uint AidStranglingCoil = 36160u;
        private const uint AidSusurrantBreath = 36156u;
        private readonly ArcaneLightningComponent _arcane;
        private bool _active;
        private bool _isDonut;
        private Vector2 _posXZ;
        private float _rotRad;
        private float _endSec;

        public StranglingCoilSusurrantBreathComponent(EncounterModule module, ArcaneLightningComponent arcane) : base(module)
        {
            _arcane = arcane;
        }

        public override void Reset() => _active = false;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidStranglingCoil);
            sink.RegisterOwnedActionId(AidSusurrantBreath);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidStranglingCoil)
                _isDonut = true;
            else if (cast.ActionId == AidSusurrantBreath)
                _isDonut = false;
            else
                return;

            _active = true;
            _posXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            _rotRad = cast.RotationRad;
            _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 7.3f;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidStranglingCoil or AidSusurrantBreath)
                _active = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && world.NowSec > _endSec + 1.5f)
                _active = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active || _arcane.ActiveCount != 0)
                return;

            var endSec = MathF.Max(_endSec, world.NowSec + 0.25f);
            var startSec = MathF.Max(world.NowSec, endSec - 0.35f);
            var spec = _isDonut
                ? HazardSpec.Donut(_posXZ, 8f, 30f, startSec, endSec, id: 0x119520u, dangerWeight: 2f, actionId: AidStranglingCoil)
                : HazardSpec.Cone(_posXZ, _rotRad, 50f, 40f * DegToRad, startSec, endSec, id: 0x119521u, dangerWeight: 2f, actionId: AidSusurrantBreath);
            sink.SubmitHazard(in spec);
        }
    }

    private sealed class ChillingCataclysmComponent : EncounterComponent
    {
        private const uint OidArcaneSphere2 = 0x4493u;
        private const uint AidChillingCataclysmVisual = 39264u;
        private const uint AidChillingCataclysm = 39265u;
        // Verified in BossMod/Util/Angle.cs: AnglesCardinals[1] = -0.003 deg, AnglesIntercardinals[1] = 44.998 deg
        private const float CardinalRotRad = -0.003f * DegToRad;
        private const float IntercardinalRotRad = 44.998f * DegToRad;
        private const float QuarterTurnRad = MathF.PI * 0.5f;
        private const float CrossRotTolRad = 0.2f;
        private const float MatchPosTolSq = 1.0f;
        private const int MaxEntries = 48;

        private struct Entry
        {
            public ulong CasterId;
            public uint HazardId;
            public Vector2 PosXZ;
            public float RotRad;
            public float EndSec;
            public float TimeoutSec;
            public bool CastBound;
        }

        private readonly Entry[] _entries = new Entry[MaxEntries];
        private int _count;
        private uint _seq = 1u;

        public ChillingCataclysmComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_entries, 0, _count);
            _count = 0;
            _seq = 1u;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidChillingCataclysmVisual);
            sink.RegisterOwnedActionId(AidChillingCataclysm);
        }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId != OidArcaneSphere2 || _count + 2 > MaxEntries)
                return;

            var endSec = nowSec + 7.1f;
            var timeoutSec = endSec + 2.0f;
            _entries[_count++] = new Entry { CasterId = actor.EntityId, HazardId = 0x119540u + _seq++, PosXZ = actor.PosXZ, RotRad = CardinalRotRad, EndSec = endSec, TimeoutSec = timeoutSec };
            _entries[_count++] = new Entry { CasterId = actor.EntityId, HazardId = 0x119540u + _seq++, PosXZ = actor.PosXZ, RotRad = IntercardinalRotRad, EndSec = endSec, TimeoutSec = timeoutSec };
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidChillingCataclysm)
                return;

            var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 1.2f;
            var castPos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var castRot = ResolveCastRotation(in caster, in cast);

            for (var i = 0; i < _count; i++)
            {
                if (_entries[i].CastBound && _entries[i].CasterId == caster.EntityId && IsSameCrossOrientation(_entries[i].RotRad, castRot))
                {
                    _entries[i].PosXZ = castPos;
                    _entries[i].RotRad = castRot;
                    _entries[i].EndSec = endSec;
                    _entries[i].TimeoutSec = endSec + 1.5f;
                    return;
                }
            }

            var matchIdx = FindUnboundMatch(castPos, castRot);
            if (matchIdx >= 0)
            {
                _entries[matchIdx].CasterId = caster.EntityId;
                _entries[matchIdx].CastBound = true;
                _entries[matchIdx].PosXZ = castPos;
                _entries[matchIdx].RotRad = castRot;
                _entries[matchIdx].EndSec = endSec;
                _entries[matchIdx].TimeoutSec = endSec + 1.5f;
                return;
            }

            if (_count < MaxEntries)
            {
                _entries[_count++] = new Entry
                {
                    CasterId = caster.EntityId,
                    HazardId = 0x119540u + _seq++,
                    PosXZ = castPos,
                    RotRad = castRot,
                    EndSec = endSec,
                    TimeoutSec = endSec + 1.5f,
                    CastBound = true
                };
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidChillingCataclysm)
                RemoveMatching(in caster, in cast);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidChillingCataclysm)
                RemoveMatching(in caster, in cast);
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _entries[i].TimeoutSec)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _count; i++)
            {
                ref readonly var e = ref _entries[i];
                var endSec = MathF.Max(e.EndSec, world.NowSec + 0.25f);
                var startSec = MathF.Max(world.NowSec, endSec - 0.35f);
                sink.SubmitHazard(HazardSpec.Cross(e.PosXZ, e.RotRad, 40f, 2.5f, startSec, endSec, ownerEntityId: e.CasterId, id: e.HazardId, dangerWeight: 2f, actionId: AidChillingCataclysm));
            }
        }

        private void RemoveMatching(in EncounterActor caster, in ActorCastInfo cast)
        {
            if (_count <= 0)
                return;

            var removed = false;
            for (var i = _count - 1; i >= 0; i--)
            {
                if (_entries[i].CastBound && _entries[i].CasterId == caster.EntityId)
                {
                    RemoveAt(i);
                    removed = true;
                }
            }

            if (removed)
                return;

            var castPos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var castRot = ResolveCastRotation(in caster, in cast);
            var matchIdx = FindUnboundMatch(castPos, castRot);
            if (matchIdx >= 0)
                RemoveAt(matchIdx);
        }

        private int FindUnboundMatch(Vector2 posXZ, float rotRad)
        {
            var bestIdx = -1;
            var bestDistSq = MatchPosTolSq;
            for (var i = 0; i < _count; i++)
            {
                if (_entries[i].CastBound)
                    continue;
                if (!IsSameCrossOrientation(_entries[i].RotRad, rotRad))
                    continue;
                var distSq = Vector2.DistanceSquared(_entries[i].PosXZ, posXZ);
                if (distSq <= bestDistSq)
                {
                    bestDistSq = distSq;
                    bestIdx = i;
                }
            }
            return bestIdx;
        }

        private static float ResolveCastRotation(in EncounterActor caster, in ActorCastInfo cast)
            => cast.HasLocation || MathF.Abs(cast.RotationRad) > 1e-4f ? cast.RotationRad : caster.FacingRad;

        private static bool IsSameCrossOrientation(float a, float b)
        {
            var diff = MathF.IEEERemainder(a - b, QuarterTurnRad);
            return MathF.Abs(diff) <= CrossRotTolRad;
        }

        private void RemoveAt(int index)
        {
            var rem = _count - index - 1;
            if (rem > 0)
                Array.Copy(_entries, index + 1, _entries, index, rem);
            _entries[--_count] = default;
        }
    }

    private sealed class NorthernCrossComponent : EncounterComponent
    {
        private const uint AidNorthernCross1 = 36168u;
        private const uint AidNorthernCross2 = 36169u;
        private const float CrossRotRad = -126.875f * DegToRad;

        private bool _active;
        private Vector2 _posXZ;
        private float _endSec;

        public NorthernCrossComponent(EncounterModule module) : base(module) { }

        public override void Reset() => _active = false;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidNorthernCross1);
            sink.RegisterOwnedActionId(AidNorthernCross2);
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            if (mapEffect.Index != 0x02)
                return;

            if (mapEffect.State == 0x00200010u)
                _posXZ = new Vector2(131.487f, 107.988f);
            else if (mapEffect.State == 0x00020001u)
                _posXZ = new Vector2(116.472f, 127.977f);
            else
                return;

            _active = true;
            _endSec = mapEffect.ObservedAtSec + 9.2f;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidNorthernCross1 or AidNorthernCross2)
                _active = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && world.NowSec > _endSec + 0.5f)
                _active = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;
            var startSec = MathF.Max(world.NowSec, _endSec - 0.35f);
            sink.SubmitHazard(HazardSpec.Rect(_posXZ, CrossRotRad, 60f, 12.5f, startSec, _endSec, id: 0x119560u, dangerWeight: 2f, actionId: AidNorthernCross1));
        }
    }

    private sealed class ThunderPlatformComponent : EncounterComponent
    {
        private const uint AidThunderousBreath = 36176u;
        private const uint AidBlightedBoltVisual = 36172u;
        private const uint AidBlightedBolt1 = 36173u;
        private const uint AidBlightedBolt2 = 36174u;
        private const uint SidLevitate = 3974u;

        private bool _active;
        private bool _requireLevitate;
        private bool _blightedBoltActive;
        private float _endSec;

        public ThunderPlatformComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _active = false;
            _blightedBoltActive = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidThunderousBreath);
            sink.RegisterOwnedActionId(AidBlightedBoltVisual);
            sink.RegisterOwnedActionId(AidBlightedBolt1);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidThunderousBreath)
            {
                _active = true;
                _requireLevitate = true;
                _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 7.9f;
            }
            else if (cast.ActionId == AidBlightedBoltVisual)
            {
                _active = true;
                _requireLevitate = false;
                _blightedBoltActive = true;
                _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 7.8f;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidBlightedBoltVisual)
                _blightedBoltActive = false;
            if (cast.ActionId is AidThunderousBreath or AidBlightedBolt2)
                _active = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            if ((_active || _blightedBoltActive) && world.NowSec > _endSec + 0.5f)
            {
                _active = false;
                _blightedBoltActive = false;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;

            var playerLevitate = world.HasStatus(world.Player.EntityId, SidLevitate);
            if (playerLevitate != _requireLevitate)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.HealCheck,
                    TargetEntityId = world.Player.EntityId,
                    ActionOrStatusId = SidLevitate,
                    TriggerAtSec = _endSec,
                    Severity = 4,
                    HintCode = _requireLevitate ? "need_levitate" : "stay_on_ground"
                });
            }

            var startSec = MathF.Max(world.NowSec, _endSec - 0.35f);
            uint tileId = 0x119580u;
            for (var x = 0; x < 2; x++)
            {
                for (var z = 0; z < 3; z++)
                {
                    var cellLevitating = ((x ^ z) & 1) != 0;
                    if (cellLevitating != _requireLevitate)
                    {
                        var leftPos = ArenaCenterXZ + new Vector2(-5f - 10f * x, -10f + 10f * z);
                        var rightPos = ArenaCenterXZ + new Vector2(5f + 10f * x, -10f + 10f * z);
                        var tileActionId = _requireLevitate ? AidThunderousBreath : AidBlightedBolt1;
                        sink.SubmitHazard(HazardSpec.Rect(leftPos, 0f, 5f, 5f, startSec, _endSec, backLengthYalms: 5f, id: tileId++, dangerWeight: 2f, actionId: tileActionId));
                        sink.SubmitHazard(HazardSpec.Rect(rightPos, 0f, 5f, 5f, startSec, _endSec, backLengthYalms: 5f, id: tileId++, dangerWeight: 2f, actionId: tileActionId));
                    }
                }
            }

            if (_blightedBoltActive)
            {
                var selfId = world.Player.EntityId;
                for (var i = 0; i < world.Party.Length; i++)
                {
                    ref readonly var p = ref world.Party[i];
                    if (p.EntityId == selfId || p.IsDead)
                        continue;
                    if (IsOnLevitatingTile(p.PosXZ))
                    {
                        sink.SubmitHazard(HazardSpec.Circle(
                            p.PosXZ, 3f, startSec, _endSec,
                            HazardCertainty.AllyOwnedDynamic, p.EntityId,
                            0x1195A0u ^ unchecked((uint)p.EntityId), dangerWeight: 2f, actionId: AidBlightedBolt2));
                    }
                }
            }
        }

        private static bool IsOnLevitatingTile(Vector2 pos)
        {
            var rel = pos - ArenaCenterXZ;
            var absX = MathF.Abs(rel.X);
            if (absX > 20f || MathF.Abs(rel.Y) > 15f)
                return false;
            var xi = absX >= 10f ? 1 : 0;
            var zi = rel.Y < -5f ? 0 : rel.Y > 5f ? 2 : 1;
            return ((xi ^ zi) & 1) != 0;
        }
    }

    private sealed class FreezingDustComponent : EncounterComponent
    {
        private const uint AidFreezingDust = 36177u;
        private const uint IconFreezingDust = 225u;
        private const uint SidFreezingUp = 3523u;
        private const uint SidDeepFreeze = 4150u;
        private const float FreezingUpDurationSec = 2f;

        private ulong _playerId;
        private bool _coldSeen;
        private bool _active;
        private float _startSec;
        private float _endSec;

        public FreezingDustComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _playerId = 0;
            _coldSeen = false;
            _active = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidFreezingDust);
            sink.RegisterOwnedHeadmarkerId(IconFreezingDust);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidFreezingDust)
                return;
            _coldSeen = false;
            _active = true;
            _startSec = nowSec;
            _endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5.8f) + 1f;
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (_playerId != 0 && actor.EntityId == _playerId && status.StatusId == SidFreezingUp)
                StopMoving();
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (_playerId == 0 || actor.EntityId != _playerId)
                return;
            if (status.StatusId == SidFreezingUp)
                BeginCold(nowSec, status.RemainingSec);
            else if (status.StatusId == SidDeepFreeze)
                StopMoving();
        }

        private void BeginCold(float nowSec, float remainingSec)
        {
            _coldSeen = true;
            _active = true;
            _startSec = nowSec;
            _endSec = nowSec + (remainingSec > 0f && float.IsFinite(remainingSec) ? remainingSec : FreezingUpDurationSec);
        }

        private void StopMoving()
        {
            // Do not re-arm from a stale status snapshot on the resolution frame.
            _coldSeen = true;
            _active = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_playerId != world.Player.EntityId)
            {
                if (_playerId != 0)
                    Reset();
                _playerId = world.Player.EntityId;
            }

            // Recover a missed gain once, without pushing the timeout forward each frame.
            if (world.HasStatus(_playerId, SidDeepFreeze))
                StopMoving();
            else if (!_coldSeen && world.TryGetStatus(_playerId, SidFreezingUp, out var cold))
                BeginCold(world.NowSec, cold.RemainingSec);

            if (_active && world.NowSec > _endSec + 0.1f)
                _active = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;

            sink.SubmitKinematicsOverride(new KinematicsSpec
            {
                Kind = KinematicsKind.Freezing,
                OriginXZ = world.Player.PosXZ,
                StartSec = _startSec,
                EndSec = _endSec,
                TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8
            });
            // Avoid emitting a PointAnchor while Freezing is imminent/active so it does not fight continuous movement.
            if (!_coldSeen && world.NowSec < _endSec - 2.0f)
            {
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = ArenaCenterXZ,
                    RadiusYalms = 10f,
                    TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                    Weight = 3f,
                    StartSec = _startSec,
                    EndSec = _endSec - 2.0f,
                    IsMandatory = false
                });
            }
        }
    }

    private sealed class CalamitousCryComponent : EncounterComponent
    {
        private const uint AidResolve = 36194u;
        private const uint AidLbEnd = 38323u;
        private readonly uint _markerId;
        private bool _active;
        private ulong _targetId;
        private float _startSec;
        private float _endSec;

        public CalamitousCryComponent(EncounterModule module, uint markerId) : base(module)
        {
            _markerId = markerId;
        }

        public override void Reset()
        {
            _active = false;
            _targetId = 0UL;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(_markerId);
            sink.RegisterOwnedActionId(AidResolve);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == _markerId && cast.TargetEntityId != 0UL)
            {
                _active = true;
                _targetId = cast.TargetEntityId;
                _startSec = nowSec;
                _endSec = nowSec + 5f;
            }
            else if (cast.ActionId is AidResolve or AidLbEnd)
            {
                _active = false;
                _targetId = 0UL;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && world.NowSec > _endSec + 0.5f)
                _active = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active || _targetId == 0UL || _targetId == world.Player.EntityId || !world.HasPrimaryBoss)
                return;
            if (!world.TryFindActor(_targetId, out var target) || target.IsDead)
                return;

            var srcPos = world.PrimaryBoss.PosXZ;
            sink.SubmitGoal(new GoalHintSpec
            {
                Kind = GoalHintKind.LineStack,
                OriginXZ = srcPos,
                TargetXZ = target.PosXZ,
                RadiusYalms = 3f,
                LengthYalms = 50f,
                MinAlongYalms = 1.5f,
                TargetEntityId = _targetId,
                TargetPartyMask = PartyBitMask.All8,
                Weight = 5f,
                StartSec = _startSec,
                EndSec = _endSec,
                IsMandatory = true
            });
        }
    }

    private sealed class RuinfallTowerAndKbComponent : EncounterComponent
    {
        private const uint AidTower = 36187u;
        private const uint AidKb = 36189u;
        private const int MaxTowers = 4;

        private struct TowerEntry
        {
            public ulong CasterId;
            public Vector2 PosXZ;
            public float EndSec;
        }

        private readonly TowerEntry[] _towers = new TowerEntry[MaxTowers];
        private int _count;
        private bool _kbActive;
        private float _kbEndSec;

        public RuinfallTowerAndKbComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_towers, 0, _count);
            _count = 0;
            _kbActive = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(AidTower);

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidTower && _count < MaxTowers)
            {
                _towers[_count++] = new TowerEntry
                {
                    CasterId = caster.EntityId,
                    PosXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                    EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5.6f
                };
            }
            else if (cast.ActionId == AidKb)
            {
                _kbActive = true;
                _kbEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 8f;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidTower)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_towers[i].CasterId == caster.EntityId)
                    {
                        var rem = _count - i - 1;
                        if (rem > 0)
                            Array.Copy(_towers, i + 1, _towers, i, rem);
                        _towers[--_count] = default;
                    }
                }
            }
            else if (cast.ActionId == AidKb)
            {
                _kbActive = false;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _towers[i].EndSec + 0.25f)
                {
                    var rem = _count - i - 1;
                    if (rem > 0)
                        Array.Copy(_towers, i + 1, _towers, i, rem);
                    _towers[--_count] = default;
                }
            }
            if (_kbActive && world.NowSec > _kbEndSec + 0.25f)
                _kbActive = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0)
                return;

            var isTank = world.Player.Role == JobRole.Tank;
            if (!isTank)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var t = ref _towers[i];
                    var endSec = MathF.Max(t.EndSec, world.NowSec + 0.15f);
                    var startSec = MathF.Max(world.NowSec, endSec - 0.35f);
                    sink.SubmitHazard(HazardSpec.Circle(t.PosXZ, 6f, startSec, endSec, id: 0x1195C0u + (uint)i, dangerWeight: 5f, actionId: AidTower));
                }
                return;
            }

            var selfSlot = world.PlayerSlot;
            var allowed = PartyBitMask.Empty;
            for (var i = 0; i < world.Party.Length; i++)
            {
                ref readonly var p = ref world.Party[i];
                if (p.Role == JobRole.Tank)
                {
                    var slot = p.PartySlot >= 0 ? p.PartySlot : i;
                    if ((uint)slot < 8u)
                        allowed = allowed.With(slot);
                }
            }
            if (selfSlot >= 0)
                allowed = allowed.With(selfSlot);
            if (allowed.IsEmpty)
                allowed = PartyBitMask.All8;

            if (_count == 1)
            {
                ref readonly var t = ref _towers[0];
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.SoakDisk,
                    TargetXZ = t.PosXZ,
                    RadiusYalms = 6f,
                    TargetPartyMask = selfSlot >= 0 ? PartyBitMask.FromSlot(selfSlot) : allowed,
                    Weight = 7f,
                    StartSec = world.NowSec,
                    EndSec = t.EndSec,
                    IsMandatory = true
                });
            }
            else
            {
                var slotCount = Math.Min(_count, 8);
                var slots = default(SlotCandidateBuffer8);
                var earliestEndSec = float.MaxValue;
                for (var i = 0; i < slotCount; i++)
                {
                    ref readonly var t = ref _towers[i];
                    if (t.EndSec < earliestEndSec)
                        earliestEndSec = t.EndSec;
                    slots[i] = new SlotCandidateSpec
                    {
                        SlotIndex = (byte)i,
                        AnchorXZ = t.PosXZ,
                        CoreRadiusYalms = 6f,
                        AllowedPositions = PartyPositionMask.All,
                        IsVitalSlot = true,
                        MinSoakers = 1,
                        MaxSoakers = 1
                    };
                }

                sink.SubmitSlotAssignment(new SlotAssignmentSpec
                {
                    RuleId = AidTower,
                    StageIndex = 0,
                    Mode = SlotAssignmentMode.PriorityQueue,
                    SlotCount = (byte)slotCount,
                    Slots = slots,
                    ResolveAtSec = earliestEndSec,
                    AllowedPartyMask = allowed,
                    IsSingleSoakerTowerSet = true
                });
            }

            if (_kbActive && (_kbEndSec - world.NowSec) < 5f)
            {
                for (var i = 0; i < _count; i++)
                {
                    if (Vector2.DistanceSquared(world.Player.PosXZ, _towers[i].PosXZ) <= 36f)
                    {
                        sink.SubmitCombatHint(new CombatHintSpec
                        {
                            Kind = CombatHintKind.Mitigation,
                            SourceEntityId = world.PrimaryBoss.EntityId,
                            TargetEntityId = world.Player.EntityId,
                            ActionOrStatusId = AidKb,
                            TriggerAtSec = _kbEndSec,
                            Severity = 4,
                            HintCode = "armslength"
                        });
                        break;
                    }
                }
            }
        }
    }

    private sealed class TulidisasterComponent : EncounterComponent
    {
        private const uint AidVisual = 36197u;
        private const uint AidHit1 = 36199u;
        private const uint AidHit2 = 36200u;
        private const uint AidHit3 = 36198u;
        private bool _active;
        private float _baseEndSec;

        public TulidisasterComponent(EncounterModule module) : base(module) { }

        public override void Reset() => _active = false;

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidVisual)
                return;
            _active = true;
            _baseEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 10f;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && world.NowSec > _baseEndSec + 20.5f)
                _active = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;

            var now = world.NowSec;
            if (now <= _baseEndSec + 3.1f)
                EmitRaidwide(sink, AidHit1, _baseEndSec + 3.1f);
            else if (now <= _baseEndSec + 11.6f)
                EmitRaidwide(sink, AidHit2, _baseEndSec + 11.6f);
            else if (now <= _baseEndSec + 19.6f)
                EmitRaidwide(sink, AidHit3, _baseEndSec + 19.6f);
        }

        private static void EmitRaidwide(IMechanicSink sink, uint aid, float atSec)
        {
            sink.SubmitCombatHint(new CombatHintSpec
            {
                Kind = CombatHintKind.Raidwide,
                ActionOrStatusId = aid,
                TriggerAtSec = atSec,
                Severity = 3,
                HintCode = "raidwide"
            });
        }
    }
}
