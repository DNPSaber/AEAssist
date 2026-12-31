using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D14saintMociannesArboretumHard;

/// <summary>
/// Generated from BossModReborn CFC 584 for duty 'd14saint_mociannes_arboretum_hard' (Territory 788).
/// </summary>
public sealed class D14saintMociannesArboretumHardEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d14saint_mociannes_arboretum_hard";
    public const uint MapTerritoryId = 788u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D14saintMociannesArboretumHardEncounterScript()
    {
        RegisterBoss(new D141NullchuModule(), [0x242Fu]);
        RegisterBoss(new D142LakhamuModule(), [0x2429u]);
        RegisterBoss(new D143TokkapchiModule(), [0x242Bu]);
    }

    private sealed class D141NullchuModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenterXZ = new(0f, -82.15f);
        private static readonly ArenaCutout[] DoorwayCutouts =
        [
            ArenaCutout.Rect(new Vector2(-0.05f, -62.07f), 20f, 1.26f),
            ArenaCutout.Rect(new Vector2(17.97f, -90.68f), 20f, 1.25f, -64.5f * (MathF.PI / 180f)),
        ];

        private static ArenaBoundsSpec BuildArena() =>
            ArenaBoundsSpec.CustomMultiDiff(ArenaCenterXZ, 19.5f, 0f, DoorwayCutouts);

        public D141NullchuModule()
            : base(BuildArena())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Stormblood/Dungeon/D14SaintMociannesArboretumHard/D141Nullchu.cs
            ActivatePersistentComponent(new OdiousAtmosphereComponent(this));
            ActivatePersistentComponent(new SpreadFromIconComponent(this, 141u, 7f, durationSec: 5.5f, clearActionId: 11852u));
            ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 2009593u, dropActionId: 11854u));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 6f, 0f, actionId: 11853u, iconId: 1u, tetherId: 0u, isTankBuster: false));
            ActivatePersistentComponent(new StackWithCastComponent(this, 11850u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f, suppressHeadmarkerId: 62u, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 11849u, HazardShape.Cone, 14f, 1.047f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.3f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Cleanse, ActionId = 0u, StatusId = 559u, Severity = 4, HintCode = "cleanse" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 11848u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }

        /// <summary>5-hit 180-degree cone triggered by Devour (11855) or OdiousAtmosphereVisual (11856).</summary>
        private sealed class OdiousAtmosphereComponent : EncounterComponent
        {
            private const uint AidDevour = 11855u;
            private const uint AidVisual = 11856u;
            private const uint AidResolve = 11857u;

            private bool _active;
            private ulong _casterId;
            private Vector2 _originXZ;
            private float _facingRad;
            private float _endSec;
            private int _numCasts;

            public OdiousAtmosphereComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _active = false;
                _casterId = 0UL;
                _numCasts = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidDevour);
                sink.RegisterOwnedActionId(AidVisual);
                sink.RegisterOwnedActionId(AidResolve);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidDevour)
                {
                    var loc = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    var castEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f;
                    _active = true;
                    _casterId = caster.EntityId;
                    _originXZ = loc;
                    _facingRad = MechanicsMath.FacingBetween(loc, ArenaCenterXZ);
                    _endSec = castEnd + 5.7f;
                    _numCasts = 0;
                }
                else if (cast.ActionId == AidVisual)
                {
                    var castEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + 1.5f;
                    _active = true;
                    _casterId = caster.EntityId;
                    _originXZ = caster.PosXZ;
                    _facingRad = cast.RotationRad;
                    _endSec = castEnd + 1.7f;
                    _numCasts = 0;
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_active && cast.ActionId == AidResolve && ++_numCasts >= 5)
                    _active = false;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec + 10.0f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var endSec = _endSec;
                if (endSec <= world.NowSec || !_active)
                    return;

                sink.SubmitHazard(HazardSpec.Cone(
                    _originXZ, _facingRad, 40.5f, MathF.PI * 0.5f,
                    MathF.Max(world.NowSec, endSec - 0.5f), endSec,
                    HazardCertainty.DeterministicStatic, _casterId, AidResolve, dangerWeight: 2f, actionId: AidResolve));
            }
        }
    }

    private sealed class D142LakhamuModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenterXZ = new(86.51f, -84.29f);
        private const float ArenaHalfSize = 19.5f;
        private const float ArenaRotRad = 45f * (MathF.PI / 180f);

        public D142LakhamuModule()
            : base(ArenaBoundsSpec.Rect(ArenaCenterXZ, ArenaHalfSize, ArenaHalfSize, ArenaRotRad))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Stormblood/Dungeon/D14SaintMociannesArboretumHard/D142Lakhamu.cs
            ActivatePersistentComponent(new LandslipComponent(this));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 75.5f, 0.262f, actionId: 12593u, iconId: 40u, tetherId: 0u, isTankBuster: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 12591u, HazardShape.Donut, 20.5f, 10f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 12590u, HazardShape.Circle, 10.5f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new Gaze(this, 12587u, invertLookAt: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 12588u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 12586u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }

        /// <summary>Combines Landslip (12595/12607) conveyor knockbacks, Rockslide (12596) gating, and safe-spot solver.</summary>
        private sealed class LandslipComponent : EncounterComponent
        {
            private const uint AidLandslip1 = 12595u;
            private const uint AidLandslip2 = 12607u;
            private const uint AidRockslide = 12596u;
            private const int MaxEntries = 4;

            private struct RectEntry
            {
                public ulong CasterId;
                public Vector2 OriginXZ;
                public float FacingRad;
                public float HalfWidth;
                public float EndSec;
            }

            private readonly RectEntry[] _belts = new RectEntry[MaxEntries];
            private readonly RectEntry[] _rockslides = new RectEntry[MaxEntries];
            private int _beltCount;
            private int _rockslideCount;

            public LandslipComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_belts, 0, _beltCount);
                Array.Clear(_rockslides, 0, _rockslideCount);
                _beltCount = 0;
                _rockslideCount = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidLandslip1);
                sink.RegisterOwnedActionId(AidLandslip2);
                sink.RegisterOwnedActionId(AidRockslide);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidLandslip1 && _beltCount < MaxEntries)
                {
                    _belts[_beltCount++] = MakeEntry(in caster, in cast, 5.0f, nowSec, 10f);
                }
                else if (cast.ActionId == AidLandslip2 && _beltCount < MaxEntries)
                {
                    _belts[_beltCount++] = MakeEntry(in caster, in cast, 6.5f, nowSec, 10f);
                }
                else if (cast.ActionId == AidRockslide && _rockslideCount < MaxEntries)
                {
                    _rockslides[_rockslideCount++] = MakeEntry(in caster, in cast, 5.0f, nowSec, 8f);
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is AidLandslip1 or AidLandslip2)
                    RemoveById(_belts, ref _beltCount, caster.EntityId);
                else if (cast.ActionId == AidRockslide)
                    RemoveById(_rockslides, ref _rockslideCount, caster.EntityId);
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _beltCount - 1; i >= 0; i--)
                {
                    if (world.NowSec > _belts[i].EndSec + 0.5f)
                        RemoveAt(_belts, ref _beltCount, i);
                }
                for (var i = _rockslideCount - 1; i >= 0; i--)
                {
                    if (world.NowSec > _rockslides[i].EndSec + 0.5f)
                        RemoveAt(_rockslides, ref _rockslideCount, i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_beltCount == 0)
                {
                    for (var i = 0; i < _rockslideCount; i++)
                    {
                        ref readonly var r = ref _rockslides[i];
                        sink.SubmitHazard(HazardSpec.Rect(
                            r.OriginXZ, r.FacingRad,
                            lengthYalms: 45f, halfWidthYalms: r.HalfWidth,
                            startSec: MathF.Max(world.NowSec, r.EndSec - 0.35f),
                            endSec: r.EndSec,
                            backLengthYalms: 0f,
                            certainty: HazardCertainty.DeterministicStatic,
                            ownerEntityId: r.CasterId,
                            id: AidRockslide ^ unchecked((uint)r.CasterId),
                            dangerWeight: 2f,
                            actionId: AidRockslide));
                    }
                    return;
                }

                var playerPos = world.Player.PosXZ;
                var mask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8;
                var (arenaSin, arenaCos) = MathF.SinCos(ArenaRotRad);

                // Emit unimmunizable knockback override if player stands on an active belt.
                for (var i = 0; i < _beltCount; i++)
                {
                    ref readonly var b = ref _belts[i];
                    if (IsInsideRect(playerPos, b.OriginXZ, b.FacingRad, 45f, b.HalfWidth))
                    {
                        sink.SubmitKinematicsOverride(new KinematicsSpec
                        {
                            Kind = KinematicsKind.Knockback,
                            OriginXZ = b.OriginXZ,
                            DirectionRad = b.FacingRad,
                            DistanceYalms = 20f,
                            StartSec = MathF.Max(world.NowSec, b.EndSec - 0.35f),
                            EndSec = b.EndSec,
                            IsRadial = false,
                            ImmuneCanNegate = false,
                            TargetPartyMask = mask
                        });
                        break;
                    }
                }

                // Sample valid knockback safe spots inside active belts whose destination stays in arena and outside rockslides.
                var found = false;
                var bestPos = Vector2.Zero;
                var bestDistSq = float.MaxValue;
                var earliestEnd = _belts[0].EndSec;

                for (var i = 0; i < _beltCount; i++)
                {
                    ref readonly var b = ref _belts[i];
                    if (b.EndSec < earliestEnd)
                        earliestEnd = b.EndSec;

                    var fwd = MechanicsMath.DirectionFromFacing(b.FacingRad);
                    var right = new Vector2(-fwd.Y, fwd.X);
                    var halfW = b.HalfWidth - 0.75f;

                    for (var s = 0; s < 9; s++)
                    {
                        var along = 3f + (s * 4.5f);
                        for (var t = -2; t <= 2; t++)
                        {
                            var lateral = t * (halfW * 0.45f);
                            var p = b.OriginXZ + (fwd * along) + (right * lateral);
                            if (!IsInsideArena(p, arenaSin, arenaCos, ArenaHalfSize - 0.5f))
                                continue;

                            var dest = p + (fwd * 20f);
                            if (!IsInsideArena(dest, arenaSin, arenaCos, ArenaHalfSize - 0.75f))
                                continue;

                            if (HitsAnyRockslide(dest))
                                continue;

                            var dSq = Vector2.DistanceSquared(playerPos, p);
                            if (dSq < bestDistSq)
                            {
                                bestDistSq = dSq;
                                bestPos = p;
                                found = true;
                            }
                        }
                    }
                }

                if (found)
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = bestPos,
                        RadiusYalms = 1.5f,
                        TargetPartyMask = mask,
                        Weight = 8f,
                        StartSec = MathF.Max(world.NowSec, earliestEnd - 0.5f),
                        EndSec = earliestEnd,
                        IsMandatory = true
                    });
                }
            }

            private bool HitsAnyRockslide(Vector2 pos)
            {
                for (var i = 0; i < _rockslideCount; i++)
                {
                    ref readonly var r = ref _rockslides[i];
                    if (IsInsideRect(pos, r.OriginXZ, r.FacingRad, 45f, r.HalfWidth + 0.25f))
                        return true;
                }
                return false;
            }

            private static bool IsInsideArena(Vector2 pos, float sin, float cos, float halfExtent)
            {
                var rel = pos - ArenaCenterXZ;
                var lx = (rel.X * cos) - (rel.Y * sin);
                var lz = (rel.X * sin) + (rel.Y * cos);
                return MathF.Abs(lx) <= halfExtent && MathF.Abs(lz) <= halfExtent;
            }

            private static bool IsInsideRect(Vector2 pos, Vector2 origin, float facingRad, float length, float halfWidth)
            {
                var fwd = MechanicsMath.DirectionFromFacing(facingRad);
                var rel = pos - origin;
                var along = Vector2.Dot(rel, fwd);
                var perp = MathF.Abs((rel.X * fwd.Y) - (rel.Y * fwd.X));
                return along >= 0f && along <= length && perp <= halfWidth;
            }

            private static RectEntry MakeEntry(in EncounterActor caster, in ActorCastInfo cast, float halfWidth, float nowSec, float fallbackSec) => new()
            {
                CasterId = caster.EntityId,
                OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                FacingRad = cast.RotationRad,
                HalfWidth = halfWidth,
                EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + fallbackSec
            };

            private static void RemoveById(RectEntry[] arr, ref int count, ulong casterId)
            {
                for (var i = count - 1; i >= 0; i--)
                {
                    if (arr[i].CasterId == casterId)
                        RemoveAt(arr, ref count, i);
                }
            }

            private static void RemoveAt(RectEntry[] arr, ref int count, int idx)
            {
                var rem = count - idx - 1;
                if (rem > 0)
                    Array.Copy(arr, idx + 1, arr, idx, rem);
                arr[--count] = default;
            }
        }
    }

    private sealed class D143TokkapchiModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenterXZ = new(352.63f, -350.73f);
        private static readonly ArenaCutout[] DoorwayCutouts =
        [
            ArenaCutout.Rect(new Vector2(338.76f, -336.86f), 20f, 1.25f, -45f * (MathF.PI / 180f)),
        ];
        private static readonly Vector2[] PlatformCenters =
        [
            new(352.63f, -362.04f),
            new(363.94f, -350.73f),
            new(352.63f, -339.41f),
            new(341.32f, -350.73f),
        ];
        private const uint OidQuagmireVoidzone = 2009594u;
        private const float PlatformRadius = 6f;

        private static ArenaBoundsSpec BuildArena() =>
            ArenaBoundsSpec.CustomMultiDiff(ArenaCenterXZ, 19.5f, 0f, DoorwayCutouts);

        public D143TokkapchiModule()
            : base(BuildArena())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Stormblood/Dungeon/D14SaintMociannesArboretumHard/D143Tokkapchi.cs
            ActivatePersistentComponent(new QuagmireComponent(this));
            ActivatePersistentComponent(new QuickmireComponent(this));
            ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: OidQuagmireVoidzone, dropActionId: 0u));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x242Eu], priority: -1));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x242Cu], priority: 10));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 13196u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 12576u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 12604u, HazardShape.Cone, 40f, 0.524f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 8f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 12603u, HazardShape.Donut, 20f, 10f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 12602u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 5f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 13197u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 13216u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 12597u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }

        private static bool IsPlatformDirty(in EncounterWorldView world, Vector2 platform)
        {
            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var a = ref world.Actors[i];
                if (a.DataId == OidQuagmireVoidzone && a.EventState != 7 && Vector2.DistanceSquared(a.PosXZ, platform) <= 4f)
                    return true;
            }
            return false;
        }

        /// <summary>Quagmire (Icon 139) spread clearing on 12601/12828 plus clean-platform forbidden zones for targets.</summary>
        private sealed class QuagmireComponent : EncounterComponent
        {
            private const uint IconQuagmire = 139u;
            private const uint AidQuagmire1 = 12601u;
            private const uint AidQuagmire2 = 12828u;
            private const int MaxSpreads = 8;

            private struct SpreadEntry
            {
                public ulong TargetId;
                public float StartSec;
                public float EndSec;
            }

            private readonly SpreadEntry[] _spreads = new SpreadEntry[MaxSpreads];
            private int _count;

            public QuagmireComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_spreads, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedHeadmarkerId(IconQuagmire);
                sink.RegisterOwnedActionId(AidQuagmire1);
                sink.RegisterOwnedActionId(AidQuagmire2);
            }

            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
            {
                if (iconId != IconQuagmire || targetEntityId == 0UL)
                    return;

                for (var i = 0; i < _count; i++)
                {
                    if (_spreads[i].TargetId == targetEntityId)
                    {
                        _spreads[i].StartSec = nowSec;
                        _spreads[i].EndSec = nowSec + 5.2f;
                        return;
                    }
                }

                if (_count < MaxSpreads)
                    _spreads[_count++] = new SpreadEntry { TargetId = targetEntityId, StartSec = nowSec, EndSec = nowSec + 5.2f };
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is AidQuagmire1 or AidQuagmire2)
                    Reset();
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _spreads[i].EndSec + 0.15f)
                    {
                        var rem = _count - i - 1;
                        if (rem > 0)
                            Array.Copy(_spreads, i + 1, _spreads, i, rem);
                        _spreads[--_count] = default;
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;

                var selfId = world.Player.EntityId;
                var selfTargeted = false;
                var selfStart = 0f;
                var selfEnd = 0f;

                for (var i = 0; i < _count; i++)
                {
                    ref readonly var s = ref _spreads[i];
                    if (s.TargetId == selfId)
                    {
                        selfTargeted = true;
                        selfStart = s.StartSec;
                        selfEnd = s.EndSec;
                        continue;
                    }

                    if (!world.TryFindActor(s.TargetId, out var target) || target.IsDead)
                        continue;

                    sink.SubmitHazard(HazardSpec.Circle(
                        target.PosXZ, 6f, s.StartSec, s.EndSec,
                        HazardCertainty.AllyOwnedDynamic, s.TargetId,
                        IconQuagmire ^ unchecked((uint)s.TargetId), dangerWeight: 2f, actionId: AidQuagmire1));
                }

                if (selfTargeted)
                {
                    for (var i = 0; i < PlatformCenters.Length; i++)
                    {
                        if (IsPlatformDirty(in world, PlatformCenters[i]))
                            continue;

                        sink.SubmitHazard(HazardSpec.Circle(
                            PlatformCenters[i], PlatformRadius, selfStart, selfEnd,
                            HazardCertainty.DeterministicStatic, selfId,
                            0x139000u + (uint)i, dangerWeight: 3f, actionId: AidQuagmire1));
                    }
                }
            }
        }

        /// <summary>Guides player onto the nearest clean platform during Quickmire (12598).</summary>
        private sealed class QuickmireComponent : EncounterComponent
        {
            private const uint OidMudFloor = 0x1EA1A1u;
            private const uint OidMudSlime = 0x242Eu;
            private const uint AidQuickmire = 12598u;

            private bool _active;
            private bool _pendingDelay;
            private float _endSec;

            public QuickmireComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _active = false;
                _pendingDelay = false;
                _endSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(AidQuickmire);

            public override void OnActorEAnim(in EncounterActor actor, ushort param1, ushort param2, float nowSec)
            {
                var state = ((uint)param1 << 16) | param2;
                if (actor.DataId == OidMudFloor && state == 0x00010002u && Vector2.DistanceSquared(actor.PosXZ, ArenaCenterXZ) <= 4f)
                {
                    _active = true;
                    _pendingDelay = true;
                    _endSec = nowSec + 8f;
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidQuickmire)
                    _active = false;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (!_active)
                    return;

                if (_pendingDelay)
                {
                    _pendingDelay = false;
                    var hasSlime = false;
                    for (var i = 0; i < world.Actors.Length; i++)
                    {
                        ref readonly var a = ref world.Actors[i];
                        if (a.DataId == OidMudSlime && !a.IsDead && a.IsTargetable)
                        {
                            hasSlime = true;
                            break;
                        }
                    }
                    _endSec = world.NowSec + (hasSlime ? 10f : 8f);
                }
                else if (world.NowSec > _endSec + 1.0f)
                {
                    _active = false;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;

                var playerPos = world.Player.PosXZ;
                var found = false;
                var bestPos = Vector2.Zero;
                var bestDistSq = float.MaxValue;

                for (var i = 0; i < PlatformCenters.Length; i++)
                {
                    var p = PlatformCenters[i];
                    if (IsPlatformDirty(in world, p))
                        continue;
                    var dSq = Vector2.DistanceSquared(playerPos, p);
                    if (dSq < bestDistSq)
                    {
                        bestDistSq = dSq;
                        bestPos = p;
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
                    RadiusYalms = PlatformRadius - 0.5f,
                    TargetPartyMask = mask,
                    Weight = 10f,
                    StartSec = MathF.Max(world.NowSec, _endSec - 0.5f),
                    EndSec = _endSec,
                    IsMandatory = true
                });
            }
        }
    }
}
