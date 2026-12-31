using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D16greatGubalLibraryHard;

/// <summary>
/// Generated from BossModReborn CFC 196 for duty 'd16great_gubal_library_hard' (Territory 578).
/// </summary>
public sealed class D16greatGubalLibraryHardEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d16great_gubal_library_hard";
    public const uint MapTerritoryId = 578u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D16greatGubalLibraryHardEncounterScript()
    {
        RegisterBoss(new D161DemonOfTheTomeModule(), [0x1767u]);
        RegisterBoss(new D162LiquidFlameModule(), [0x176Bu]);
        RegisterBoss(new D163StrixModule(), [0x176Eu]);
    }

    private sealed class D161DemonOfTheTomeModule : EncounterModule
    {
        public D161DemonOfTheTomeModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(0f, 0f), 19.6f, 9.5f, 0f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Heavensward/Dungeon/D16GreatGubalLibraryHard/D161DemonOfTheTome.cs
            ActivatePersistentComponent(new IssueTopPushComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 6466u, HazardShape.Rect, 20.5f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 6465u, HazardShape.Rect, 2.5f, 5f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 6464u, HazardShape.Rect, 18.5f, 10f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 6463u, HazardShape.Rect, 3.5f, 10f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 6461u, HazardShape.Rect, 21.5f, 7f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 4f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 6459u, HazardShape.Circle, 7.7f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3f));
        }

        /// <summary>Sideways push following IssueTop (6461) and extended forbidden rects over IssueMiddle (6463).</summary>
        private sealed class IssueTopPushComponent : EncounterComponent
        {
            private const uint AidIssueTop = 6461u;
            private const uint AidIssueTopPush = 6462u;
            private const uint AidIssueMiddle = 6463u;
            private const int MaxMiddleCasts = 8;

            private struct MiddleCast
            {
                public ulong CasterId;
                public Vector2 OriginXZ;
                public float FacingRad;
                public float EndSec;
            }

            private readonly MiddleCast[] _middle = new MiddleCast[MaxMiddleCasts];
            private int _middleCount;
            private bool _active;
            private float _activationSec;

            public IssueTopPushComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _active = false;
                _activationSec = 0f;
                Array.Clear(_middle, 0, _middleCount);
                _middleCount = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidIssueTopPush);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidIssueTop)
                {
                    var castEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f;
                    _active = true;
                    _activationSec = castEnd + 0.6f;
                }
                else if (cast.ActionId == AidIssueMiddle && _middleCount < MaxMiddleCasts)
                {
                    _middle[_middleCount++] = new MiddleCast
                    {
                        CasterId = caster.EntityId,
                        OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                        FacingRad = cast.RotationRad,
                        EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 3f
                    };
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidIssueMiddle)
                    return;
                for (var i = _middleCount - 1; i >= 0; i--)
                {
                    if (_middle[i].CasterId == caster.EntityId)
                        RemoveMiddleAt(i);
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidIssueTopPush)
                    _active = false;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _activationSec + 1.0f)
                    _active = false;
                for (var i = _middleCount - 1; i >= 0; i--)
                {
                    if (world.NowSec > _middle[i].EndSec + 0.5f)
                        RemoveMiddleAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;

                var startSec = MathF.Max(world.NowSec, _activationSec - 0.35f);
                var centerX = world.Arena.Shape != ArenaShape.Unbounded ? world.Arena.CenterXZ.X : 0f;
                var dirRad = world.Player.PosXZ.X < centerX ? -MathF.PI * 0.5f : MathF.PI * 0.5f;
                var mask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8;

                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Knockback,
                    OriginXZ = world.Player.PosXZ,
                    DirectionRad = dirRad,
                    DistanceYalms = 5f,
                    StartSec = startSec,
                    EndSec = _activationSec,
                    IsRadial = false,
                    ImmuneCanNegate = true,
                    TargetPartyMask = mask
                });

                for (var i = 0; i < _middleCount; i++)
                {
                    ref readonly var m = ref _middle[i];
                    sink.SubmitHazard(HazardSpec.Rect(
                        m.OriginXZ,
                        m.FacingRad,
                        lengthYalms: 8.5f,
                        halfWidthYalms: 10f,
                        startSec: startSec,
                        endSec: _activationSec,
                        backLengthYalms: 0f,
                        certainty: HazardCertainty.DeterministicStatic,
                        ownerEntityId: m.CasterId,
                        id: AidIssueTopPush ^ unchecked((uint)m.CasterId),
                        dangerWeight: 3f, actionId: AidIssueTopPush) with { KnockbackDependent = true });
                }
            }

            private void RemoveMiddleAt(int idx)
            {
                var rem = _middleCount - idx - 1;
                if (rem > 0)
                    Array.Copy(_middle, idx + 1, _middle, idx, rem);
                _middle[--_middleCount] = default;
            }
        }
    }

    private sealed class D162LiquidFlameModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenterXZ = new(177.79f, 27.12f);
        private static readonly ArenaCutout[] DoorwayCutouts =
        [
            ArenaCutout.Rect(new Vector2(177.79f, 2.34f), 8f, 1f),
            ArenaCutout.Rect(new Vector2(177.79f, 51.88f), 8f, 1f),
        ];

        private static ArenaBoundsSpec BuildArena() =>
            ArenaBoundsSpec.CustomMultiDiff(ArenaCenterXZ, 24.35f, 0f, DoorwayCutouts);

        public D162LiquidFlameModule()
            : base(BuildArena())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Heavensward/Dungeon/D16GreatGubalLibraryHard/D162LiquidFlame.cs
            ActivatePersistentComponent(new FerrofluidComponent(this));
            ActivatePersistentComponent(new VortexFireComponent(this));
            ActivatePersistentComponent(new SloshBaitComponent(this));
            ActivatePersistentComponent(new SealOfNightAndDayComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 6504u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new CleaveComponent(this, 6472u, HazardShape.Cone, 13f, 0.524f, activeOnlyDuringCast: false, enemyOids: [0x176Bu]));
            ActivatePersistentComponent(new CleaveComponent(this, 6468u, HazardShape.Cone, 11f, 0.524f, activeOnlyDuringCast: false, enemyOids: [0x176Bu]));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 6469u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        /// <summary>Magnetic push/pull knockback based on Positive (698) and Negative (699) charges.</summary>
        private sealed class FerrofluidComponent : EncounterComponent
        {
            private const uint AidFerrofluid = 6475u;
            private const uint AidMagnetism = 6476u;
            private const uint AidRepel = 6477u;
            private const uint SidPositive = 698u;
            private const uint SidNegative = 699u;
            private const uint IconChargeA = 48u;
            private const uint IconChargeB = 49u;
            private const uint TetherFerrofluid = 28u;

            private bool _active;
            private float _activationSec;

            public FerrofluidComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _active = false;
                _activationSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidFerrofluid);
                sink.RegisterOwnedActionId(AidMagnetism);
                sink.RegisterOwnedActionId(AidRepel);
                sink.RegisterOwnedHeadmarkerId(IconChargeA);
                sink.RegisterOwnedHeadmarkerId(IconChargeB);
                sink.RegisterOwnedTetherId(TetherFerrofluid);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidFerrofluid)
                    return;
                var castEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6f;
                _active = true;
                _activationSec = castEnd + 0.8f;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is AidMagnetism or AidRepel)
                    _active = false;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _activationSec + 1.5f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active || !world.HasPrimaryBoss)
                    return;

                var bc = Charge(in world, world.PrimaryBoss.EntityId);
                var pc = Charge(in world, world.Player.EntityId);
                if (bc == 0 || pc == 0)
                    return;

                var startSec = MathF.Max(world.NowSec, _activationSec - 0.35f);
                var bossPos = world.PrimaryBoss.PosXZ;
                var same = bc == pc;
                var mask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8;

                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Knockback,
                    OriginXZ = bossPos,
                    DistanceYalms = same ? 10f : -10f,
                    StartSec = startSec,
                    EndSec = _activationSec,
                    IsRadial = true,
                    ImmuneCanNegate = true,
                    TargetPartyMask = mask
                });

                if (same)
                {
                    // Repel: stay close to boss so push lands inside safe ring (4y..18y).
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = bossPos,
                        RadiusYalms = 7.0f,
                        TargetPartyMask = mask,
                        Weight = 6f,
                        StartSec = startSec,
                        EndSec = _activationSec,
                        IsMandatory = true,
                        KnockbackDependent = true
                    });
                }
                else
                {
                    // Magnetism: stay outside 14.5y of boss so pull avoids center fire circle (4y).
                    sink.SubmitHazard(HazardSpec.Circle(
                        bossPos, 14.5f, startSec, _activationSec,
                        HazardCertainty.DeterministicStatic, world.PrimaryBoss.EntityId, AidMagnetism, dangerWeight: 3f, actionId: AidMagnetism) with { KnockbackDependent = true });
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.StayOutside,
                        TargetXZ = bossPos,
                        RadiusYalms = 14.5f,
                        TargetPartyMask = mask,
                        Weight = 5f,
                        StartSec = startSec,
                        EndSec = _activationSec,
                        IsMandatory = true,
                        KnockbackDependent = true
                    });
                }
            }

            private static int Charge(in EncounterWorldView world, ulong entityId)
            {
                if (world.HasStatus(entityId, SidPositive))
                    return 1;
                if (world.HasStatus(entityId, SidNegative))
                    return -1;
                return 0;
            }
        }

        /// <summary>Persistent fire center circle (4y) and outer ring donut (18y..25y) hazards.</summary>
        private sealed class VortexFireComponent : EncounterComponent
        {
            private const uint OidFireRing = 0x1EA1D5u;
            private const uint OidFireCenter = 0x1EA1FAu;

            public VortexFireComponent(EncounterModule module) : base(module) { }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var startSec = world.NowSec;
                var endSec = startSec + 1.0f;
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var a = ref world.Actors[i];
                    if (a.EventState == 7)
                        continue;

                    if (a.DataId == OidFireCenter)
                    {
                        sink.SubmitHazard(HazardSpec.Circle(
                            a.PosXZ, 4f, startSec, endSec,
                            HazardCertainty.DeterministicStatic, a.EntityId, OidFireCenter ^ unchecked((uint)a.EntityId), dangerWeight: 2f));
                    }
                    else if (a.DataId == OidFireRing)
                    {
                        sink.SubmitHazard(HazardSpec.Donut(
                            a.PosXZ, 18f, 25f, startSec, endSec,
                            HazardCertainty.DeterministicStatic, a.EntityId, OidFireRing ^ unchecked((uint)a.EntityId), dangerWeight: 2f));
                    }
                }
            }
        }

        /// <summary>Slosh (6471, Tether 57) charge bait: line hazard for allies, 18y stay-outside zone for the target.</summary>
        private sealed class SloshBaitComponent : EncounterComponent
        {
            private const uint AidSlosh = 6471u;
            private const uint TetherSlosh = 57u;
            private bool _active;
            private ulong _sourceId;
            private ulong _targetId;
            private float _startSec;
            private float _endSec;

            public SloshBaitComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _active = false;
                _sourceId = 0UL;
                _targetId = 0UL;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidSlosh);
                sink.RegisterOwnedTetherId(TetherSlosh);
            }

            public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if (tether.TetherId != TetherSlosh || tether.TargetEntityId == 0UL)
                    return;
                _active = true;
                _sourceId = source.EntityId;
                _targetId = tether.TargetEntityId;
                _startSec = nowSec;
                _endSec = nowSec + 5.6f;
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidSlosh)
                    return;
                _active = true;
                _sourceId = caster.EntityId;
                _targetId = cast.TargetEntityId != 0UL ? cast.TargetEntityId : caster.CastTargetId;
                _startSec = nowSec;
                _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidSlosh && caster.EntityId == _sourceId)
                    _active = false;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec + 0.25f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active || _targetId == 0UL || !world.TryFindActor(_sourceId, out var src))
                    return;

                if (_targetId == world.Player.EntityId)
                {
                    var mask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8;
                    sink.SubmitHazard(HazardSpec.Circle(
                        src.PosXZ, 18f, _startSec, _endSec,
                        HazardCertainty.DeterministicStatic, _sourceId, AidSlosh, dangerWeight: 3f, actionId: AidSlosh));
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.StayOutside,
                        TargetXZ = src.PosXZ,
                        RadiusYalms = 18f,
                        TargetPartyMask = mask,
                        Weight = 5f,
                        StartSec = _startSec,
                        EndSec = _endSec,
                        IsMandatory = true
                    });
                    return;
                }

                if (!world.TryFindActor(_targetId, out var target) || target.IsDead)
                    return;

                var facing = MechanicsMath.FacingBetween(src.PosXZ, target.PosXZ);
                sink.SubmitHazard(HazardSpec.Rect(
                    src.PosXZ, facing,
                    lengthYalms: 20f, halfWidthYalms: 2f,
                    startSec: _startSec, endSec: _endSec,
                    backLengthYalms: 0f,
                    certainty: HazardCertainty.AllyOwnedDynamic,
                    ownerEntityId: _sourceId, id: AidSlosh ^ unchecked((uint)_targetId), dangerWeight: 2f, actionId: AidSlosh));
            }
        }

        /// <summary>Sun/Moon seal matching floor tiles triggered by EAnim on Floor (0x1EA1D6).</summary>
        private sealed class SealOfNightAndDayComponent : EncounterComponent
        {
            private const uint OidFloor = 0x1EA1D6u;
            private const uint AidSeal = 6473u;
            private const uint SidSunseal = 1135u;
            private const uint SidMoonseal = 1136u;
            private const float SpotRadius = 2.5f;

            private static readonly Vector2 Nw = new(167.18f, 16.51f);
            private static readonly Vector2 Se = new(188.40f, 37.73f);
            private static readonly Vector2 Ne = new(188.40f, 16.51f);
            private static readonly Vector2 Sw = new(167.18f, 37.73f);

            private byte _mode;
            private float _activationSec;

            public SealOfNightAndDayComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _mode = 0;
                _activationSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(AidSeal);

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidSeal)
                    _activationSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 6f) + 1.1f;
            }

            public override void OnActorEAnim(in EncounterActor actor, ushort param1, ushort param2, float nowSec)
            {
                if (actor.DataId != OidFloor)
                    return;

                var state = ((uint)param1 << 16) | param2;
                switch (state)
                {
                    case 0x00040008u:
                        _mode = 1;
                        break;
                    case 0x00200040u:
                        _mode = 2;
                        break;
                    case 0x01000200u:
                        _mode = 3;
                        break;
                    default:
                        _mode = 0;
                        _activationSec = 0f;
                        break;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_mode == 0)
                    return;

                bool isSun;
                if (world.HasStatus(world.Player.EntityId, SidSunseal))
                    isSun = true;
                else if (world.HasStatus(world.Player.EntityId, SidMoonseal))
                    isSun = false;
                else
                    return;

                var playerPos = world.Player.PosXZ;
                Vector2 best;
                if (_mode == 1)
                {
                    var a = isSun ? Se : Ne;
                    var b = isSun ? Nw : Sw;
                    best = Vector2.DistanceSquared(playerPos, a) <= Vector2.DistanceSquared(playerPos, b) ? a : b;
                }
                else if (_mode == 2)
                {
                    best = isSun ? Nw : Ne;
                }
                else
                {
                    best = isSun ? Se : Sw;
                }

                var mask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8;
                var endSec = _activationSec > world.NowSec ? _activationSec : world.NowSec + 5f;
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.SoakDisk,
                    TargetXZ = best,
                    RadiusYalms = SpotRadius - 0.5f,
                    TargetPartyMask = mask,
                    Weight = 8f,
                    StartSec = world.NowSec,
                    EndSec = endSec,
                    IsMandatory = true
                });
            }
        }
    }

    private sealed class D163StrixModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenterXZ = new(364f, -154f);

        public D163StrixModule()
            : base(ArenaBoundsSpec.Circle(ArenaCenterXZ, 24.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Heavensward/Dungeon/D16GreatGubalLibraryHard/D163Strix.cs
            ActivatePersistentComponent(new EclipticMeteorComponent(this));
            ActivatePersistentComponent(new TornadosSpreadComponent(this));
            ActivatePersistentComponent(new WaterCirclesComponent(this));
            ActivatePersistentComponent(new PropertyCirclesComponent(this, 0x1EA1E2u, 67u, 6487u, 6488u, 5f));
            ActivatePersistentComponent(new PropertyCirclesComponent(this, 0x1E9582u, 12u, 6486u, 6486u, 6f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 6505u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 6494u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 6480u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 6479u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SpreadFromIconComponent(this, 24u, 3f, durationSec: 7f, clearActionId: 6491u));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 6485u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 6489u, StatusId = 0u, Severity = 3, HintCode = "imps_transform" },
            ]));
        }

        /// <summary>Radial LoS shelter behind Meteor (0x1770) actors during EclipticMeteor (6493/6492).</summary>
        private sealed class EclipticMeteorComponent : EncounterComponent
        {
            private const uint OidMeteor = 0x1770u;
            private const uint AidEclipticMeteor = 6492u;
            private const uint AidEclipticMeteorVisual = 6493u;

            private bool _active;
            private ulong _casterId;
            private float _endSec;

            public EclipticMeteorComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _active = false;
                _casterId = 0UL;
                _endSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidEclipticMeteor);
                sink.RegisterOwnedActionId(AidEclipticMeteorVisual);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidEclipticMeteorVisual)
                    return;
                _active = true;
                _casterId = caster.EntityId;
                _endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 24f) + 1.0f;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidEclipticMeteor)
                    _active = false;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec + 1.0f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var endSec = _endSec;
                if (endSec <= world.NowSec || !_active)
                    return;

                var blockers = default(LineOfSightBlockerBuffer16);
                byte count = 0;
                for (var i = 0; i < world.Actors.Length && count < LineOfSightShelterSpec.MaxBlockers; i++)
                {
                    ref readonly var a = ref world.Actors[i];
                    if (a.DataId != OidMeteor || a.IsDead)
                        continue;
                    blockers[count++] = new LineOfSightBlocker(a.PosXZ, a.HitboxRadius > 0.1f ? a.HitboxRadius : 2.4f);
                }

                if (count == 0)
                    return;

                var spec = new LineOfSightShelterSpec
                {
                    Id = AidEclipticMeteor,
                    Mode = LineOfSightMode.Radial,
                    OriginXZ = ArenaCenterXZ,
                    MaxRangeYalms = 100f,
                    StartSec = MathF.Max(world.NowSec, endSec - 0.5f),
                    EndSec = endSec,
                    SafeInsideHitbox = false,
                    BlockersImpassable = true,
                    DangerWeight = 6f,
                    OwnerEntityId = _casterId,
                    TargetPartyMask = PartyBitMask.All8,
                    Blockers = blockers,
                    BlockerCount = count
                };
                sink.SubmitLineOfSightShelter(in spec);
            }
        }

        /// <summary>4y party-wide spread during TornadosVisual (6487) until Tornados (6488) resolves.</summary>
        private sealed class TornadosSpreadComponent : EncounterComponent
        {
            private const uint AidTornadosVisual = 6487u;
            private const uint AidTornados = 6488u;

            private bool _active;
            private float _startSec;
            private float _endSec;

            public TornadosSpreadComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _active = false;
                _startSec = 0f;
                _endSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidTornadosVisual);
                sink.RegisterOwnedActionId(AidTornados);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidTornadosVisual)
                    return;
                _active = true;
                _startSec = nowSec;
                _endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 7f) + 0.9f;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidTornados)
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

                var selfId = world.Player.EntityId;
                for (var i = 0; i < world.Party.Length; i++)
                {
                    ref readonly var m = ref world.Party[i];
                    if (m.EntityId == 0UL || m.EntityId == selfId || m.IsDead)
                        continue;
                    sink.SubmitHazard(HazardSpec.Circle(
                        m.PosXZ, 4f, _startSec, _endSec,
                        HazardCertainty.AllyOwnedDynamic, m.EntityId,
                        AidTornados ^ unchecked((uint)m.EntityId), dangerWeight: 2f, actionId: AidTornados));
                }
            }
        }

        /// <summary>Green water circles (0x1EA1D4): soak to cleanse Imp (1134), otherwise avoid.</summary>
        private sealed class WaterCirclesComponent : EncounterComponent
        {
            private const uint OidWaterCircle = 0x1EA1D4u;
            private const uint SidImp = 1134u;
            private const float Radius = 3.5f;

            public WaterCirclesComponent(EncounterModule module) : base(module) { }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var isImp = world.HasStatus(world.Player.EntityId, SidImp);
                var playerPos = world.Player.PosXZ;
                var bestDistSq = float.MaxValue;
                var bestPos = Vector2.Zero;
                var found = false;

                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var a = ref world.Actors[i];
                    if (a.DataId != OidWaterCircle || a.EventState == 7)
                        continue;

                    if (isImp)
                    {
                        var dSq = Vector2.DistanceSquared(playerPos, a.PosXZ);
                        if (dSq < bestDistSq)
                        {
                            bestDistSq = dSq;
                            bestPos = a.PosXZ;
                            found = true;
                        }
                    }
                    else
                    {
                        sink.SubmitHazard(HazardSpec.Circle(
                            a.PosXZ, Radius, world.NowSec, world.NowSec + 1.0f,
                            HazardCertainty.DeterministicStatic, a.EntityId,
                            OidWaterCircle ^ unchecked((uint)a.EntityId), dangerWeight: 2f));
                    }
                }

                if (isImp && found)
                {
                    var mask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8;
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.SoakDisk,
                        TargetXZ = bestPos,
                        RadiusYalms = Radius - 0.5f,
                        TargetPartyMask = mask,
                        Weight = 6f,
                        StartSec = world.NowSec,
                        EndSec = world.NowSec + 5f,
                        IsMandatory = true
                    });
                }
            }
        }

        /// <summary>Guides player into nearest active Gravity/Levitation circle until the matching status is gained.</summary>
        private sealed class PropertyCirclesComponent : EncounterComponent
        {
            private readonly uint _circleDataId;
            private readonly uint _statusId;
            private readonly uint _resolveCastId;
            private readonly uint _resolveEventId;
            private readonly float _radius;

            private bool _active;
            private float _endSec;

            public PropertyCirclesComponent(
                EncounterModule module,
                uint circleDataId,
                uint statusId,
                uint resolveCastId,
                uint resolveEventId,
                float radius)
                : base(module)
            {
                _circleDataId = circleDataId;
                _statusId = statusId;
                _resolveCastId = resolveCastId;
                _resolveEventId = resolveEventId;
                _radius = radius;
            }

            public override void Reset()
            {
                _active = false;
                _endSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                if (_resolveCastId != 0u)
                    sink.RegisterOwnedActionId(_resolveCastId);
                if (_resolveEventId != 0u && _resolveEventId != _resolveCastId)
                    sink.RegisterOwnedActionId(_resolveEventId);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != _resolveCastId)
                    return;
                _active = true;
                _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 7f;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == _resolveEventId)
                    _active = false;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec + 1.0f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active || world.HasStatus(world.Player.EntityId, _statusId))
                    return;

                var playerPos = world.Player.PosXZ;
                var bestDistSq = float.MaxValue;
                var bestPos = Vector2.Zero;
                var found = false;

                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var a = ref world.Actors[i];
                    if (a.DataId != _circleDataId || a.EventState == 7)
                        continue;

                    var dSq = Vector2.DistanceSquared(playerPos, a.PosXZ);
                    if (dSq < bestDistSq)
                    {
                        bestDistSq = dSq;
                        bestPos = a.PosXZ;
                        found = true;
                    }
                }

                if (!found)
                    return;

                var mask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8;
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.SoakDisk,
                    TargetXZ = bestPos,
                    RadiusYalms = MathF.Max(1f, _radius - 0.5f),
                    TargetPartyMask = mask,
                    Weight = 8f,
                    StartSec = MathF.Max(world.NowSec, _endSec - 0.5f),
                    EndSec = _endSec,
                    IsMandatory = true
                });
            }
        }
    }
}
