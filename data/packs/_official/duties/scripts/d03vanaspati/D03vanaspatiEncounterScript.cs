using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D03vanaspati;

/// <summary>
/// Hand-verified encounter script from BossModReborn CFC 789 for duty 'd03vanaspati' (Territory 970).
/// </summary>
public sealed class D03vanaspatiEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d03vanaspati";
    public const uint MapTerritoryId = 970u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D03vanaspatiEncounterScript()
    {
        RegisterBoss(new D031SnatcherModule(), [0x33E8u]);
        RegisterBoss(new D032WreckerModule(), [0x33E9u]);
        RegisterBoss(new D033SvarbhanuModule(), [0x33EBu]);
    }

    private sealed class D031SnatcherModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenterXZ = new(-375f, 85f);
        private static readonly ArenaCutout[] DoorwayCutouts =
        [
            ArenaCutout.Rect(new Vector2(-375f, 105f), 20f, 1.2f),
            ArenaCutout.Rect(new Vector2(-375f, 61f), 20f, 2f, -30f * (MathF.PI / 180f)),
        ];

        private static ArenaBoundsSpec BuildBounds() =>
            ArenaBoundsSpec.CustomMultiDiff(ArenaCenterXZ, 19.5f * 1.00382f, 0f, DoorwayCutouts);

        public D031SnatcherModule()
            : base(BuildBounds())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Endwalker/Dungeon/D03Vanaspati/D031Snatcher.cs
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 25142u, 6f, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25138u, HazardShape.Circle, 13f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 9f));
            // LostHope (25143) applies Temporary Misdirection status (BMR watches 1422/2936/3694/3909)
            ActivatePersistentComponent(new MisdirectionComponent(this, 1422u));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25139u, HazardShape.Cone, 40f, MathF.PI * 0.5f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 8f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25140u, HazardShape.Cone, 40f, MathF.PI * 0.5f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 8f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 25141u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 25144u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Mitigation, ActionId = 25143u, StatusId = 0u, Severity = 2, HintCode = "lost_hope_misdirection" },
            ]));
        }
    }

    private sealed class D032WreckerModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenterXZ = new(-295f, -354f);
        private static readonly ArenaCutout[] StartingDoorways =
        [
            ArenaCutout.Rect(new Vector2(-295f, -328f), 20f, 2.5f),
            ArenaCutout.Rect(new Vector2(-295f, -379f), 20f, 1.32f),
        ];

        private static readonly ArenaBoundsSpec StartingArena =
            ArenaBoundsSpec.CustomMultiDiff(ArenaCenterXZ, 24.5f, 0f, StartingDoorways);
        private static readonly ArenaBoundsSpec DefaultArena =
            ArenaBoundsSpec.Circle(ArenaCenterXZ, 20f);

        public D032WreckerModule()
            : base(StartingArena)
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Endwalker/Dungeon/D03Vanaspati/D032Wrecker.cs
            ActivatePersistentComponent(new ArenaChangeComponent(this));
            ActivatePersistentComponent(new QueerBubbleAndSprayComponent(this));
            ActivatePersistentComponent(new StackWithCastComponent(this, 27851u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f, defaultDurationSec: 5f));
            ActivatePersistentComponent(new KnockbackComponent(this, 25148u, 13f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 25153u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 25154u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 25148u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 25147u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        private sealed class ArenaChangeComponent : EncounterComponent
        {
            private const uint AidMeaninglessDestruction = 25153u;

            private bool _donutActive;
            private float _startSec;
            private float _endSec;

            public ArenaChangeComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _donutActive = false;
                Module.ClearArenaModifier(10);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidMeaninglessDestruction && Module.CurrentBounds.HalfWidthOrRadius > 20f)
                {
                    _donutActive = true;
                    _startSec = nowSec;
                    _endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f) + 0.7f;
                }
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.Index == 0x06 && mapEffect.State == 0x00020001u)
                {
                    Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, DefaultArena);
                    _donutActive = false;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_donutActive)
                {
                    sink.SubmitHazard(HazardSpec.Donut(
                        ArenaCenterXZ, 20f, 30f, _startSec, _endSec,
                        HazardCertainty.DeterministicStatic, 0UL, 0x032AC001u, dangerWeight: 3f, actionId: AidMeaninglessDestruction));
                }
            }
        }

        private sealed class QueerBubbleAndSprayComponent : EncounterComponent
        {
            private const uint OidQueerBubble = 0x3731u;
            private const uint AidAetherSprayFire = 25147u;
            private const uint AidAetherSprayWater = 25148u;
            private const uint AidWithdraw = 27847u;
            private const float BubbleRadius = 2.5f;
            private const int MaxBubbles = 16;

            private struct BubbleEntry
            {
                public ulong EntityId;
                public Vector2 PosXZ;
            }

            private readonly BubbleEntry[] _bubbles = new BubbleEntry[MaxBubbles];
            private int _bubbleCount;

            private bool _fireActive;
            private float _fireStartSec;
            private float _fireEndSec;

            private bool _waterActive;
            private Vector2 _waterOriginXZ;
            private float _waterStartSec;
            private float _waterEndSec;

            public QueerBubbleAndSprayComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_bubbles, 0, _bubbleCount);
                _bubbleCount = 0;
                _fireActive = false;
                _waterActive = false;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidWithdraw);
            }

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId == OidQueerBubble)
                    UpsertBubble(actor.EntityId, actor.PosXZ);
            }

            public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId == OidQueerBubble)
                    RemoveBubble(actor.EntityId);
            }

            public override void OnActorDeath(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId == OidQueerBubble)
                    RemoveBubble(actor.EntityId);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidWithdraw)
                {
                    RemoveBubble(caster.EntityId);
                }
                else if (cast.ActionId == AidAetherSprayFire)
                {
                    _fireActive = true;
                    _fireStartSec = nowSec;
                    _fireEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 7f;
                }
                else if (cast.ActionId == AidAetherSprayWater)
                {
                    _waterActive = true;
                    _waterOriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    _waterStartSec = nowSec;
                    _waterEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 7f;
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidAetherSprayFire)
                    _fireActive = false;
                else if (cast.ActionId == AidAetherSprayWater)
                    _waterActive = false;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_fireActive && world.NowSec > _fireEndSec + 0.25f)
                    _fireActive = false;
                if (_waterActive && world.NowSec > _waterEndSec + 0.25f)
                    _waterActive = false;

                // Keep bubble positions synced and remove dead ones
                for (var i = _bubbleCount - 1; i >= 0; i--)
                {
                    if (world.TryFindActor(_bubbles[i].EntityId, out var b))
                    {
                        if (b.IsDead)
                            RemoveBubbleAt(i);
                        else
                            _bubbles[i].PosXZ = b.PosXZ;
                    }
                    else
                    {
                        RemoveBubbleAt(i);
                    }
                }

                // Discover bubbles already present when module initializes
                var actors = world.Actors;
                for (var i = 0; i < actors.Length; i++)
                {
                    ref readonly var a = ref actors[i];
                    if (a.DataId == OidQueerBubble && !a.IsDead)
                        UpsertBubble(a.EntityId, a.PosXZ);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_bubbleCount == 0)
                    return;

                if (_fireActive)
                {
                    // Enter the nearest live QueerBubble to survive AetherSprayFire
                    var playerPos = world.Player.PosXZ;
                    var bestIdx = 0;
                    var bestDistSq = Vector2.DistanceSquared(playerPos, _bubbles[0].PosXZ);
                    for (var i = 1; i < _bubbleCount; i++)
                    {
                        var dSq = Vector2.DistanceSquared(playerPos, _bubbles[i].PosXZ);
                        if (dSq < bestDistSq)
                        {
                            bestDistSq = dSq;
                            bestIdx = i;
                        }
                    }

                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.SoakDisk,
                        TargetXZ = _bubbles[bestIdx].PosXZ,
                        RadiusYalms = 2.2f,
                        TargetEntityId = _bubbles[bestIdx].EntityId,
                        TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                        Weight = 12f,
                        StartSec = _fireStartSec,
                        EndSec = _fireEndSec,
                        DeadbandYalms = 1.0f,
                        IsMandatory = true
                    });
                    return;
                }

                // Outside AetherSprayFire, bubbles pull players via Withdraw
                for (var i = 0; i < _bubbleCount; i++)
                {
                    ref readonly var b = ref _bubbles[i];
                    var id = 0x032BB000u ^ unchecked((uint)b.EntityId) ^ unchecked((uint)(b.EntityId >> 32));
                    sink.SubmitHazard(HazardSpec.Circle(
                        b.PosXZ, BubbleRadius, world.NowSec, world.NowSec + 1.0f,
                        HazardCertainty.DeterministicStatic, b.EntityId, id, dangerWeight: 1.5f));
                }

                // During AetherSprayWater knockback, forbid getting knocked into any bubble
                if (_waterActive && !world.HasKnockbackImmunity(world.Player.EntityId, MathF.Max(0f, _waterEndSec - world.NowSec)))
                {
                    for (var i = 0; i < _bubbleCount; i++)
                    {
                        var toBubble = _bubbles[i].PosXZ - _waterOriginXZ;
                        var dist = toBubble.Length();
                        if (dist <= BubbleRadius)
                            continue;

                        var facing = MechanicsMath.FacingFromDirection(toBubble);
                        var halfAngle = MathF.Asin(Math.Clamp(BubbleRadius / dist, 0f, 1f));
                        sink.SubmitHazard(HazardSpec.Cone(
                            _waterOriginXZ, facing, 100f, halfAngle, _waterStartSec, _waterEndSec,
                            HazardCertainty.DeterministicStatic, _bubbles[i].EntityId, 0x032BC000u + (uint)i, dangerWeight: 2.5f));
                    }
                }
            }

            private void UpsertBubble(ulong entityId, Vector2 posXZ)
            {
                for (var i = 0; i < _bubbleCount; i++)
                {
                    if (_bubbles[i].EntityId == entityId)
                    {
                        _bubbles[i].PosXZ = posXZ;
                        return;
                    }
                }
                if (_bubbleCount < MaxBubbles)
                    _bubbles[_bubbleCount++] = new BubbleEntry { EntityId = entityId, PosXZ = posXZ };
            }

            private void RemoveBubble(ulong entityId)
            {
                for (var i = _bubbleCount - 1; i >= 0; i--)
                {
                    if (_bubbles[i].EntityId == entityId)
                        RemoveBubbleAt(i);
                }
            }

            private void RemoveBubbleAt(int index)
            {
                var remaining = _bubbleCount - index - 1;
                if (remaining > 0)
                    Array.Copy(_bubbles, index + 1, _bubbles, index, remaining);
                _bubbles[--_bubbleCount] = default;
            }
        }
    }

    private sealed class D033SvarbhanuModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenterXZ = new(300f, -157f);
        private static readonly ArenaBoundsSpec StartingArena = ArenaBoundsSpec.Rect(ArenaCenterXZ, 24.5f, 24.5f);
        private static readonly ArenaBoundsSpec DefaultArena = ArenaBoundsSpec.Rect(ArenaCenterXZ, 20f, 20f);
        private static readonly float[] LaneZ = [-142f, -152f, -162f, -172f];

        public D033SvarbhanuModule()
            : base(StartingArena)
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Endwalker/Dungeon/D03Vanaspati/D033Svarbhanu.cs
            ActivatePersistentComponent(new ArenaChangeComponent(this));
            ActivatePersistentComponent(new ChaoticUndercurrentComponent(this));
            ActivatePersistentComponent(new CosmicKissRectComponent(this));
            ActivatePersistentComponent(new KnockbackComponent(this, 25169u, 13f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 25167u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 25168u, 6f, defaultDurationSec: 8f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 25171u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 25170u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 25169u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        private sealed class ArenaChangeComponent : EncounterComponent
        {
            private const uint AidFlamesOfDecay = 25170u;

            private bool _borderActive;
            private float _startSec;
            private float _endSec;

            public ArenaChangeComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _borderActive = false;
                Module.ClearArenaModifier(10);
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidFlamesOfDecay && Module.CurrentBounds.HalfWidthOrRadius > 21f)
                {
                    _borderActive = true;
                    _startSec = nowSec;
                    _endSec = nowSec + 8.9f;
                }
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.Index == 0x07 && mapEffect.State == 0x00020001u)
                {
                    Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, DefaultArena);
                    _borderActive = false;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_borderActive)
                    return;

                // Decompose Square(24.5) \ Square(20) into 4 exact outer border strips
                sink.SubmitHazard(HazardSpec.Rect(new Vector2(300f, -179.25f), 0f, 2.25f, 24.5f, _startSec, _endSec, backLengthYalms: 2.25f, id: 0x033AC001u, actionId: AidFlamesOfDecay, dangerWeight: 3f));
                sink.SubmitHazard(HazardSpec.Rect(new Vector2(300f, -134.75f), 0f, 2.25f, 24.5f, _startSec, _endSec, backLengthYalms: 2.25f, id: 0x033AC002u, actionId: AidFlamesOfDecay, dangerWeight: 3f));
                sink.SubmitHazard(HazardSpec.Rect(new Vector2(277.75f, -157f), 0f, 20f, 2.25f, _startSec, _endSec, backLengthYalms: 20f, id: 0x033AC003u, actionId: AidFlamesOfDecay, dangerWeight: 3f));
                sink.SubmitHazard(HazardSpec.Rect(new Vector2(322.25f, -157f), 0f, 20f, 2.25f, _startSec, _endSec, backLengthYalms: 20f, id: 0x033AC004u, actionId: AidFlamesOfDecay, dangerWeight: 3f));
            }
        }

        private sealed class ChaoticUndercurrentComponent : EncounterComponent
        {
            private enum Pattern : byte { None, BBRR, RRBB, BRRB, RBBR }

            private const uint AidRedVisual = 25164u;
            private const uint AidBlueVisual = 25165u;
            private const uint AidRedRect = 25162u;
            private const uint AidBlueRect = 25163u;
            private const uint AidCosmicKiss = 25169u;
            private const float EastFacingRad = MathF.PI * 0.5f;
            private const float KbDistance = 13f;
            private const float SafeHalfExtent = 19f;
            private const int MaxLanes = 4;

            private struct ActiveLane
            {
                public byte LaneIndex;
                public float StartSec;
                public float EndSec;
            }

            private readonly ActiveLane[] _lanes = new ActiveLane[MaxLanes];
            private int _laneCount;
            private Pattern _pattern;

            private bool _kbActive;
            private Vector2 _kbOriginXZ;
            private float _kbStartSec;
            private float _kbEndSec;

            public ChaoticUndercurrentComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_lanes, 0, _laneCount);
                _laneCount = 0;
                _pattern = Pattern.None;
                _kbActive = false;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidRedVisual);
                sink.RegisterOwnedActionId(AidBlueVisual);
                sink.RegisterOwnedActionId(AidRedRect);
                sink.RegisterOwnedActionId(AidBlueRect);
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.Index == 0x08)
                {
                    _pattern = mapEffect.State switch
                    {
                        0x00400020u => Pattern.RBBR,
                        0x00020001u => Pattern.BBRR,
                        0x00100008u => Pattern.BRRB,
                        0x01000080u => Pattern.RRBB,
                        _ => Pattern.None
                    };
                }
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidCosmicKiss)
                {
                    _kbActive = true;
                    _kbOriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    _kbStartSec = nowSec;
                    _kbEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6f;
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidCosmicKiss)
                    _kbActive = false;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                switch (cast.ActionId)
                {
                    case AidBlueVisual:
                        AddLanesForPattern(isBlue: true, nowSec);
                        break;
                    case AidRedVisual:
                        AddLanesForPattern(isBlue: false, nowSec);
                        break;
                    case AidRedRect:
                    case AidBlueRect:
                        Array.Clear(_lanes, 0, _laneCount);
                        _laneCount = 0;
                        _pattern = Pattern.None;
                        break;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_kbActive && world.NowSec > _kbEndSec + 0.2f)
                    _kbActive = false;

                for (var i = _laneCount - 1; i >= 0; i--)
                {
                    if (world.NowSec > _lanes[i].EndSec + 0.5f)
                    {
                        var rem = _laneCount - i - 1;
                        if (rem > 0)
                            Array.Copy(_lanes, i + 1, _lanes, i, rem);
                        _lanes[--_laneCount] = default;
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_laneCount == 0)
                    return;

                var kbPendingUnimmune = _kbActive &&
                    !world.HasKnockbackImmunity(world.Player.EntityId, MathF.Max(0f, _kbEndSec - world.NowSec));

                if (!kbPendingUnimmune)
                {
                    for (var i = 0; i < _laneCount; i++)
                    {
                        ref readonly var lane = ref _lanes[i];
                        sink.SubmitHazard(HazardSpec.Rect(
                            new Vector2(280f, LaneZ[lane.LaneIndex]), EastFacingRad, 40f, 5f,
                            lane.StartSec, lane.EndSec, id: 0x033C0000u + (uint)i, dangerWeight: 2f));
                    }
                    return;
                }

                // During un-immuned CosmicKiss knockback, suppress raw lane hazards and guide to closest safe KB launch point
                var playerPos = world.Player.PosXZ;
                var found = false;
                var bestLaunch = playerPos;
                var bestDistSq = float.PositiveInfinity;

                ReadOnlySpan<float> radii = [1.5f, 3.0f, 4.5f, 6.0f];
                const int AngleSteps = 32;
                for (var rIdx = 0; rIdx < radii.Length; rIdx++)
                {
                    var r = radii[rIdx];
                    for (var aIdx = 0; aIdx < AngleSteps; aIdx++)
                    {
                        var ang = (MechanicsMath.TwoPi / AngleSteps) * aIdx;
                        var dir = MechanicsMath.DirectionFromFacing(ang);
                        var launch = _kbOriginXZ + (dir * r);
                        var landing = launch + (dir * KbDistance);

                        if (MathF.Abs(landing.X - ArenaCenterXZ.X) > SafeHalfExtent ||
                            MathF.Abs(landing.Y - ArenaCenterXZ.Y) > SafeHalfExtent)
                        {
                            continue;
                        }

                        var safe = true;
                        for (var i = 0; i < _laneCount; i++)
                        {
                            if (MathF.Abs(landing.Y - LaneZ[_lanes[i].LaneIndex]) <= 5.5f)
                            {
                                safe = false;
                                break;
                            }
                        }
                        if (!safe)
                            continue;

                        var dSq = Vector2.DistanceSquared(playerPos, launch);
                        if (dSq < bestDistSq)
                        {
                            bestDistSq = dSq;
                            bestLaunch = launch;
                            found = true;
                        }
                    }
                }

                if (found)
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = bestLaunch,
                        RadiusYalms = 1.5f,
                        TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                        Weight = 12f,
                        StartSec = _kbStartSec,
                        EndSec = _kbEndSec,
                        DeadbandYalms = 0.75f,
                        IsMandatory = true
                    });
                }
            }

            private void AddLanesForPattern(bool isBlue, float nowSec)
            {
                int i0;
                int i1;
                switch (_pattern)
                {
                    case Pattern.RBBR:
                        (i0, i1) = isBlue ? (1, 2) : (0, 3);
                        break;
                    case Pattern.BBRR:
                        (i0, i1) = isBlue ? (2, 3) : (0, 1);
                        break;
                    case Pattern.BRRB:
                        (i0, i1) = isBlue ? (0, 3) : (1, 2);
                        break;
                    case Pattern.RRBB:
                        (i0, i1) = isBlue ? (0, 1) : (2, 3);
                        break;
                    default:
                        return;
                }

                var endSec = nowSec + 7.7f;
                var startSec = nowSec;
                if (_laneCount < MaxLanes)
                    _lanes[_laneCount++] = new ActiveLane { LaneIndex = (byte)i0, StartSec = startSec, EndSec = endSec };
                if (_laneCount < MaxLanes)
                    _lanes[_laneCount++] = new ActiveLane { LaneIndex = (byte)i1, StartSec = startSec, EndSec = endSec };
            }
        }

        private sealed class CosmicKissRectComponent : EncounterComponent
        {
            private const uint AidCosmicKissRect = 25374u;
            private const float WestFacingRad = -MathF.PI * 0.5f;
            private const int MaxQueued = 9;

            private struct RectEntry
            {
                public byte LaneIndex;
                public uint HazardId;
                public float StartSec;
                public float EndSec;
            }

            private readonly RectEntry[] _queue = new RectEntry[MaxQueued];
            private int _count;
            private uint _seq = 1u;

            public CosmicKissRectComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_queue, 0, _count);
                _count = 0;
                _seq = 1u;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidCosmicKissRect);
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.State != 0x00020001u || _count != 0)
                    return;

                var nowSec = mapEffect.ObservedAtSec;
                if (mapEffect.Index == 0x0A)
                {
                    // Set 09, 0A, 0C -> 1B, 1D, 1E -> 09, 0A, 0B
                    EnqueueWave(0, 2, 3, nowSec, nowSec + 4.3f);
                    EnqueueWave(0, 1, 3, nowSec, nowSec + 9.5f);
                    EnqueueWave(1, 2, 3, nowSec, nowSec + 14.6f);
                }
                else if (mapEffect.Index == 0x0B)
                {
                    // Set 09, 0B, 0C -> 1B, 1C, 1E -> 0A, 0B, 0C
                    EnqueueWave(0, 1, 3, nowSec, nowSec + 4.3f);
                    EnqueueWave(0, 2, 3, nowSec, nowSec + 9.5f);
                    EnqueueWave(0, 1, 2, nowSec, nowSec + 14.6f);
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_count != 0 && cast.ActionId == AidCosmicKissRect)
                    Dequeue();
            }

            public override void Update(in EncounterWorldView world)
            {
                while (_count > 0 && world.NowSec > _queue[0].EndSec + 1.5f)
                    Dequeue();
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var max = _count > 3 ? 3 : _count;
                for (var i = 0; i < max; i++)
                {
                    ref readonly var e = ref _queue[i];
                    sink.SubmitHazard(HazardSpec.Rect(
                        new Vector2(320f, LaneZ[e.LaneIndex]), WestFacingRad, 50f, 5f,
                        e.StartSec, e.EndSec, id: e.HazardId, dangerWeight: 2f, actionId: AidCosmicKissRect));
                }
            }

            private void EnqueueWave(int a, int b, int c, float startSec, float endSec)
            {
                Enqueue(a, startSec, endSec);
                Enqueue(b, startSec, endSec);
                Enqueue(c, startSec, endSec);
            }

            private void Enqueue(int laneIndex, float startSec, float endSec)
            {
                if (_count >= MaxQueued)
                    return;
                _queue[_count++] = new RectEntry
                {
                    LaneIndex = (byte)laneIndex,
                    HazardId = 0x033D0000u + _seq++,
                    StartSec = startSec,
                    EndSec = endSec
                };
            }

            private void Dequeue()
            {
                var rem = _count - 1;
                if (rem > 0)
                    Array.Copy(_queue, 1, _queue, 0, rem);
                _queue[--_count] = default;
            }
        }
    }
}
