using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.TX6fe1295;

/// <summary>
/// Full BMR-parity encounter script for duty 't_x6fe_1295' (CFC 1061, Territory 1295).
/// </summary>
public sealed class TX6fe1295EncounterScript : EncounterModule, IEncounterScript
{
    public const string Key = "t_x6fe_1295";
    public const uint MapTerritoryId = 1295u;

    private static readonly Vector2 ArenaCenter = new(100f, 100f);
    private static readonly ArenaBoundsSpec DefaultRectArena = ArenaBoundsSpec.Rect(ArenaCenter, 18f, 15f);
    private static readonly ArenaBoundsSpec GrandCrossCircleArena = ArenaBoundsSpec.Circle(ArenaCenter, 9f);
    private static readonly ArenaBoundsSpec SplitArena = ArenaBoundsSpec.CustomMultiDiff(
        ArenaCenter,
        18f,
        15f,
        [ArenaCutout.Rect(ArenaCenter, 6f, 15f, 0f)]);

    public string DutyKey => Key;
    public uint TerritoryId => MapTerritoryId;

    public TX6fe1295EncounterScript()
        : base(DefaultRectArena)
    {
        RegisterComponents();
    }

    public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);
    public new void ResetRun() => base.ResetRun();
    protected override void OnInitializeComponents() => RegisterComponents();

    private void RegisterComponents()
    {
        // Source: Dawntrail/Trial/T05Necron/T05Necron.cs & companions
        ActivatePersistentComponent(new WipeTrackerComponent(this));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x4908u, 0x4904u, 0x4905u, 0x4906u, 0x4909u], priority: 1, reasonCode: "icy_hands"));
        ActivatePersistentComponent(new PrisonsComponent(this));
        ActivatePersistentComponent(new MassMacabreComponent(this));
        ActivatePersistentComponent(new InvitationComponent(this));
        ActivatePersistentComponent(new BlueShockwaveComponent(this));
        ActivatePersistentComponent(new GrandCrossArenaChangeComponent(this));
        ActivatePersistentComponent(new GrandCrossRectComponent(this));
        ActivatePersistentComponent(new AetherblightComponent(this));
        ActivatePersistentComponent(new ColdGripExistentialDreadComponent(this));
        ActivatePersistentComponent(new MementoMoriComponent(this));
        ActivatePersistentComponent(new FearOfDeathAoeComponent(this));
        ActivatePersistentComponent(new ChokingGraspComponent(this));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 44535u, HazardShape.Rect, 100f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 44536u, HazardShape.Circle, 3f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 44540u, HazardShape.Circle, 3f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new DelayedCastHintComponent(this, 44538u, 44539u, 2.6f, CombatHintKind.Raidwide, 3, "raidwide"));
        ActivatePersistentComponent(new DelayedCastHintComponent(this, 44541u, 44542u, 6.4f, CombatHintKind.Raidwide, 3, "raidwide"));
        ActivatePersistentComponent(new CombatHintsComponent(this, [
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 44521u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 44533u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 44535u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 44549u, StatusId = 0u, Severity = 5, HintCode = "enrage" },
        ]));
    }

    /// <summary>Matches BMR RaidwideCastDelay by holding hint until the delayed hit EventCast.</summary>
    private sealed class DelayedCastHintComponent(
        EncounterModule module,
        uint visualActionId,
        uint resolveActionId,
        float delaySec,
        CombatHintKind kind,
        byte severity,
        string hintCode) : EncounterComponent(module)
    {
        private bool _active;
        private ulong _sourceId;
        private ulong _targetId;
        private float _triggerAtSec;

        public override void Reset()
        {
            _active = false;
            _sourceId = 0UL;
            _targetId = 0UL;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(visualActionId);
            sink.RegisterOwnedActionId(resolveActionId);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != visualActionId)
                return;
            _active = true;
            _sourceId = caster.EntityId;
            _targetId = cast.TargetEntityId;
            _triggerAtSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 7f) + delaySec;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == resolveActionId)
                _active = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && world.NowSec > _triggerAtSec + 1.0f)
                _active = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;
            sink.SubmitCombatHint(new CombatHintSpec
            {
                Kind = kind,
                SourceEntityId = _sourceId,
                TargetEntityId = _targetId,
                ActionOrStatusId = resolveActionId,
                TriggerAtSec = _triggerAtSec,
                Severity = severity,
                HintCode = hintCode
            });
        }
    }

    private sealed class WipeTrackerComponent : EncounterComponent
    {
        private bool _wiped;

        public WipeTrackerComponent(EncounterModule module) : base(module) { }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset() => _wiped = false;

        public override void OnDirectorUpdate(in DirectorUpdateEvent directorUpdate)
        {
            if (directorUpdate.UpdateId == 0x80000029u)
                _wiped = true;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_wiped)
            {
                _wiped = false;
                Module.ClearArenaModifier(11);
                Module.ClearArenaModifier(12);
            }
        }
    }

    private sealed class BlueShockwaveComponent : EncounterComponent
    {
        private const uint IconBlueShockwave = 615u;
        private const uint AidBlueShockwave = 44547u;
        private const float HalfAngleRad = 50f * (MathF.PI / 180f);

        private bool _active;
        private ulong _targetEntityId;
        private Vector2 _originXZ;
        private float _endSec;

        public BlueShockwaveComponent(EncounterModule module) : base(module) { }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            _active = false;
            _targetEntityId = 0UL;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidBlueShockwave);
            sink.RegisterOwnedHeadmarkerId(IconBlueShockwave);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId == IconBlueShockwave)
            {
                _active = true;
                _targetEntityId = targetEntityId != 0UL ? targetEntityId : actor.EntityId;
                _originXZ = actor.PosXZ;
                _endSec = nowSec + 7.2f;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidBlueShockwave)
                _active = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (!_active)
                return;

            if (world.NowSec > _endSec + 1f)
            {
                _active = false;
                return;
            }

            if (world.TryFindActor(_targetEntityId, out var target))
            {
                if (target.IsDead || target.PositionYalms.Y < -100f)
                    _active = false;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active || !world.TryFindActor(_targetEntityId, out var target))
                return;

            var origin = world.HasPrimaryBoss ? world.PrimaryBoss.PosXZ : _originXZ;
            var facing = MechanicsMath.FacingBetween(origin, target.PosXZ);
            var startSec = MathF.Max(world.NowSec, _endSec - 0.35f);
            var mask = PartyBitMask.All8;
            if (world.TryFindPartySlot(_targetEntityId, out var slot) && slot is >= 0 and < 8)
                mask = PartyBitMask.All8.Without(slot);

            var spec = HazardSpec.Cone(origin, facing, 100f, HalfAngleRad, startSec, _endSec, id: AidBlueShockwave, targetPartyMask: mask);
            sink.SubmitHazard(in spec);
        }
    }

    private sealed class MassMacabreComponent : EncounterComponent
    {
        private const int MaxTowers = 4;

        private struct Tower
        {
            public byte Index;
            public Vector2 PosXZ;
            public float EndSec;
        }

        private readonly Tower[] _towers = new Tower[MaxTowers];
        private int _count;
        private int _numAdded;

        public MassMacabreComponent(EncounterModule module) : base(module) { }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            _count = 0;
            _numAdded = 0;
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            if (mapEffect.State == 0x00020001u && _numAdded < 4)
            {
                Vector2 pos;
                switch (mapEffect.Index)
                {
                    case 0x1A: pos = new Vector2(94f, 90f); break;
                    case 0x1B: pos = new Vector2(106f, 90f); break;
                    case 0x1C: pos = new Vector2(94f, 100f); break;
                    case 0x1D: pos = new Vector2(106f, 100f); break;
                    default: return;
                }

                if (_count < MaxTowers)
                {
                    _numAdded++;
                    _towers[_count++] = new Tower
                    {
                        Index = mapEffect.Index,
                        PosXZ = pos,
                        EndSec = mapEffect.ObservedAtSec + 15f
                    };
                }
            }
            else if (mapEffect.State == 0x00080004u || mapEffect.State == 0x08000400u)
            {
                for (var i = 0; i < _count; i++)
                {
                    if (_towers[i].Index == mapEffect.Index)
                    {
                        _towers[i] = _towers[--_count];
                        if (_count == 0)
                            _numAdded = 0;
                        return;
                    }
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _count; i++)
            {
                ref readonly var t = ref _towers[i];
                var goal = new GoalHintSpec
                {
                    Kind = GoalHintKind.SoakDisk,
                    TargetXZ = t.PosXZ,
                    RadiusYalms = 3f,
                    Weight = 5f,
                    StartSec = world.NowSec,
                    EndSec = t.EndSec,
                    IsMandatory = true
                };
                sink.SubmitGoal(in goal);
                var marker = new RadarMarkerSpec
                {
                    Id = 4454800u + t.Index,
                    Kind = RadarMarkerKind.CircleRing,
                    PosXZ = t.PosXZ,
                    RadiusYalms = 3f,
                    Label = "tower"
                };
                sink.SubmitRadarMarker(in marker);
            }
        }
    }

    private sealed class InvitationComponent : EncounterComponent
    {
        private const uint OidLoomingSpecter1 = 0x49DDu;
        private const uint AidInvitation = 44817u;
        private const int MaxAoes = 8;

        private struct RectAoe
        {
            public Vector2 OriginXZ;
            public float FacingRad;
            public float EndSec;
            public uint Id;
        }

        private readonly RectAoe[] _aoes = new RectAoe[MaxAoes];
        private int _count;
        private uint _nextSeq = 1u;

        public InvitationComponent(EncounterModule module) : base(module) { }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            _count = 0;
            _nextSeq = 1u;
        }

        public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(AidInvitation);

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (source.DataId == OidLoomingSpecter1 && _count < MaxAoes)
            {
                _aoes[_count++] = new RectAoe
                {
                    OriginXZ = source.PosXZ,
                    FacingRad = source.FacingRad,
                    EndSec = nowSec + 12.3f,
                    Id = AidInvitation ^ (_nextSeq++ * 2654435761u)
                };
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (_count != 0 && cast.ActionId == AidInvitation)
            {
                var rem = _count - 1;
                if (rem > 0)
                    Array.Copy(_aoes, 1, _aoes, 0, rem);
                _count--;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _count; i++)
            {
                ref readonly var a = ref _aoes[i];
                var startSec = MathF.Max(world.NowSec, a.EndSec - 0.35f);
                var spec = HazardSpec.Rect(a.OriginXZ, a.FacingRad, 36f, 5f, startSec, a.EndSec, id: a.Id);
                sink.SubmitHazard(in spec);
            }
        }
    }

    private sealed class GrandCrossArenaChangeComponent : EncounterComponent
    {
        private const uint AidArenaChangeVisual = 44603u;
        private bool _warningActive;
        private bool _circleActive;
        private float _warnEndSec;

        public GrandCrossArenaChangeComponent(EncounterModule module) : base(module) { }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            _warningActive = false;
            _circleActive = false;
            _warnEndSec = 0f;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidArenaChangeVisual)
            {
                _warningActive = true;
                _warnEndSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 7f) + 1.1f;
            }
        }

        public override void OnDirectorUpdate(in DirectorUpdateEvent directorUpdate)
        {
            if (directorUpdate.UpdateId != 0x8000000Du)
                return;

            if (directorUpdate.Param1 == 0x2u)
            {
                _circleActive = true;
                _warningActive = false;
                Module.SetArenaModifier(11, 30, ArenaModifierOp.ReplaceOuter, GrandCrossCircleArena);
            }
            else if (directorUpdate.Param1 == 0x1u)
            {
                _circleActive = false;
                Module.ClearArenaModifier(11);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_circleActive && world.Player.PositionYalms.Y >= -100f)
                sink.SetArenaBounds(GrandCrossCircleArena);

            if (_warningActive)
            {
                var startSec = MathF.Max(world.NowSec, _warnEndSec - 0.35f);
                var spec = HazardSpec.Donut(ArenaCenter, 9f, 60f, startSec, _warnEndSec, id: AidArenaChangeVisual);
                sink.SubmitHazard(in spec);
            }
        }
    }

    private sealed class GrandCrossRectComponent : EncounterComponent
    {
        private const uint OidAzureAether1 = 0x4948u;
        private const uint OidAzureAether2 = 0x490Au;
        private const uint AidGrandCrossRect = 44534u;
        private const float DegToRad = MathF.PI / 180f;
        private const int MaxAoes = 4;

        private struct RectAoe
        {
            public Vector2 OriginXZ;
            public float FacingRad;
            public float Length;
            public float HalfWidth;
            public float BackLength;
            public float EndSec;
            public uint Id;
        }

        private readonly RectAoe[] _aoes = new RectAoe[MaxAoes];
        private int _count;
        private uint _nextSeq = 1u;

        public GrandCrossRectComponent(EncounterModule module) : base(module) { }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            _count = 0;
            _nextSeq = 1u;
        }

        public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(AidGrandCrossRect);

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (_count >= MaxAoes)
                return;

            float offsetRad;
            float delay;
            if (source.DataId == OidAzureAether1)
            {
                offsetRad = 41f * DegToRad;
                delay = 7.6f;
            }
            else if (source.DataId == OidAzureAether2)
            {
                offsetRad = -153f * DegToRad;
                delay = 5.6f;
            }
            else
            {
                return;
            }

            _aoes[_count++] = new RectAoe
            {
                OriginXZ = ArenaCenter,
                FacingRad = MechanicsMath.FacingBetween(source.PosXZ, ArenaCenter) + offsetRad,
                Length = 50f,
                HalfWidth = 2.25f,
                BackLength = 50f,
                EndSec = nowSec + delay,
                Id = AidGrandCrossRect ^ (_nextSeq++ * 2654435761u)
            };

            if (_count > 1 && _aoes[0].EndSec > _aoes[1].EndSec)
                (_aoes[0], _aoes[1]) = (_aoes[1], _aoes[0]);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (_count != 0 && cast.ActionId == AidGrandCrossRect)
            {
                _aoes[0] = new RectAoe
                {
                    OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                    FacingRad = cast.RotationRad,
                    Length = 100f,
                    HalfWidth = 2f,
                    BackLength = 0f,
                    EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 0.5f,
                    Id = _aoes[0].Id
                };
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidGrandCrossRect && _count != 0)
            {
                var rem = _count - 1;
                if (rem > 0)
                    Array.Copy(_aoes, 1, _aoes, 0, rem);
                _count--;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _count; i++)
            {
                ref readonly var a = ref _aoes[i];
                var startSec = MathF.Max(world.NowSec, a.EndSec - 0.35f);
                var spec = HazardSpec.Rect(a.OriginXZ, a.FacingRad, a.Length, a.HalfWidth, startSec, a.EndSec, backLengthYalms: a.BackLength, id: a.Id);
                sink.SubmitHazard(in spec);
            }
        }
    }

    private sealed class AetherblightComponent : EncounterComponent
    {
        private const uint IconCircle1 = 604u;
        private const uint IconCircle2 = 621u;
        private const uint IconDonut1 = 605u;
        private const uint IconDonut2 = 622u;
        private const uint AidSoulReaping = 44527u;
        private const uint AidAetherblight = 44528u;
        private const uint AidRelentlessReaping = 44531u;
        private const uint AidAetherblightCircle = 45181u;
        private const uint AidAetherblightDonut = 45182u;
        private const int MaxItems = 8;

        private struct AoeItem
        {
            public bool IsDonut;
            public Vector2 OriginXZ;
            public float EndSec;
            public uint Id;
        }

        private readonly bool[] _storedDonut = new bool[MaxItems];
        private int _storedCount;
        private readonly AoeItem[] _aoes = new AoeItem[MaxItems];
        private int _aoeCount;
        private bool _show = true;
        private bool _relentlessReaping;
        private bool _rotated;
        private uint _nextSeq = 1u;

        public AetherblightComponent(EncounterModule module) : base(module) { }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            _storedCount = 0;
            _aoeCount = 0;
            _show = true;
            _relentlessReaping = false;
            _rotated = false;
            _nextSeq = 1u;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidAetherblightCircle);
            sink.RegisterOwnedActionId(AidAetherblightDonut);
            sink.RegisterOwnedHeadmarkerId(IconCircle1);
            sink.RegisterOwnedHeadmarkerId(IconCircle2);
            sink.RegisterOwnedHeadmarkerId(IconDonut1);
            sink.RegisterOwnedHeadmarkerId(IconDonut2);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            bool isDonut;
            if (iconId == IconCircle1 || iconId == IconCircle2)
                isDonut = false;
            else if (iconId == IconDonut1 || iconId == IconDonut2)
                isDonut = true;
            else
                return;

            if (_storedCount < MaxItems)
                _storedDonut[_storedCount++] = isDonut;

            if (!_relentlessReaping && _aoeCount < MaxItems)
            {
                _aoes[_aoeCount++] = new AoeItem
                {
                    IsDonut = isDonut,
                    OriginXZ = actor.PosXZ,
                    EndSec = nowSec + 10f,
                    Id = (isDonut ? AidAetherblightDonut : AidAetherblightCircle) ^ (_nextSeq++ * 2654435761u)
                };
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidSoulReaping:
                    _show = false;
                    break;
                case AidAetherblight:
                    _show = true;
                    if (_aoeCount != 0)
                        _aoes[0].EndSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f) + 1.2f;
                    break;
                case AidRelentlessReaping:
                    _relentlessReaping = true;
                    break;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidAetherblightCircle && cast.ActionId != AidAetherblightDonut)
                return;

            _relentlessReaping = false;
            if (_aoeCount != 0)
            {
                var rem = _aoeCount - 1;
                if (rem > 0)
                    Array.Copy(_aoes, 1, _aoes, 0, rem);
                _aoeCount--;
            }
            if (_storedCount != 0)
            {
                var rem = _storedCount - 1;
                if (rem > 0)
                    Array.Copy(_storedDonut, 1, _storedDonut, 0, rem);
                _storedCount--;
            }
            if (_storedCount == 0)
                _rotated = false;
        }

        public override void OnActorModelStateChanged(in EncounterActor actor, ushort oldState, ushort newState, float nowSec)
        {
            if (_rotated || !_relentlessReaping || _storedCount != 4)
                return;

            var index = newState switch
            {
                21 => 0,
                147 => 1,
                65 => 2,
                22 => 3,
                _ => -1
            };
            if (index < 0)
                return;

            // Rotate stored 4-element pattern in place without allocation.
            Span<bool> tmp = stackalloc bool[4];
            for (var i = 0; i < 4; i++)
                tmp[i] = _storedDonut[(i + index) & 3];
            for (var i = 0; i < 4; i++)
                _storedDonut[i] = tmp[i];

            _aoeCount = 0;
            for (var i = 0; i < 4; i++)
            {
                _aoes[_aoeCount++] = new AoeItem
                {
                    IsDonut = _storedDonut[i],
                    OriginXZ = actor.PosXZ,
                    EndSec = nowSec + 14.4f + (i * 2.8f),
                    Id = (_storedDonut[i] ? AidAetherblightDonut : AidAetherblightCircle) ^ (_nextSeq++ * 2654435761u)
                };
            }
            _rotated = true;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_show || _aoeCount == 0)
                return;

            ref readonly var first = ref _aoes[0];
            var startSec = MathF.Max(world.NowSec, first.EndSec - 0.35f);
            var spec = first.IsDonut
                ? HazardSpec.Donut(first.OriginXZ, 16f, 60f, startSec, first.EndSec, id: first.Id)
                : HazardSpec.Circle(first.OriginXZ, 20f, startSec, first.EndSec, id: first.Id);
            sink.SubmitHazard(in spec);

            if (_aoeCount > 1 && _aoes[1].IsDonut)
            {
                var stayNear = new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = _aoes[1].OriginXZ,
                    RadiusYalms = 15f,
                    Weight = 2f,
                    StartSec = world.NowSec,
                    EndSec = first.EndSec,
                    IsMandatory = false
                };
                sink.SubmitGoal(in stayNear);
            }
        }
    }

    private sealed class ColdGripExistentialDreadComponent : EncounterComponent
    {
        private const uint AidColdGripVisual1 = 44524u;
        private const uint AidColdGripVisual2 = 44525u;
        private const uint AidColdGrip = 44611u;
        private const uint AidExistentialDread = 44526u;
        private const int MaxAoes = 4;

        private struct RectAoe
        {
            public Vector2 OriginXZ;
            public float FacingRad;
            public float HalfWidth;
            public float EndSec;
            public uint Id;
        }

        private readonly RectAoe[] _aoes = new RectAoe[MaxAoes];
        private int _count;
        private float _offset;
        private uint _nextSeq = 1u;

        public ColdGripExistentialDreadComponent(EncounterModule module) : base(module) { }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            _count = 0;
            _offset = 0f;
            _nextSeq = 1u;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidColdGrip);
            sink.RegisterOwnedActionId(AidExistentialDread);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidColdGrip && _count < MaxAoes)
            {
                var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6f;
                _aoes[_count++] = new RectAoe
                {
                    OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                    FacingRad = cast.RotationRad,
                    HalfWidth = 6f,
                    EndSec = endSec,
                    Id = AidColdGrip ^ (_nextSeq++ * 2654435761u)
                };
                if (_offset != 0f)
                    TryAddLastAoe(cast.RotationRad, endSec + 1.6f);
            }
            else if (cast.ActionId == AidColdGripVisual1)
            {
                _offset = 6f;
                var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6f;
                TryAddLastAoe(cast.RotationRad, endSec + 2.6f);
            }
            else if (cast.ActionId == AidColdGripVisual2)
            {
                _offset = -6f;
                var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6f;
                TryAddLastAoe(cast.RotationRad, endSec + 2.6f);
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidColdGrip && cast.ActionId != AidExistentialDread)
                return;

            if (_count == 0)
                return;

            var prevCount = _count;
            var rem = _count - 1;
            if (rem > 0)
                Array.Copy(_aoes, 1, _aoes, 0, rem);
            _count--;

            if (prevCount == 2 && _count == 1)
            {
                _aoes[0].OriginXZ = new Vector2(100f + _offset, 85f);
                _offset = 0f;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _count; i++)
            {
                ref readonly var a = ref _aoes[i];
                var startSec = MathF.Max(world.NowSec, a.EndSec - 0.35f);
                var spec = HazardSpec.Rect(a.OriginXZ, a.FacingRad, 30f, a.HalfWidth, startSec, a.EndSec, id: a.Id);
                sink.SubmitHazard(in spec);
            }
        }

        private void TryAddLastAoe(float rotationRad, float endSec)
        {
            if (_count != 2 || _count >= MaxAoes)
                return;

            _aoes[_count++] = new RectAoe
            {
                OriginXZ = new Vector2(100f + _offset + (_offset > 0f ? 1f : -1f), 85f),
                FacingRad = rotationRad,
                HalfWidth = 12f,
                EndSec = endSec,
                Id = AidExistentialDread ^ (_nextSeq++ * 2654435761u)
            };
        }
    }

    private sealed class MementoMoriComponent : EncounterComponent
    {
        private const uint AidMementoMori = 44532u;
        private bool _active;
        private Vector2 _originXZ;
        private float _facingRad;
        private float _endSec;

        public MementoMoriComponent(EncounterModule module) : base(module) { }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset() => _active = false;

        public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(AidMementoMori);

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidMementoMori)
            {
                _active = true;
                _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _facingRad = cast.RotationRad;
                _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
            }
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            if (mapEffect.Index != 0x18)
                return;

            if (mapEffect.State == 0x00020001u)
            {
                Module.SetArenaModifier(12, 20, ArenaModifierOp.ReplaceOuter, SplitArena);
                _active = false;
            }
            else if (mapEffect.State == 0x00080004u)
            {
                Module.ClearArenaModifier(12);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;

            var startSec = MathF.Max(world.NowSec, _endSec - 0.35f);
            var spec = HazardSpec.Rect(_originXZ, _facingRad, 37f, 6f, startSec, _endSec, id: AidMementoMori);
            sink.SubmitHazard(in spec);
        }
    }

    private sealed class FearOfDeathAoeComponent : EncounterComponent
    {
        private const uint OidIcyHands1 = 0x4903u;
        private const uint AidFearOfDeath = 44521u;
        private const uint AidFearOfDeathAoe1 = 44522u;
        private const int MaxAoes = 16;

        private struct CircleAoe
        {
            public Vector2 OriginXZ;
            public float EndSec;
            public uint Id;
        }

        private readonly CircleAoe[] _aoes = new CircleAoe[MaxAoes];
        private int _count;
        private bool _tracking;
        private bool _scanExisting;
        private float _scanEndSec;
        private uint _nextSeq = 1u;

        public FearOfDeathAoeComponent(EncounterModule module) : base(module) { }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            _count = 0;
            _tracking = false;
            _scanExisting = false;
            _nextSeq = 1u;
        }

        public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(AidFearOfDeathAoe1);

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (_tracking && actor.DataId == OidIcyHands1 && _count < MaxAoes)
            {
                _aoes[_count++] = new CircleAoe
                {
                    OriginXZ = actor.PosXZ,
                    EndSec = nowSec + 8f,
                    Id = AidFearOfDeathAoe1 ^ (_nextSeq++ * 2654435761u)
                };
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidFearOfDeath)
            {
                _tracking = true;
                _scanExisting = true;
                _scanEndSec = nowSec + 8f;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidFearOfDeathAoe1)
            {
                _count = 0;
                _tracking = false;
                _scanExisting = false;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (!_scanExisting)
                return;

            _scanExisting = false;
            for (var i = 0; i < world.Actors.Length && _count < MaxAoes; i++)
            {
                ref readonly var actor = ref world.Actors[i];
                if (actor.DataId != OidIcyHands1)
                    continue;
                _aoes[_count++] = new CircleAoe
                {
                    OriginXZ = actor.PosXZ,
                    EndSec = _scanEndSec,
                    Id = AidFearOfDeathAoe1 ^ (_nextSeq++ * 2654435761u)
                };
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _count; i++)
            {
                ref readonly var a = ref _aoes[i];
                var startSec = MathF.Max(world.NowSec, a.EndSec - 0.35f);
                var spec = HazardSpec.Circle(a.OriginXZ, 3f, startSec, a.EndSec, id: a.Id);
                sink.SubmitHazard(in spec);
            }
        }
    }

    private sealed class ChokingGraspComponent : EncounterComponent
    {
        private const uint OidIcyHands1 = 0x4903u;
        private const uint AidFearOfDeath = 44521u;
        private const uint AidMementoMori = 44532u;
        private const uint AidChokingGrasp = 44523u;
        private const int MaxAoes = 16;

        private struct RectAoe
        {
            public Vector2 OriginXZ;
            public float FacingRad;
            public float EndSec;
            public uint Id;
        }

        private readonly RectAoe[] _aoes = new RectAoe[MaxAoes];
        private int _count;
        private bool _fearOfDeath;
        private bool _mementoMori;
        private bool _scanExisting;
        private float _scanEndSec;
        private uint _nextSeq = 1u;

        public ChokingGraspComponent(EncounterModule module) : base(module) { }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            _count = 0;
            _fearOfDeath = false;
            _mementoMori = false;
            _scanExisting = false;
            _nextSeq = 1u;
        }

        public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(AidChokingGrasp);

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if ((_fearOfDeath || _mementoMori) && actor.DataId == OidIcyHands1 && _count < MaxAoes)
            {
                _aoes[_count++] = new RectAoe
                {
                    OriginXZ = actor.PosXZ,
                    FacingRad = actor.FacingRad,
                    EndSec = nowSec + (_fearOfDeath ? 13.7f : 11.1f),
                    Id = AidChokingGrasp ^ (_nextSeq++ * 2654435761u)
                };
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidFearOfDeath)
            {
                _fearOfDeath = true;
                _scanExisting = true;
                _scanEndSec = nowSec + 13.7f;
            }
            else if (cast.ActionId == AidMementoMori)
            {
                _mementoMori = true;
                _scanExisting = true;
                _scanEndSec = nowSec + 11.1f;
            }
            else if (cast.ActionId == AidChokingGrasp && caster.DataId != OidIcyHands1 && _count < MaxAoes)
            {
                _aoes[_count++] = new RectAoe
                {
                    OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                    FacingRad = cast.RotationRad,
                    EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 3f,
                    Id = AidChokingGrasp ^ (_nextSeq++ * 2654435761u)
                };
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidChokingGrasp)
                return;

            if (caster.DataId == OidIcyHands1)
            {
                _count = 0;
                _fearOfDeath = false;
                _mementoMori = false;
                _scanExisting = false;
            }
            else if (_count != 0)
            {
                var rem = _count - 1;
                if (rem > 0)
                    Array.Copy(_aoes, 1, _aoes, 0, rem);
                _count--;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (!_scanExisting)
                return;

            _scanExisting = false;
            for (var i = 0; i < world.Actors.Length && _count < MaxAoes; i++)
            {
                ref readonly var actor = ref world.Actors[i];
                if (actor.DataId != OidIcyHands1)
                    continue;
                _aoes[_count++] = new RectAoe
                {
                    OriginXZ = actor.PosXZ,
                    FacingRad = actor.FacingRad,
                    EndSec = _scanEndSec,
                    Id = AidChokingGrasp ^ (_nextSeq++ * 2654435761u)
                };
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _count; i++)
            {
                ref readonly var a = ref _aoes[i];
                var startSec = MathF.Max(world.NowSec, a.EndSec - 0.35f);
                var spec = HazardSpec.Rect(a.OriginXZ, a.FacingRad, 24f, 3f, startSec, a.EndSec, id: a.Id);
                sink.SubmitHazard(in spec);
            }
        }
    }

    private sealed class PrisonsComponent : EncounterComponent
    {
        private static readonly Vector2[] PrisonPositions =
        [
            new(100f, -100f), new(300f, -100f), new(300f, 100f), new(300f, 300f),
            new(100f, 300f), new(-100f, 300f), new(-100f, 100f), new(-100f, -100f)
        ];

        private byte _activeTeleporterMask;

        public PrisonsComponent(EncounterModule module) : base(module) { }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset() => _activeTeleporterMask = 0;

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            if (mapEffect.Index > 7)
                return;

            var bit = (byte)(1 << mapEffect.Index);
            if (mapEffect.State == 0x00020001u)
                _activeTeleporterMask |= bit;
            else if (mapEffect.State == 0x00080004u)
                _activeTeleporterMask &= (byte)~bit;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (world.Player.PositionYalms.Y >= -100f)
                return;

            var playerPos = world.Player.PosXZ;
            for (var i = 0; i < 8; i++)
            {
                var pos = PrisonPositions[i];
                if (MathF.Abs(playerPos.X - pos.X) > 50f || MathF.Abs(playerPos.Y - pos.Y) > 50f)
                    continue;

                // Provide bounding rect covering the 4-chamber prison complex.
                sink.SetArenaBounds(ArenaBoundsSpec.Rect(new Vector2(pos.X + 6f, pos.Y - 8f), 20f, 20f));

                if ((_activeTeleporterMask & (1 << i)) == 0)
                    return;

                // Guide through the 3 teleporter pads to the exit portal at pos + (20, 0).
                var p1 = new Vector2(pos.X, pos.Y - 7.4f);
                var p2 = new Vector2(pos.X - 2.5f, pos.Y - 20f);
                var p3 = new Vector2(pos.X + 15f, pos.Y - 11.5f);
                var exit = new Vector2(pos.X + 20f, pos.Y);

                Vector2 nextGoal;
                if (playerPos.X > pos.X + 10f && playerPos.Y > pos.Y - 8f)
                    nextGoal = exit;
                else if (playerPos.X > pos.X + 6f)
                    nextGoal = p3;
                else if (playerPos.Y < pos.Y - 14f)
                    nextGoal = p2;
                else
                    nextGoal = p1;

                var goal = new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = nextGoal,
                    RadiusYalms = 1.5f,
                    Weight = 9f,
                    StartSec = world.NowSec,
                    EndSec = world.NowSec + 5f,
                    IsMandatory = true
                };
                sink.SubmitGoal(in goal);
                sink.SubmitRadarMarker(new RadarMarkerSpec { Id = 4455001u, Kind = RadarMarkerKind.Waypoint, PosXZ = p1, RadiusYalms = 2f, Label = "tp1" });
                sink.SubmitRadarMarker(new RadarMarkerSpec { Id = 4455002u, Kind = RadarMarkerKind.Waypoint, PosXZ = p2, RadiusYalms = 2f, Label = "tp2" });
                sink.SubmitRadarMarker(new RadarMarkerSpec { Id = 4455003u, Kind = RadarMarkerKind.Waypoint, PosXZ = p3, RadiusYalms = 2f, Label = "tp3" });
                sink.SubmitRadarMarker(new RadarMarkerSpec { Id = 4455004u, Kind = RadarMarkerKind.CircleRing, PosXZ = exit, RadiusYalms = 1.5f, Label = "exit" });
                return;
            }
        }
    }
}
