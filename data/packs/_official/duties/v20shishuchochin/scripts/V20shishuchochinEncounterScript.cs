using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.V20shishuchochin;

/// <summary>
/// Generated and completed from BossModReborn CFC 945 for duty 'v20shishuchochin' (Territory 1137).
/// </summary>
public sealed class V20shishuchochinEncounterScript : MultiBossEncounterScript
{
    public const string Key = "v20shishuchochin";
    public const uint MapTerritoryId = 1137u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public V20shishuchochinEncounterScript()
    {
        RegisterBoss(new V20ShishuChochinModule(), [0x3EFCu]);
        RegisterBoss(new V21YozakuraModule(), [0x3EDBu]);
        RegisterBoss(new V22MokoOtherPathsModule(), [0x3F81u]);
        RegisterBoss(new V22MokoPath2Module(), [0x3FB3u]);
        RegisterBoss(new V23GoraiModule(), [0x3F5Cu]);
        RegisterBoss(new V24ShishioModule(), [0x3F40u]);
        RegisterBoss(new V25EnenraModule(), [0x3EADu]);
    }

    private const float DegToRad = MathF.PI / 180f;

    private static void EmitSquareShrinkDanger(
        IMechanicSink sink,
        Vector2 center,
        float outerHalf,
        float innerHalf,
        float startSec,
        float endSec,
        uint baseId)
    {
        var thickness = outerHalf - innerHalf;
        if (thickness <= 0.05f)
            return;

        var halfThick = thickness * 0.5f;
        var mid = innerHalf + halfThick;

        var north = HazardSpec.Rect(
            new Vector2(center.X, center.Y - mid), 0f, halfThick, outerHalf,
            startSec, endSec, backLengthYalms: halfThick, id: baseId);
        var south = HazardSpec.Rect(
            new Vector2(center.X, center.Y + mid), 0f, halfThick, outerHalf,
            startSec, endSec, backLengthYalms: halfThick, id: baseId + 1u);
        var west = HazardSpec.Rect(
            new Vector2(center.X - mid, center.Y), MathF.PI * 0.5f, halfThick, innerHalf,
            startSec, endSec, backLengthYalms: halfThick, id: baseId + 2u);
        var east = HazardSpec.Rect(
            new Vector2(center.X + mid, center.Y), MathF.PI * 0.5f, halfThick, innerHalf,
            startSec, endSec, backLengthYalms: halfThick, id: baseId + 3u);

        sink.SubmitHazard(in north);
        sink.SubmitHazard(in south);
        sink.SubmitHazard(in west);
        sink.SubmitHazard(in east);
    }

    private static bool IsPointInRect(Vector2 point, Vector2 origin, float facingRad, float length, float backLength, float halfWidth)
    {
        var dir = MechanicsMath.DirectionFromFacing(facingRad);
        var right = new Vector2(-dir.Y, dir.X);
        var delta = point - origin;
        var fwd = Vector2.Dot(delta, dir);
        var side = Vector2.Dot(delta, right);
        return fwd >= -backLength && fwd <= length && MathF.Abs(side) <= halfWidth;
    }

    // -------------------------------------------------------------------------
    // V20 Shishu Chochin (0x3EFC)
    // -------------------------------------------------------------------------

    private sealed class V20ShishuChochinModule : EcsEncounterModule
    {
        // Tight bounding rect enclosing the multi-segment corridor polygon
        // (X in [680.45, 738.46], Z in [-30.04, 59.02]); ArenaBoundsSpec.ConvexPolygon caps at 8 vertices.
        private static readonly Vector2 CorridorCenter = new(709.455f, 14.49f);
        private const float CorridorHalfWidth = 29.005f;
        private const float CorridorHalfLength = 44.53f;

        private bool _seenBossAlive;

        public V20ShishuChochinModule()
            : base(ArenaBoundsSpec.Rect(CorridorCenter, CorridorHalfWidth, CorridorHalfLength))
        {
            RegisterComponents();
        }

        public override void ResetRun()
        {
            _seenBossAlive = false;
            base.ResetRun();
        }

        public override bool IsEncounterComplete(in EncounterWorldView world)
        {
            var anyAlive = false;
            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var actor = ref world.Actors[i];
                if (actor.DataId == 0x3EFCu && !actor.IsDead)
                {
                    anyAlive = true;
                    break;
                }
            }

            if (anyAlive)
            {
                _seenBossAlive = true;
                return false;
            }

            return _seenBossAlive;
        }

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            b.BaseArena(ArenaBoundsSpec.Rect(CorridorCenter, CorridorHalfWidth, CorridorHalfLength));
            b.SimpleAoe(33618u, HazardShape.Cone, 6f, 45f * DegToRad, origin: AoeOriginSource.CastLocation);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // Source: Endwalker/Variant/V2MountRokkon/V20ShishuChochin/V20ShishuChochin.cs
            ActivatePersistentComponent(new LanternsComponent(this));
        }

        private sealed class LanternsComponent : EncounterComponent
        {
            private const uint OidShishuChochin = 0x3EFCu;
            private const uint AidIllume = 33618u;
            private const float LanternRadius = 1f;

            private static readonly Vector2[] LanternPositions =
            [
                new(723.5f, 57.5f),
                new(690.5f, 57.5f),
                new(681.2f, 51.6f),
            ];

            private readonly bool[] _active = [true, true, true];
            private int _numCasts;

            public LanternsComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _active[0] = true;
                _active[1] = true;
                _active[2] = true;
                _numCasts = 0;
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.State != 0x00020001u)
                    return;

                var idx = mapEffect.Index switch
                {
                    0x48 => 0,
                    0x47 => 1,
                    0x46 => 2,
                    _ => -1
                };
                if (idx >= 0)
                    _active[idx] = false;
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidIllume)
                    _numCasts++;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var remainingLanterns = 0;
                for (var i = 0; i < 3; i++)
                {
                    if (_active[i])
                        remainingLanterns++;
                }

                if (remainingLanterns == 0 || (3 - _numCasts) != remainingLanterns)
                    return;

                // Softly guide toward the nearest remaining lantern spot so ghosts can be killed facing a lantern.
                var playerPos = world.Player.PosXZ;
                var bestLantern = -1;
                var bestLanternDistSq = float.MaxValue;
                var inAnyLantern = false;
                for (var i = 0; i < 3; i++)
                {
                    if (!_active[i])
                        continue;
                    var distSq = Vector2.DistanceSquared(playerPos, LanternPositions[i]);
                    if (distSq <= LanternRadius * LanternRadius)
                        inAnyLantern = true;
                    if (distSq < bestLanternDistSq)
                    {
                        bestLanternDistSq = distSq;
                        bestLantern = i;
                    }
                }

                if (bestLantern >= 0)
                {
                    var goal = new GoalHintSpec
                    {
                        Kind = GoalHintKind.SoakDisk,
                        TargetXZ = LanternPositions[bestLantern],
                        RadiusYalms = LanternRadius,
                        TargetPartyMask = PartyBitMask.All8,
                        Weight = 1f,
                        StartSec = world.NowSec,
                        EndSec = world.NowSec + 5f,
                        IsMandatory = false
                    };
                    sink.SubmitGoal(in goal);
                }

                if (!inAnyLantern)
                    return;

                ulong closestId = 0UL;
                var closestDistSq = float.MaxValue;
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var actor = ref world.Actors[i];
                    if (actor.DataId != OidShishuChochin || actor.IsDead || !actor.IsTargetable || !actor.IsHostile)
                        continue;
                    var dSq = Vector2.DistanceSquared(actor.PosXZ, playerPos);
                    if (dSq < closestDistSq)
                    {
                        closestDistSq = dSq;
                        closestId = actor.EntityId;
                    }
                }

                if (closestId != 0UL)
                {
                    sink.SubmitPriorityTarget(new PriorityTargetSpec
                    {
                        EntityId = closestId,
                        DataId = OidShishuChochin,
                        Kind = PriorityTargetKind.FocusAdd,
                        Priority = 1,
                        ReasonCode = "lantern_ghost"
                    });
                }
            }
        }
    }

    // -------------------------------------------------------------------------
    // V21 Yozakura (0x3EDB)
    // -------------------------------------------------------------------------

    private sealed class V21YozakuraModule : EcsEncounterModule
    {
        private const uint OidYozakura = 0x3EDBu;
        private const uint OidLivingGaol = 0x3EE2u;
        private const uint OidAutumnalTempest = 0x3EE3u;
        private const uint OidMudVoidzone = 0x1EB907u;
        private const uint OidAccursedSeedling = 0x3EE1u;
        private const uint OidFireSeal = 0x1EB88Bu;
        private const uint OidWindSeal = 0x1EB88Cu;
        private const uint OidWaterSeal = 0x1EB88Du;
        private const uint OidThunderSeal = 0x1EB88Eu;

        private const uint AidGloryNeverlasting = 33705u;
        private const uint AidDriftingPetals = 33683u;
        private const uint AidMudrain = 33674u;
        private const uint IconRootArrangement = 197u;

        public V21YozakuraModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(47f, 93f), 22.5f, 22.5f))
        {
            RegisterComponents();
        }

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(47f, 93f), 22.5f, 22.5f));
            b.SimpleAoe(33641u, HazardShape.Donut, 60f, 5f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(33640u, HazardShape.Circle, 9f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(33686u, HazardShape.Rect, 40f, 5f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(33696u, HazardShape.Circle, 6f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(33678u, HazardShape.Rect, 60f, 3f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(33664u, HazardShape.Rect, 10f, 3f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(33676u, HazardShape.Circle, 6f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(33682u, HazardShape.Circle, 3f, origin: AoeOriginSource.CastLocation);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 33706u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 33646u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.TankBuster, actionId: AidGloryNeverlasting, severity: 4, hintCode: "tankbuster");
        }

        internal void SetArenaModifierSynced(ushort modifierId, short priority, ArenaModifierOp op, in ArenaBoundsSpec bounds, float requiredPlayerYBelow = float.NaN)
        {
            SetArenaModifier(modifierId, priority, op, in bounds, requiredPlayerYBelow);
            TriggerRuleSystem.UpsertArenaModifier(MechWorld, modifierId, priority, op, in bounds, requiredPlayerYBelow);
            MechWorld.FlushDestroyQueue();
            ArenaCompositionSystem.Run(MechWorld, Blueprint);
            CurrentBounds = MechWorld.EffectiveArenaBounds;
        }

        internal void ClearArenaModifierSynced(ushort modifierId)
        {
            ClearArenaModifier(modifierId);
            var idx = MechWorld.ArenaModifiers.FindByModifierId(modifierId);
            if (idx >= 0)
            {
                MechWorld.MarkDestroyBySlot(MechWorld.ArenaModifiers.DenseToSlot[idx]);
                MechWorld.FlushDestroyQueue();
            }
            ArenaCompositionSystem.Run(MechWorld, Blueprint);
            CurrentBounds = MechWorld.EffectiveArenaBounds;
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // Source: Endwalker/Variant/V2MountRokkon/V21Yozakura/V21Yozakura.cs
            ActivatePersistentComponent(new YozakuraArenaChangeComponent(this));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [OidLivingGaol], priority: 1, reasonCode: "living_gaol"));
            ActivatePersistentComponent(new SeasonsOfTheFleetingComponent(this));
            ActivatePersistentComponent(new SealOfRiotousBloomComponent(this));
            ActivatePersistentComponent(new LevinblossomLanceComponent(this));
            ActivatePersistentComponent(new WindblossomWhirlComponent(this));
            ActivatePersistentComponent(new DriftingPetalsHintComponent(this));
            ActivatePersistentComponent(new ChasingAoeComponent(this, 33701u, 33702u, 4f, intervalSec: 1f, numHits: 4, iconId: IconRootArrangement));
            ActivatePersistentComponent(new RootArrangementHintComponent(this));

            ActivatePersistentComponent(new Gaze(this, 33693u, invertLookAt: false));
            ActivatePersistentComponent(new Gaze(this, 33694u, invertLookAt: false));
            ActivatePersistentComponent(new KnockbackComponent(this, AidDriftingPetals, 15f, isRadial: true, ignoreImmunity: true, isDrawIn: false));
            ActivatePersistentComponent(new VoidzoneComponent(this, 5f, entityDataId: OidMudVoidzone, dropActionId: AidMudrain));
            ActivatePersistentComponent(new VoidzoneComponent(this, 3f, entityDataId: OidAutumnalTempest, dropActionId: 0u));
            ActivatePersistentComponent(new VoidzoneComponent(this, 4f, entityDataId: OidAccursedSeedling, dropActionId: 0u));
        }

        private sealed class YozakuraArenaChangeComponent : EncounterComponent
        {
            private const ushort ModIdRoomSelect = 10;
            private const short ModPrioRoomSelect = 10;
            private const ushort ModIdArenaShrink = 20;
            private const short ModPrioArenaShrink = 20;
            private bool _initialized;
            private Vector2 _center = new(47f, 93f);
            private float _halfSize = 22.5f;
            private bool _dangerActive;
            private float _dangerEndSec;

            public YozakuraArenaChangeComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _initialized = false;
                _center = new Vector2(47f, 93f);
                _halfSize = 22.5f;
                _dangerActive = false;
                _dangerEndSec = 0f;
                if (Module is V21YozakuraModule ecs)
                {
                    ecs.ClearArenaModifierSynced(ModIdArenaShrink);
                    ecs.ClearArenaModifierSynced(ModIdRoomSelect);
                }
            }

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (!_initialized && actor.DataId == OidYozakura)
                    InitFromBossX(actor.PosXZ.X);
            }

            public override void Update(in EncounterWorldView world)
            {
                if (!_initialized && world.HasPrimaryBoss && world.PrimaryBoss.DataId == OidYozakura)
                    InitFromBossX(world.PrimaryBoss.PosXZ.X);

                if (_dangerActive && world.NowSec > _dangerEndSec)
                    _dangerActive = false;
            }

            private void InitFromBossX(float x)
            {
                if (x < -700f)
                {
                    _center = new Vector2(-775f, 16f);
                    _halfSize = 22.5f;
                }
                else if (x > 700f)
                {
                    _center = new Vector2(737f, 220f);
                    _halfSize = 19.5f;
                }
                else
                {
                    _center = new Vector2(47f, 93f);
                    _halfSize = 22.5f;
                }
                _initialized = true;
                if (Module is V21YozakuraModule ecs)
                {
                    if (x < -700f || x > 700f)
                    {
                        var bounds = ArenaBoundsSpec.Rect(_center, _halfSize, _halfSize);
                        ecs.SetArenaModifierSynced(ModIdRoomSelect, ModPrioRoomSelect, ArenaModifierOp.ReplaceOuter, in bounds);
                    }
                    else
                    {
                        ecs.ClearArenaModifierSynced(ModIdRoomSelect);
                    }
                }
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidGloryNeverlasting && _halfSize > 20f)
                {
                    _dangerActive = true;
                    _dangerEndSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f) + 3.7f;
                }
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if ((mapEffect.Index == 0x35 || mapEffect.Index == 0x36) && mapEffect.State == 0x00020001u)
                {
                    _halfSize = 20f;
                    _dangerActive = false;
                    if (Module is V21YozakuraModule ecs)
                    {
                        var bounds = ArenaBoundsSpec.Rect(_center, 20f, 20f);
                        ecs.SetArenaModifierSynced(ModIdArenaShrink, ModPrioArenaShrink, ArenaModifierOp.ReplaceOuter, in bounds);
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                sink.SetArenaBounds(ArenaBoundsSpec.Rect(_center, _halfSize, _halfSize));
                if (_dangerActive && _halfSize > 20f)
                    EmitSquareShrinkDanger(sink, _center, _halfSize, 20f, world.NowSec, _dangerEndSec, 337050u);
            }
        }

        private sealed class SeasonsOfTheFleetingComponent : EncounterComponent
        {
            private const uint AidFireWaterTelegraph = 33667u;
            private const uint AidEarthLightningTelegraph = 33668u;
            private const uint AidSeasonFire = 33669u;
            private const uint AidSeasonWater = 33670u;
            private const uint AidSeasonLightning = 33671u;
            private const uint AidSeasonEarth = 33672u;
            private const int MaxItems = 16;

            private struct Entry
            {
                public HazardShape Shape;
                public Vector2 OriginXZ;
                public float FacingRad;
                public float EndSec;
            }

            private readonly Entry[] _entries = new Entry[MaxItems];
            private int _count;

            public SeasonsOfTheFleetingComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_entries, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidFireWaterTelegraph);
                sink.RegisterOwnedActionId(AidEarthLightningTelegraph);
                sink.RegisterOwnedActionId(AidSeasonFire);
                sink.RegisterOwnedActionId(AidSeasonWater);
                sink.RegisterOwnedActionId(AidSeasonLightning);
                sink.RegisterOwnedActionId(AidSeasonEarth);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_count >= MaxItems)
                    return;

                HazardShape shape;
                if (cast.ActionId == AidFireWaterTelegraph)
                    shape = HazardShape.Rect;
                else if (cast.ActionId == AidEarthLightningTelegraph)
                    shape = HazardShape.Cone;
                else
                    return;

                _entries[_count++] = new Entry
                {
                    Shape = shape,
                    OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                    FacingRad = cast.RotationRad,
                    EndSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 2f) + 7.4f
                };
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_count == 0)
                    return;

                if (cast.ActionId is AidSeasonFire or AidSeasonWater or AidSeasonLightning or AidSeasonEarth)
                {
                    for (var i = 1; i < _count; i++)
                        _entries[i - 1] = _entries[i];
                    _entries[--_count] = default;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var max = _count < 8 ? _count : 8;
                for (var i = 0; i < max; i++)
                {
                    ref readonly var e = ref _entries[i];
                    var weight = (_count > 4 && i < 4) ? 1.5f : 1f;
                    var spec = e.Shape == HazardShape.Rect
                        ? HazardSpec.Rect(e.OriginXZ, e.FacingRad, 46f, 2.5f, world.NowSec, e.EndSec, id: 33667u + (uint)i, dangerWeight: weight, actionId: AidFireWaterTelegraph)
                        : HazardSpec.Cone(e.OriginXZ, e.FacingRad, 70f, 22.5f * DegToRad, world.NowSec, e.EndSec, id: 33668u + (uint)i, dangerWeight: weight, actionId: AidEarthLightningTelegraph);
                    sink.SubmitHazard(in spec);
                }
            }
        }

        private sealed class SealOfRiotousBloomComponent : EncounterComponent
        {
            private enum Element : byte { None = 0, Fire = 1, Water = 2, Thunder = 3, Wind = 4 }

            private const uint AidSealFire = 33653u;
            private const uint AidSealWind = 33654u;
            private const int MaxAoes = 16;

            private struct AoeItem
            {
                public HazardShape Shape;
                public Vector2 OriginXZ;
                public float FacingRad;
                public float Param1;
                public float Param2;
                public float EndSec;
            }

            private readonly Element[] _elements = new Element[4];
            private int _elementCount;
            private readonly AoeItem[] _aoes = new AoeItem[MaxAoes];
            private int _aoeCount;

            public SealOfRiotousBloomComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_elements, 0, _elements.Length);
                _elementCount = 0;
                Array.Clear(_aoes, 0, _aoes.Length);
                _aoeCount = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidSealFire);
                sink.RegisterOwnedActionId(AidSealWind);
                sink.RegisterOwnedActionId(33655u);
                sink.RegisterOwnedActionId(33656u);
            }

            public override void OnActorEAnim(in EncounterActor actor, ushort param1, ushort param2, float nowSec)
            {
                var elem = actor.DataId switch
                {
                    OidFireSeal => Element.Fire,
                    OidWaterSeal => Element.Water,
                    OidWindSeal => Element.Wind,
                    OidThunderSeal => Element.Thunder,
                    _ => Element.None
                };
                if (elem == Element.None)
                    return;

                var state = ((uint)param1 << 16) | param2;
                if (state == 0x00100020u)
                {
                    if (_elementCount < 4)
                        _elements[_elementCount++] = elem;
                }
                else if (state == 0x00400080u)
                {
                    for (var i = 0; i < _elementCount; i++)
                    {
                        if (_elements[i] == elem)
                        {
                            ActivateElement(elem, nowSec + 8.1f, Module.CurrentBounds.CenterXZ, nowSec);
                            break;
                        }
                    }
                }
            }

            private void ActivateElement(Element elem, float endSec, Vector2 center, float nowSec)
            {
                switch (elem)
                {
                    case Element.Fire:
                        PushAoe(HazardShape.Circle, center, 0f, 9f, 0f, endSec);
                        break;
                    case Element.Wind:
                        PushAoe(HazardShape.Donut, center, 0f, 60f, 5f, endSec);
                        break;
                    case Element.Thunder:
                        PushConeSet(center, 0f, endSec);
                        break;
                    case Element.Water:
                        PushConeSet(center, 45f * DegToRad, endSec);
                        break;
                }

                for (var i = 0; i < _elementCount; i++)
                {
                    if (_elements[i] == elem)
                    {
                        for (var j = i + 1; j < _elementCount; j++)
                            _elements[j - 1] = _elements[j];
                        _elements[--_elementCount] = Element.None;
                        break;
                    }
                }

                if (_aoeCount == 5 && _elementCount != 0)
                {
                    var secondEnd = nowSec + 16.3f;
                    for (var i = _elementCount - 1; i >= 0; i--)
                        ActivateElement(_elements[i], secondEnd, center, nowSec);
                }
            }

            private void PushConeSet(Vector2 center, float offsetRad, float endSec)
            {
                var halfAngle = 22.5f * DegToRad;
                for (var i = 0; i < 4; i++)
                    PushAoe(HazardShape.Cone, center, offsetRad + (i * MathF.PI * 0.5f), 70f, halfAngle, endSec);
            }

            private void PushAoe(HazardShape shape, Vector2 center, float facing, float p1, float p2, float endSec)
            {
                if (_aoeCount >= MaxAoes)
                    return;
                _aoes[_aoeCount++] = new AoeItem
                {
                    Shape = shape,
                    OriginXZ = center,
                    FacingRad = facing,
                    Param1 = p1,
                    Param2 = p2,
                    EndSec = endSec
                };
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_aoeCount > 4 && cast.ActionId is AidSealFire or AidSealWind)
                {
                    var remaining = _aoeCount - 5;
                    for (var i = 0; i < remaining; i++)
                        _aoes[i] = _aoes[i + 5];
                    for (var i = remaining; i < _aoeCount; i++)
                        _aoes[i] = default;
                    _aoeCount = remaining;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var max = _aoeCount < 5 ? _aoeCount : 5;
                for (var i = 0; i < max; i++)
                {
                    ref readonly var a = ref _aoes[i];
                    var spec = a.Shape switch
                    {
                        HazardShape.Donut => HazardSpec.Donut(a.OriginXZ, a.Param2, a.Param1, world.NowSec, a.EndSec, id: 33652u + (uint)i),
                        HazardShape.Cone => HazardSpec.Cone(a.OriginXZ, a.FacingRad, a.Param1, a.Param2, world.NowSec, a.EndSec, id: 33652u + (uint)i),
                        _ => HazardSpec.Circle(a.OriginXZ, a.Param1, world.NowSec, a.EndSec, id: 33652u + (uint)i)
                    };
                    sink.SubmitHazard(in spec);
                }
            }
        }

        private sealed class LevinblossomLanceComponent : EncounterComponent
        {
            private const uint AidCw = 33687u;
            private const uint AidCcw = 33688u;
            private const uint AidFirst = 33689u;
            private const uint AidRest = 33690u;

            private bool _active;
            private Vector2 _originXZ;
            private float _facingRad;
            private float _incrementRad;
            private float _nextSec;
            private int _remaining;

            public LevinblossomLanceComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _active = false;
                _remaining = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidCw);
                sink.RegisterOwnedActionId(AidCcw);
                sink.RegisterOwnedActionId(AidFirst);
                sink.RegisterOwnedActionId(AidRest);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                var inc = cast.ActionId switch
                {
                    AidCw => -28f * DegToRad,
                    AidCcw => 28f * DegToRad,
                    _ => 0f
                };
                if (inc == 0f)
                    return;

                _active = true;
                _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _facingRad = cast.RotationRad;
                _incrementRad = inc;
                _nextSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f) + 0.8f;
                _remaining = 5;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (!_active || (cast.ActionId != AidFirst && cast.ActionId != AidRest))
                    return;

                _remaining--;
                if (_remaining <= 0)
                {
                    _active = false;
                }
                else
                {
                    _facingRad = MechanicsMath.NormalizeSignedAngle(_facingRad + _incrementRad);
                    _nextSec = nowSec + 1f;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;

                var show = _remaining < 2 ? _remaining : 2;
                var angVel = _incrementRad;
                for (var i = 0; i < show; i++)
                {
                    var facing = MechanicsMath.NormalizeSignedAngle(_facingRad + (_incrementRad * i));
                    var hitSec = _nextSec + i;
                    var spec = HazardSpec.Rect(
                        _originXZ, facing, 30f, 3.5f, world.NowSec, hitSec,
                        backLengthYalms: 30f,
                        id: AidFirst + (uint)i,
                        dangerWeight: i == 0 ? 1.5f : 1f,
                        isRotating: true,
                        angularVelocityRadPerSec: angVel,
                        motionRefSec: world.NowSec,
                        actionId: i == 0 ? AidFirst : AidRest);
                    sink.SubmitHazard(in spec);
                }
            }
        }

        private sealed class WindblossomWhirlComponent : EncounterComponent
        {
            private const uint AidVisual = 33679u;
            private const uint AidWhirl1 = 33680u;
            private const uint AidWhirl2 = 34544u;

            private bool _active;
            private float _endSec;
            private int _numCasts;

            public WindblossomWhirlComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _active = false;
                _endSec = 0f;
                _numCasts = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidVisual);
                sink.RegisterOwnedActionId(AidWhirl1);
                sink.RegisterOwnedActionId(AidWhirl2);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidVisual)
                {
                    _active = true;
                    _numCasts = 0;
                    _endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 3f) + 6.3f;
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (!_active || (cast.ActionId != AidWhirl1 && cast.ActionId != AidWhirl2))
                    return;

                _numCasts++;
                if (_numCasts >= 5)
                {
                    _active = false;
                    _numCasts = 0;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;

                var spec = HazardSpec.Donut(Module.CurrentBounds.CenterXZ, 5f, 60f, world.NowSec, _endSec, id: AidWhirl1, actionId: AidWhirl1);
                sink.SubmitHazard(in spec);
            }
        }

        private sealed class DriftingPetalsHintComponent : EncounterComponent
        {
            private bool _active;
            private Vector2 _originXZ;
            private float _endSec;

            public DriftingPetalsHintComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _active = false;

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidDriftingPetals)
                {
                    _active = true;
                    _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidDriftingPetals)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;

                var halfAngle = 20f * DegToRad;
                var idx = 0u;
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var actor = ref world.Actors[i];
                    var isMud = actor.DataId == OidMudVoidzone && actor.EventState != 7;
                    var isTempest = actor.DataId == OidAutumnalTempest && !actor.IsDead;
                    if (!isMud && !isTempest)
                        continue;

                    var dir = actor.PosXZ - _originXZ;
                    if (dir.LengthSquared() < 0.01f)
                        continue;

                    var facing = MechanicsMath.FacingFromDirection(dir);
                    var cone = HazardSpec.Cone(_originXZ, facing, 20f, halfAngle, world.NowSec, _endSec, id: 336830u + idx++, dangerWeight: 1.5f, actionId: AidDriftingPetals);
                    sink.SubmitHazard(in cone);
                }
            }
        }

        private sealed class RootArrangementHintComponent : EncounterComponent
        {
            private ulong _targetEntityId;
            private float _endSec;

            public RootArrangementHintComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _targetEntityId = 0UL;
                _endSec = 0f;
            }

            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
            {
                if (iconId != IconRootArrangement || targetEntityId == 0UL)
                    return;

                _targetEntityId = targetEntityId;
                _endSec = nowSec + 7f;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_targetEntityId != 0UL && world.NowSec > _endSec)
                    _targetEntityId = 0UL;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_targetEntityId == 0UL)
                    return;

                // Keep only the marked target along outer east/west edge (mirrors BMR SDRect(center+(19,0), center-(19,0), 20)).
                if (!world.TryFindPartySlot(_targetEntityId, out var slot))
                {
                    if (world.Player.EntityId != _targetEntityId || world.PlayerSlot < 0)
                        return;
                    slot = world.PlayerSlot;
                }

                var mask = PartyBitMask.FromSlot(slot);
                var center = Module.CurrentBounds.CenterXZ;
                var band = HazardSpec.Rect(
                    center, 0f, 20f, 19f, world.NowSec, _endSec,
                    backLengthYalms: 20f, id: 337010u, dangerWeight: 0.8f, targetPartyMask: mask);
                sink.SubmitHazard(in band);
            }
        }
    }

    // -------------------------------------------------------------------------
    // V22 Moko (0x3F81 OtherPaths & 0x3FB3 Path2)
    // -------------------------------------------------------------------------

    private interface IMokoBoundsTarget
    {
        void SetArenaModifierSynced(ushort modifierId, short priority, ArenaModifierOp op, in ArenaBoundsSpec bounds, float requiredPlayerYBelow = float.NaN);
        void ClearArenaModifierSynced(ushort modifierId);
    }

    private sealed class V22MokoOtherPathsModule : EcsEncounterModule, IMokoBoundsTarget
    {
        private static readonly ArenaBoundsSpec DefaultMokoBounds = ArenaBoundsSpec.Rect(new Vector2(-700f, 540f), 24.5f, 24.5f);

        public V22MokoOtherPathsModule()
            : base(DefaultMokoBounds)
        {
            RegisterV22MokoComponents(this);
        }

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        protected override void BuildBlueprint(DutyEcsBuilder b) => BuildV22MokoBlueprint(b, DefaultMokoBounds);

        public void SetArenaModifierSynced(ushort modifierId, short priority, ArenaModifierOp op, in ArenaBoundsSpec bounds, float requiredPlayerYBelow = float.NaN)
        {
            SetArenaModifier(modifierId, priority, op, in bounds, requiredPlayerYBelow);
            TriggerRuleSystem.UpsertArenaModifier(MechWorld, modifierId, priority, op, in bounds, requiredPlayerYBelow);
            MechWorld.FlushDestroyQueue();
            ArenaCompositionSystem.Run(MechWorld, Blueprint);
            CurrentBounds = MechWorld.EffectiveArenaBounds;
        }

        public void ClearArenaModifierSynced(ushort modifierId)
        {
            ClearArenaModifier(modifierId);
            var idx = MechWorld.ArenaModifiers.FindByModifierId(modifierId);
            if (idx >= 0)
            {
                MechWorld.MarkDestroyBySlot(MechWorld.ArenaModifiers.DenseToSlot[idx]);
                MechWorld.FlushDestroyQueue();
            }
            ArenaCompositionSystem.Run(MechWorld, Blueprint);
            CurrentBounds = MechWorld.EffectiveArenaBounds;
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterV22MokoComponents(this);
        }
    }

    private sealed class V22MokoPath2Module : EcsEncounterModule, IMokoBoundsTarget
    {
        private static readonly ArenaBoundsSpec DefaultMokoBounds = ArenaBoundsSpec.Rect(new Vector2(-700f, 540f), 24.5f, 24.5f);

        public V22MokoPath2Module()
            : base(DefaultMokoBounds)
        {
            RegisterV22MokoComponents(this);
        }

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        protected override void BuildBlueprint(DutyEcsBuilder b) => BuildV22MokoBlueprint(b, DefaultMokoBounds);

        public void SetArenaModifierSynced(ushort modifierId, short priority, ArenaModifierOp op, in ArenaBoundsSpec bounds, float requiredPlayerYBelow = float.NaN)
        {
            SetArenaModifier(modifierId, priority, op, in bounds, requiredPlayerYBelow);
            TriggerRuleSystem.UpsertArenaModifier(MechWorld, modifierId, priority, op, in bounds, requiredPlayerYBelow);
            MechWorld.FlushDestroyQueue();
            ArenaCompositionSystem.Run(MechWorld, Blueprint);
            CurrentBounds = MechWorld.EffectiveArenaBounds;
        }

        public void ClearArenaModifierSynced(ushort modifierId)
        {
            ClearArenaModifier(modifierId);
            var idx = MechWorld.ArenaModifiers.FindByModifierId(modifierId);
            if (idx >= 0)
            {
                MechWorld.MarkDestroyBySlot(MechWorld.ArenaModifiers.DenseToSlot[idx]);
                MechWorld.FlushDestroyQueue();
            }
            ArenaCompositionSystem.Run(MechWorld, Blueprint);
            CurrentBounds = MechWorld.EffectiveArenaBounds;
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterV22MokoComponents(this);
        }
    }

    private static void BuildV22MokoBlueprint(DutyEcsBuilder b, ArenaBoundsSpec bounds)
    {
        b.BaseArena(bounds);
        // Route 1
        b.SimpleAoe(34217u, HazardShape.Circle, 3f, origin: AoeOriginSource.CastLocation);
        b.SimpleAoe(34218u, HazardShape.Rect, 40f, 2.5f, origin: AoeOriginSource.CastLocation);
        // Route 2
        b.SimpleAoe(34200u, HazardShape.Circle, 6f, origin: AoeOriginSource.SourceActor);
        b.SimpleAoe(34220u, HazardShape.Cone, 22f, 90f * DegToRad, origin: AoeOriginSource.CastLocation);
        b.SimpleAoe(34203u, HazardShape.Rect, 60f, 15f, origin: AoeOriginSource.CastLocation);
        // Route 3
        b.SimpleAoe(34212u, HazardShape.Circle, 5f, origin: AoeOriginSource.CastLocation);
        b.SimpleAoe(34210u, HazardShape.Rect, 40f, 2.5f, origin: AoeOriginSource.CastLocation);
        // Route 4
        b.SimpleAoe(34214u, HazardShape.Circle, 6f, origin: AoeOriginSource.CastLocation);
        // Standard mechanics
        b.SimpleAoe(34196u, HazardShape.Circle, 10f, origin: AoeOriginSource.CastLocation);
        b.SimpleAoe(34204u, HazardShape.Donut, 40f, 6f, origin: AoeOriginSource.CastLocation);
        b.SimpleAoe(34202u, HazardShape.Rect, 60f, 5f, origin: AoeOriginSource.CastLocation);
        b.SimpleAoe(34206u, HazardShape.Rect, 60f, 5f, origin: AoeOriginSource.CastLocation);
        b.SimpleAoe(34207u, HazardShape.Rect, 60f, 5f, origin: AoeOriginSource.CastLocation, dangerWeight: 1.5f);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 34221u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 34219u, severity: 3, hintCode: "raidwide");
    }

    private static void RegisterV22MokoComponents(EncounterModule module)
    {
        // Source: Endwalker/Variant/V2MountRokkon/V22Moko/V22Moko.cs
        module.ActivatePersistentComponent(new MokoArenaChangeComponent(module));
        module.ActivatePersistentComponent(new KnockbackComponent(module, 34210u, 33f, isRadial: false, ignoreImmunity: false, isDrawIn: false));
        module.ActivatePersistentComponent(new MokoSpiritflamesComponent(module));
        module.ActivatePersistentComponent(new MokoSpearmanOrdersComponent(module, 0x3F82u, 34199u, 3f, 2f, 0.474f, 3.474f, 12, 4));
        module.ActivatePersistentComponent(new MokoSpearmanOrdersComponent(module, 0x3F83u, 34514u, 2f, 2f, 0.316f, 2.316f, 18, 2));
        module.ActivatePersistentComponent(new MokoGiriComponent(module));
        module.ActivatePersistentComponent(new MokoUpwellRestComponent(module));
    }

    private sealed class MokoArenaChangeComponent : EncounterComponent
    {
        private const ushort ModIdArenaShrink = 10;
        private const short ModPrioArenaShrink = 20;
        private static readonly Vector2 Center = new(-700f, 540f);
        private float _halfSize = 24.5f;
        private bool _dangerActive;
        private float _dangerEndSec;

        public MokoArenaChangeComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _halfSize = 24.5f;
            _dangerActive = false;
            _dangerEndSec = 0f;
            if (Module is IMokoBoundsTarget target)
                target.ClearArenaModifierSynced(ModIdArenaShrink);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == 34221u && _halfSize > 21f)
            {
                _dangerActive = true;
                _dangerEndSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f) + 2.1f;
            }
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            if (mapEffect.Index == 0x5B && mapEffect.State == 0x00020001u)
            {
                _halfSize = 20f;
                _dangerActive = false;
                if (Module is IMokoBoundsTarget target)
                {
                    var bounds = ArenaBoundsSpec.Rect(Center, 20f, 20f);
                    target.SetArenaModifierSynced(ModIdArenaShrink, ModPrioArenaShrink, ArenaModifierOp.ReplaceOuter, in bounds);
                }
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_dangerActive && world.NowSec > _dangerEndSec)
                _dangerActive = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            sink.SetArenaBounds(ArenaBoundsSpec.Rect(Center, _halfSize, _halfSize));
            if (_dangerActive && _halfSize > 21f)
                EmitSquareShrinkDanger(sink, Center, _halfSize, 20f, world.NowSec, _dangerEndSec, 342210u);
        }
    }

    private sealed class MokoSpiritflamesComponent : EncounterComponent
    {
        private const uint OidSpiritflame = 0x3F87u;
        private const float Radius = 2.4f;
        private const float Length = 6f;
        private const int MaxFlames = 16;

        private readonly ulong[] _flameIds = new ulong[MaxFlames];
        private int _count;

        public MokoSpiritflamesComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_flameIds, 0, _count);
            _count = 0;
        }

        public override void OnActorPlayActionTimeline(in EncounterActor actor, ushort timelineId, float nowSec)
        {
            if (actor.DataId != OidSpiritflame)
                return;

            if (timelineId == 0x1E46)
            {
                for (var i = 0; i < _count; i++)
                {
                    if (_flameIds[i] == actor.EntityId)
                        return;
                }
                if (_count < MaxFlames)
                    _flameIds[_count++] = actor.EntityId;
            }
            else if (timelineId == 0x1E3C)
            {
                for (var i = 0; i < _count; i++)
                {
                    if (_flameIds[i] != actor.EntityId)
                        continue;
                    for (var j = i + 1; j < _count; j++)
                        _flameIds[j - 1] = _flameIds[j];
                    _flameIds[--_count] = 0UL;
                    return;
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _count; i++)
            {
                if (!world.TryFindActor(_flameIds[i], out var flame) || flame.IsDead)
                    continue;

                var start = flame.PosXZ;
                var end = start + MechanicsMath.DirectionFromFacing(flame.FacingRad) * Length;
                var capsule = new HazardSpec
                {
                    Id = 342140u + (uint)i,
                    Shape = HazardShape.Capsule,
                    OriginXZ = start,
                    SecondaryXZ = end,
                    Param1 = Radius,
                    TargetPartyMask = PartyBitMask.All8,
                    StartSec = world.NowSec,
                    EndSec = world.NowSec + 1.5f,
                    DangerWeight = 1f
                };
                sink.SubmitHazard(in capsule);

                var circle = HazardSpec.Circle(start, Radius, world.NowSec, world.NowSec + 0.5f, id: 342160u + (uint)i, dangerWeight: 1.5f);
                sink.SubmitHazard(in circle);
            }
        }
    }

    private sealed class MokoSpearmanOrdersComponent : EncounterComponent
    {
        private const int MaxLines = 16;

        private struct Line
        {
            public Vector2 NextPosXZ;
            public Vector2 StepDirXZ;
            public float FacingRad;
            public float NextHitSec;
            public int Remaining;
        }

        private readonly uint _actorDataId;
        private readonly uint _actionId;
        private readonly float _length;
        private readonly float _halfWidth;
        private readonly float _backLength;
        private readonly float _stepDistance;
        private readonly int _totalSteps;
        private readonly int _maxShown;
        private readonly Line[] _lines = new Line[MaxLines];
        private int _count;

        public MokoSpearmanOrdersComponent(
            EncounterModule module,
            uint actorDataId,
            uint actionId,
            float length,
            float halfWidth,
            float backLength,
            float stepDistance,
            int totalSteps,
            int maxShown)
            : base(module)
        {
            _actorDataId = actorDataId;
            _actionId = actionId;
            _length = length;
            _halfWidth = halfWidth;
            _backLength = backLength;
            _stepDistance = stepDistance;
            _totalSteps = totalSteps;
            _maxShown = maxShown;
        }

        public override void Reset()
        {
            Array.Clear(_lines, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(_actionId);

        public override void OnActorPlayActionTimeline(in EncounterActor actor, ushort timelineId, float nowSec)
        {
            if (actor.DataId != _actorDataId || timelineId != 0x25E9 || _count >= MaxLines)
                return;

            var dir = MechanicsMath.DirectionFromFacing(actor.FacingRad);
            _lines[_count++] = new Line
            {
                NextPosXZ = actor.PosXZ,
                StepDirXZ = dir * _stepDistance,
                FacingRad = actor.FacingRad,
                NextHitSec = nowSec + 7.8f,
                Remaining = _totalSteps
            };
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != _actionId)
                return;

            var pos = caster.PosXZ;
            for (var i = 0; i < _count; i++)
            {
                if (Vector2.DistanceSquared(_lines[i].NextPosXZ, pos) > 1.5f)
                    continue;

                _lines[i].Remaining--;
                if (_lines[i].Remaining <= 0)
                {
                    for (var j = i + 1; j < _count; j++)
                        _lines[j - 1] = _lines[j];
                    _lines[--_count] = default;
                }
                else
                {
                    _lines[i].NextPosXZ = pos + _lines[i].StepDirXZ;
                    _lines[i].NextHitSec = nowSec + 0.6f;
                }
                return;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _count; i++)
            {
                ref readonly var line = ref _lines[i];
                var shown = line.Remaining < _maxShown ? line.Remaining : _maxShown;
                for (var s = 0; s < shown; s++)
                {
                    var pos = line.NextPosXZ + line.StepDirXZ * s;
                    var end = line.NextHitSec + (s * 0.6f);
                    var rect = HazardSpec.Rect(
                        pos, line.FacingRad, _length, _halfWidth,
                        world.NowSec, end, backLengthYalms: _backLength,
                        id: _actionId + (uint)(i * 16 + s),
                        dangerWeight: s == 0 ? 1.5f : 1f,
                        actionId: _actionId);
                    sink.SubmitHazard(in rect);
                }
            }
        }
    }

    private sealed class MokoGiriComponent : EncounterComponent
    {
        private enum SafeDir : byte { None = 0, Front = 1, Back = 2, Left = 3, Right = 4 }

        private const uint SidGiriDirection = 2970u;

        private struct GiriAoe
        {
            public Vector2 OriginXZ;
            public float FacingRad;
            public float EndSec;
        }

        private readonly GiriAoe[] _aoes = new GiriAoe[2];
        private int _count;
        private bool _hasCast;
        private Vector2 _initOrigin;
        private float _initFacing;
        private float _initEndSec;
        private SafeDir _nextDir;

        public MokoGiriComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_aoes, 0, _aoes.Length);
            _count = 0;
            _hasCast = false;
            _nextDir = SafeDir.None;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            for (var id = 34183u; id <= 34194u; id++)
                sink.RegisterOwnedActionId(id);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is >= 34183u and <= 34190u)
            {
                _hasCast = true;
                _initOrigin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _initFacing = cast.RotationRad;
                _initEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
                InitIfReady();
            }
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId != SidGiriDirection)
                return;

            _nextDir = status.ExtraParam switch
            {
                0x248 => SafeDir.Back,
                0x24A => SafeDir.Front,
                0x249 => SafeDir.Left,
                0x24B => SafeDir.Right,
                _ => SafeDir.None
            };
            InitIfReady();
        }

        private void InitIfReady()
        {
            if (_nextDir == SafeDir.None || !_hasCast || _count >= 2)
                return;

            var isSecond = _count == 1;
            var facing = _nextDir switch
            {
                SafeDir.Back => _initFacing,
                SafeDir.Front => isSecond ? _initFacing + MathF.PI : _initFacing,
                SafeDir.Left => isSecond ? _initFacing - (MathF.PI * 0.5f) : _initFacing,
                SafeDir.Right => isSecond ? _initFacing + (MathF.PI * 0.5f) : _initFacing,
                _ => _initFacing
            };

            _aoes[_count++] = new GiriAoe
            {
                OriginXZ = _initOrigin,
                FacingRad = MechanicsMath.NormalizeSignedAngle(facing),
                EndSec = isSecond ? _initEndSec + 3.5f : _initEndSec
            };
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (_count == 0 || cast.ActionId is < 34183u or > 34194u)
                return;

            if (_count == 2)
                _aoes[0] = _aoes[1];
            _aoes[--_count] = default;

            if (_count == 0)
            {
                _hasCast = false;
                _nextDir = SafeDir.None;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0)
                return;

            ref readonly var a = ref _aoes[0];
            var spec = HazardSpec.Cone(a.OriginXZ, a.FacingRad, 60f, 135f * DegToRad, world.NowSec, a.EndSec, id: 34183u, dangerWeight: 1.5f);
            sink.SubmitHazard(in spec);
        }
    }

    private sealed class MokoUpwellRestComponent : EncounterComponent
    {
        private const uint AidUpwellFirst = 34207u;
        private const uint AidUpwellRest = 34208u;
        private const int MaxLines = 16;

        private struct Line
        {
            public Vector2 NextPosXZ;
            public Vector2 StepDirXZ;
            public float FacingRad;
            public float NextHitSec;
            public int Remaining;
        }

        private readonly Line[] _lines = new Line[MaxLines];
        private int _count;

        public MokoUpwellRestComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_lines, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(AidUpwellRest);

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidUpwellFirst)
                return;

            var pos = caster.PosXZ;
            var center = Module.CurrentBounds.CenterXZ;
            var isCenter = Vector2.DistanceSquared(pos, center) <= 1f;
            var isNorth = MathF.Abs(pos.Y - 530f) < 0.5f;
            var isSouth = MathF.Abs(pos.Y - 550f) < 0.5f;
            var num1 = (isCenter || isSouth) ? 5 : 1;
            var num2 = (isCenter || isNorth) ? 5 : 1;

            var fwd = MechanicsMath.DirectionFromFacing(cast.RotationRad);
            // FFXIV XZ right-hand normal of (sin f, cos f) is (-cos f, sin f), matching BMR OrthoR().
            var orthoR = new Vector2(-fwd.Y, fwd.X);
            var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 8f;

            AddLine(pos + orthoR * 7.5f, orthoR * 5f, cast.RotationRad, endSec, num2);
            AddLine(pos - orthoR * 7.5f, -orthoR * 5f, MechanicsMath.NormalizeSignedAngle(cast.RotationRad + MathF.PI), endSec, num1);
        }

        private void AddLine(Vector2 first, Vector2 step, float facing, float endSec, int explosions)
        {
            if (_count >= MaxLines)
                return;
            _lines[_count++] = new Line
            {
                NextPosXZ = first,
                StepDirXZ = step,
                FacingRad = facing,
                NextHitSec = endSec,
                Remaining = explosions
            };
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidUpwellRest)
                return;

            var pos = caster.PosXZ;
            var rot = caster.FacingRad;
            for (var i = 0; i < _count; i++)
            {
                var angleDiff = MathF.Abs(MechanicsMath.AngleDelta(_lines[i].FacingRad, rot));
                if (Vector2.DistanceSquared(_lines[i].NextPosXZ, pos) > 9f || angleDiff > 0.05f)
                    continue;

                _lines[i].Remaining--;
                if (_lines[i].Remaining <= 0)
                {
                    for (var j = i + 1; j < _count; j++)
                        _lines[j - 1] = _lines[j];
                    _lines[--_count] = default;
                }
                else
                {
                    var fwd = MechanicsMath.DirectionFromFacing(_lines[i].FacingRad);
                    var orthoR = new Vector2(-fwd.Y, fwd.X);
                    _lines[i].NextPosXZ = pos + orthoR * 2.5f + _lines[i].StepDirXZ;
                    _lines[i].NextHitSec = nowSec + 2f;
                }
                return;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var deadline = world.NowSec + 5f;
            for (var i = 0; i < _count; i++)
            {
                ref readonly var line = ref _lines[i];
                var shown = line.Remaining < 2 ? line.Remaining : 2;
                for (var s = 0; s < shown; s++)
                {
                    var end = line.NextHitSec + (s * 2f);
                    if (end > deadline)
                        continue;
                    var pos = line.NextPosXZ + line.StepDirXZ * s;
                    var rect = HazardSpec.Rect(
                        pos, line.FacingRad, 30f, 2.5f, world.NowSec, end,
                        backLengthYalms: 30f,
                        id: AidUpwellRest + (uint)(i * 4 + s),
                        dangerWeight: s == 0 ? 1.5f : 1f,
                        actionId: AidUpwellRest);
                    sink.SubmitHazard(in rect);
                }
            }
        }
    }

    // -------------------------------------------------------------------------
    // V23 Gorai (0x3F5C)
    // -------------------------------------------------------------------------

    private sealed class V23GoraiModule : EcsEncounterModule
    {
        private static readonly Vector2 GoraiCenter = new(741f, -190f);
        private const uint OidWhiteBaboon = 0x3F5Du;

        public V23GoraiModule()
            : base(ArenaBoundsSpec.Rect(GoraiCenter, 22.5f, 22.5f))
        {
            RegisterComponents();
        }

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            b.BaseArena(ArenaBoundsSpec.Rect(GoraiCenter, 22.5f, 22.5f));
            b.SimpleAoe(34021u, HazardShape.Circle, 5f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(34023u, HazardShape.Cone, 60f, 22.5f * DegToRad, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(34024u, HazardShape.Cone, 60f, 22.5f * DegToRad, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(34039u, HazardShape.Circle, 3f, origin: AoeOriginSource.CastLocation);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 34045u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 34041u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 34030u, severity: 3, hintCode: "raidwide");
        }

        internal void SetArenaModifierSynced(ushort modifierId, short priority, ArenaModifierOp op, in ArenaBoundsSpec bounds, float requiredPlayerYBelow = float.NaN)
        {
            SetArenaModifier(modifierId, priority, op, in bounds, requiredPlayerYBelow);
            TriggerRuleSystem.UpsertArenaModifier(MechWorld, modifierId, priority, op, in bounds, requiredPlayerYBelow);
            MechWorld.FlushDestroyQueue();
            ArenaCompositionSystem.Run(MechWorld, Blueprint);
            CurrentBounds = MechWorld.EffectiveArenaBounds;
        }

        internal void ClearArenaModifierSynced(ushort modifierId)
        {
            ClearArenaModifier(modifierId);
            var idx = MechWorld.ArenaModifiers.FindByModifierId(modifierId);
            if (idx >= 0)
            {
                MechWorld.MarkDestroyBySlot(MechWorld.ArenaModifiers.DenseToSlot[idx]);
                MechWorld.FlushDestroyQueue();
            }
            ArenaCompositionSystem.Run(MechWorld, Blueprint);
            CurrentBounds = MechWorld.EffectiveArenaBounds;
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // Source: Endwalker/Variant/V2MountRokkon/V23Gorai/V23Gorai.cs
            ActivatePersistentComponent(new GoraiArenaChangeComponent(this));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [OidWhiteBaboon], priority: 1, reasonCode: "white_baboon"));
            ActivatePersistentComponent(new GoraiMalformedPrayerComponent(this));
            ActivatePersistentComponent(new GoraiFlameAndSulphurComponent(this));
            ActivatePersistentComponent(new ConcentricAoeComponent(this, [34026u, 34027u, 34028u], [0f, 10f, 20f], [10f, 20f, 30f], intervalSec: 2f));
            ActivatePersistentComponent(new RotatingAoeComponent(this, 34043u, 34044u, HazardShape.Cross, 60f, 10f, -22.5f * DegToRad, 3.7f, maxRotations: 5));
            ActivatePersistentComponent(new RotatingAoeComponent(this, 34042u, 34044u, HazardShape.Cross, 60f, 10f, 22.5f * DegToRad, 3.7f, maxRotations: 5));
            ActivatePersistentComponent(new GoraiThundercallComponent(this));

            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 6f, 0f, actionId: 34047u, iconId: 344u, tetherId: 0u, isTankBuster: true));
            ActivatePersistentComponent(new DelayedCastHintComponent(this, 34048u, 34049u, 0.5f, CombatHintKind.Raidwide, 3, "raidwide"));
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
                _triggerAtSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f) + delaySec;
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

        private sealed class GoraiArenaChangeComponent : EncounterComponent
        {
            private const ushort ModIdArenaShrink = 10;
            private const short ModPrioArenaShrink = 20;
            private const ushort ModIdOctagonCutouts = 20;
            private const short ModPrioOctagonCutouts = 30;
            private static readonly Vector2[] OctagonCenters =
            [
                new(731f, -200f),
                new(751f, -200f),
                new(731f, -180f),
                new(751f, -180f),
            ];
            private const float OctagonOuterRadius = 9.698552f;

            private readonly bool[] _octagonActive = new bool[4];
            private float _halfSize = 22.5f;
            private bool _dangerActive;
            private float _dangerEndSec;

            public GoraiArenaChangeComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_octagonActive, 0, 4);
                _halfSize = 22.5f;
                _dangerActive = false;
                _dangerEndSec = 0f;
                if (Module is V23GoraiModule ecs)
                {
                    ecs.ClearArenaModifierSynced(ModIdOctagonCutouts);
                    ecs.ClearArenaModifierSynced(ModIdArenaShrink);
                }
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == 34048u && _halfSize > 21f)
                {
                    _dangerActive = true;
                    _dangerEndSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f) + 0.5f;
                }
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.Index == 0x16 && mapEffect.State == 0x00020001u)
                {
                    _halfSize = 20f;
                    _dangerActive = false;
                    ApplyBounds();
                }
                else if (mapEffect.Index is >= 0x3D and <= 0x40 && mapEffect.State != 0x00020001u)
                {
                    var slot = mapEffect.Index - 0x3D;
                    _octagonActive[slot] = mapEffect.State == 0x00200010u;
                    ApplyBounds();
                }
            }

            private void ApplyBounds()
            {
                Span<ArenaCutout> cutouts = stackalloc ArenaCutout[4];
                var count = 0;
                for (var i = 0; i < 4; i++)
                {
                    if (_octagonActive[i])
                        cutouts[count++] = ArenaCutout.Circle(OctagonCenters[i], OctagonOuterRadius);
                }

                if (Module is not V23GoraiModule ecs)
                    return;
                if (_halfSize <= 20f)
                {
                    var shrunk = ArenaBoundsSpec.Rect(GoraiCenter, 20f, 20f);
                    ecs.SetArenaModifierSynced(ModIdArenaShrink, ModPrioArenaShrink, ArenaModifierOp.ReplaceOuter, in shrunk);
                }
                else
                {
                    ecs.ClearArenaModifierSynced(ModIdArenaShrink);
                }
                if (count == 0)
                {
                    ecs.ClearArenaModifierSynced(ModIdOctagonCutouts);
                }
                else
                {
                    var withCutouts = ArenaBoundsSpec.CustomMultiDiff(GoraiCenter, 20f, 20f, cutouts[..count]);
                    ecs.SetArenaModifierSynced(ModIdOctagonCutouts, ModPrioOctagonCutouts, ArenaModifierOp.ReplaceOuter, in withCutouts);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                sink.SetArenaBounds(Module.CurrentBounds);
                if (_dangerActive && _halfSize > 21f)
                    EmitSquareShrinkDanger(sink, GoraiCenter, _halfSize, 20f, world.NowSec, _dangerEndSec, 340480u);
            }
        }

        private sealed class GoraiMalformedPrayerComponent : EncounterComponent
        {
            private const uint AidBurst = 34018u;
            private const uint AidImpure1 = 34023u;
            private const uint AidImpure2 = 34024u;
            private const int MaxTowers = 8;

            private struct TowerItem
            {
                public Vector2 CenterXZ;
                public float EndSec;
            }

            private readonly TowerItem[] _towers = new TowerItem[MaxTowers];
            private int _count;
            private int _impureActive;

            public GoraiMalformedPrayerComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_towers, 0, _count);
                _count = 0;
                _impureActive = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(AidBurst);

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is AidImpure1 or AidImpure2)
                    _impureActive++;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is AidImpure1 or AidImpure2 && _impureActive > 0)
                    _impureActive--;
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.State != 0x00020001u || _count >= MaxTowers)
                    return;

                Vector2 pos = mapEffect.Index switch
                {
                    0x1F => new(741f, -201f),
                    0x20 => new(748.778f, -197.778f),
                    0x21 => new(752f, -190f),
                    0x22 => new(748.778f, -182.222f),
                    0x23 => new(741f, -179f),
                    0x24 => new(733.222f, -182.222f),
                    0x25 => new(730f, -190f),
                    0x26 => new(733.222f, -197.778f),
                    _ => Vector2.Zero
                };
                if (pos == Vector2.Zero)
                    return;

                _towers[_count++] = new TowerItem { CenterXZ = pos, EndSec = mapEffect.ObservedAtSec + 9f };
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_count == 0 || cast.ActionId != AidBurst)
                    return;

                for (var i = 1; i < _count; i++)
                    _towers[i - 1] = _towers[i];
                _towers[--_count] = default;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;

                ref readonly var active = ref _towers[0];
                var insideFirst = Vector2.DistanceSquared(world.Player.PosXZ, active.CenterXZ) <= 16f;
                if (_impureActive > 0 && !insideFirst)
                {
                    var centerGoal = new GoalHintSpec
                    {
                        Kind = GoalHintKind.SoakDisk,
                        TargetXZ = GoraiCenter,
                        RadiusYalms = 3f,
                        TargetPartyMask = PartyBitMask.All8,
                        Weight = 1.5f,
                        StartSec = world.NowSec,
                        EndSec = active.EndSec,
                        IsMandatory = false
                    };
                    sink.SubmitGoal(in centerGoal);
                }
                else
                {
                    var soakGoal = new GoalHintSpec
                    {
                        Kind = GoalHintKind.SoakDisk,
                        TargetXZ = active.CenterXZ,
                        RadiusYalms = 4f,
                        TargetPartyMask = PartyBitMask.All8,
                        Weight = 2f,
                        StartSec = world.NowSec,
                        EndSec = active.EndSec,
                        IsMandatory = true
                    };
                    sink.SubmitGoal(in soakGoal);
                }
            }
        }

        private sealed class GoraiFlameAndSulphurComponent : EncounterComponent
        {
            private const uint OidFlame = 0x1EB893u;
            private const uint OidRock = 0x1EB894u;
            private const uint AidExpand = 34008u;
            private const uint AidSplit = 34009u;
            private const uint AidFireExpand = 34010u;
            private const uint AidFireSplit = 34011u;
            private const uint AidRockExpand = 34013u;
            private const uint AidRockSplit = 34014u;
            private const int MaxAoes = 16;

            private struct AoeItem
            {
                public HazardShape Shape;
                public Vector2 OriginXZ;
                public float FacingRad;
                public float Param1;
                public float Param2;
                public float EndSec;
            }

            private readonly AoeItem[] _aoes = new AoeItem[MaxAoes];
            private int _count;
            private byte _pendingMode;
            private float _pendingEndSec;

            public GoraiFlameAndSulphurComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_aoes, 0, _count);
                _count = 0;
                _pendingMode = 0;
                _pendingEndSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidFireExpand);
                sink.RegisterOwnedActionId(AidFireSplit);
                sink.RegisterOwnedActionId(AidRockExpand);
                sink.RegisterOwnedActionId(AidRockSplit);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidExpand)
                {
                    _pendingMode = 1;
                    _pendingEndSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f) + 3.1f;
                }
                else if (cast.ActionId == AidSplit)
                {
                    _pendingMode = 2;
                    _pendingEndSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f) + 3.1f;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_pendingMode == 0)
                    return;

                var mode = _pendingMode;
                var endSec = _pendingEndSec;
                _pendingMode = 0;

                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var actor = ref world.Actors[i];
                    if (actor.DataId == OidFlame)
                    {
                        if (mode == 1)
                        {
                            Add(HazardShape.Rect, actor.PosXZ, actor.FacingRad, 46f, 5f, endSec);
                        }
                        else
                        {
                            var fwd = MechanicsMath.DirectionFromFacing(actor.FacingRad);
                            var orthoL = new Vector2(-fwd.Y, fwd.X) * 7.5f;
                            Add(HazardShape.Rect, actor.PosXZ + orthoL, actor.FacingRad, 46f, 2.5f, endSec);
                            Add(HazardShape.Rect, actor.PosXZ - orthoL, actor.FacingRad, 46f, 2.5f, endSec);
                        }
                    }
                    else if (actor.DataId == OidRock)
                    {
                        if (mode == 1)
                            Add(HazardShape.Circle, actor.PosXZ, 0f, 11f, 0f, endSec);
                        else
                            Add(HazardShape.Donut, actor.PosXZ, 0f, 16f, 5f, endSec);
                    }
                }
            }

            private void Add(HazardShape shape, Vector2 origin, float facing, float p1, float p2, float endSec)
            {
                if (_count >= MaxAoes)
                    return;
                _aoes[_count++] = new AoeItem
                {
                    Shape = shape,
                    OriginXZ = origin,
                    FacingRad = facing,
                    Param1 = p1,
                    Param2 = p2,
                    EndSec = endSec
                };
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is AidFireExpand or AidFireSplit or AidRockExpand or AidRockSplit)
                {
                    Array.Clear(_aoes, 0, _count);
                    _count = 0;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var a = ref _aoes[i];
                    var spec = a.Shape switch
                    {
                        HazardShape.Rect => HazardSpec.Rect(a.OriginXZ, a.FacingRad, a.Param1, a.Param2, world.NowSec, a.EndSec, id: 340080u + (uint)i),
                        HazardShape.Donut => HazardSpec.Donut(a.OriginXZ, a.Param2, a.Param1, world.NowSec, a.EndSec, id: 340080u + (uint)i),
                        _ => HazardSpec.Circle(a.OriginXZ, a.Param1, world.NowSec, a.EndSec, id: 340080u + (uint)i)
                    };
                    sink.SubmitHazard(in spec);
                }
            }
        }

        private sealed class GoraiThundercallComponent : EncounterComponent
        {
            private const uint OidOrb = 0x3F60u;
            private const uint SidSmallOrb = 2970u;
            private const uint AidShockSmall = 34036u;
            private const uint AidShockLarge = 34037u;
            private const int MaxAoes = 8;

            private struct OrbAoe
            {
                public Vector2 OriginXZ;
                public float Radius;
                public float EndSec;
            }

            private readonly OrbAoe[] _aoes = new OrbAoe[MaxAoes];
            private int _count;
            private int _createdCounter;
            private ulong _pendingSmallOrbId;
            private float _pendingEndSec;

            public GoraiThundercallComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_aoes, 0, _aoes.Length);
                _count = 0;
                _createdCounter = 0;
                _pendingSmallOrbId = 0UL;
                _pendingEndSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidShockSmall);
                sink.RegisterOwnedActionId(AidShockLarge);
            }

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (_createdCounter < 2 && actor.DataId == OidOrb && _count < MaxAoes)
                {
                    _aoes[_count++] = new OrbAoe { OriginXZ = actor.PosXZ, Radius = 18f, EndSec = nowSec + 10.8f };
                    _createdCounter++;
                }
            }

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (actor.DataId == OidOrb && status.StatusId == SidSmallOrb)
                {
                    _pendingSmallOrbId = actor.EntityId;
                    _pendingEndSec = nowSec + 10f;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_pendingSmallOrbId == 0UL)
                    return;

                var smallId = _pendingSmallOrbId;
                var endSec = _pendingEndSec;
                _pendingSmallOrbId = 0UL;

                for (var i = 0; i < world.Actors.Length && _count < MaxAoes; i++)
                {
                    ref readonly var orb = ref world.Actors[i];
                    if (orb.DataId != OidOrb || orb.IsDead)
                        continue;

                    _aoes[_count++] = new OrbAoe
                    {
                        OriginXZ = orb.PosXZ,
                        Radius = orb.EntityId == smallId ? 8f : 18f,
                        EndSec = endSec
                    };
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is AidShockSmall or AidShockLarge)
                {
                    Array.Clear(_aoes, 0, _count);
                    _count = 0;
                    _createdCounter = 0;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var a = ref _aoes[i];
                    var circle = HazardSpec.Circle(a.OriginXZ, a.Radius, world.NowSec, a.EndSec, id: 340360u + (uint)i, actionId: a.Radius <= 8.5f ? AidShockSmall : AidShockLarge);
                    sink.SubmitHazard(in circle);
                }
            }
        }
    }

    // -------------------------------------------------------------------------
    // V24 Shishio (0x3F40)
    // -------------------------------------------------------------------------

    private sealed class V24ShishioModule : EcsEncounterModule
    {
        private static readonly Vector2 ShishioCenter = new(-40f, -300f);

        public V24ShishioModule()
            : base(ArenaBoundsSpec.Rect(ShishioCenter, 20f, 20f))
        {
            RegisterComponents();
        }

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            b.BaseArena(ArenaBoundsSpec.Rect(ShishioCenter, 20f, 20f));
            b.SimpleAoe(33763u, HazardShape.Rect, 100f, 1f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(33764u, HazardShape.Rect, 100f, 3f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(33765u, HazardShape.Rect, 100f, 6f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(33757u, HazardShape.Rect, 60f, 7f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(34725u, HazardShape.Rect, 60f, 7f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(34732u, HazardShape.Rect, 60f, 7f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(33766u, HazardShape.Rect, 20f, 6f, origin: AoeOriginSource.SourceActor, isCharge: true);
            b.SimpleAoe(33773u, HazardShape.Circle, 6f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(33771u, HazardShape.Circle, 6f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(33762u, HazardShape.Circle, 6f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(34809u, HazardShape.Circle, 6f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(34811u, HazardShape.Circle, 6f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(34604u, HazardShape.Circle, 6f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(33776u, HazardShape.Cone, 40f, 90f * DegToRad, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(33777u, HazardShape.Cone, 40f, 90f * DegToRad, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(33775u, HazardShape.Circle, 5f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(33774u, HazardShape.Rect, 20f, 4f, origin: AoeOriginSource.SourceActor, isCharge: true);
            b.SimpleAoe(33780u, HazardShape.Donut, 30f, 8f, origin: AoeOriginSource.CastLocation);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 33781u, severity: 3, hintCode: "raidwide");
        }

        internal void SetArenaModifierSynced(ushort modifierId, short priority, ArenaModifierOp op, in ArenaBoundsSpec bounds, float requiredPlayerYBelow = float.NaN)
        {
            SetArenaModifier(modifierId, priority, op, in bounds, requiredPlayerYBelow);
            TriggerRuleSystem.UpsertArenaModifier(MechWorld, modifierId, priority, op, in bounds, requiredPlayerYBelow);
            MechWorld.FlushDestroyQueue();
            ArenaCompositionSystem.Run(MechWorld, Blueprint);
            CurrentBounds = MechWorld.EffectiveArenaBounds;
        }

        internal void ClearArenaModifierSynced(ushort modifierId)
        {
            ClearArenaModifier(modifierId);
            var idx = MechWorld.ArenaModifiers.FindByModifierId(modifierId);
            if (idx >= 0)
            {
                MechWorld.MarkDestroyBySlot(MechWorld.ArenaModifiers.DenseToSlot[idx]);
                MechWorld.FlushDestroyQueue();
            }
            ArenaCompositionSystem.Run(MechWorld, Blueprint);
            CurrentBounds = MechWorld.EffectiveArenaBounds;
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // Source: Endwalker/Variant/V2MountRokkon/V24Shishio/V24Shishio.cs
            ActivatePersistentComponent(new ShishioArenaChangeComponent(this));
            ActivatePersistentComponent(new ShishioRokujoComponent(this));
            ActivatePersistentComponent(new ShishioLevinburstComponent(this));
            ActivatePersistentComponent(new ShishioReisho2Component(this));
            ActivatePersistentComponent(new ShishioFocusedTremorYokiUzuComponent(this));

            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 60f, 7f, actionId: 33782u, iconId: 471u, tetherId: 0u, isTankBuster: true));
        }

        private sealed class ShishioArenaChangeComponent : EncounterComponent
        {
            private const ushort ModIdCircleArena = 10;
            private const short ModPrioCircleArena = 20;
            private bool _isCircle;
            private bool _dangerActive;
            private float _dangerEndSec;

            public ShishioArenaChangeComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _isCircle = false;
                _dangerActive = false;
                _dangerEndSec = 0f;
                if (Module is V24ShishioModule ecs)
                    ecs.ClearArenaModifierSynced(ModIdCircleArena);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == 33751u)
                {
                    _dangerActive = true;
                    _dangerEndSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 3f) + 0.7f;
                }
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.Index != 0x64)
                    return;

                if (mapEffect.State == 0x00020001u)
                {
                    _isCircle = true;
                    _dangerActive = false;
                    if (Module is V24ShishioModule ecs)
                    {
                        var circle = ArenaBoundsSpec.Circle(ShishioCenter, 20f);
                        ecs.SetArenaModifierSynced(ModIdCircleArena, ModPrioCircleArena, ArenaModifierOp.ReplaceOuter, in circle);
                    }
                }
                else if (mapEffect.State == 0x00080004u)
                {
                    _isCircle = false;
                    if (Module is V24ShishioModule ecs)
                        ecs.ClearArenaModifierSynced(ModIdCircleArena);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                sink.SetArenaBounds(_isCircle
                    ? ArenaBoundsSpec.Circle(ShishioCenter, 20f)
                    : ArenaBoundsSpec.Rect(ShishioCenter, 20f, 20f));

                if (_dangerActive)
                {
                    var donut = HazardSpec.Donut(ShishioCenter, 20f, 28f, world.NowSec, _dangerEndSec, id: 337510u, actionId: 33751u);
                    sink.SubmitHazard(in donut);
                }
            }
        }

        private sealed class ShishioRokujoComponent : EncounterComponent
        {
            private const uint OidRaiun = 0x3F41u;
            private const uint AidSmokeaterAbsorb = 33754u;
            private const uint AidOnce = 33757u;
            private const uint AidTwice = 34725u;
            private const uint AidThriceVisual = 34726u;
            private const uint AidLevin1 = 33758u;
            private const uint AidLevin2 = 33759u;
            private const uint AidLevin3 = 33760u;
            private const int MaxClouds = 24;
            private const int MaxAoes = 32;

            private struct Cloud
            {
                public ulong EntityId;
                public Vector2 PosXZ;
            }

            private struct CloudAoe
            {
                public Vector2 OriginXZ;
                public float Radius;
                public float EndSec;
            }

            private readonly Cloud[] _clouds = new Cloud[MaxClouds];
            private int _cloudCount;
            private readonly CloudAoe[] _aoes = new CloudAoe[MaxAoes];
            private int _aoeCount;

            public ShishioRokujoComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_clouds, 0, _cloudCount);
                _cloudCount = 0;
                Array.Clear(_aoes, 0, _aoeCount);
                _aoeCount = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidLevin1);
                sink.RegisterOwnedActionId(AidLevin2);
                sink.RegisterOwnedActionId(AidLevin3);
            }

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId == OidRaiun && _cloudCount < MaxClouds)
                    _clouds[_cloudCount++] = new Cloud { EntityId = actor.EntityId, PosXZ = actor.PosXZ };
            }

            public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId == OidRaiun)
                    RemoveCloud(actor.EntityId);
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidSmokeaterAbsorb)
                    RemoveCloud(caster.EntityId);
            }

            private void RemoveCloud(ulong entityId)
            {
                for (var i = 0; i < _cloudCount; i++)
                {
                    if (_clouds[i].EntityId != entityId)
                        continue;
                    for (var j = i + 1; j < _cloudCount; j++)
                        _clouds[j - 1] = _clouds[j];
                    _clouds[--_cloudCount] = default;
                    return;
                }
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                var baseEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + 7.5f;
                switch (cast.ActionId)
                {
                    case AidOnce:
                        Propagate(caster.PosXZ, cast.RotationRad, 8f, baseEnd + 1f, isOnce: true, baseEnd);
                        break;
                    case AidTwice:
                        Propagate(caster.PosXZ, cast.RotationRad, 12f, baseEnd + 1.6f, isOnce: false, baseEnd);
                        break;
                    case AidThriceVisual:
                        for (var i = 0; i < _cloudCount && _aoeCount < MaxAoes; i++)
                            _aoes[_aoeCount++] = new CloudAoe { OriginXZ = _clouds[i].PosXZ, Radius = 23f, EndSec = baseEnd + 7.1f };
                        break;
                }
            }

            private void Propagate(Vector2 origin, float facingRad, float radius, float initialEnd, bool isOnce, float baseEnd)
            {
                for (var i = _cloudCount - 1; i >= 0; i--)
                {
                    if (IsPointInRect(_clouds[i].PosXZ, origin, facingRad, 30f, 30f, 7f))
                    {
                        if (_aoeCount < MaxAoes)
                            _aoes[_aoeCount++] = new CloudAoe { OriginXZ = _clouds[i].PosXZ, Radius = radius, EndSec = initialEnd };
                        RemoveCloudAt(i);
                    }
                }

                Span<int> nextIndices = stackalloc int[MaxClouds];
                var rSq = radius * radius;
                while (_cloudCount > 0 && _aoeCount < MaxAoes)
                {
                    var waveCount = 0;
                    var checkStart = _aoeCount > 2 ? _aoeCount - 2 : 0;
                    var checkEnd = _aoeCount;

                    for (var i = _cloudCount - 1; i >= 0; i--)
                    {
                        for (var j = checkStart; j < checkEnd; j++)
                        {
                            if (Vector2.DistanceSquared(_aoes[j].OriginXZ, _clouds[i].PosXZ) <= rSq)
                            {
                                nextIndices[waveCount++] = i;
                                break;
                            }
                        }
                    }

                    if (waveCount == 0)
                        break;

                    var nextDelay = isOnce ? (1f + MathF.Ceiling(checkEnd / 2f)) : 3.1f;
                    var nextEnd = baseEnd + nextDelay;
                    for (var k = 0; k < waveCount; k++)
                    {
                        var idx = nextIndices[k];
                        if (_aoeCount < MaxAoes)
                            _aoes[_aoeCount++] = new CloudAoe { OriginXZ = _clouds[idx].PosXZ, Radius = radius, EndSec = nextEnd };
                        RemoveCloudAt(idx);
                    }
                }
            }

            private void RemoveCloudAt(int index)
            {
                for (var j = index + 1; j < _cloudCount; j++)
                    _clouds[j - 1] = _clouds[j];
                _clouds[--_cloudCount] = default;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_aoeCount == 0 || cast.ActionId is not (AidLevin1 or AidLevin2 or AidLevin3))
                    return;

                for (var i = 1; i < _aoeCount; i++)
                    _aoes[i - 1] = _aoes[i];
                _aoes[--_aoeCount] = default;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var max = _aoeCount < 6 ? _aoeCount : 6;
                for (var i = 0; i < max; i++)
                {
                    ref readonly var a = ref _aoes[i];
                    var weight = (_aoeCount > 2 && i < 2) ? 1.5f : 1f;
                    var circle = HazardSpec.Circle(a.OriginXZ, a.Radius, world.NowSec, a.EndSec, id: 337580u + (uint)i, dangerWeight: weight);
                    sink.SubmitHazard(in circle);
                }
            }
        }

        private sealed class ShishioLevinburstComponent : EncounterComponent
        {
            private const uint OidRairin = 0x3F42u;
            private const uint AidLevinburst = 33767u;
            private const int MaxItems = 12;

            private struct BurstItem
            {
                public Vector2 OriginXZ;
                public float FacingRad;
                public float EndSec;
            }

            private readonly BurstItem[] _items = new BurstItem[MaxItems];
            private int _count;

            public ShishioLevinburstComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_items, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(AidLevinburst);

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId == OidRairin && _count < MaxItems)
                {
                    _items[_count++] = new BurstItem
                    {
                        OriginXZ = actor.PosXZ,
                        FacingRad = actor.FacingRad,
                        EndSec = nowSec + 6.9f
                    };
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidLevinburst)
                {
                    Array.Clear(_items, 0, _count);
                    _count = 0;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var item = ref _items[i];
                    var rect = HazardSpec.Rect(
                        item.OriginXZ, item.FacingRad, 5f, 20f,
                        world.NowSec, item.EndSec, backLengthYalms: 5f, id: AidLevinburst + (uint)i, actionId: AidLevinburst);
                    sink.SubmitHazard(in rect);
                }
            }
        }

        private sealed class ShishioReisho2Component : EncounterComponent
        {
            private const uint OidHauntingThrall = 0x3F47u;
            private const uint AidReishoFirst = 34604u;
            private const uint AidReishoRest = 33778u;
            private const uint AidThunderVortex = 33780u;

            private bool _started;
            private int _numCasts;

            public ShishioReisho2Component(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _started = false;
                _numCasts = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(AidReishoRest);

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidReishoFirst)
                    _started = true;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidReishoRest)
                    _numCasts++;
                else if (cast.ActionId == AidThunderVortex)
                {
                    _started = false;
                    _numCasts = 0;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_started || _numCasts >= 20)
                    return;

                var idx = 0u;
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var actor = ref world.Actors[i];
                    if (actor.DataId != OidHauntingThrall || actor.IsDead)
                        continue;

                    var circle = HazardSpec.Circle(actor.PosXZ, 6f, world.NowSec, world.NowSec + 1f, id: AidReishoRest + idx++, actionId: AidReishoRest);
                    sink.SubmitHazard(in circle);
                }
            }
        }

        private sealed class ShishioFocusedTremorYokiUzuComponent : EncounterComponent
        {
            private const uint AidYokiUzu = 33772u;
            private const uint SidSixFulmsUnder = 567u;

            private bool _hasRect;
            private Vector2 _rectOrigin;
            private float _rectFacing;
            private bool _yokiActive;
            private Vector2 _yokiOrigin;
            private float _yokiEndSec;

            public ShishioFocusedTremorYokiUzuComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _hasRect = false;
                _yokiActive = false;
                _yokiEndSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(AidYokiUzu);

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidYokiUzu)
                {
                    _yokiActive = true;
                    _yokiOrigin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    _yokiEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 8f;
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidYokiUzu)
                    _yokiActive = false;
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.State == 0x00020001u)
                {
                    switch (mapEffect.Index)
                    {
                        case 0x67:
                            _hasRect = true;
                            _rectOrigin = new Vector2(ShishioCenter.X - 20f, ShishioCenter.Y);
                            _rectFacing = 90f * DegToRad;
                            break;
                        case 0x65:
                            _hasRect = true;
                            _rectOrigin = new Vector2(ShishioCenter.X + 20f, ShishioCenter.Y);
                            _rectFacing = -90f * DegToRad;
                            break;
                        case 0x66:
                            _hasRect = true;
                            _rectOrigin = new Vector2(ShishioCenter.X, ShishioCenter.Y - 20f);
                            _rectFacing = 0f;
                            break;
                        case 0x68:
                            _hasRect = true;
                            _rectOrigin = new Vector2(ShishioCenter.X, ShishioCenter.Y + 20f);
                            _rectFacing = 180f * DegToRad;
                            break;
                        default:
                            _hasRect = false;
                            break;
                    }
                }
                else if (mapEffect.State == 0x00080004u && mapEffect.Index is 0x65 or 0x66 or 0x67 or 0x68)
                {
                    _hasRect = false;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var hasSixFulms = world.TryGetStatus(world.Player.EntityId, SidSixFulmsUnder, out var status);
                if (_yokiActive)
                {
                    // YokiUzu hits within 23y; step into the quicksand edge zone beyond 23y to survive.
                    var innerDanger = HazardSpec.Circle(_yokiOrigin, 23f, world.NowSec, _yokiEndSec, id: AidYokiUzu, actionId: AidYokiUzu, dangerWeight: 2f);
                    sink.SubmitHazard(in innerDanger);

                    if (!hasSixFulms || status.RemainingSec <= 8f)
                    {
                        var sprint = new SprintWindowSpec
                        {
                            WindowId = AidYokiUzu,
                            Priority = SprintPriority.ContingencySafety,
                            StartSec = world.NowSec,
                            EndSec = _yokiEndSec,
                            MinDistanceYalms = 10f,
                            ReasonCode = "yoki_uzu_quicksand"
                        };
                        sink.SubmitSprintWindow(in sprint);
                    }
                }
                else if (_hasRect)
                {
                    var endSec = hasSixFulms ? world.NowSec + MathF.Max(0.5f, status.RemainingSec) : world.NowSec + 10f;
                    var quicksand = HazardSpec.Rect(_rectOrigin, _rectFacing, 30f, 20f, world.NowSec, endSec, id: 337690u, dangerWeight: 1f, actionId: AidYokiUzu);
                    sink.SubmitHazard(in quicksand);
                }
            }
        }
    }

    // -------------------------------------------------------------------------
    // V25 Enenra (0x3EAD)
    // -------------------------------------------------------------------------

    private sealed class V25EnenraModule : EcsEncounterModule
    {
        private static readonly Vector2 EnenraCenter = new(900f, -900f);

        public V25EnenraModule()
            : base(ArenaBoundsSpec.Circle(EnenraCenter, 20.5f))
        {
            RegisterComponents();
        }

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            b.BaseArena(ArenaBoundsSpec.Circle(EnenraCenter, 20.5f));
            b.SimpleAoe(32851u, HazardShape.Circle, 16f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(32848u, HazardShape.Circle, 8f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(32855u, HazardShape.Circle, 6f, origin: AoeOriginSource.CastLocation);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 32834u, severity: 3, hintCode: "raidwide");
        }

        internal void SetArenaModifierSynced(ushort modifierId, short priority, ArenaModifierOp op, in ArenaBoundsSpec bounds, float requiredPlayerYBelow = float.NaN)
        {
            SetArenaModifier(modifierId, priority, op, in bounds, requiredPlayerYBelow);
            TriggerRuleSystem.UpsertArenaModifier(MechWorld, modifierId, priority, op, in bounds, requiredPlayerYBelow);
            MechWorld.FlushDestroyQueue();
            ArenaCompositionSystem.Run(MechWorld, Blueprint);
            CurrentBounds = MechWorld.EffectiveArenaBounds;
        }

        internal void ClearArenaModifierSynced(ushort modifierId)
        {
            ClearArenaModifier(modifierId);
            var idx = MechWorld.ArenaModifiers.FindByModifierId(modifierId);
            if (idx >= 0)
            {
                MechWorld.MarkDestroyBySlot(MechWorld.ArenaModifiers.DenseToSlot[idx]);
                MechWorld.FlushDestroyQueue();
            }
            ArenaCompositionSystem.Run(MechWorld, Blueprint);
            CurrentBounds = MechWorld.EffectiveArenaBounds;
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // Source: Endwalker/Variant/V2MountRokkon/V25Enenra/V25Enenra.cs
            ActivatePersistentComponent(new EnenraArenaChangeComponent(this));
            ActivatePersistentComponent(new ConcentricAoeComponent(this, [32840u, 32841u, 32842u, 32843u], [0f, 6f, 12f, 18f], [6f, 12f, 18f, 24f], intervalSec: 2f));
            ActivatePersistentComponent(new ClearingSmokeHintComponent(this));
            ActivatePersistentComponent(new IntoTheFireComponent(this));

            ActivatePersistentComponent(new KnockbackComponent(this, 32850u, 16f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 6f, 0f, actionId: 32854u, iconId: 0u, tetherId: 0u, isTankBuster: true));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 60f, 5f, actionId: 0u, iconId: 0u, tetherId: 17u, isTankBuster: false));
        }

        private sealed class EnenraArenaChangeComponent : EncounterComponent
        {
            private const ushort ModIdArenaShrink = 10;
            private const short ModPrioArenaShrink = 20;
            private float _radius = 20.5f;
            private bool _dangerActive;
            private float _dangerEndSec;

            public EnenraArenaChangeComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _radius = 20.5f;
                _dangerActive = false;
                _dangerEndSec = 0f;
                if (Module is V25EnenraModule ecs)
                    ecs.ClearArenaModifierSynced(ModIdArenaShrink);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == 32834u && _radius > 20f)
                {
                    _dangerActive = true;
                    _dangerEndSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f) + 2.9f;
                }
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.Index == 0x28 && mapEffect.State == 0x00020001u)
                {
                    _radius = 20f;
                    _dangerActive = false;
                    if (Module is V25EnenraModule ecs)
                    {
                        var circle = ArenaBoundsSpec.Circle(EnenraCenter, 20f);
                        ecs.SetArenaModifierSynced(ModIdArenaShrink, ModPrioArenaShrink, ArenaModifierOp.ReplaceOuter, in circle);
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                sink.SetArenaBounds(ArenaBoundsSpec.Circle(EnenraCenter, _radius));
                if (_dangerActive && _radius > 20f)
                {
                    var donut = HazardSpec.Donut(EnenraCenter, 20f, 21f, world.NowSec, _dangerEndSec, id: 328340u, actionId: 32834u);
                    sink.SubmitHazard(in donut);
                }
            }
        }

        private sealed class ClearingSmokeHintComponent : EncounterComponent
        {
            private const uint AidClearingSmoke = 32850u;
            private const uint AidSmoldering = 32848u;

            private bool _kbActive;
            private float _kbEndSec;
            private int _smolderingCount;

            public ClearingSmokeHintComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _kbActive = false;
                _kbEndSec = 0f;
                _smolderingCount = 0;
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidClearingSmoke)
                {
                    _kbActive = true;
                    _kbEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 11.5f;
                }
                else if (cast.ActionId == AidSmoldering)
                {
                    _smolderingCount++;
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidClearingSmoke)
                    _kbActive = false;
                else if (cast.ActionId == AidSmoldering && _smolderingCount > 0)
                    _smolderingCount--;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_kbActive || _smolderingCount <= 0)
                    return;

                var goal = new GoalHintSpec
                {
                    Kind = GoalHintKind.SoakDisk,
                    TargetXZ = EnenraCenter,
                    RadiusYalms = 4f,
                    TargetPartyMask = PartyBitMask.All8,
                    Weight = 1.5f,
                    StartSec = world.NowSec,
                    EndSec = _kbEndSec,
                    IsMandatory = false
                };
                sink.SubmitGoal(in goal);
            }
        }

        private sealed class IntoTheFireComponent : EncounterComponent
        {
            private const uint OidSmoke1 = 0x1EB88Fu;
            private const uint OidSmoke2 = 0x1EB890u;
            private const uint OidSmoke3 = 0x1EB891u;
            private const uint AidIntoTheFire = 32856u;
            private const float DiagonalOffset = 15.556349f;
            private const int MaxItems = 8;

            private struct FireItem
            {
                public Vector2 OriginXZ;
                public float FacingRad;
                public float EndSec;
            }

            private readonly FireItem[] _items = new FireItem[MaxItems];
            private int _count;

            public IntoTheFireComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_items, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(AidIntoTheFire);

            public override void OnActorEAnim(in EncounterActor actor, ushort param1, ushort param2, float nowSec)
            {
                var state = ((uint)param1 << 16) | param2;
                if (state != 0x00010002u || _count >= MaxItems)
                    return;

                var rot = actor.FacingRad;
                Vector2 offset;
                float facing;
                switch (actor.DataId)
                {
                    case OidSmoke1:
                        offset = MechanicsMath.DirectionFromFacing(rot - (45f * DegToRad)) * DiagonalOffset;
                        facing = rot + (90f * DegToRad);
                        break;
                    case OidSmoke2:
                        offset = MechanicsMath.DirectionFromFacing(rot + (45f * DegToRad)) * DiagonalOffset;
                        facing = rot - (90f * DegToRad);
                        break;
                    case OidSmoke3:
                        offset = MechanicsMath.DirectionFromFacing(rot) * 22f;
                        facing = rot + MathF.PI;
                        break;
                    default:
                        return;
                }

                var rawPos = actor.PosXZ + offset;
                _items[_count++] = new FireItem
                {
                    OriginXZ = new Vector2(MathF.Round(rawPos.X), MathF.Round(rawPos.Y)),
                    FacingRad = MechanicsMath.NormalizeSignedAngle(facing),
                    EndSec = nowSec + 16.6f
                };
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_count == 0 || cast.ActionId != AidIntoTheFire)
                    return;

                for (var i = 1; i < _count; i++)
                    _items[i - 1] = _items[i];
                _items[--_count] = default;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var item = ref _items[i];
                    var rect = HazardSpec.Rect(item.OriginXZ, item.FacingRad, 50f, 25f, world.NowSec, item.EndSec, id: AidIntoTheFire + (uint)i, actionId: AidIntoTheFire);
                    sink.SubmitHazard(in rect);
                }
            }
        }
    }
}
