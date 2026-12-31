using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.DO3d11142;

/// <summary>
/// Generated from BossModReborn CFC 238 for duty 'd_o3d1_1142' (Territory 1142).
/// </summary>
public sealed class DO3d11142EncounterScript : MultiBossEncounterScript
{
    public const string Key = "d_o3d1_1142";
    public const uint MapTerritoryId = 1142u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public DO3d11142EncounterScript()
    {
        RegisterBoss(new D011LugatModule(), [0x1AFBu]);
        RegisterBoss(new DO12TheGovernorModule(), [0x1AFCu]);
        RegisterBoss(new D013LoreleiModule(), [0x1AFEu]);
    }

    private sealed class D011LugatModule : EncounterModule
    {
        public D011LugatModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-2.7f, -217f), 21.55f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Stormblood/Dungeon/D01SirensongSea/D011Lugat.cs
            ActivatePersistentComponent(new SimpleAoeComponent(this, 8026u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 8027u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 8022u, HazardShape.Cone, 24.5f, 1.571f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5f));
            ActivatePersistentComponent(new StackWithIconComponent(this, 62u, 8023u, 5f, durationSec: 5f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 8024u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 8025u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }
    }

    private sealed class DO12TheGovernorModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenter = new(-8f, 79f);

        public DO12TheGovernorModule()
            : base(ArenaBoundsSpec.Circle(ArenaCenter, 19.25f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Stormblood/Dungeon/D01SirensongSea/D012TheGovernor.cs
            ActivatePersistentComponent(new EnterNightPullComponent(this));
            ActivatePersistentComponent(new ShadowFlowComponent(this, ArenaCenter));
            ActivatePersistentComponent(new TetherComponent(this, 61u, TetherMechanicKind.StretchTether, distanceYalms: 16f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 8028u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        /// <summary>Emits Enter Night pull-in hint/override for icon 22 target until tether 61 breaks.</summary>
        private sealed class EnterNightPullComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint IconId = 22u;
            private const uint TetherId = 61u;
            private ulong _sourceId;
            private ulong _targetId;
            private float _endSec;

            public override void Reset()
            {
                _sourceId = 0UL;
                _targetId = 0UL;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedHeadmarkerId(IconId);
                sink.RegisterOwnedTetherId(TetherId);
            }

            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
            {
                if (iconId == IconId && targetEntityId != 0UL)
                {
                    _targetId = targetEntityId;
                    _endSec = nowSec + 3f;
                }
            }

            public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if (tether.TetherId == TetherId && (tether.TargetEntityId == _targetId || (_targetId == 0UL && tether.TargetEntityId != 0UL)))
                    _sourceId = source.EntityId;
            }

            public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if ((tether.TetherId == 0u || tether.TetherId == TetherId)
                    && (tether.TargetEntityId == _targetId
                        || (tether.TargetEntityId == 0UL && source.EntityId != 0UL && (source.EntityId == _sourceId || source.EntityId == _targetId))))
                {
                    _sourceId = 0UL;
                    _targetId = 0UL;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_targetId != 0UL && world.NowSec > _endSec + 1f)
                {
                    _sourceId = 0UL;
                    _targetId = 0UL;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_targetId == 0UL || _targetId != world.Player.EntityId || !world.HasPrimaryBoss)
                    return;
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Knockback,
                    OriginXZ = world.PrimaryBoss.PosXZ,
                    DistanceYalms = -40f,
                    IsRadial = true,
                    ImmuneCanNegate = true,
                    StartSec = MathF.Max(world.NowSec, _endSec - 0.35f),
                    EndSec = _endSec,
                    TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8
                });
            }
        }

        /// <summary>Tracks Shadow Flow cones (6x) and resulting center + Groveller 6y circles.</summary>
        private sealed class ShadowFlowComponent(EncounterModule module, Vector2 center) : EncounterComponent(module)
        {
            private const uint ShadowFlowConeActionId = 8031u;
            private const uint ShadowFlowCircleActionId = 8034u;
            private const uint GrovellerDataId = 0x1AFDu;
            private const float ConeHalfAngle = 23f * MathF.PI / 180f;

            private readonly float[] _coneAngles = new float[6];
            private int _coneCount;
            private readonly Vector2[] _circles = new Vector2[10];
            private int _circleCount;
            private float _endSec;
            private bool _captureCircles;

            public override void Reset()
            {
                _coneCount = 0;
                _circleCount = 0;
                _captureCircles = false;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(ShadowFlowConeActionId);
                sink.RegisterOwnedActionId(ShadowFlowCircleActionId);
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != ShadowFlowConeActionId || _coneCount >= _coneAngles.Length)
                    return;
                _coneAngles[_coneCount++] = caster.FacingRad;
                _endSec = nowSec + 8f;
                if (_coneCount == 6)
                    _captureCircles = true;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_captureCircles)
                {
                    _captureCircles = false;
                    _circleCount = 0;
                    _circles[_circleCount++] = center;
                    for (var i = 0; i < world.Actors.Length && _circleCount < _circles.Length; i++)
                    {
                        ref readonly var a = ref world.Actors[i];
                        if (a.DataId == GrovellerDataId && !a.IsDead)
                            _circles[_circleCount++] = a.PosXZ;
                    }
                }

                if (_coneCount > 0 && world.NowSec > _endSec)
                {
                    _coneCount = 0;
                    _circleCount = 0;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_coneCount < 6)
                    return;
                var startSec = MathF.Max(world.NowSec, _endSec - 0.35f);
                for (var i = 0; i < _coneCount; i++)
                    sink.SubmitHazard(HazardSpec.Cone(center, _coneAngles[i], 22f, ConeHalfAngle, startSec, _endSec, id: ShadowFlowConeActionId + (uint)i, actionId: ShadowFlowConeActionId));
                for (var i = 0; i < _circleCount; i++)
                    sink.SubmitHazard(HazardSpec.Circle(_circles[i], 6f, startSec, _endSec, id: ShadowFlowCircleActionId + (uint)i, actionId: ShadowFlowCircleActionId));
            }
        }
    }

    private sealed class D013LoreleiModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenter = new(-44.5f, 465f);

        public D013LoreleiModule()
            : base(ArenaBoundsSpec.Circle(ArenaCenter, 21.554f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Stormblood/Dungeon/D01SirensongSea/D013Lorelei.cs
            ActivatePersistentComponent(new VirginTearsArenaChangeComponent(this, ArenaCenter));
            ActivatePersistentComponent(new ForcedMarchComponent(this, forwardStatusId: 1257u, backwardStatusId: 3629u, marchDistanceYalms: 12f));
            ActivatePersistentComponent(new MorbidMarchHintComponent(this, ArenaCenter));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 8040u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.5f));
            ActivatePersistentComponent(new VoidzoneComponent(this, 7f, entityDataId: 2007808u, dropActionId: 0u));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 8039u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        /// <summary>Updates arena radius on EState 0x001/0x002 and warns during Virgin Tears.</summary>
        private sealed class VirginTearsArenaChangeComponent(EncounterModule module, Vector2 center) : EncounterComponent(module)
        {
            private const uint VirginTearsActionId = 8041u;
            private bool _shrunk;
            private bool _warningActive;
            private float _warningEndSec;
            private int _castCount;

            public override void Reset()
            {
                _shrunk = false;
                _warningActive = false;
                _castCount = 0;
                Module.ClearArenaModifier(10);
            }

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(VirginTearsActionId);

            public override void OnActorEState(in EncounterActor actor, ushort state, float nowSec)
            {
                if (state == 0x001u)
                {
                    _shrunk = false;
                    Module.ClearArenaModifier(10);
                }
                else if (state == 0x002u)
                {
                    _shrunk = true;
                    _warningActive = false;
                    Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, ArenaBoundsSpec.Circle(center, 15.957f));
                }
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != VirginTearsActionId || _shrunk)
                    return;
                if (++_castCount > 3)
                {
                    _warningActive = true;
                    _warningEndSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 3f) + 0.7f;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_warningActive && world.NowSec > _warningEndSec + 0.5f)
                    _warningActive = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_shrunk)
                    sink.SetArenaBounds(ArenaBoundsSpec.Circle(center, 15.957f));
                var endSec = _warningEndSec;
                if (_warningActive && endSec > world.NowSec)
                    sink.SubmitHazard(HazardSpec.Donut(center, 15.75f, 22f, MathF.Max(world.NowSec, endSec - 0.35f), endSec, id: VirginTearsActionId, actionId: VirginTearsActionId));
            }
        }

        /// <summary>Action-driven forced march solver for Morbid Advance (8037) and Morbid Retreat (8038).</summary>
        private sealed class MorbidMarchHintComponent(EncounterModule module, Vector2 center) : EncounterComponent(module)
        {
            private const uint AdvanceActionId = 8037u;
            private const uint RetreatActionId = 8038u;
            private bool _active;
            private float _dirOffsetRad;
            private float _startSec;
            private float _endSec;

            public override void Reset() => _active = false;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AdvanceActionId);
                sink.RegisterOwnedActionId(RetreatActionId);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is not (AdvanceActionId or RetreatActionId))
                    return;
                _active = true;
                _dirOffsetRad = cast.ActionId == RetreatActionId ? MathF.PI : 0f;
                _startSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f) + 1f;
                _endSec = _startSec + 3f;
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
                var optimalFacing = ForcedMarch.SolveOptimalFacingRad(in world, _dirOffsetRad, 18f);
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.ForcedMarch,
                    OriginXZ = world.Player.PosXZ,
                    DirectionRad = optimalFacing,
                    DistanceYalms = 18f,
                    StartSec = _startSec,
                    EndSec = _endSec,
                    TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8
                });
                sink.SubmitHazard(HazardSpec.Circle(center, 3f, world.NowSec, _endSec, id: AdvanceActionId, dangerWeight: 0.7f, actionId: AdvanceActionId));
            }
        }
    }
}
