using System;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.C01amt;

/// <summary>
/// Full zero-alloc encounter script for Another Merchant's Tale (Criterion, Territory 1317, CFC 1079).
/// Covers C013PariOfPlenty (0x4A70), C011DaryaTheSeaMaid (0x4A99), and C012LoneSwordmaster (0x4B1A).
/// </summary>
public sealed class C01amtEncounterScript : MultiBossEncounterScript
{
    public const string Key = "c01amt";
    public const uint MapTerritoryId = 1317u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public C01amtEncounterScript()
    {
        RegisterBoss(new C013PariOfPlentyModule(), [0x4A70u]);
        RegisterBoss(new C011DaryaTheSeaMaidModule(), [0x4A99u]);
        RegisterBoss(new C012LoneSwordmasterModule(), [0x4B1Au]);
    }

    private const float HalfPi = MathF.PI * 0.5f;
    private const float Deg45 = MathF.PI * 0.25f;
    private const float Deg30 = MathF.PI / 6f;

    private static float CrossXZ(Vector2 a, Vector2 b) => a.X * b.Y - a.Y * b.X;
    private static Vector2 OrthoL(Vector2 d) => new(d.Y, -d.X);
    private static Vector2 OrthoR(Vector2 d) => new(-d.Y, d.X);

    private static bool AlmostEqualXZ(Vector2 a, Vector2 b, float eps) =>
        MathF.Abs(a.X - b.X) <= eps && MathF.Abs(a.Y - b.Y) <= eps;

    private static bool InRect(Vector2 point, Vector2 origin, Vector2 dir, float lenFront, float lenBack, float halfWidth)
    {
        var offset = point - origin;
        var front = Vector2.Dot(offset, dir);
        if (front < -lenBack || front > lenFront)
            return false;
        var side = MathF.Abs(CrossXZ(dir, offset));
        return side <= halfWidth;
    }

    private static bool InCross(Vector2 point, Vector2 origin, float facingRad, float length, float halfWidth)
    {
        var d1 = MechanicsMath.DirectionFromFacing(facingRad);
        var d2 = OrthoL(d1);
        return InRect(point, origin, d1, length, length, halfWidth) ||
               InRect(point, origin, d2, length, length, halfWidth);
    }

    private static bool IsSupportRole(JobRole role) => role is JobRole.Tank or JobRole.Healer;

    private static PartyBitMask AllAlivePartyMask(in EncounterWorldView world)
    {
        var bits = 0UL;
        for (var i = 0; i < world.Party.Length; i++)
        {
            var m = world.Party[i];
            if (m.IsAlive)
            {
                var slot = m.PartySlot >= 0 ? m.PartySlot : i;
                if ((uint)slot < 64u)
                    bits |= 1UL << slot;
            }
        }
        return new PartyBitMask(bits);
    }

    private static uint PackEAnim(ushort param1, ushort param2) => ((uint)param1 << 16) | param2;

    // =========================================================================
    // Boss 1: C013PariOfPlenty (0x4A70, Center (-760, -805), Square half 20)
    // =========================================================================
    private sealed class C013PariOfPlentyModule : EcsEncounterModule
    {
        public static readonly Vector2 ArenaCenter = new(-760f, -805f);
        private static readonly Vector2 NorthSpawn = new(-760f, -824.9f);
        private static readonly Vector2 SouthSpawn = new(-759.988f, -785.093f);
        private static readonly Vector2 WestSpawn = new(-779.885f, -804.986f);
        private static readonly Vector2 EastSpawn = new(-740.095f, -805f);

        private const uint OidFalseFlame = 0x4A71u;
        private const uint OidFieryBauble = 0x4A72u;
        private const uint OidIcyBauble = 0x4A73u;
        private const uint OidBurnPuddle = 0x1EBF20u;

        private const uint AidHeatBurst = 45517u;
        private const uint AidFireflightByEmberlightRight = 45434u;
        private const uint AidFireflightByEmberlightLeft = 45435u;
        private const uint AidFireflightByPyrelightRight = 45436u;
        private const uint AidFireflightByPyrelightLeft = 45437u;
        private const uint AidCarpetRide1Right = 45442u;
        private const uint AidCarpetRide1Left = 45443u;
        private const uint AidFireflightByEmberlightStack = 45444u;
        private const uint AidFireflightByPyrelightSpread = 45445u;
        private const uint AidSunCirclet = 45448u;

        private const uint AidWheelOfFableflightCCW = 45478u;
        private const uint AidWheelOfFableflightCW = 45479u;
        private const uint AidScatteredKindlingCast = 45536u;
        private const uint AidScatteredKindling = 45537u;
        private const uint AidKindledFlame1Cast = 45538u;
        private const uint AidKindledFlame1 = 45539u;
        private const uint AidWheelOfFireflightRTLBack = 45469u;
        private const uint AidWheelOfFireflightRTLFront = 45470u;
        private const uint AidWheelOfFireflightLTRFront = 45471u;
        private const uint AidWheelOfFireflightLTRBack = 45472u;
        private const uint AidFireOfVictory = 45519u;

        private const uint AidFireflightFourLongNightsE = 45467u;
        private const uint AidFireflightFourLongNightsW = 45468u;
        private const uint AidFellFirework = 45476u;
        private const uint AidFireWell = 45477u;

        private const uint AidParisCurse = 45551u;
        private const uint AidCarpetAppear = 45504u;
        private const uint AidCarpetDash = 47153u;
        private const uint AidUnravel = 45506u;
        private const uint AidFableflightRightVerySlow = 45438u;
        private const uint AidFableflightLeftVerySlow = 45439u;
        private const uint AidBurningGleam = 45548u;
        private const uint AidChillingGleam = 45501u;
        private const uint AidFirePowder = 45523u;
        private const uint AidHighFirePowder = 45524u;

        private const uint AidSpurningFlames = 45482u;
        private const uint AidImpassionedSparksPuddle = 45488u;
        private const uint AidBurningPillar = 45527u;
        private const uint AidHotFoot = 45542u;
        private const uint AidScouringScorn = 45491u;

        private const uint AidFableflightRightFast = 45449u;
        private const uint AidFableflightLeftFast = 45450u;
        private const uint AidFableflightRightSlow = 45451u;
        private const uint AidFableflightLeftSlow = 45452u;
        private const uint AidExplosion = 45532u;
        private const uint AidUnmitigatedExplosion = 45533u;
        private const uint AidCarpetRideTetherRight = 46573u;
        private const uint AidCarpetRideTetherLeft = 46574u;

        private const uint AidKindledFlame2 = 45541u;
        private const uint AidCharmdFlightFourNightsE = 47031u;
        private const uint AidCharmdFlightFourNightsW = 47032u;

        private const uint AidSpurningFlamesPreEnrage = 45492u;
        private const uint AidScouringScornEnrageCast = 45493u;
        private const uint AidScouringScornEnrage = 45494u;

        private const uint SidPrey = 2939u;
        private const uint SidWitchHunt = 2970u;
        private const uint SidCurseOfSolitude = 4615u;
        private const uint SidCurseOfCompanionship = 4616u;
        private const uint SidCurseOfImmolation = 4617u;

        private const uint IconLeftToRight3Sec = 624u;
        private const uint IconLeftToLeft3Sec = 625u;
        private const uint IconLeftToRight8Sec = 628u;
        private const uint IconLeftToLeft8Sec = 629u;
        private const uint IconRug = 631u;
        private const uint IconRightToRight3Sec = 644u;
        private const uint IconRightToLeft3Sec = 645u;
        private const uint IconRightToRight8Sec = 646u;
        private const uint IconRightToLeft8Sec = 647u;
        private const uint IconSpread10 = 138u;
        private const uint IconStack = 161u;

        private const uint TetherChain = 9u;
        private const uint TetherGeneric = 17u;
        private const uint TetherRug = 355u;

        private const ushort GemActivatedTimeline = 0x11D3;

        public C013PariOfPlentyModule()
            : base(ArenaBoundsSpec.Rect(ArenaCenter, 20f, 20f))
        {
            RegisterComponents();
        }

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            b.BaseArena(ArenaBoundsSpec.Rect(ArenaCenter, 20f, 20f));
            b.SimpleAoe(AidImpassionedSparksPuddle, HazardShape.Circle, 8f, origin: AoeOriginSource.CastLocation);
            b.CombatHint(CombatHintKind.Raidwide, actionId: AidHeatBurst, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: AidParisCurse, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: AidSpurningFlames, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: AidScouringScorn, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: AidSpurningFlamesPreEnrage, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: AidScouringScornEnrageCast, severity: 5, hintCode: "enrage");
            b.CombatHint(CombatHintKind.Raidwide, actionId: AidScouringScornEnrage, severity: 5, hintCode: "enrage");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new FireflightAndEmberPyreComponent(this));
            ActivatePersistentComponent(new WheelOfFireflightComponent(this));
            ActivatePersistentComponent(new KindlingComponent(this));
            ActivatePersistentComponent(new FourLongNightsComponent(this));
            ActivatePersistentComponent(new ParisCurseComponent(this));
            ActivatePersistentComponent(new GleamComponent(this));
            ActivatePersistentComponent(new BurningPillarComponent(this));
            ActivatePersistentComponent(new DoublingAndFableflightComponent(this));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 4f, 0f, actionId: AidFireOfVictory, iconId: 0u, tetherId: 0u, isTankBuster: true));
            ActivatePersistentComponent(new TetherComponent(this, TetherChain, TetherMechanicKind.Chains, distanceYalms: 35f));
            ActivatePersistentComponent(new SpreadFromIconComponent(this, IconSpread10, 10f, durationSec: 5.2f, clearActionId: AidHotFoot));
            ActivatePersistentComponent(new StackWithIconComponent(this, IconStack, AidKindledFlame2, 6f, durationSec: 5.2f));
        }

        private sealed class FireflightAndEmberPyreComponent(EncounterModule module) : EncounterComponent(module)
        {
            private struct PathSeg
            {
                public ulong FromId;
                public ulong ToId;
                public float ActivationSec;
                public bool IsDonut;
            }

            private struct StartRect
            {
                public ulong CasterId;
                public Vector2 OriginXZ;
                public float FacingRad;
                public float EndSec;
                public uint ActionId;
            }

            private readonly PathSeg[] _paths = new PathSeg[8];
            private int _pathCount;
            private readonly StartRect[] _starts = new StartRect[4];
            private int _startCount;
            private float _sideOffsetRad;
            private float _firstSec;
            private int _nextMode; // 1 = stack (pyrelight), 2 = spread (emberlight)
            private int _numCarpets;
            private bool _ssActive;
            private float _ssEndSec;
            private ulong _ssStackTargetId;

            public override void Reset()
            {
                _pathCount = 0;
                _startCount = 0;
                _sideOffsetRad = 0f;
                _firstSec = 0f;
                _nextMode = 0;
                _numCarpets = 0;
                _ssActive = false;
                _ssEndSec = 0f;
                _ssStackTargetId = 0UL;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidFireflightByEmberlightRight);
                sink.RegisterOwnedActionId(AidFireflightByEmberlightLeft);
                sink.RegisterOwnedActionId(AidFireflightByPyrelightRight);
                sink.RegisterOwnedActionId(AidFireflightByPyrelightLeft);
                sink.RegisterOwnedActionId(AidCarpetRide1Right);
                sink.RegisterOwnedActionId(AidCarpetRide1Left);
                sink.RegisterOwnedActionId(AidFireflightByEmberlightStack);
                sink.RegisterOwnedActionId(AidFireflightByPyrelightSpread);
                sink.RegisterOwnedActionId(AidSunCirclet);
                sink.RegisterOwnedTetherId(TetherRug);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                switch (cast.ActionId)
                {
                    case AidFireflightByEmberlightRight:
                        _nextMode = 2;
                        _sideOffsetRad = -HalfPi;
                        _firstSec = cast.EndSec + 2.7f;
                        AddStart(caster.EntityId, caster.PosXZ, cast.RotationRad, cast.EndSec, cast.ActionId);
                        break;
                    case AidFireflightByEmberlightLeft:
                        _nextMode = 2;
                        _sideOffsetRad = HalfPi;
                        _firstSec = cast.EndSec + 2.7f;
                        AddStart(caster.EntityId, caster.PosXZ, cast.RotationRad, cast.EndSec, cast.ActionId);
                        break;
                    case AidFireflightByPyrelightRight:
                        _nextMode = 1;
                        _sideOffsetRad = -HalfPi;
                        _firstSec = cast.EndSec + 2.7f;
                        AddStart(caster.EntityId, caster.PosXZ, cast.RotationRad, cast.EndSec, cast.ActionId);
                        break;
                    case AidFireflightByPyrelightLeft:
                        _nextMode = 1;
                        _sideOffsetRad = HalfPi;
                        _firstSec = cast.EndSec + 2.7f;
                        AddStart(caster.EntityId, caster.PosXZ, cast.RotationRad, cast.EndSec, cast.ActionId);
                        break;
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is AidFireflightByEmberlightRight or AidFireflightByEmberlightLeft or AidFireflightByPyrelightRight or AidFireflightByPyrelightLeft)
                {
                    RemoveStart(caster.EntityId);
                }
            }

            public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if (tether.TetherId != TetherRug || _pathCount >= _paths.Length)
                    return;
                var idx = _pathCount;
                _paths[_pathCount++] = new PathSeg
                {
                    FromId = source.EntityId,
                    ToId = tether.TargetEntityId,
                    ActivationSec = _firstSec + 2.1f * idx,
                    IsDonut = false
                };
                if (_pathCount == 3 && _pathCount < _paths.Length)
                {
                    _paths[_pathCount++] = new PathSeg
                    {
                        FromId = tether.TargetEntityId,
                        ToId = tether.TargetEntityId,
                        ActivationSec = _firstSec + 6.3f,
                        IsDonut = true
                    };
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                switch (cast.ActionId)
                {
                    case AidCarpetRide1Left:
                    case AidCarpetRide1Right:
                        RemoveFirstPath();
                        if (++_numCarpets == 3)
                        {
                            _ssActive = true;
                            _ssEndSec = nowSec + 4.9f;
                            _ssStackTargetId = 0UL;
                        }
                        break;
                    case AidSunCirclet:
                        RemoveFirstPath();
                        break;
                    case AidFireflightByEmberlightStack:
                    case AidFireflightByPyrelightSpread:
                        _ssActive = false;
                        _numCarpets = 0;
                        _ssStackTargetId = 0UL;
                        break;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var now = world.NowSec;
                for (var i = 0; i < _startCount; i++)
                {
                    ref readonly var s = ref _starts[i];
                    if (s.EndSec < now - 0.5f)
                        continue;
                    sink.SubmitHazard(HazardSpec.Rect(s.OriginXZ, s.FacingRad, 40f, 2f, now, s.EndSec, id: 13001u + (uint)i, actionId: s.ActionId));
                }

                var emitPaths = Math.Min(_pathCount, 2);
                for (var i = 0; i < emitPaths; i++)
                {
                    ref readonly var p = ref _paths[i];
                    if (!world.TryFindActor(p.FromId, out var from))
                        continue;
                    HazardSpec haz;
                    if (p.IsDonut)
                    {
                        haz = HazardSpec.Donut(from.PosXZ, 8f, 60f, now, p.ActivationSec, id: 13010u + (uint)i, actionId: AidSunCirclet);
                    }
                    else
                    {
                        if (!world.TryFindActor(p.ToId, out var to))
                            continue;
                        var dir = to.PosXZ - from.PosXZ;
                        var half = MathF.Max(1f, dir.Length() * 0.5f);
                        var facing = MechanicsMath.FacingFromDirection(dir) + _sideOffsetRad;
                        haz = HazardSpec.Rect(from.PosXZ + dir * 0.5f, facing, 50f, half, now, p.ActivationSec, id: 13010u + (uint)i, actionId: _sideOffsetRad < 0f ? AidCarpetRide1Right : AidCarpetRide1Left);
                    }
                    if (i == 0)
                        sink.SubmitHazard(in haz);
                    else
                        sink.SubmitFutureHazard(in haz);
                }

                if (_ssActive && _ssEndSec >= now - 0.5f)
                {
                    if (_nextMode == 1)
                    {
                        if (_ssStackTargetId == 0UL)
                            _ssStackTargetId = PickStackTarget(in world);
                        if (_ssStackTargetId != 0UL && world.TryFindActor(_ssStackTargetId, out var tgt))
                        {
                            sink.SubmitGoal(new GoalHintSpec
                            {
                                Kind = GoalHintKind.StackOnAlly,
                                TargetXZ = tgt.PosXZ,
                                RadiusYalms = 3f,
                                TargetEntityId = tgt.EntityId,
                                TargetPartyMask = AllAlivePartyMask(in world),
                                Weight = 2f,
                                StartSec = now,
                                EndSec = _ssEndSec,
                                IsMandatory = true
                            });
                        }
                    }
                    else if (_nextMode == 2)
                    {
                        for (var i = 0; i < world.Party.Length; i++)
                        {
                            var m = world.Party[i];
                            if (!m.IsAlive)
                                continue;
                            var slot = m.PartySlot >= 0 ? m.PartySlot : i;
                            var otherMask = AllAlivePartyMask(in world).Without(slot);
                            if (!otherMask.IsEmpty)
                            {
                                sink.SubmitHazard(HazardSpec.Circle(m.PosXZ, 3f, now, _ssEndSec,
                                    HazardCertainty.AllyOwnedDynamic, m.EntityId, 13020u + (uint)slot,
                                    targetPartyMask: otherMask));
                            }
                        }
                    }
                }
            }

            private void AddStart(ulong id, Vector2 origin, float facing, float endSec, uint actionId)
            {
                if (_startCount < _starts.Length)
                    _starts[_startCount++] = new StartRect { CasterId = id, OriginXZ = origin, FacingRad = facing, EndSec = endSec, ActionId = actionId };
            }

            private void RemoveStart(ulong id)
            {
                for (var i = _startCount - 1; i >= 0; i--)
                {
                    if (_starts[i].CasterId == id)
                        _starts[i] = _starts[--_startCount];
                }
            }

            private void RemoveFirstPath()
            {
                if (_pathCount == 0)
                    return;
                for (var i = 1; i < _pathCount; i++)
                    _paths[i - 1] = _paths[i];
                _pathCount--;
            }

            private static ulong PickStackTarget(in EncounterWorldView world)
            {
                ulong first = 0UL;
                for (var i = 0; i < world.Party.Length; i++)
                {
                    var m = world.Party[i];
                    if (!m.IsAlive)
                        continue;
                    if (first == 0UL)
                        first = m.EntityId;
                    if (m.Role == JobRole.Healer)
                        return m.EntityId;
                }
                return first;
            }
        }

        private sealed class WheelOfFireflightComponent(EncounterModule module) : EncounterComponent(module)
        {
            private struct WheelStart
            {
                public ulong CasterId;
                public Vector2 OriginXZ;
                public float FacingRad;
                public float EndSec;
                public uint ActionId;
            }

            private struct ConePred
            {
                public Vector2 OriginXZ;
                public float FacingRad;
                public float ActivationSec;
            }

            private readonly WheelStart[] _starts = new WheelStart[8];
            private int _startCount;
            private readonly ConePred[] _cones = new ConePred[8];
            private int _coneCount;

            public override void Reset()
            {
                _startCount = 0;
                _coneCount = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidWheelOfFableflightCCW);
                sink.RegisterOwnedActionId(AidWheelOfFableflightCW);
                sink.RegisterOwnedActionId(AidWheelOfFireflightRTLBack);
                sink.RegisterOwnedActionId(AidWheelOfFireflightRTLFront);
                sink.RegisterOwnedActionId(AidWheelOfFireflightLTRFront);
                sink.RegisterOwnedActionId(AidWheelOfFireflightLTRBack);
                sink.RegisterOwnedHeadmarkerId(IconLeftToRight8Sec);
                sink.RegisterOwnedHeadmarkerId(IconLeftToLeft8Sec);
                sink.RegisterOwnedHeadmarkerId(IconRightToRight8Sec);
                sink.RegisterOwnedHeadmarkerId(IconRightToLeft8Sec);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is AidWheelOfFableflightCCW or AidWheelOfFableflightCW && _startCount < _starts.Length)
                {
                    _starts[_startCount++] = new WheelStart
                    {
                        CasterId = caster.EntityId,
                        OriginXZ = caster.PosXZ,
                        FacingRad = cast.RotationRad,
                        EndSec = cast.EndSec,
                        ActionId = cast.ActionId
                    };
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is AidWheelOfFableflightCCW or AidWheelOfFableflightCW)
                {
                    for (var i = _startCount - 1; i >= 0; i--)
                    {
                        if (_starts[i].CasterId == caster.EntityId)
                            _starts[i] = _starts[--_startCount];
                    }
                }
            }

            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
            {
                float offset;
                switch (iconId)
                {
                    case IconLeftToRight8Sec:
                    case IconRightToRight8Sec:
                        offset = -HalfPi;
                        break;
                    case IconLeftToLeft8Sec:
                    case IconRightToLeft8Sec:
                        offset = HalfPi;
                        break;
                    default:
                        return;
                }
                for (var i = 0; i < _startCount; i++)
                {
                    if (AlmostEqualXZ(_starts[i].OriginXZ, actor.PosXZ, 0.5f) && _coneCount < _cones.Length)
                    {
                        _cones[_coneCount++] = new ConePred
                        {
                            OriginXZ = _starts[i].OriginXZ,
                            FacingRad = _starts[i].FacingRad + offset,
                            ActivationSec = _starts[i].EndSec + 10f
                        };
                        return;
                    }
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is AidWheelOfFireflightLTRBack or AidWheelOfFireflightLTRFront or AidWheelOfFireflightRTLFront or AidWheelOfFireflightRTLBack)
                {
                    _coneCount = 0;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var now = world.NowSec;
                for (var i = 0; i < _startCount; i++)
                {
                    ref readonly var s = ref _starts[i];
                    if (s.EndSec >= now - 0.5f)
                        sink.SubmitHazard(HazardSpec.Rect(s.OriginXZ, s.FacingRad, 40f, 2f, now, s.EndSec, id: 13100u + (uint)i, actionId: s.ActionId));
                }
                for (var i = 0; i < _coneCount; i++)
                {
                    ref readonly var c = ref _cones[i];
                    if (c.ActivationSec >= now - 0.5f)
                        sink.SubmitHazard(HazardSpec.Cone(c.OriginXZ, c.FacingRad, 40f, HalfPi, now, c.ActivationSec, id: 13120u + (uint)i));
                }
            }
        }

        private sealed class KindlingComponent(EncounterModule module) : EncounterComponent(module)
        {
            private int _mode; // 0 none, 1 spread, 2 stack
            private float _endSec;

            public override void Reset()
            {
                _mode = 0;
                _endSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidScatteredKindlingCast);
                sink.RegisterOwnedActionId(AidScatteredKindling);
                sink.RegisterOwnedActionId(AidKindledFlame1Cast);
                sink.RegisterOwnedActionId(AidKindledFlame1);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                switch (cast.ActionId)
                {
                    case AidScatteredKindlingCast:
                        _mode = 1;
                        _endSec = cast.EndSec;
                        break;
                    case AidKindledFlame1Cast:
                        _mode = 2;
                        _endSec = cast.EndSec;
                        break;
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is AidScatteredKindling or AidKindledFlame1)
                    _mode = 0;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_mode == 0 || _endSec < world.NowSec - 0.5f)
                    return;
                var now = world.NowSec;
                var all = AllAlivePartyMask(in world);
                if (_mode == 1)
                {
                    for (var i = 0; i < world.Party.Length; i++)
                    {
                        var m = world.Party[i];
                        if (!m.IsAlive)
                            continue;
                        var slot = m.PartySlot >= 0 ? m.PartySlot : i;
                        var others = all.Without(slot);
                        if (!others.IsEmpty)
                            sink.SubmitHazard(HazardSpec.Circle(m.PosXZ, 6f, now, _endSec, HazardCertainty.AllyOwnedDynamic, m.EntityId, 13200u + (uint)slot, targetPartyMask: others, actionId: AidScatteredKindling));
                    }
                }
                else
                {
                    var added = 0;
                    for (var pass = 0; pass < 2 && added < 2; pass++)
                    {
                        for (var i = 0; i < world.Party.Length && added < 2; i++)
                        {
                            var m = world.Party[i];
                            if (!m.IsAlive)
                                continue;
                            var isSup = IsSupportRole(m.Role);
                            if ((pass == 0 && !isSup) || (pass == 1 && isSup))
                                continue;
                            sink.SubmitGoal(new GoalHintSpec
                            {
                                Kind = GoalHintKind.StackOnAlly,
                                TargetXZ = m.PosXZ,
                                RadiusYalms = 6f,
                                TargetEntityId = m.EntityId,
                                TargetPartyMask = all,
                                Weight = 1.5f,
                                StartSec = now,
                                EndSec = _endSec,
                                IsMandatory = true
                            });
                            added++;
                        }
                    }
                }
            }
        }

        private sealed class FourLongNightsComponent(EncounterModule module) : EncounterComponent(module)
        {
            private static readonly int[] RotateL = [3, 0, 1, 2];
            private static readonly int[] RotateR = [1, 2, 3, 0];
            private static readonly int[] Invert = [2, 3, 0, 1];
            private static readonly float[] SideAngles = [MathF.PI, HalfPi, 0f, -HalfPi];

            private struct StartRect
            {
                public ulong CasterId;
                public Vector2 OriginXZ;
                public float FacingRad;
                public float EndSec;
                public uint ActionId;
            }

            private struct SideEntry
            {
                public int Side;
                public float ActivationSec;
            }

            private struct BaitEntry
            {
                public bool CloseSpread;
                public float ActivationSec;
            }

            private readonly StartRect[] _starts = new StartRect[4];
            private int _startCount;
            private readonly SideEntry[] _sides = new SideEntry[8];
            private int _sideCount;
            private int _numSideCasts;
            private int _prevSide;
            private float _sideStartSec;

            private readonly BaitEntry[] _baits = new BaitEntry[8];
            private int _baitCount;
            private float _baitStartSec;
            private int _numStacks;
            private int _numSpreads;

            public override void Reset()
            {
                _startCount = 0;
                _sideCount = 0;
                _numSideCasts = 0;
                _prevSide = 0;
                _sideStartSec = 0f;
                _baitCount = 0;
                _baitStartSec = 0f;
                _numStacks = 0;
                _numSpreads = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidFireflightFourLongNightsE);
                sink.RegisterOwnedActionId(AidFireflightFourLongNightsW);
                sink.RegisterOwnedActionId(AidCharmdFlightFourNightsE);
                sink.RegisterOwnedActionId(AidCharmdFlightFourNightsW);
                sink.RegisterOwnedActionId(AidFellFirework);
                sink.RegisterOwnedActionId(AidFireWell);
                sink.RegisterOwnedActionId(AidWheelOfFireflightLTRBack);
                sink.RegisterOwnedActionId(AidWheelOfFireflightLTRFront);
                sink.RegisterOwnedActionId(AidWheelOfFireflightRTLFront);
                sink.RegisterOwnedActionId(AidWheelOfFireflightRTLBack);
                sink.RegisterOwnedHeadmarkerId(IconLeftToRight3Sec);
                sink.RegisterOwnedHeadmarkerId(IconLeftToLeft3Sec);
                sink.RegisterOwnedHeadmarkerId(IconRightToRight3Sec);
                sink.RegisterOwnedHeadmarkerId(IconRightToLeft3Sec);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                switch (cast.ActionId)
                {
                    case AidFireflightFourLongNightsE:
                    case AidFireflightFourLongNightsW:
                        _numSideCasts = 0;
                        SetSideStart(cast.EndSec + 2.2f);
                        _baitStartSec = cast.EndSec + 2.2f;
                        AddStart(caster.EntityId, caster.PosXZ, cast.RotationRad, cast.EndSec, cast.ActionId);
                        break;
                    case AidCharmdFlightFourNightsE:
                    case AidCharmdFlightFourNightsW:
                        _numSideCasts = 0;
                        SetSideStart(cast.EndSec + 2.1f);
                        AddStart(caster.EntityId, caster.PosXZ, cast.RotationRad, cast.EndSec, cast.ActionId);
                        break;
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is AidFireflightFourLongNightsE or AidFireflightFourLongNightsW or AidCharmdFlightFourNightsE or AidCharmdFlightFourNightsW)
                {
                    for (var i = _startCount - 1; i >= 0; i--)
                    {
                        if (_starts[i].CasterId == caster.EntityId)
                            _starts[i] = _starts[--_startCount];
                    }
                }
            }

            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
            {
                switch (iconId)
                {
                    case IconLeftToRight3Sec: AddSide(3, RotateR); break;
                    case IconRightToRight3Sec: AddSide(1, RotateR); break;
                    case IconLeftToLeft3Sec: AddSide(3, RotateL); break;
                    case IconRightToLeft3Sec: AddSide(1, RotateL); break;
                }
            }

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (status.StatusId == SidWitchHunt && status.ExtraParam is 0x3F4 or 0x3F5 && _baitCount < _baits.Length)
                {
                    _baits[_baitCount++] = new BaitEntry
                    {
                        CloseSpread = status.ExtraParam == 0x3F4,
                        ActivationSec = _baitStartSec + 3f * (_baitCount + _numSpreads)
                    };
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                switch (cast.ActionId)
                {
                    case AidWheelOfFireflightLTRBack:
                    case AidWheelOfFireflightLTRFront:
                    case AidWheelOfFireflightRTLFront:
                    case AidWheelOfFireflightRTLBack:
                        _numSideCasts++;
                        if (_sideCount > 0)
                        {
                            for (var i = 1; i < _sideCount; i++)
                                _sides[i - 1] = _sides[i];
                            _sideCount--;
                        }
                        break;
                    case AidFellFirework:
                        _numSpreads++;
                        TryAdvanceBait();
                        break;
                    case AidFireWell:
                        _numStacks++;
                        TryAdvanceBait();
                        break;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var now = world.NowSec;
                for (var i = 0; i < _startCount; i++)
                {
                    ref readonly var s = ref _starts[i];
                    if (s.EndSec >= now - 0.5f)
                        sink.SubmitHazard(HazardSpec.Rect(s.OriginXZ, s.FacingRad, 40f, 2f, now, s.EndSec, id: 13300u + (uint)i, actionId: s.ActionId));
                }

                if (world.HasPrimaryBoss && _sideCount > 0)
                {
                    var origin = world.PrimaryBoss.PosXZ;
                    var count = Math.Min(_sideCount, 2);
                    for (var i = 0; i < count; i++)
                    {
                        ref readonly var se = ref _sides[i];
                        var haz = HazardSpec.Cone(origin, SideAngles[se.Side], 40f, HalfPi, now, se.ActivationSec, id: 13310u + (uint)i);
                        if (i == 0)
                            sink.SubmitHazard(in haz);
                        else
                            sink.SubmitFutureHazard(in haz);
                    }
                }

                if (world.HasPrimaryBoss && _baitCount > 0 && world.Party.Length >= 2)
                {
                    var origin = world.PrimaryBoss.PosXZ;
                    var closestIdx = -1;
                    var farthestIdx = -1;
                    var minDist = float.MaxValue;
                    var maxDist = -1f;
                    for (var i = 0; i < world.Party.Length; i++)
                    {
                        var m = world.Party[i];
                        if (!m.IsAlive)
                            continue;
                        var d = (m.PosXZ - origin).LengthSquared();
                        if (d < minDist) { minDist = d; closestIdx = i; }
                        if (d > maxDist) { maxDist = d; farthestIdx = i; }
                    }
                    if (closestIdx >= 0 && farthestIdx >= 0)
                    {
                        var b = _baits[0];
                        var spreadMember = world.Party[b.CloseSpread ? closestIdx : farthestIdx];
                        var stackMember = world.Party[b.CloseSpread ? farthestIdx : closestIdx];
                        var spreadSlot = spreadMember.PartySlot >= 0 ? spreadMember.PartySlot : (b.CloseSpread ? closestIdx : farthestIdx);
                        var all = AllAlivePartyMask(in world);
                        var others = all.Without(spreadSlot);
                        if (!others.IsEmpty)
                        {
                            sink.SubmitHazard(HazardSpec.Circle(spreadMember.PosXZ, 3f, now, b.ActivationSec,
                                HazardCertainty.AllyOwnedDynamic, spreadMember.EntityId, 13320u, targetPartyMask: others, actionId: AidFellFirework));
                        }
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.StackOnAlly,
                            TargetXZ = stackMember.PosXZ,
                            RadiusYalms = 3f,
                            TargetEntityId = stackMember.EntityId,
                            TargetPartyMask = others,
                            Weight = 1.5f,
                            StartSec = now,
                            EndSec = b.ActivationSec,
                            IsMandatory = true
                        });
                    }
                }
            }

            private void AddStart(ulong id, Vector2 origin, float facing, float endSec, uint actionId)
            {
                if (_startCount < _starts.Length)
                    _starts[_startCount++] = new StartRect { CasterId = id, OriginXZ = origin, FacingRad = facing, EndSec = endSec, ActionId = actionId };
            }

            private void SetSideStart(float startSec)
            {
                _sideStartSec = startSec;
                for (var i = 0; i < _sideCount; i++)
                    _sides[i].ActivationSec = startSec + 3f * i;
            }

            private void AddSide(int initial, int[] rot)
            {
                if (_sideCount == 0 && _numSideCasts == 0)
                    _prevSide = initial;
                var side = rot[_prevSide];
                if (_sideCount < _sides.Length)
                {
                    _sides[_sideCount++] = new SideEntry
                    {
                        Side = side,
                        ActivationSec = _sideStartSec + 3f * (_sideCount + _numSideCasts)
                    };
                }
                _prevSide = Invert[_prevSide];
            }

            private void TryAdvanceBait()
            {
                if (_numStacks == _numSpreads && _baitCount > 0)
                {
                    for (var i = 1; i < _baitCount; i++)
                        _baits[i - 1] = _baits[i];
                    _baitCount--;
                }
            }
        }

        private sealed class ParisCurseComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const int GridDim = 4;
            private const float CellSize = 10f;
            private const float GridHalf = GridDim * CellSize * 0.5f;
            private static readonly int[] AllowedNorth = [0, 1, 2, 3, 4, 5, 6, 8, 9, 12];
            private static readonly int[] AllowedSouth = [3, 6, 7, 9, 10, 11, 12, 13, 14, 15];

            private readonly byte[] _tiles = new byte[16]; // 0=E, 1=B, 2=R
            private readonly Vector2[] _redCrystals = new Vector2[8];
            private int _redCount;
            private ulong _blueTrackerId;
            private float _blueTrackerDistSq = float.MaxValue;
            private int _safeHalf; // 0 unknown, 1 north, 2 south
            private bool _solved;
            private readonly int[] _assignedTile = new int[8];
            private readonly int[] _spotTiles = new int[3];
            private bool _hasSpot;

            private bool _longActive;
            private Vector2 _longOrigin;
            private float _longFacing;
            private float _longEndSec;
            private bool _longStartActive;
            private ulong _longStartCasterId;
            private float _longStartEndSec;
            private uint _longStartActionId;

            private readonly float[] _stackEndSec = new float[8];
            private readonly float[] _spreadEndSec = new float[8];
            private PartyBitMask _stackMask;
            private PartyBitMask _spreadMask;

            public override void Reset()
            {
                Array.Clear(_tiles, 0, _tiles.Length);
                _redCount = 0;
                _blueTrackerId = 0UL;
                _blueTrackerDistSq = float.MaxValue;
                _safeHalf = 0;
                _solved = false;
                _hasSpot = false;
                for (var i = 0; i < 8; i++)
                {
                    _assignedTile[i] = -1;
                    _stackEndSec[i] = 0f;
                    _spreadEndSec[i] = 0f;
                }
                _longActive = false;
                _longStartActive = false;
                _longStartCasterId = 0UL;
                _stackMask = PartyBitMask.Empty;
                _spreadMask = PartyBitMask.Empty;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidFableflightLeftVerySlow);
                sink.RegisterOwnedActionId(AidFableflightRightVerySlow);
                sink.RegisterOwnedActionId(AidCarpetAppear);
                sink.RegisterOwnedActionId(AidUnravel);
                sink.RegisterOwnedActionId(AidFirePowder);
                sink.RegisterOwnedActionId(AidHighFirePowder);
            }

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (actor.PartySlot < 0 || actor.PartySlot >= 8)
                    return;
                var slot = actor.PartySlot;
                if (status.StatusId == SidCurseOfCompanionship)
                {
                    _stackMask = _stackMask.With(slot);
                    _stackEndSec[slot] = nowSec + status.RemainingSec;
                }
                else if (status.StatusId == SidCurseOfSolitude)
                {
                    _spreadMask = _spreadMask.With(slot);
                    _spreadEndSec[slot] = nowSec + status.RemainingSec;
                }
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                switch (cast.ActionId)
                {
                    case AidFableflightLeftVerySlow:
                        _safeHalf = 1;
                        _longActive = true;
                        _longOrigin = caster.PosXZ;
                        _longFacing = cast.RotationRad;
                        _longEndSec = cast.EndSec + 2f;
                        _longStartActive = true;
                        _longStartCasterId = caster.EntityId;
                        _longStartEndSec = cast.EndSec;
                        _longStartActionId = cast.ActionId;
                        break;
                    case AidFableflightRightVerySlow:
                        _safeHalf = 2;
                        _longActive = true;
                        _longOrigin = caster.PosXZ;
                        _longFacing = cast.RotationRad;
                        _longEndSec = cast.EndSec + 2f;
                        _longStartActive = true;
                        _longStartCasterId = caster.EntityId;
                        _longStartEndSec = cast.EndSec;
                        _longStartActionId = cast.ActionId;
                        break;
                    case AidBurningGleam:
                        if (_redCount < _redCrystals.Length)
                            _redCrystals[_redCount++] = caster.PosXZ;
                        break;
                    case AidUnravel:
                        _pendingSolve = true;
                        break;
                }
            }

            private bool _pendingSolve;

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidCarpetAppear)
                {
                    _pendingTrackerId = caster.EntityId;
                    _pendingTrackerPos = caster.PosXZ;
                }
                else if (cast.ActionId is AidFableflightLeftVerySlow or AidFableflightRightVerySlow && caster.EntityId == _longStartCasterId)
                {
                    _longStartActive = false;
                }
            }

            private ulong _pendingTrackerId;
            private Vector2 _pendingTrackerPos;

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                switch (cast.ActionId)
                {
                    case AidCarpetRide1Left:
                    case AidCarpetRide1Right:
                        _longActive = false;
                        break;
                    case AidFirePowder:
                        _spreadMask = PartyBitMask.Empty;
                        break;
                    case AidHighFirePowder:
                        _stackMask = PartyBitMask.Empty;
                        break;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_pendingTrackerId != 0UL)
                {
                    for (var i = 0; i < world.Actors.Length; i++)
                    {
                        var a = world.Actors[i];
                        if (a.DataId == OidIcyBauble)
                        {
                            var d = (_pendingTrackerPos - a.PosXZ).LengthSquared();
                            if (d < _blueTrackerDistSq)
                            {
                                _blueTrackerDistSq = d;
                                _blueTrackerId = _pendingTrackerId;
                            }
                            break;
                        }
                    }
                    _pendingTrackerId = 0UL;
                }

                if (_pendingSolve && !_solved)
                {
                    _pendingSolve = false;
                    SolveGrid(in world);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var now = world.NowSec;
                if (_longStartActive && _longStartEndSec >= now - 0.5f)
                    sink.SubmitHazard(HazardSpec.Rect(_longOrigin, _longFacing, 40f, 2f, now, _longStartEndSec, id: 13400u, actionId: _longStartActionId));
                if (_longActive && _longEndSec >= now - 0.5f)
                    sink.SubmitHazard(HazardSpec.Rect(_longOrigin, _longFacing, 40f, 80f, now, _longEndSec, id: 13401u, actionId: _safeHalf == 1 ? AidCarpetRide1Left : AidCarpetRide1Right));

                if (_hasSpot)
                {
                    var slots = default(SlotCandidateBuffer8);
                    var slotCount = 0;
                    GoalHintSpec singleGoal = default;
                    for (var i = 0; i < world.Party.Length; i++)
                    {
                        var m = world.Party[i];
                        if (!m.IsAlive)
                            continue;
                        var slot = m.PartySlot >= 0 ? m.PartySlot : i;
                        if ((uint)slot >= 8u || _assignedTile[slot] < 0)
                            continue;
                        var anchor = GridToWorld(_assignedTile[slot]);
                        singleGoal = new GoalHintSpec
                        {
                            Kind = GoalHintKind.PointAnchor,
                            TargetXZ = anchor,
                            RadiusYalms = 4f,
                            TargetPartyMask = PartyBitMask.FromSlot(slot),
                            Weight = 1.5f,
                            StartSec = now,
                            EndSec = now + 8f,
                            IsMandatory = false
                        };
                        if (slotCount < 8)
                        {
                            slots[slotCount] = new SlotCandidateSpec
                            {
                                SlotIndex = (byte)slotCount,
                                AnchorXZ = anchor,
                                CoreRadiusYalms = 4f,
                                AllowedPositions = PartyPositionMask.All,
                                ForbiddenPartyMask = ~PartyBitMask.FromSlot(slot) & PartyBitMask.All8,
                                IsVitalSlot = false
                            };
                            slotCount++;
                        }
                    }
                    if (slotCount == 1)
                        sink.SubmitGoal(in singleGoal);
                    else if (slotCount >= 2)
                    {
                        sink.SubmitSlotAssignment(new SlotAssignmentSpec
                        {
                            RuleId = 13402u,
                            StageIndex = 0,
                            Mode = SlotAssignmentMode.PriorityQueue,
                            SlotCount = (byte)slotCount,
                            Slots = slots,
                            ResolveAtSec = now + 8f,
                            AllowedPartyMask = PartyBitMask.All8
                        });
                    }
                }

                if (!_spreadMask.IsEmpty)
                {
                    var all = AllAlivePartyMask(in world);
                    for (var i = 0; i < world.Party.Length; i++)
                    {
                        var m = world.Party[i];
                        if (!m.IsAlive)
                            continue;
                        var slot = m.PartySlot >= 0 ? m.PartySlot : i;
                        if (!_spreadMask.Has(slot) || _spreadEndSec[slot] < now - 0.5f)
                            continue;
                        var others = all.Without(slot);
                        if (!others.IsEmpty)
                            sink.SubmitHazard(HazardSpec.Circle(m.PosXZ, 15f, now, _spreadEndSec[slot],
                                HazardCertainty.AllyOwnedDynamic, m.EntityId, 13410u + (uint)slot, targetPartyMask: others, actionId: AidFirePowder));
                    }
                }
                if (!_stackMask.IsEmpty)
                {
                    var all = AllAlivePartyMask(in world);
                    var slots = default(SlotCandidateBuffer8);
                    var slotCount = 0;
                    GoalHintSpec singleGoal = default;
                    for (var i = 0; i < world.Party.Length; i++)
                    {
                        var m = world.Party[i];
                        if (!m.IsAlive)
                            continue;
                        var slot = m.PartySlot >= 0 ? m.PartySlot : i;
                        if (!_stackMask.Has(slot) || _stackEndSec[slot] < now - 0.5f)
                            continue;
                        singleGoal = new GoalHintSpec
                        {
                            Kind = GoalHintKind.StackOnAlly,
                            TargetXZ = m.PosXZ,
                            RadiusYalms = 15f,
                            TargetEntityId = m.EntityId,
                            TargetPartyMask = all,
                            Weight = 1.2f,
                            StartSec = now,
                            EndSec = _stackEndSec[slot],
                            IsMandatory = false
                        };
                        if (slotCount < 8)
                        {
                            slots[slotCount] = new SlotCandidateSpec
                            {
                                SlotIndex = (byte)slotCount,
                                AnchorXZ = m.PosXZ,
                                CoreRadiusYalms = 15f,
                                AllowedPositions = PartyPositionMask.All,
                                IsVitalSlot = false
                            };
                            slotCount++;
                        }
                    }
                    if (slotCount == 1)
                        sink.SubmitGoal(in singleGoal);
                    else if (slotCount >= 2)
                    {
                        sink.SubmitSlotAssignment(new SlotAssignmentSpec
                        {
                            RuleId = 13411u,
                            StageIndex = 0,
                            Mode = SlotAssignmentMode.PriorityQueue,
                            SlotCount = (byte)slotCount,
                            Slots = slots,
                            ResolveAtSec = singleGoal.EndSec,
                            AllowedPartyMask = all
                        });
                    }
                }
            }

            private static Vector2 GridToWorld(int cell)
            {
                var start = GridHalf - CellSize * 0.5f;
                return new Vector2(
                    ArenaCenter.X - start + (cell % GridDim) * CellSize,
                    ArenaCenter.Y - start + (cell / GridDim) * CellSize);
            }

            private void MarkCross(Vector2 origin, byte tileType)
            {
                const float half = CellSize * 0.5f;
                for (var i = 0; i < 16; i++)
                {
                    if (tileType != 2 && _tiles[i] == 2)
                        continue;
                    var c = GridToWorld(i);
                    if (InCross(c, origin, 0f, 40f, 4f) ||
                        InCross(new Vector2(c.X - half, c.Y - half), origin, 0f, 40f, 4f) ||
                        InCross(new Vector2(c.X - half, c.Y + half), origin, 0f, 40f, 4f) ||
                        InCross(new Vector2(c.X + half, c.Y - half), origin, 0f, 40f, 4f) ||
                        InCross(new Vector2(c.X + half, c.Y + half), origin, 0f, 40f, 4f))
                    {
                        _tiles[i] = tileType;
                    }
                }
            }

            private void SolveGrid(in EncounterWorldView world)
            {
                if (_blueTrackerId == 0UL || !world.TryFindActor(_blueTrackerId, out var blueActor))
                    return;
                Array.Clear(_tiles, 0, _tiles.Length);
                MarkCross(blueActor.PosXZ, 1);
                for (var i = 0; i < _redCount; i++)
                    MarkCross(_redCrystals[i], 2);

                var allowed = _safeHalf == 1 ? AllowedNorth : AllowedSouth;
                var found = false;
                for (var y = 0; y < GridDim && !found; y++)
                {
                    for (var x = 0; x < GridDim && !found; x++)
                    {
                        for (var o = 0; o < 4 && !found; o++)
                        {
                            var dx = (o & 1) == 0 ? 1 : -1;
                            var dy = (o & 2) == 0 ? 1 : -1;
                            var x2 = x + 2 * dx;
                            var y2 = y + 2 * dy;
                            if ((uint)x2 >= GridDim || (uint)y2 >= GridDim)
                                continue;
                            if (_tiles[y * GridDim + x + dx] != 2 || _tiles[(y + dy) * GridDim + x] != 2)
                                continue;
                            var p0 = y * GridDim + x;
                            var p2 = y * GridDim + x2;
                            var p4 = y2 * GridDim + x;
                            if (!IsAllowed(p0, allowed) || !IsAllowed(p2, allowed) || !IsAllowed(p4, allowed))
                                continue;

                            int empty = -1, b1 = -1, b2 = -1, nb = 0, ne = 0;
                            Classify(p0, ref empty, ref b1, ref b2, ref nb, ref ne);
                            Classify(p2, ref empty, ref b1, ref b2, ref nb, ref ne);
                            Classify(p4, ref empty, ref b1, ref b2, ref nb, ref ne);
                            if (nb == 2 && ne == 1)
                            {
                                _spotTiles[0] = b1;
                                _spotTiles[1] = b2;
                                _spotTiles[2] = empty;
                                _hasSpot = true;
                                _solved = true;
                                AssignSpot(in world);
                                found = true;
                            }
                        }
                    }
                }
            }

            private static bool IsAllowed(int tile, int[] allowed)
            {
                for (var i = 0; i < allowed.Length; i++)
                {
                    if (allowed[i] == tile)
                        return true;
                }
                return false;
            }

            private void Classify(int tile, ref int empty, ref int b1, ref int b2, ref int nb, ref int ne)
            {
                if (_tiles[tile] == 0) { empty = tile; ne++; }
                else if (_tiles[tile] == 1) { if (nb++ == 0) b1 = tile; else b2 = tile; }
            }

            private void AssignSpot(in EncounterWorldView world)
            {
                var north = _safeHalf == 2
                    ? Math.Min(_spotTiles[0], Math.Min(_spotTiles[1], _spotTiles[2]))
                    : Math.Max(_spotTiles[0], Math.Max(_spotTiles[1], _spotTiles[2]));
                int oa = -1, ob = -1;
                for (var i = 0; i < 3; i++)
                {
                    if (_spotTiles[i] != north)
                    {
                        if (oa < 0) oa = _spotTiles[i];
                        else ob = _spotTiles[i];
                    }
                }
                if (ob < 0)
                    return;
                var second = _safeHalf == 1 ? Math.Min(oa, ob) : Math.Max(oa, ob);
                var third = oa == second ? ob : oa;

                Span<int> ordered = [north, second, third];
                Span<int> blueTiles = stackalloc int[3];
                var nb = 0;
                var emptyTile = -1;
                for (var i = 0; i < 3; i++)
                {
                    if (_tiles[ordered[i]] == 1) blueTiles[nb++] = ordered[i];
                    else if (_tiles[ordered[i]] == 0) emptyTile = ordered[i];
                }
                if (nb != 2 || emptyTile < 0)
                    return;

                Span<int> fireSlots = stackalloc int[8];
                Span<int> firePrio = stackalloc int[8];
                var nf = 0;
                var spreadSlot = -1;
                for (var i = 0; i < world.Party.Length; i++)
                {
                    var m = world.Party[i];
                    if (!m.IsAlive)
                        continue;
                    var slot = m.PartySlot >= 0 ? m.PartySlot : i;
                    if ((uint)slot >= 8u)
                        continue;
                    if (!world.HasStatus(m.EntityId, SidCurseOfImmolation))
                    {
                        _assignedTile[slot] = emptyTile;
                        continue;
                    }
                    var prio = RolePriority(m.Role);
                    var idx = nf++;
                    while (idx > 0 && firePrio[idx - 1] > prio)
                    {
                        fireSlots[idx] = fireSlots[idx - 1];
                        firePrio[idx] = firePrio[idx - 1];
                        idx--;
                    }
                    fireSlots[idx] = slot;
                    firePrio[idx] = prio;
                    if (world.HasStatus(m.EntityId, SidCurseOfSolitude))
                        spreadSlot = slot;
                }
                for (var i = 0; i < nf; i++)
                {
                    var slot = fireSlots[i];
                    if (nf == 2)
                        _assignedTile[slot] = blueTiles[i];
                    else if (nf == 3 && spreadSlot >= 0)
                        _assignedTile[slot] = slot == spreadSlot ? blueTiles[1] : blueTiles[0];
                }
            }

            private static int RolePriority(JobRole r) => r switch
            {
                JobRole.Tank => 0,
                JobRole.MeleeDps => 1,
                JobRole.RangedDps => 2,
                JobRole.MagicDps => 2,
                JobRole.Healer => 3,
                _ => 4
            };
        }

        private sealed class GleamComponent(EncounterModule module) : EncounterComponent(module)
        {
            private struct FireCross
            {
                public Vector2 OriginXZ;
                public float ActivationSec;
            }

            private readonly FireCross[] _fires = new FireCross[16];
            private int _fireCount;
            private bool _slowMode;

            private ulong _iceGemId;
            private Vector2 _iceGemPos;
            private ulong _iceCarpetId;
            private int _iceMoves;
            private bool _iceCrossActive;
            private Vector2 _iceCrossPos;
            private float _iceActivationSec;
            private PartyBitMask _immolationMask;

            public override void Reset()
            {
                _fireCount = 0;
                _slowMode = false;
                _iceGemId = 0UL;
                _iceCarpetId = 0UL;
                _iceMoves = 0;
                _iceCrossActive = false;
                _immolationMask = PartyBitMask.Empty;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidBurningGleam);
                sink.RegisterOwnedActionId(AidChillingGleam);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is AidCharmdFlightFourNightsE or AidCharmdFlightFourNightsW)
                    _slowMode = true;
                else if (cast.ActionId == AidHeatBurst)
                    _slowMode = false;
            }

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (status.StatusId == SidCurseOfImmolation && (uint)actor.PartySlot < 8u)
                    _immolationMask = _immolationMask.With(actor.PartySlot);
            }

            public override void OnActorPlayActionTimeline(in EncounterActor actor, ushort timelineId, float nowSec)
            {
                if (timelineId != GemActivatedTimeline)
                    return;
                if (actor.DataId == OidFieryBauble && _fireCount < _fires.Length)
                {
                    _fires[_fireCount++] = new FireCross
                    {
                        OriginXZ = actor.PosXZ,
                        ActivationSec = nowSec + (_slowMode ? 18f : 9f)
                    };
                }
                else if (actor.DataId == OidIcyBauble)
                {
                    _iceGemId = actor.EntityId;
                    _iceGemPos = actor.PosXZ;
                    _iceCarpetId = 0UL;
                    _iceMoves = 0;
                    _iceActivationSec = nowSec + 23.4f;
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                switch (cast.ActionId)
                {
                    case AidBurningGleam:
                        for (var i = _fireCount - 1; i >= 0; i--)
                        {
                            if (AlmostEqualXZ(_fires[i].OriginXZ, caster.PosXZ, 1f))
                                _fires[i] = _fires[--_fireCount];
                        }
                        break;
                    case AidCarpetAppear:
                        if (_iceGemId != 0UL && AlmostEqualXZ(caster.PosXZ, _iceGemPos, 1f))
                            _iceCarpetId = caster.EntityId;
                        break;
                    case AidCarpetDash:
                        if (caster.EntityId == _iceCarpetId && ++_iceMoves == 3)
                        {
                            _iceCrossActive = true;
                            _iceCrossPos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                        }
                        break;
                    case AidChillingGleam:
                        _iceCrossActive = false;
                        _iceGemId = 0UL;
                        _iceCarpetId = 0UL;
                        _iceMoves = 0;
                        break;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var now = world.NowSec;
                var maxShown = _slowMode ? 2 : _fireCount;
                var shown = Math.Min(_fireCount, maxShown);
                for (var i = 0; i < shown; i++)
                {
                    ref readonly var f = ref _fires[i];
                    if (f.ActivationSec >= now - 0.5f)
                        sink.SubmitHazard(HazardSpec.Cross(f.OriginXZ, 0f, 40f, 5f, now, f.ActivationSec, id: 13500u + (uint)i, actionId: AidBurningGleam));
                }

                if (_iceCrossActive && _iceActivationSec >= now - 0.5f)
                {
                    var avoidMask = AllAlivePartyMask(in world) & ~_immolationMask;
                    if (!avoidMask.IsEmpty)
                        sink.SubmitHazard(HazardSpec.Cross(_iceCrossPos, 0f, 40f, 5f, now, _iceActivationSec, id: 13520u, targetPartyMask: avoidMask, actionId: AidChillingGleam));
                    if (!_immolationMask.IsEmpty)
                    {
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.SoakDisk,
                            TargetXZ = _iceCrossPos,
                            RadiusYalms = 5f,
                            TargetPartyMask = _immolationMask,
                            Weight = 2f,
                            StartSec = now,
                            EndSec = _iceActivationSec,
                            IsMandatory = true
                        });
                    }
                }
            }
        }

        private sealed class BurningPillarComponent(EncounterModule module) : EncounterComponent(module)
        {
            private struct CastDrop
            {
                public ulong CasterId;
                public Vector2 OriginXZ;
                public float EndSec;
            }

            private readonly CastDrop[] _drops = new CastDrop[16];
            private int _dropCount;

            public override void Reset() => _dropCount = 0;

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(AidBurningPillar);

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidBurningPillar && _dropCount < _drops.Length)
                {
                    _drops[_dropCount++] = new CastDrop
                    {
                        CasterId = caster.EntityId,
                        OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                        EndSec = cast.EndSec + 0.8f
                    };
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var now = world.NowSec;
                for (var i = _dropCount - 1; i >= 0; i--)
                {
                    if (_drops[i].EndSec < now)
                        _drops[i] = _drops[--_dropCount];
                    else
                        sink.SubmitHazard(HazardSpec.Circle(_drops[i].OriginXZ, 10f, now, _drops[i].EndSec, id: 13600u + (uint)i, dangerWeight: 1.5f, actionId: AidBurningPillar));
                }

                uint pid = 13620u;
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    var a = world.Actors[i];
                    if (a.DataId == OidBurnPuddle && a.EventState != 7)
                        sink.SubmitHazard(HazardSpec.Circle(a.PosXZ, 10f, now, now + 4f, id: pid++, dangerWeight: 2f, actionId: AidBurningPillar));
                }
            }
        }

        private sealed class DoublingAndFableflightComponent(EncounterModule module) : EncounterComponent(module)
        {
            private struct StartRect
            {
                public ulong CasterId;
                public Vector2 OriginXZ;
                public float FacingRad;
                public float EndSec;
                public bool IsRight;
                public uint ActionId;
            }

            private struct TowerEntry
            {
                public ulong CasterId;
                public Vector2 PosXZ;
                public float EndSec;
            }

            private struct BaitedRect
            {
                public ulong CasterId;
                public Vector2 OriginXZ;
                public float FacingRad;
                public float HalfWidth;
                public float EndSec;
                public uint ActionId;
            }

            private struct TetherBait
            {
                public ulong SourceId;
                public ulong TargetId;
                public float ResolveSec;
                public bool IsRight;
            }

            private readonly StartRect[] _starts = new StartRect[8];
            private int _startCount;
            private readonly TowerEntry[] _towers = new TowerEntry[8];
            private int _towerCount;
            private readonly BaitedRect[] _baitedRects = new BaitedRect[8];
            private int _baitedRectCount;

            private readonly ulong[] _tetherSource = new ulong[8];
            private readonly float[] _preyResolveSec = new float[8];
            private readonly int[] _tetherRoleDir = new int[8]; // 0=N,1=E,2=S,3=W,-1=none
            private readonly ulong[] _tetherRolePlayer = new ulong[4];
            private int _tetherRoleCount;
            private readonly ulong[] _priorityPlayers = new ulong[4];
            private int _priorityCount;
            private PartyBitMask _eastMask;
            private int _side; // 1 left, 2 right
            private bool _towerWave1;

            private readonly TetherBait[] _activeBaits = new TetherBait[4];
            private int _activeBaitCount;
            private readonly TetherBait[] _futureBaits = new TetherBait[4];
            private int _futureBaitCount;
            private bool _baitsInitialized;

            public override void Reset()
            {
                _startCount = 0;
                _towerCount = 0;
                _baitedRectCount = 0;
                Array.Clear(_tetherSource, 0, _tetherSource.Length);
                Array.Clear(_preyResolveSec, 0, _preyResolveSec.Length);
                Array.Clear(_tetherRolePlayer, 0, _tetherRolePlayer.Length);
                for (var i = 0; i < 8; i++) _tetherRoleDir[i] = -1;
                _tetherRoleCount = 0;
                _priorityCount = 0;
                _eastMask = PartyBitMask.Empty;
                _side = 0;
                _towerWave1 = false;
                _activeBaitCount = 0;
                _futureBaitCount = 0;
                _baitsInitialized = false;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidFableflightRightFast);
                sink.RegisterOwnedActionId(AidFableflightLeftFast);
                sink.RegisterOwnedActionId(AidFableflightRightSlow);
                sink.RegisterOwnedActionId(AidFableflightLeftSlow);
                sink.RegisterOwnedActionId(AidExplosion);
                sink.RegisterOwnedActionId(AidUnmitigatedExplosion);
                sink.RegisterOwnedActionId(AidCarpetRideTetherRight);
                sink.RegisterOwnedActionId(AidCarpetRideTetherLeft);
                sink.RegisterOwnedHeadmarkerId(IconRug);
                sink.RegisterOwnedTetherId(TetherGeneric);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                switch (cast.ActionId)
                {
                    case AidFableflightLeftFast:
                    case AidFableflightLeftSlow:
                        if (AlmostEqualXZ(caster.PosXZ, NorthSpawn, 1f))
                            _side = 1;
                        AddStart(caster.EntityId, caster.PosXZ, cast.RotationRad, cast.EndSec, false, cast.ActionId);
                        break;
                    case AidFableflightRightFast:
                    case AidFableflightRightSlow:
                        if (AlmostEqualXZ(caster.PosXZ, NorthSpawn, 1f))
                            _side = 2;
                        AddStart(caster.EntityId, caster.PosXZ, cast.RotationRad, cast.EndSec, true, cast.ActionId);
                        break;
                    case AidExplosion:
                        if (_towerCount < _towers.Length)
                        {
                            _towers[_towerCount++] = new TowerEntry
                            {
                                CasterId = caster.EntityId,
                                PosXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                                EndSec = cast.EndSec
                            };
                        }
                        break;
                    case AidCarpetRideTetherRight:
                    case AidCarpetRideTetherLeft:
                    {
                        var side = cast.ActionId == AidCarpetRideTetherRight ? -HalfPi : HalfPi;
                        var loc = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                        var dir = loc - caster.PosXZ;
                        if (_baitedRectCount < _baitedRects.Length)
                        {
                            _baitedRects[_baitedRectCount++] = new BaitedRect
                            {
                                CasterId = caster.EntityId,
                                OriginXZ = caster.PosXZ + dir * 0.5f,
                                FacingRad = MechanicsMath.FacingFromDirection(dir) + side,
                                HalfWidth = MathF.Max(1f, dir.Length() * 0.5f),
                                EndSec = cast.EndSec,
                                ActionId = cast.ActionId
                            };
                        }
                        if (_activeBaitCount > 0)
                        {
                            for (var i = 1; i < _activeBaitCount; i++)
                                _activeBaits[i - 1] = _activeBaits[i];
                            _activeBaitCount--;
                        }
                        break;
                    }
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is AidFableflightLeftFast or AidFableflightRightFast or AidFableflightLeftSlow or AidFableflightRightSlow)
                {
                    for (var i = _startCount - 1; i >= 0; i--)
                    {
                        if (_starts[i].CasterId == caster.EntityId)
                            _starts[i] = _starts[--_startCount];
                    }
                }
                else if (cast.ActionId == AidExplosion)
                {
                    for (var i = _towerCount - 1; i >= 0; i--)
                    {
                        if (_towers[i].CasterId == caster.EntityId)
                            _towers[i] = _towers[--_towerCount];
                    }
                    if (!_towerWave1)
                    {
                        _towerWave1 = true;
                        var drop = Math.Min(2, _priorityCount);
                        for (var i = drop; i < _priorityCount; i++)
                            _priorityPlayers[i - drop] = _priorityPlayers[i];
                        _priorityCount -= drop;
                    }
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is AidCarpetRideTetherRight or AidCarpetRideTetherLeft)
                {
                    for (var i = _baitedRectCount - 1; i >= 0; i--)
                    {
                        if (_baitedRects[i].CasterId == caster.EntityId)
                            _baitedRects[i] = _baitedRects[--_baitedRectCount];
                    }
                }
                else if (cast.ActionId is AidExplosion or AidUnmitigatedExplosion)
                {
                    if (_activeBaitCount == 0 && _futureBaitCount > 0)
                    {
                        for (var i = 0; i < _futureBaitCount; i++)
                            _activeBaits[i] = _futureBaits[i];
                        _activeBaitCount = _futureBaitCount;
                        _futureBaitCount = 0;
                    }
                }
            }

            public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if (tether.TetherId != TetherGeneric || source.DataId != OidFalseFlame)
                    return;
                var dir = -1;
                if (AlmostEqualXZ(source.PosXZ, NorthSpawn, 1f)) dir = 0;
                else if (AlmostEqualXZ(source.PosXZ, EastSpawn, 1f)) dir = 1;
                else if (AlmostEqualXZ(source.PosXZ, SouthSpawn, 1f)) dir = 2;
                else if (AlmostEqualXZ(source.PosXZ, WestSpawn, 1f)) dir = 3;
                if (dir >= 0 && _tetherRoleCount < 4)
                {
                    var dup = false;
                    for (var i = 0; i < _tetherRoleCount; i++)
                    {
                        if (_tetherRolePlayer[i] == tether.TargetEntityId) { dup = true; break; }
                    }
                    if (!dup)
                    {
                        _tetherRolePlayer[_tetherRoleCount] = tether.TargetEntityId;
                        _tetherRoleDir[_tetherRoleCount] = dir;
                        _tetherRoleCount++;
                    }
                }
                _pendingTetherSrc = source.EntityId;
                _pendingTetherTgt = tether.TargetEntityId;
            }

            private ulong _pendingTetherSrc;
            private ulong _pendingTetherTgt;

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (status.StatusId == SidPrey && (uint)actor.PartySlot < 8u)
                    _preyResolveSec[actor.PartySlot] = nowSec + status.RemainingSec;
            }

            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
            {
                if (iconId == IconRug && _priorityCount < _priorityPlayers.Length)
                    _priorityPlayers[_priorityCount++] = targetEntityId;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_pendingTetherSrc != 0UL)
                {
                    if (world.TryFindPartySlot(_pendingTetherTgt, out var slot) && (uint)slot < 8u)
                        _tetherSource[slot] = _pendingTetherSrc;
                    _pendingTetherSrc = 0UL;
                }

                if (_tetherRoleCount == 4 && _eastMask.IsEmpty && _side != 0)
                {
                    for (var i = 0; i < 4; i++)
                    {
                        var d = _tetherRoleDir[i];
                        var westSide = _side == 1 ? (d == 3 || d == 2) : (d == 0 || d == 3);
                        if (!westSide && world.TryFindPartySlot(_tetherRolePlayer[i], out var slot) && (uint)slot < 8u)
                            _eastMask = _eastMask.With(slot);
                    }
                }

                if (!_baitsInitialized && world.Party.Length > 0)
                {
                    var allReady = true;
                    for (var i = 0; i < world.Party.Length; i++)
                    {
                        var m = world.Party[i];
                        if (!m.IsAlive)
                            continue;
                        var slot = m.PartySlot >= 0 ? m.PartySlot : i;
                        if ((uint)slot >= 8u || _tetherSource[slot] == 0UL || _preyResolveSec[slot] <= 0f)
                        {
                            allReady = false;
                            break;
                        }
                    }
                    if (allReady)
                    {
                        _baitsInitialized = true;
                        var threshold = world.NowSec + 8f;
                        for (var i = 0; i < world.Party.Length; i++)
                        {
                            var m = world.Party[i];
                            if (!m.IsAlive)
                                continue;
                            var slot = m.PartySlot >= 0 ? m.PartySlot : i;
                            var srcId = _tetherSource[slot];
                            var isRight = IsRightCaster(srcId);
                            var bait = new TetherBait
                            {
                                SourceId = srcId,
                                TargetId = m.EntityId,
                                ResolveSec = _preyResolveSec[slot],
                                IsRight = isRight
                            };
                            if (bait.ResolveSec > threshold)
                            {
                                if (_futureBaitCount < _futureBaits.Length)
                                    _futureBaits[_futureBaitCount++] = bait;
                            }
                            else
                            {
                                if (_activeBaitCount < _activeBaits.Length)
                                    _activeBaits[_activeBaitCount++] = bait;
                            }
                        }
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var now = world.NowSec;
                for (var i = 0; i < _startCount; i++)
                {
                    ref readonly var s = ref _starts[i];
                    if (s.EndSec >= now - 0.5f)
                        sink.SubmitHazard(HazardSpec.Rect(s.OriginXZ, s.FacingRad, 40f, 2f, now, s.EndSec, id: 13700u + (uint)i, actionId: s.ActionId));
                }
                for (var i = 0; i < _baitedRectCount; i++)
                {
                    ref readonly var b = ref _baitedRects[i];
                    if (b.EndSec >= now - 0.5f)
                        sink.SubmitHazard(HazardSpec.Rect(b.OriginXZ, b.FacingRad, 40f, b.HalfWidth, now, b.EndSec, id: 13720u + (uint)i, actionId: b.ActionId));
                }

                for (var i = 0; i < _activeBaitCount; i++)
                {
                    ref readonly var b = ref _activeBaits[i];
                    if (!world.TryFindActor(b.SourceId, out var src) || !world.TryFindActor(b.TargetId, out var tgt))
                        continue;
                    var offset = b.IsRight ? -HalfPi : HalfPi;
                    var facing = MechanicsMath.FacingBetween(src.PosXZ, tgt.PosXZ) + offset;
                    var targetSlot = tgt.PartySlot;
                    var others = AllAlivePartyMask(in world).Without(targetSlot);
                    if (!others.IsEmpty)
                        sink.SubmitHazard(HazardSpec.Cone(src.PosXZ, facing, 50f, HalfPi, now, b.ResolveSec,
                            HazardCertainty.AllyOwnedDynamic, tgt.EntityId, 13740u + (uint)i, targetPartyMask: others, actionId: b.IsRight ? AidCarpetRideTetherRight : AidCarpetRideTetherLeft));
                }

                if (_towerCount > 0)
                {
                    Span<int> eastIdx = stackalloc int[8];
                    Span<int> westIdx = stackalloc int[8];
                    var ec = 0;
                    var wc = 0;
                    for (var i = 0; i < _towerCount; i++)
                    {
                        if (_towers[i].PosXZ.X > ArenaCenter.X) eastIdx[ec++] = i;
                        else westIdx[wc++] = i;
                    }
                    SortTowers(eastIdx[..ec], true);
                    SortTowers(westIdx[..wc], false);

                    var numPrio = Math.Min(2, _priorityCount);
                    for (var i = 0; i < world.Party.Length; i++)
                    {
                        var m = world.Party[i];
                        if (!m.IsAlive)
                            continue;
                        var slot = m.PartySlot >= 0 ? m.PartySlot : i;
                        var isPrio = false;
                        for (var p = 0; p < numPrio; p++)
                        {
                            if (_priorityPlayers[p] == m.EntityId) { isPrio = true; break; }
                        }
                        var isEast = _eastMask.Has(slot);
                        var count = isEast ? ec : wc;
                        if (count == 0)
                            continue;
                        var tIdx = isEast ? eastIdx[isPrio ? 0 : Math.Min(1, count - 1)] : westIdx[isPrio ? 0 : Math.Min(1, count - 1)];
                        ref readonly var tw = ref _towers[tIdx];
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.SoakDisk,
                            TargetXZ = tw.PosXZ,
                            RadiusYalms = 4f,
                            TargetPartyMask = PartyBitMask.FromSlot(slot),
                            Weight = 2f,
                            StartSec = now,
                            EndSec = tw.EndSec,
                            IsMandatory = true
                        });
                    }
                }
            }

            private void AddStart(ulong id, Vector2 origin, float facing, float endSec, bool isRight, uint actionId)
            {
                if (_startCount < _starts.Length)
                    _starts[_startCount++] = new StartRect { CasterId = id, OriginXZ = origin, FacingRad = facing, EndSec = endSec, IsRight = isRight, ActionId = actionId };
            }

            private bool IsRightCaster(ulong id)
            {
                for (var i = 0; i < _startCount; i++)
                {
                    if (_starts[i].CasterId == id)
                        return _starts[i].IsRight;
                }
                return false;
            }

            private void SortTowers(Span<int> indices, bool east)
            {
                for (var i = 1; i < indices.Length; i++)
                {
                    var key = indices[i];
                    var keyVal = TowerOrder(_towers[key].PosXZ, east);
                    var j = i - 1;
                    while (j >= 0 && TowerOrder(_towers[indices[j]].PosXZ, east) > keyVal)
                    {
                        indices[j + 1] = indices[j];
                        j--;
                    }
                    indices[j + 1] = key;
                }
            }

            private float TowerOrder(Vector2 pos, bool east)
            {
                var angle = MechanicsMath.FacingFromDirection(pos - ArenaCenter);
                var startAngle = east == (_side == 1) ? MathF.PI : 0f;
                var diff = MechanicsMath.NormalizeSignedAngle(angle - startAngle);
                if (_side == 1)
                    diff = -diff;
                if (diff < 0f)
                    diff += MechanicsMath.TwoPi;
                return diff;
            }
        }
    }

    // =========================================================================
    // Boss 2: C011DaryaTheSeaMaid (0x4A99, Center (375, 530), Square half 20)
    // =========================================================================
    private sealed class C011DaryaTheSeaMaidModule : EcsEncounterModule
    {
        public static readonly Vector2 ArenaCenter = new(375f, 530f);

        private const uint OidDarya = 0x4A99u;
        private const uint OidSeabornSteed = 0x4A9Au;
        private const uint OidSeabornSteward = 0x4A9Bu;
        private const uint OidSeabornSoldier = 0x4A9Cu;
        private const uint OidSeabornServant = 0x4A9Du;
        private const uint OidSeabornShrike = 0x4A9Eu;
        private const uint OidBlueOrb = 0x1EBF1Bu;
        private const uint OidBlueSphere = 0x1EBF1Cu;
        private const uint OidDonutSphere = 0x1EBF1Du;
        private const uint OidWaterTile = 0x1EBF1Eu;

        private const uint EAnimFirstState = 1048608u; // 0x00100020
        private const uint EAnimThirdState = 262152u;  // 0x00040008

        private const uint AidPiercingPlunge = 45870u;
        private const uint AidEchoedReprise = 45844u;
        private const uint AidWatersong = 45843u;
        private const uint AidWatersong1 = 45839u;
        private const uint AidWatersong2 = 45841u;
        private const uint AidWatersong3 = 45842u;
        private const uint AidWatersong4 = 45840u;
        private const uint AidHydrobullet1 = 45848u;
        private const uint AidSurgingCurrent1 = 45866u;
        private const uint AidAlluringOrder = 45861u;
        private const uint AidSwimmingInTheAir = 45845u;
        private const uint AidHydrofall = 45846u;
        private const uint AidTidalspout = 45858u;
        private const uint AidCeaselessCurrent1 = 45863u;
        private const uint AidCeaselessCurrent2 = 45864u;
        private const uint AidCrossCurrent = 45860u;
        private const uint AidWaterZone1 = 45853u;
        private const uint AidWaterZone3 = 45854u;
        private const uint AidAquaBall1 = 45868u;
        private const uint AidSphereShatter = 45850u;
        private const uint AidSphereShatter1 = 45851u;
        private const uint AidHydrobullet2 = 47088u;
        private const uint AidPiercingPlungeEnrage = 45872u;
        private const uint AidPiercingPlungeEnrage1 = 45873u;

        private const uint SidForwardMarch = 2161u;
        private const uint SidAboutFace = 2162u;
        private const uint SidLeftFace = 2163u;
        private const uint SidRightFace = 2164u;
        private const uint SidTidalspoutTarget = 4726u;
        private const uint SidHydrobulletTarget = 4968u;

        private const uint IconCrossCurrent = 20u;
        private const uint IconYellowTile = 185u;

        private const uint TetherFar = 129u;
        private const uint TetherNear = 130u;
        private const uint TetherSafe = 3u;

        private const uint VfxHorse = 2741u;
        private const uint VfxTurtle = 2743u;
        private const uint VfxCrab = 2744u;
        private const uint VfxBomb = 2745u;
        private const uint VfxBird = 2746u;

        private static Vector2 TileCenter(Vector2 pos)
        {
            var rel = (pos - ArenaCenter) / 8f;
            return ArenaCenter + new Vector2(MathF.Round(rel.X) * 8f, MathF.Round(rel.Y) * 8f);
        }

        public C011DaryaTheSeaMaidModule()
            : base(ArenaBoundsSpec.Rect(ArenaCenter, 20f, 20f))
        {
            RegisterComponents();
        }

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            b.BaseArena(ArenaBoundsSpec.Rect(ArenaCenter, 20f, 20f));
            b.SimpleAoe(AidAquaBall1, HazardShape.Circle, 5f, origin: AoeOriginSource.CastLocation);
            b.CombatHint(CombatHintKind.Raidwide, actionId: AidPiercingPlunge, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: AidAlluringOrder, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: AidPiercingPlungeEnrage, severity: 5, hintCode: "enrage");
            b.CombatHint(CombatHintKind.Raidwide, actionId: AidPiercingPlungeEnrage1, severity: 5, hintCode: "enrage");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SurgingCurrentComponent(this));
            ActivatePersistentComponent(new FamiliarAndRepriseComponent(this));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, AidHydrobullet1, 15f));
            ActivatePersistentComponent(new ForcedMarchComponent(this, SidForwardMarch, backwardStatusId: SidAboutFace, leftStatusId: SidLeftFace, rightStatusId: SidRightFace, marchDistanceYalms: 3f));
            ActivatePersistentComponent(new StatusStackComponent(this, SidTidalspoutTarget, AidTidalspout, 6f, 11100u));
            ActivatePersistentComponent(new StatusStackComponent(this, SidHydrobulletTarget, AidHydrobullet2, 15f, 11120u));
            ActivatePersistentComponent(new SwimmingAndSunkenComponent(this));
            ActivatePersistentComponent(new CeaselessCurrentComponent(this));
            ActivatePersistentComponent(new CrossCurrentComponent(this));
            ActivatePersistentComponent(new AquaSpearComponent(this));
            ActivatePersistentComponent(new SeaShacklesComponent(this));
        }

        private sealed class SurgingCurrentComponent(EncounterModule module) : EncounterComponent(module)
        {
            private struct CastEntry
            {
                public ulong CasterId;
                public Vector2 OriginXZ;
                public float FacingRad;
                public float EndSec;
            }

            private readonly CastEntry[] _casts = new CastEntry[8];
            private int _count;

            public override void Reset() => _count = 0;
            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(AidSurgingCurrent1);

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidSurgingCurrent1 || _count >= _casts.Length)
                    return;
                var entry = new CastEntry
                {
                    CasterId = caster.EntityId,
                    OriginXZ = caster.PosXZ,
                    FacingRad = cast.RotationRad,
                    EndSec = cast.EndSec
                };
                var idx = _count++;
                while (idx > 0 && _casts[idx - 1].EndSec > entry.EndSec)
                {
                    _casts[idx] = _casts[idx - 1];
                    idx--;
                }
                _casts[idx] = entry;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidSurgingCurrent1)
                    return;
                for (var i = 0; i < _count; i++)
                {
                    if (_casts[i].CasterId == caster.EntityId)
                    {
                        for (var j = i + 1; j < _count; j++) _casts[j - 1] = _casts[j];
                        _count--;
                        break;
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var shown = Math.Min(_count, 2);
                for (var i = 0; i < shown; i++)
                {
                    ref readonly var c = ref _casts[i];
                    if (c.EndSec >= world.NowSec - 0.5f)
                    {
                        var haz = HazardSpec.Cone(c.OriginXZ, c.FacingRad, 60f, Deg45, world.NowSec, c.EndSec, id: 11000u + (uint)i, actionId: AidSurgingCurrent1);
                        if (i == 0) sink.SubmitHazard(in haz);
                        else sink.SubmitFutureHazard(in haz);
                    }
                }
            }
        }

        private sealed class FamiliarAndRepriseComponent(EncounterModule module) : EncounterComponent(module)
        {
            private struct FamGroup
            {
                public uint DataId;
                public HazardShape Shape;
                public float Param1;
                public float Param2;
                public float ActivationSec;
                public int Remaining;
                public bool IsRect;
            }

            private readonly FamGroup[] _groups = new FamGroup[8];
            private int _groupCount;
            private float _lastActSec;

            private readonly uint[] _repriseOrder = new uint[8];
            private readonly float[] _repriseAct = new float[8];
            private int _repriseCount;
            private bool _repriseActive;

            public override void Reset()
            {
                _groupCount = 0;
                _lastActSec = 0f;
                _repriseCount = 0;
                _repriseActive = false;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidWatersong);
                sink.RegisterOwnedActionId(AidWatersong1);
                sink.RegisterOwnedActionId(AidWatersong2);
                sink.RegisterOwnedActionId(AidWatersong3);
                sink.RegisterOwnedActionId(AidWatersong4);
                sink.RegisterOwnedActionId(AidEchoedReprise);
            }

            public override void OnEventVfx(in EncounterActor actor, uint vfxId, ulong targetEntityId, float nowSec)
            {
                if (actor.DataId != OidDarya)
                    return;
                uint oid;
                HazardShape shape;
                float p1, p2;
                bool isRect;
                switch (vfxId)
                {
                    case VfxHorse: oid = OidSeabornSteed; shape = HazardShape.Rect; p1 = 40f; p2 = 4f; isRect = true; break;
                    case VfxTurtle: oid = OidSeabornSteward; shape = HazardShape.Rect; p1 = 40f; p2 = 4f; isRect = true; break;
                    case VfxCrab: oid = OidSeabornSoldier; shape = HazardShape.Rect; p1 = 40f; p2 = 4f; isRect = true; break;
                    case VfxBomb: oid = OidSeabornServant; shape = HazardShape.Cone; p1 = 20f; p2 = HalfPi; isRect = false; break;
                    case VfxBird: oid = OidSeabornShrike; shape = HazardShape.Cone; p1 = 45f; p2 = Deg30; isRect = false; break;
                    default: return;
                }

                if (_groupCount < _groups.Length)
                {
                    _lastActSec = _groupCount != 0 ? _lastActSec + 3f : nowSec + 11.6f;
                    _groups[_groupCount++] = new FamGroup
                    {
                        DataId = oid,
                        Shape = shape,
                        Param1 = p1,
                        Param2 = p2,
                        ActivationSec = _lastActSec,
                        Remaining = -1,
                        IsRect = isRect
                    };
                }

                if (!_repriseActive && _repriseCount < _repriseOrder.Length)
                    _repriseOrder[_repriseCount++] = isRect ? oid : 0u;
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidEchoedReprise)
                {
                    _repriseActive = true;
                    for (var i = 0; i < _repriseCount; i++)
                        _repriseAct[i] = nowSec + 7.6f + 3.2f * i;
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                var aid = cast.ActionId;
                var isWs = aid is AidWatersong or AidWatersong1 or AidWatersong2 or AidWatersong3 or AidWatersong4;
                if (!isWs)
                    return;

                if (_repriseActive && _repriseCount > 0 && aid is AidWatersong1 or AidWatersong2 or AidWatersong4)
                {
                    if (MathF.Abs(nowSec - _repriseAct[0]) < 1.2f)
                    {
                        for (var i = 1; i < _repriseCount; i++)
                        {
                            _repriseOrder[i - 1] = _repriseOrder[i];
                            _repriseAct[i - 1] = _repriseAct[i];
                        }
                        _repriseCount--;
                        if (_repriseCount == 0)
                            _repriseActive = false;
                        return;
                    }
                }

                if (_groupCount > 0 && _groups[0].DataId == caster.DataId)
                {
                    if (_groups[0].Remaining > 0)
                        _groups[0].Remaining--;
                    if (_groups[0].Remaining == 0)
                    {
                        for (var i = 1; i < _groupCount; i++)
                            _groups[i - 1] = _groups[i];
                        _groupCount--;
                    }
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var g = 0; g < _groupCount; g++)
                {
                    if (_groups[g].Remaining < 0)
                    {
                        var cnt = 0;
                        for (var i = 0; i < world.Actors.Length; i++)
                        {
                            if (world.Actors[i].DataId == _groups[g].DataId)
                                cnt++;
                        }
                        if (cnt > 0)
                            _groups[g].Remaining = cnt;
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var now = world.NowSec;
                var showGroups = Math.Min(_groupCount, 2);
                for (var g = 0; g < showGroups; g++)
                {
                    ref readonly var grp = ref _groups[g];
                    uint seq = 0u;
                    for (var i = 0; i < world.Actors.Length; i++)
                    {
                        var a = world.Actors[i];
                        if (a.DataId != grp.DataId)
                            continue;
                        var haz = grp.Shape == HazardShape.Rect
                            ? HazardSpec.Rect(a.PosXZ, a.FacingRad, grp.Param1, grp.Param2, now, grp.ActivationSec, id: 11200u + (uint)g * 16u + seq++)
                            : HazardSpec.Cone(a.PosXZ, a.FacingRad, grp.Param1, grp.Param2, now, grp.ActivationSec, id: 11200u + (uint)g * 16u + seq++);
                        if (g == 0) sink.SubmitHazard(in haz);
                        else sink.SubmitFutureHazard(in haz);
                    }
                }

                if (_repriseActive && _repriseCount > 0 && _repriseOrder[0] != 0u)
                {
                    var oid = _repriseOrder[0];
                    var act = _repriseAct[0];
                    uint seq = 0u;
                    for (var i = 0; i < world.Actors.Length; i++)
                    {
                        var a = world.Actors[i];
                        if (a.DataId == oid)
                            sink.SubmitHazard(HazardSpec.Rect(a.PosXZ, a.FacingRad, 40f, 4f, now, act, id: 11280u + seq++));
                    }
                }
            }
        }

        private sealed class StatusStackComponent(EncounterModule module, uint statusId, uint resolveActionId, float radius, uint baseId) : EncounterComponent(module)
        {
            private readonly ulong[] _targets = new ulong[4];
            private readonly float[] _endSec = new float[4];
            private int _count;

            public override void Reset() => _count = 0;
            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(resolveActionId);

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (status.StatusId != statusId || _count >= _targets.Length)
                    return;
                for (var i = 0; i < _count; i++)
                {
                    if (_targets[i] == actor.EntityId) { _endSec[i] = nowSec + status.RemainingSec; return; }
                }
                _targets[_count] = actor.EntityId;
                _endSec[_count] = nowSec + status.RemainingSec;
                _count++;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != resolveActionId)
                    return;

                var targetId = cast.TargetEntityId != 0UL ? cast.TargetEntityId : caster.EntityId;
                if (targetId != 0UL)
                {
                    for (var i = _count - 1; i >= 0; i--)
                    {
                        if (_targets[i] == targetId)
                        {
                            _count--;
                            _targets[i] = _targets[_count];
                            _endSec[i] = _endSec[_count];
                            return;
                        }
                    }
                }
                _count = 0;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var now = world.NowSec;
                var all = AllAlivePartyMask(in world);
                var slots = default(SlotCandidateBuffer8);
                var slotCount = 0;
                GoalHintSpec singleGoal = default;
                for (var i = 0; i < _count; i++)
                {
                    if (_endSec[i] < now - 0.5f || !world.TryFindActor(_targets[i], out var tgt))
                        continue;
                    singleGoal = new GoalHintSpec
                    {
                        Kind = GoalHintKind.StackOnAlly,
                        TargetXZ = tgt.PosXZ,
                        RadiusYalms = radius,
                        TargetEntityId = tgt.EntityId,
                        TargetPartyMask = all,
                        Weight = 1.6f,
                        StartSec = now,
                        EndSec = _endSec[i],
                        IsMandatory = true
                    };
                    if (slotCount < 8)
                    {
                        slots[slotCount] = new SlotCandidateSpec
                        {
                            SlotIndex = (byte)slotCount,
                            AnchorXZ = tgt.PosXZ,
                            CoreRadiusYalms = radius,
                            AllowedPositions = PartyPositionMask.All,
                            IsVitalSlot = true
                        };
                        slotCount++;
                    }
                    sink.SubmitRadarMarker(new RadarMarkerSpec { Id = baseId + (uint)i, Kind = RadarMarkerKind.CircleRing, PosXZ = tgt.PosXZ, RadiusYalms = radius, ExpiresAtSec = _endSec[i] });
                }
                if (slotCount == 1)
                    sink.SubmitGoal(in singleGoal);
                else if (slotCount >= 2)
                {
                    sink.SubmitSlotAssignment(new SlotAssignmentSpec
                    {
                        RuleId = baseId,
                        StageIndex = 0,
                        Mode = SlotAssignmentMode.PriorityQueue,
                        SlotCount = (byte)slotCount,
                        Slots = slots,
                        ResolveAtSec = singleGoal.EndSec,
                        AllowedPartyMask = all
                    });
                }
            }
        }

        private sealed class SwimmingAndSunkenComponent(EncounterModule module) : EncounterComponent(module)
        {
            private struct OrbHazard
            {
                public Vector2 PosXZ;
                public float ActivationSec;
                public bool IsDonut;
            }

            private float _swimActivationSec;
            private readonly OrbHazard[] _orbs = new OrbHazard[16];
            private int _orbCount;

            public override void Reset()
            {
                _swimActivationSec = 0f;
                _orbCount = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidSwimmingInTheAir);
                sink.RegisterOwnedActionId(AidHydrofall);
                sink.RegisterOwnedActionId(AidSphereShatter);
                sink.RegisterOwnedActionId(AidSphereShatter1);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidSwimmingInTheAir)
                    _swimActivationSec = nowSec + 17.6f;
            }

            public override void OnActorEAnim(in EncounterActor actor, ushort param1, ushort param2, float nowSec)
            {
                if (PackEAnim(param1, param2) != EAnimFirstState || _orbCount >= _orbs.Length)
                    return;
                bool isDonut;
                if (actor.DataId == OidBlueSphere) isDonut = false;
                else if (actor.DataId == OidDonutSphere) isDonut = true;
                else return;

                _orbs[_orbCount++] = new OrbHazard
                {
                    PosXZ = actor.PosXZ,
                    ActivationSec = nowSec + 10.2f,
                    IsDonut = isDonut
                };
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidHydrofall)
                {
                    _swimActivationSec = 0f;
                }
                else if (cast.ActionId is AidSphereShatter or AidSphereShatter1)
                {
                    for (var i = _orbCount - 1; i >= 0; i--)
                    {
                        if (AlmostEqualXZ(_orbs[i].PosXZ, caster.PosXZ, 1f))
                            _orbCount = RemoveAt(_orbs, _orbCount, i);
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var now = world.NowSec;
                if (_swimActivationSec >= now - 0.5f)
                {
                    uint seq = 0u;
                    for (var i = 0; i < world.Actors.Length; i++)
                    {
                        var a = world.Actors[i];
                        if (a.DataId == OidBlueOrb)
                            sink.SubmitHazard(HazardSpec.Circle(a.PosXZ, 12f, now, _swimActivationSec, id: 11300u + seq++, actionId: AidHydrofall));
                    }
                }

                if (_orbCount > 0)
                {
                    var limit = _orbs[0].ActivationSec + 2f;
                    for (var i = 0; i < _orbCount; i++)
                    {
                        ref readonly var o = ref _orbs[i];
                        if (o.ActivationSec > limit)
                            break;
                        var haz = o.IsDonut
                            ? HazardSpec.Donut(o.PosXZ, 4f, 20f, now, o.ActivationSec, id: 11320u + (uint)i)
                            : HazardSpec.Circle(o.PosXZ, 18f, now, o.ActivationSec, id: 11320u + (uint)i);
                        sink.SubmitHazard(in haz);
                    }
                }
            }

            private static int RemoveAt(OrbHazard[] arr, int count, int index)
            {
                for (var i = index + 1; i < count; i++) arr[i - 1] = arr[i];
                return count - 1;
            }
        }

        private sealed class CeaselessCurrentComponent(EncounterModule module) : EncounterComponent(module)
        {
            private struct LineState
            {
                public Vector2 NextXZ;
                public Vector2 StepXZ;
                public float FacingRad;
                public float NextSec;
                public int ExplosionsLeft;
            }

            private readonly LineState[] _lines = new LineState[4];
            private int _lineCount;

            public override void Reset() => _lineCount = 0;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidCeaselessCurrent1);
                sink.RegisterOwnedActionId(AidCeaselessCurrent2);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidCeaselessCurrent1 || _lineCount >= _lines.Length)
                    return;
                var dir = MechanicsMath.DirectionFromFacing(cast.RotationRad);
                var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _lines[_lineCount++] = new LineState
                {
                    NextXZ = origin,
                    StepXZ = 8f * dir,
                    FacingRad = cast.RotationRad,
                    NextSec = cast.EndSec,
                    ExplosionsLeft = 5
                };
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is not (AidCeaselessCurrent1 or AidCeaselessCurrent2))
                    return;
                for (var i = 0; i < _lineCount; i++)
                {
                    if (MathF.Abs(MechanicsMath.NormalizeSignedAngle(_lines[i].FacingRad - caster.FacingRad)) < 0.1f)
                    {
                        _lines[i].NextXZ += _lines[i].StepXZ;
                        _lines[i].NextSec = nowSec + 2.1f;
                        _lines[i].ExplosionsLeft--;
                        if (_lines[i].ExplosionsLeft <= 0)
                        {
                            for (var j = i + 1; j < _lineCount; j++) _lines[j - 1] = _lines[j];
                            _lineCount--;
                        }
                        break;
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var now = world.NowSec;
                for (var i = 0; i < _lineCount; i++)
                {
                    ref readonly var l = ref _lines[i];
                    var steps = Math.Min(l.ExplosionsLeft, 3);
                    for (var s = 0; s < steps; s++)
                    {
                        var pos = l.NextXZ + l.StepXZ * s;
                        var endSec = l.NextSec + 2.1f * s;
                        var haz = HazardSpec.Rect(pos, l.FacingRad, 8f, 20f, now, endSec, id: 11400u + (uint)(i * 4 + s), actionId: s == 0 && l.ExplosionsLeft == 5 ? AidCeaselessCurrent1 : AidCeaselessCurrent2);
                        if (s == 0) sink.SubmitHazard(in haz);
                        else sink.SubmitFutureHazard(in haz);
                    }
                }
            }
        }

        private sealed class CrossCurrentComponent(EncounterModule module) : EncounterComponent(module)
        {
            private PartyBitMask _targets;
            private float _activationSec;

            public override void Reset()
            {
                _targets = PartyBitMask.Empty;
                _activationSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidCrossCurrent);
                sink.RegisterOwnedHeadmarkerId(IconCrossCurrent);
            }

            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
            {
                if (iconId == IconCrossCurrent)
                {
                    _pendingTargetId = targetEntityId;
                    _activationSec = nowSec + 6.1f;
                }
            }

            private ulong _pendingTargetId;

            public override void Update(in EncounterWorldView world)
            {
                if (_pendingTargetId != 0UL)
                {
                    if (world.TryFindPartySlot(_pendingTargetId, out var slot) && (uint)slot < 8u)
                        _targets = _targets.With(slot);
                    _pendingTargetId = 0UL;
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidCrossCurrent)
                {
                    _targets = PartyBitMask.Empty;
                    _activationSec = 0f;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_targets.IsEmpty || _activationSec < world.NowSec - 0.5f)
                    return;
                var all = AllAlivePartyMask(in world);
                for (var i = 0; i < world.Party.Length; i++)
                {
                    var m = world.Party[i];
                    if (!m.IsAlive)
                        continue;
                    var slot = m.PartySlot >= 0 ? m.PartySlot : i;
                    if (!_targets.Has(slot))
                        continue;
                    var others = all.Without(slot);
                    if (!others.IsEmpty)
                        sink.SubmitHazard(HazardSpec.Cross(TileCenter(m.PosXZ), 0f, 36f, 4f, world.NowSec, _activationSec,
                            HazardCertainty.AllyOwnedDynamic, m.EntityId, 11500u + (uint)slot, targetPartyMask: others, actionId: AidCrossCurrent));
                }
            }
        }

        private sealed class AquaSpearComponent(EncounterModule module) : EncounterComponent(module)
        {
            private struct ZoneCast
            {
                public ulong CasterId;
                public Vector2 OriginXZ;
                public float FacingRad;
                public float EndSec;
            }

            private readonly ZoneCast[] _casts = new ZoneCast[8];
            private int _castCount;
            private readonly ulong[] _clearedTiles = new ulong[16];
            private int _clearedCount;
            private float _playerTileActSec;

            public override void Reset()
            {
                _castCount = 0;
                _clearedCount = 0;
                _playerTileActSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidWaterZone1);
                sink.RegisterOwnedActionId(AidWaterZone3);
                sink.RegisterOwnedHeadmarkerId(IconYellowTile);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidWaterZone1 && _castCount < _casts.Length)
                {
                    _casts[_castCount++] = new ZoneCast
                    {
                        CasterId = caster.EntityId,
                        OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                        FacingRad = cast.RotationRad,
                        EndSec = cast.EndSec
                    };
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidWaterZone1)
                {
                    for (var i = _castCount - 1; i >= 0; i--)
                    {
                        if (_casts[i].CasterId == caster.EntityId)
                            _casts[i] = _casts[--_castCount];
                    }
                }
            }

            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
            {
                if (iconId == IconYellowTile)
                    _playerTileActSec = nowSec + 6f;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidWaterZone3)
                    _playerTileActSec = 0f;
            }

            public override void OnActorEAnim(in EncounterActor actor, ushort param1, ushort param2, float nowSec)
            {
                if (actor.DataId == OidWaterTile && PackEAnim(param1, param2) == EAnimThirdState && !IsTileCleared(actor.EntityId) && _clearedCount < _clearedTiles.Length)
                    _clearedTiles[_clearedCount++] = actor.EntityId;
            }

            private bool IsTileCleared(ulong entityId)
            {
                for (var i = 0; i < _clearedCount; i++)
                {
                    if (_clearedTiles[i] == entityId)
                        return true;
                }
                return false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var now = world.NowSec;
                for (var i = 0; i < _castCount; i++)
                {
                    ref readonly var c = ref _casts[i];
                    if (c.EndSec >= now - 0.5f)
                        sink.SubmitHazard(HazardSpec.Rect(c.OriginXZ, c.FacingRad, 8f, 4f, now, c.EndSec, id: 11600u + (uint)i, actionId: AidWaterZone1));
                }

                if (_playerTileActSec >= now - 0.5f)
                {
                    var all = AllAlivePartyMask(in world);
                    for (var i = 0; i < world.Party.Length; i++)
                    {
                        var m = world.Party[i];
                        if (!m.IsAlive)
                            continue;
                        var slot = m.PartySlot >= 0 ? m.PartySlot : i;
                        var others = all.Without(slot);
                        if (!others.IsEmpty)
                            sink.SubmitHazard(HazardSpec.Rect(TileCenter(m.PosXZ), 0f, 4f, 4f, now, _playerTileActSec, backLengthYalms: 4f,
                                certainty: HazardCertainty.AllyOwnedDynamic, ownerEntityId: m.EntityId, id: 11620u + (uint)slot, targetPartyMask: others, actionId: AidWaterZone3));
                    }
                }

                uint seq = 0u;
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    var a = world.Actors[i];
                    if (a.DataId == OidWaterTile && a.EventState != 7 && !IsTileCleared(a.EntityId))
                        sink.SubmitHazard(HazardSpec.Rect(a.PosXZ, 0f, 4f, 4f, now, now + 4f, backLengthYalms: 4f, id: 11640u + seq++, dangerWeight: 2f));
                }
            }
        }

        private sealed class SeaShacklesComponent(EncounterModule module) : EncounterComponent(module)
        {
            private struct Link
            {
                public ulong SourceId;
                public ulong TargetId;
                public uint TetherId;
                public float EndSec;
            }

            private readonly Link[] _links = new Link[4];
            private int _count;

            public override void Reset() => _count = 0;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedTetherId(TetherFar);
                sink.RegisterOwnedTetherId(TetherNear);
                sink.RegisterOwnedTetherId(TetherSafe);
            }

            public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if (tether.TetherId is not (TetherFar or TetherNear or TetherSafe))
                    return;
                for (var i = 0; i < _count; i++)
                {
                    if (_links[i].SourceId == source.EntityId && _links[i].TargetId == tether.TargetEntityId)
                    {
                        _links[i].TetherId = tether.TetherId;
                        return;
                    }
                }
                if (_count < _links.Length)
                {
                    _links[_count++] = new Link
                    {
                        SourceId = source.EntityId,
                        TargetId = tether.TargetEntityId,
                        TetherId = tether.TetherId,
                        EndSec = nowSec + 28f
                    };
                }
            }

            public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if (tether.TetherId != 0u && tether.TetherId is not (TetherFar or TetherNear or TetherSafe))
                    return;
                for (var i = _count - 1; i >= 0; i--)
                {
                    if ((_links[i].SourceId == source.EntityId && (tether.TargetEntityId == 0UL || _links[i].TargetId == tether.TargetEntityId))
                        || (_links[i].TargetId == source.EntityId && (tether.TargetEntityId == 0UL || _links[i].SourceId == tether.TargetEntityId)))
                        _links[i] = _links[--_count];
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;
                var now = world.NowSec;
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var l = ref _links[i];
                    if (l.EndSec < now)
                        continue;
                    if (l.TetherId == TetherSafe)
                        continue;
                    if (world.Player.EntityId == l.SourceId || world.Player.EntityId == l.TargetId)
                    {
                        var partnerId = world.Player.EntityId == l.SourceId ? l.TargetId : l.SourceId;
                        if (world.TryFindActor(partnerId, out var partner))
                        {
                            sink.SubmitCoupledBand(new CoupledBandSpec
                            {
                                RuleId = 11700u + (uint)i,
                                Kind = CoupledBandKind.PairDistanceBand,
                                PartnerEntityId = partnerId,
                                AnchorXZ = partner.PosXZ,
                                MinDistanceYalms = l.TetherId == TetherNear ? 16f : 0f,
                                MaxDistanceYalms = l.TetherId == TetherFar ? 16f : 0f,
                                StartSec = now,
                                EndSec = l.EndSec,
                                Weight = 1.8f
                            });
                        }
                    }
                }
            }
        }
    }

    // =========================================================================
    // Boss 3: C012LoneSwordmaster (0x4B1A, Center (170, -815), Square half 20)
    // =========================================================================
    private sealed class C012LoneSwordmasterModule : EcsEncounterModule
    {
        public static readonly Vector2 ArenaCenter = new(170f, -815f);
        private const float RockRadius = 1.8f;

        private static readonly ArenaBoundsSpec LavaBounds = BuildLavaBounds();

        private static ArenaBoundsSpec BuildLavaBounds()
        {
            Span<ArenaCutout> cutouts =
            [
                ArenaCutout.Rect(ArenaCenter + new Vector2(10f, -15f), 10f, 5f),
                ArenaCutout.Rect(ArenaCenter + new Vector2(15f, 10f), 5f, 10f),
                ArenaCutout.Rect(ArenaCenter + new Vector2(-10f, 15f), 10f, 5f),
                ArenaCutout.Rect(ArenaCenter + new Vector2(-15f, -10f), 5f, 10f),
            ];
            return ArenaBoundsSpec.CustomMultiDiff(ArenaCenter, 20f, 20f, cutouts);
        }

        private const uint OidForceOfWillWallTether = 0x4B1Cu;
        private const uint OidForceOfWillSmall = 0x4B1Bu;
        private const uint OidForceOfWillLarge = 0x4C3Eu;
        private const uint OidRock = 0x4B1Du;
        private const uint OidLavaArena = 0x1EBF72u;
        private const uint OidResoundingSilencePuddle = 0x1EBF73u;
        private const uint OidRockPuddle = 0x1EBFC8u;

        private const uint AidSteelsbreathReleaseCast = 46686u;
        private const uint AidSteelsbreathReleaseLavaCast = 46720u;
        private const uint AidNearToHeavenOneCast = 47566u;
        private const uint AidFarFromHeavenOneCast = 47567u;
        private const uint AidNearToHeavenTwoCast = 47568u;
        private const uint AidFarFromHeavenTwoCast = 47569u;
        private const uint AidNearToHeavenOne = 46687u;
        private const uint AidFarFromHeavenOne = 46688u;
        private const uint AidNearToHeavenTwo = 46689u;
        private const uint AidFarFromHeavenTwo = 46690u;
        private const uint AidHeavensConfluenceCircle = 46691u;
        private const uint AidHeavensConfluenceDonut = 46692u;
        private const uint AidLashOfLight = 46701u;
        private const uint AidMaleficPortentCast = 46698u;
        private const uint AidMaleficPortent = 46699u;
        private const uint AidUnyieldingWillWall = 48653u;
        private const uint AidUnyieldingWillGround = 46703u;
        private const uint AidEchoingOrbitCast = 46704u;
        private const uint AidEchoingHush = 46705u;
        private const uint AidEchoingOrbitAOE = 46706u;
        private const uint AidEchoingEightCast = 46707u;
        private const uint AidEchoingEightAOE = 46708u;
        private const uint AidWaitingWounds = 46714u;
        private const uint AidResoundingSilenceSpread = 46712u;
        private const uint AidMawOfTheWolf = 46716u;
        private const uint AidFangsOfTheUnderworldCast = 46717u;
        private const uint AidFangsOfTheUnderworldStack = 46719u;
        private const uint AidWillOfTheUnderworldSmallSlow = 46722u;
        private const uint AidWillOfTheUnderworldSmallFast = 46749u;
        private const uint AidMaleficAlignment = 46724u;
        private const uint AidPlummetTiny = 46727u;
        private const uint AidPlummetSmall = 46728u;
        private const uint AidPlummetLarge = 46729u;
        private const uint AidPlummetMeteor = 46730u;
        private const uint AidWillOfTheUnderworldLarge = 47763u;
        private const uint AidMortalFateCast = 46734u;
        private const uint AidMortalFate = 46735u;

        private const uint SidBind = 2518u;
        private const uint SidMaleficE = 4773u;
        private const uint SidMaleficNSEW = 4787u;

        private const uint IconFromHeaven1 = 332u;
        private const uint IconFromHeaven2 = 333u;
        private const uint IconSpread = 499u;
        private const uint IconFangs = 572u;
        private const uint IconPrey = 652u;

        private const uint TetherN = 357u;
        private const uint TetherE = 358u;
        private const uint TetherW = 359u;
        private const uint TetherS = 360u;
        private const uint TetherUnyieldingWill = 371u;
        private const uint TetherChains = 163u;

        [Flags]
        private enum SideMask : byte
        {
            None = 0,
            E = 1,
            W = 2,
            S = 4,
            N = 8
        }

        private static SideMask SideFromDirection(Vector2 d)
        {
            if (MathF.Abs(d.X) < MathF.Abs(d.Y))
                return d.Y > 0f ? SideMask.S : SideMask.N;
            return d.X > 0f ? SideMask.E : SideMask.W;
        }

        private static SideMask SideFromFacing(float rad) => SideFromDirection(MechanicsMath.DirectionFromFacing(rad));

        private static SideMask RotateL(SideMask a)
        {
            var s = SideMask.None;
            if ((a & SideMask.E) != 0) s |= SideMask.N;
            if ((a & SideMask.N) != 0) s |= SideMask.W;
            if ((a & SideMask.W) != 0) s |= SideMask.S;
            if ((a & SideMask.S) != 0) s |= SideMask.E;
            return s;
        }

        private static SideMask RotateR(SideMask a)
        {
            var s = SideMask.None;
            if ((a & SideMask.E) != 0) s |= SideMask.S;
            if ((a & SideMask.S) != 0) s |= SideMask.W;
            if ((a & SideMask.W) != 0) s |= SideMask.N;
            if ((a & SideMask.N) != 0) s |= SideMask.E;
            return s;
        }

        private static SideMask SideFromTether(uint tetherId) => tetherId switch
        {
            TetherE => SideMask.E,
            TetherN => SideMask.N,
            TetherS => SideMask.S,
            TetherW => SideMask.W,
            _ => SideMask.None
        };

        private sealed class MaleficState
        {
            public readonly SideMask[] Sides = new SideMask[8];
            public void Reset() => Array.Clear(Sides, 0, Sides.Length);
        }

        private const ushort ModIdLavaRect = 10;
        private const short ModPrioLavaRect = 20;

        private readonly MaleficState _malefic = new();

        public C012LoneSwordmasterModule()
            : base(ArenaBoundsSpec.Rect(ArenaCenter, 20f, 20f))
        {
            RegisterComponents();
        }

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            b.BaseArena(ArenaBoundsSpec.Rect(ArenaCenter, 20f, 20f));
            b.SimpleAoe(AidLashOfLight, HazardShape.Cone, 40f, Deg45, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(AidEchoingHush, HazardShape.Circle, 8f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(AidWaitingWounds, HazardShape.Circle, 10f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(AidMawOfTheWolf, HazardShape.Rect, 80f, 40f, origin: AoeOriginSource.CastLocation);
            b.CombatHint(CombatHintKind.Raidwide, actionId: AidSteelsbreathReleaseCast, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: AidSteelsbreathReleaseLavaCast, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: AidMortalFateCast, severity: 5, hintCode: "enrage");
            b.CombatHint(CombatHintKind.Raidwide, actionId: AidMortalFate, severity: 5, hintCode: "enrage");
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
            ActivatePersistentComponent(new MaleficComponent(this, _malefic));
            ActivatePersistentComponent(new ForceOfWillComponent(this, _malefic));
            ActivatePersistentComponent(new WillOfTheUnderworldComponent(this, _malefic));
            ActivatePersistentComponent(new EchoesComponent(this));
            ActivatePersistentComponent(new LavaRectComponent(this));
            ActivatePersistentComponent(new PlummetComponent(this));
            ActivatePersistentComponent(new FromHeavenComponent(this));
            ActivatePersistentComponent(new FangsOfTheUnderworldComponent(this));
            ActivatePersistentComponent(new SpreadFromIconComponent(this, IconSpread, 8f, durationSec: 5f, clearActionId: AidResoundingSilenceSpread));
            ActivatePersistentComponent(new VoidzoneComponent(this, 8f, entityDataId: OidResoundingSilencePuddle, dropActionId: AidResoundingSilenceSpread));
            ActivatePersistentComponent(new TetherComponent(this, TetherChains, TetherMechanicKind.Chains, distanceYalms: 30f));
            ActivatePersistentComponent(new VoidzoneComponent(this, 2.5f, entityDataId: OidRockPuddle, dropActionId: 0u));
        }

        private sealed class MaleficComponent(EncounterModule module, MaleficState state) : EncounterComponent(module)
        {
            private readonly SideMask[] _tetherSides = new SideMask[8];
            private PartyBitMask _tetherMask;

            public override void Reset()
            {
                state.Reset();
                Array.Clear(_tetherSides, 0, _tetherSides.Length);
                _tetherMask = PartyBitMask.Empty;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidMaleficPortentCast);
                sink.RegisterOwnedActionId(AidMaleficPortent);
            }

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (status.StatusId >= SidMaleficE && status.StatusId <= SidMaleficNSEW && (uint)actor.PartySlot < 8u)
                    state.Sides[actor.PartySlot] = (SideMask)(status.StatusId - (SidMaleficE - 1u));
            }

            public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (status.StatusId >= SidMaleficE && status.StatusId <= SidMaleficNSEW && (uint)actor.PartySlot < 8u)
                {
                    var val = (SideMask)(status.StatusId - (SidMaleficE - 1u));
                    if (state.Sides[actor.PartySlot] == val)
                        state.Sides[actor.PartySlot] = SideMask.None;
                }
            }

            public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                var side = SideFromTether(tether.TetherId);
                if (side != SideMask.None && (uint)source.PartySlot < 8u)
                {
                    _tetherSides[source.PartySlot] = side;
                    _tetherMask = _tetherMask.With(source.PartySlot);
                }
            }

            public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if ((tether.TetherId == 0u || SideFromTether(tether.TetherId) != SideMask.None) && (uint)source.PartySlot < 8u)
                {
                    _tetherSides[source.PartySlot] = SideMask.None;
                    _tetherMask = _tetherMask.Without(source.PartySlot);
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidMaleficPortent)
                {
                    _tetherMask = PartyBitMask.Empty;
                    Array.Clear(_tetherSides, 0, _tetherSides.Length);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_tetherMask.IsEmpty || !world.HasPrimaryBoss)
                    return;
                for (var i = 0; i < world.Party.Length; i++)
                {
                    var m = world.Party[i];
                    if (!m.IsAlive)
                        continue;
                    var slot = m.PartySlot >= 0 ? m.PartySlot : i;
                    if (_tetherMask.Has(slot))
                    {
                        sink.SubmitRadarMarker(new RadarMarkerSpec
                        {
                            Id = 12000u + (uint)slot,
                            Kind = RadarMarkerKind.LineLink,
                            PosXZ = world.PrimaryBoss.PosXZ,
                            SecondaryXZ = m.PosXZ,
                            ExpiresAtSec = world.NowSec + 1f
                        });
                    }
                }
            }
        }

        private sealed class ForceOfWillComponent(EncounterModule module, MaleficState malefic) : EncounterComponent(module)
        {
            private struct TetherEdge
            {
                public ulong FromId;
                public ulong ToId;
                public int Order;
                public bool FromIsWall;
                public bool ToIsPlayer;
            }

            private readonly TetherEdge[] _edges = new TetherEdge[16];
            private int _edgeCount;
            private float _appearedSec;
            private bool _bound;

            public override void Reset()
            {
                _edgeCount = 0;
                _appearedSec = 0f;
                _bound = false;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidUnyieldingWillWall);
                sink.RegisterOwnedActionId(AidUnyieldingWillGround);
                sink.RegisterOwnedTetherId(TetherUnyieldingWill);
            }

            public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if (tether.TetherId != TetherUnyieldingWill)
                    return;
                if (_appearedSec <= 0f)
                    _appearedSec = nowSec;
                for (var i = _edgeCount - 1; i >= 0; i--)
                {
                    if (_edges[i].FromId == source.EntityId)
                        _edges[i] = _edges[--_edgeCount];
                }
                if (_edgeCount < _edges.Length)
                {
                    var isWall = source.DataId == OidForceOfWillWallTether;
                    _edges[_edgeCount++] = new TetherEdge
                    {
                        FromId = source.EntityId,
                        ToId = tether.TargetEntityId,
                        Order = isWall ? 0 : 1,
                        FromIsWall = isWall,
                        ToIsPlayer = false
                    };
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidUnyieldingWillWall)
                {
                    for (var i = _edgeCount - 1; i >= 0; i--)
                    {
                        if (_edges[i].FromIsWall)
                            _edges[i] = _edges[--_edgeCount];
                    }
                }
                else if (cast.ActionId == AidUnyieldingWillGround)
                {
                    for (var i = _edgeCount - 1; i >= 0; i--)
                    {
                        if (_edges[i].ToIsPlayer)
                            _edges[i] = _edges[--_edgeCount];
                    }
                }
            }

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (status.StatusId == SidBind)
                    _bound = true;
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = 0; i < _edgeCount; i++)
                {
                    if (!_edges[i].ToIsPlayer && world.TryFindPartySlot(_edges[i].ToId, out _))
                        _edges[i].ToIsPlayer = true;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_edgeCount == 0)
                    return;
                var now = world.NowSec;
                var playerId = world.Player.EntityId;
                var playerSlot = world.PlayerSlot;
                ulong parentId = 0UL;
                if (world.Player.IsValid && TryFindRealSource(playerId, out var srcId) && world.TryFindActor(srcId, out var force))
                {
                    parentId = srcId;
                    if (!_bound && (uint)playerSlot < 8u)
                    {
                        var bindAt = _appearedSec + 6.8f;
                        var sides = malefic.Sides[playerSlot];
                        var rot = force.FacingRad;
                        var center = SideFromFacing(rot + MathF.PI);
                        if ((sides & center) != 0)
                            sink.SubmitHazard(HazardSpec.Rect(force.PosXZ, rot, 40f, 2f, now, bindAt, id: 12100u));
                        if ((sides & RotateL(center)) != 0)
                        {
                            var fL = rot + HalfPi;
                            sink.SubmitHazard(HazardSpec.Rect(force.PosXZ + MechanicsMath.DirectionFromFacing(fL) * 2f, fL, 38f, 40f, now, bindAt, backLengthYalms: 0f, id: 12101u));
                        }
                        if ((sides & RotateR(center)) != 0)
                        {
                            var fR = rot - HalfPi;
                            sink.SubmitHazard(HazardSpec.Rect(force.PosXZ + MechanicsMath.DirectionFromFacing(fR) * 2f, fR, 38f, 40f, now, bindAt, backLengthYalms: 0f, id: 12102u));
                        }
                    }
                }

                for (var i = 0; i < _edgeCount; i++)
                {
                    ref readonly var e = ref _edges[i];
                    if (e.ToId == playerId || e.FromId == parentId)
                        continue;
                    if (!world.TryFindActor(e.FromId, out var from) || !world.TryFindActor(e.ToId, out var to))
                        continue;
                    var dir = to.PosXZ - from.PosXZ;
                    var len = dir.Length();
                    if (len < 0.1f)
                        continue;
                    sink.SubmitHazard(HazardSpec.Rect(from.PosXZ, MechanicsMath.FacingFromDirection(dir), len, 2f, now, _appearedSec + 8f + 0.5f * e.Order, id: 12110u + (uint)i));
                }
            }

            private bool TryFindRealSource(ulong targetId, out ulong sourceId)
            {
                sourceId = 0UL;
                var found = false;
                for (var depth = 0; depth < _edgeCount; depth++)
                {
                    var next = 0UL;
                    for (var i = 0; i < _edgeCount; i++)
                    {
                        if (_edges[i].ToId == targetId)
                        {
                            next = _edges[i].FromId;
                            break;
                        }
                    }
                    if (next == 0UL)
                        break;
                    sourceId = targetId = next;
                    found = true;
                }
                return found;
            }
        }

        private sealed class WillOfTheUnderworldComponent(EncounterModule module, MaleficState malefic) : EncounterComponent(module)
        {
            private struct SlowEntry
            {
                public ulong CasterId;
                public Vector2 OriginXZ;
                public float FacingRad;
                public float EndSec;
                public SideMask Hit;
            }

            private struct SpawnEntry
            {
                public ulong CasterId;
                public Vector2 OriginXZ;
                public float FacingRad;
                public float PredictedSec;
            }

            private readonly SlowEntry[] _slows = new SlowEntry[8];
            private int _slowCount;
            private readonly SpawnEntry[] _smallFast = new SpawnEntry[8];
            private int _smallFastCount;
            private int _smallFastSpawned;
            private readonly SideMask[] _predictedSide = new SideMask[8];
            private float _tethersAtSec = float.MaxValue;

            private readonly SpawnEntry[] _large = new SpawnEntry[8];
            private int _largeCount;
            private int _largeSpawned;

            private readonly SlowEntry[] _align = new SlowEntry[8];
            private int _alignCount;

            public override void Reset()
            {
                _slowCount = 0;
                _smallFastCount = 0;
                _smallFastSpawned = 0;
                Array.Clear(_predictedSide, 0, _predictedSide.Length);
                _tethersAtSec = float.MaxValue;
                _largeCount = 0;
                _largeSpawned = 0;
                _alignCount = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidWillOfTheUnderworldSmallSlow);
                sink.RegisterOwnedActionId(AidWillOfTheUnderworldSmallFast);
                sink.RegisterOwnedActionId(AidWillOfTheUnderworldLarge);
                sink.RegisterOwnedActionId(AidMaleficAlignment);
            }

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId == OidForceOfWillSmall && _smallFastCount < _smallFast.Length)
                {
                    var d = _smallFastSpawned < 2 ? 8.7f : (_smallFastSpawned < 4 ? 6.8f : 7f);
                    _smallFast[_smallFastCount++] = new SpawnEntry
                    {
                        CasterId = actor.EntityId,
                        OriginXZ = actor.PosXZ,
                        FacingRad = actor.FacingRad,
                        PredictedSec = nowSec + d
                    };
                    _smallFastSpawned++;
                }
                else if (actor.DataId == OidForceOfWillLarge && _largeCount < _large.Length)
                {
                    var d = _largeSpawned < 2 ? 8.7f : (_largeSpawned < 4 ? 6.8f : 7f);
                    _large[_largeCount++] = new SpawnEntry
                    {
                        CasterId = actor.EntityId,
                        OriginXZ = actor.PosXZ,
                        FacingRad = actor.FacingRad,
                        PredictedSec = nowSec + d
                    };
                    _largeSpawned++;
                }
            }

            public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                var side = SideFromTether(tether.TetherId);
                if (side != SideMask.None && (uint)source.PartySlot < 8u)
                {
                    _tethersAtSec = nowSec + 7f;
                    _predictedSide[source.PartySlot] = side;
                }
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                switch (cast.ActionId)
                {
                    case AidWillOfTheUnderworldSmallSlow:
                        if (_slowCount < _slows.Length)
                        {
                            _slows[_slowCount++] = new SlowEntry
                            {
                                CasterId = caster.EntityId,
                                OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                                FacingRad = cast.RotationRad,
                                EndSec = cast.EndSec,
                                Hit = SideFromFacing(cast.RotationRad + MathF.PI)
                            };
                        }
                        break;
                    case AidWillOfTheUnderworldSmallFast:
                        for (var i = 0; i < _smallFastCount; i++)
                        {
                            if (_smallFast[i].CasterId == caster.EntityId)
                            {
                                _smallFast[i].PredictedSec = cast.EndSec;
                                _smallFast[i].FacingRad = cast.RotationRad;
                                _smallFast[i].OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                                break;
                            }
                        }
                        break;
                    case AidWillOfTheUnderworldLarge:
                        for (var i = 0; i < _largeCount; i++)
                        {
                            if (_large[i].CasterId == caster.EntityId)
                            {
                                _large[i].PredictedSec = cast.EndSec;
                                _large[i].FacingRad = cast.RotationRad;
                                _large[i].OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                                break;
                            }
                        }
                        break;
                    case AidMaleficAlignment:
                        if (_alignCount < _align.Length)
                        {
                            _align[_alignCount++] = new SlowEntry
                            {
                                CasterId = caster.EntityId,
                                OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                                FacingRad = cast.RotationRad,
                                EndSec = cast.EndSec,
                                Hit = SideFromFacing(cast.RotationRad + MathF.PI)
                            };
                        }
                        break;
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                switch (cast.ActionId)
                {
                    case AidWillOfTheUnderworldSmallSlow:
                        RemoveSlow(_slows, ref _slowCount, caster.EntityId);
                        break;
                    case AidWillOfTheUnderworldSmallFast:
                        RemoveSpawn(_smallFast, ref _smallFastCount, caster.EntityId);
                        break;
                    case AidWillOfTheUnderworldLarge:
                        RemoveSpawn(_large, ref _largeCount, caster.EntityId);
                        break;
                    case AidMaleficAlignment:
                        RemoveSlow(_align, ref _alignCount, caster.EntityId);
                        break;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var now = world.NowSec;
                var slot = world.PlayerSlot;
                var baseSides = (uint)slot < 8u ? malefic.Sides[slot] : SideMask.None;
                var predSides = (uint)slot < 8u ? _predictedSide[slot] : SideMask.None;

                for (var i = 0; i < _slowCount; i++)
                {
                    ref readonly var c = ref _slows[i];
                    if ((baseSides & c.Hit) != 0 && c.EndSec >= now - 0.5f)
                        sink.SubmitHazard(HazardSpec.Rect(c.OriginXZ, c.FacingRad, 40f, 5f, now, c.EndSec, id: 12200u + (uint)i, actionId: AidWillOfTheUnderworldSmallSlow));
                }

                var sfShown = Math.Min(_smallFastCount, 4);
                for (var i = 0; i < sfShown; i++)
                {
                    ref readonly var c = ref _smallFast[i];
                    var sides = _tethersAtSec < c.PredictedSec ? (baseSides | predSides) : baseSides;
                    if ((sides & SideFromFacing(c.FacingRad + MathF.PI)) != 0 && c.PredictedSec >= now - 0.5f)
                        sink.SubmitHazard(HazardSpec.Rect(c.OriginXZ, c.FacingRad, 40f, 5f, now, c.PredictedSec, id: 12220u + (uint)i, actionId: AidWillOfTheUnderworldSmallFast));
                }

                for (var i = 0; i < _alignCount; i++)
                {
                    ref readonly var c = ref _align[i];
                    if ((baseSides & c.Hit) != 0 && c.EndSec >= now - 0.5f)
                        sink.SubmitHazard(HazardSpec.Cone(c.OriginXZ, c.FacingRad, 40f, Deg45, now, c.EndSec, id: 12240u + (uint)i, actionId: AidMaleficAlignment));
                }

                var lgShown = Math.Min(_largeCount, 4);
                for (var i = 0; i < lgShown; i++)
                {
                    ref readonly var c = ref _large[i];
                    if ((baseSides & SideFromFacing(c.FacingRad + MathF.PI)) == 0 || c.PredictedSec < now - 0.5f)
                        continue;
                    EmitLargeRectSplitByRock(in world, sink, c.OriginXZ, c.FacingRad, c.PredictedSec, 12260u + (uint)i * 4u);
                }
            }

            private static void EmitLargeRectSplitByRock(in EncounterWorldView world, IMechanicSink sink, Vector2 origin, float facing, float endSec, uint baseId)
            {
                var dir = MechanicsMath.DirectionFromFacing(facing);
                var hasRock = false;
                var rockPos = Vector2.Zero;
                for (var j = 0; j < world.Actors.Length; j++)
                {
                    var r = world.Actors[j];
                    if (r.DataId == OidRock && !r.IsDead && InRect(r.PosXZ, origin, dir, 40f, 0f, 10f))
                    {
                        hasRock = true;
                        rockPos = r.PosXZ;
                        break;
                    }
                }
                if (!hasRock)
                {
                    sink.SubmitHazard(HazardSpec.Rect(origin, facing, 40f, 10f, world.NowSec, endSec, id: baseId, actionId: AidWillOfTheUnderworldLarge));
                    return;
                }
                var rockDir = rockPos - origin;
                var lenFront = Vector2.Dot(dir, rockDir);
                var lateral = CrossXZ(dir, rockDir);
                var lenBehind = 40f - lenFront;
                var widthR = 10f - lateral - RockRadius;
                if (widthR > 0f)
                    sink.SubmitHazard(HazardSpec.Rect(rockPos + OrthoR(dir) * (widthR * 0.5f + RockRadius), facing, lenBehind, widthR * 0.5f, world.NowSec, endSec, id: baseId, actionId: AidWillOfTheUnderworldLarge));
                var widthL = 10f + lateral - RockRadius;
                if (widthL > 0f)
                    sink.SubmitHazard(HazardSpec.Rect(rockPos + OrthoL(dir) * (widthL * 0.5f + RockRadius), facing, lenBehind, widthL * 0.5f, world.NowSec, endSec, id: baseId + 1u, actionId: AidWillOfTheUnderworldLarge));
                sink.SubmitHazard(HazardSpec.Rect(origin, facing, lenFront, 10f, world.NowSec, endSec, id: baseId + 2u, actionId: AidWillOfTheUnderworldLarge));
            }

            private static void RemoveSlow(SlowEntry[] arr, ref int count, ulong id)
            {
                for (var i = count - 1; i >= 0; i--)
                {
                    if (arr[i].CasterId == id)
                        arr[i] = arr[--count];
                }
            }

            private static void RemoveSpawn(SpawnEntry[] arr, ref int count, ulong id)
            {
                for (var i = count - 1; i >= 0; i--)
                {
                    if (arr[i].CasterId == id)
                        arr[i] = arr[--count];
                }
            }
        }

        private sealed class EchoesComponent(EncounterModule module) : EncounterComponent(module)
        {
            private float _baitUntilSec;
            private float _rockAvoidUntilSec;
            private int _nextShape; // 0 none, 1 cross, 2 donut
            private bool _predStored;
            private bool _predDraw;
            private Vector2 _predOrigin;
            private float _predActSec;

            public override void Reset()
            {
                _baitUntilSec = 0f;
                _rockAvoidUntilSec = 0f;
                _nextShape = 0;
                _predStored = false;
                _predDraw = false;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidEchoingOrbitCast);
                sink.RegisterOwnedActionId(AidEchoingEightCast);
                sink.RegisterOwnedActionId(AidEchoingOrbitAOE);
                sink.RegisterOwnedActionId(AidEchoingEightAOE);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                switch (cast.ActionId)
                {
                    case AidEchoingEightCast:
                        _baitUntilSec = cast.EndSec;
                        _rockAvoidUntilSec = cast.EndSec;
                        _nextShape = 1;
                        break;
                    case AidEchoingOrbitCast:
                        _baitUntilSec = cast.EndSec;
                        _nextShape = 2;
                        break;
                    case AidEchoingHush:
                        _baitUntilSec = 0f;
                        _rockAvoidUntilSec = 0f;
                        if (_nextShape != 0)
                        {
                            _predStored = true;
                            _predOrigin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                            _predActSec = cast.EndSec + 3f;
                        }
                        break;
                    case AidEchoingEightAOE:
                    case AidEchoingOrbitAOE:
                        _predStored = false;
                        _predDraw = false;
                        _nextShape = 0;
                        break;
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidEchoingHush && _predStored)
                    _predDraw = true;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var now = world.NowSec;
                if (_baitUntilSec >= now)
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = ArenaCenter,
                        RadiusYalms = 1f,
                        TargetPartyMask = AllAlivePartyMask(in world),
                        Weight = 1.6f,
                        StartSec = now,
                        EndSec = _baitUntilSec,
                        IsMandatory = false
                    });
                }

                if (_rockAvoidUntilSec >= now)
                {
                    uint seq = 0u;
                    for (var i = 0; i < world.Actors.Length; i++)
                    {
                        var a = world.Actors[i];
                        if (a.DataId == OidRock && !a.IsDead)
                        {
                            sink.SubmitHazard(HazardSpec.Cross(a.PosXZ, 0f, 40f, 4f + RockRadius, now, _rockAvoidUntilSec, id: 12300u + seq++, actionId: AidEchoingOrbitAOE));
                            sink.SubmitHazard(HazardSpec.Cross(a.PosXZ, Deg45, 40f, 4f + RockRadius, now, _rockAvoidUntilSec, id: 12300u + seq++, actionId: AidEchoingEightAOE));
                        }
                    }
                }

                if (_predDraw && _predActSec >= now - 0.5f)
                {
                    if (_nextShape == 1)
                    {
                        sink.SubmitHazard(HazardSpec.Cross(_predOrigin, 0f, 40f, 4f, now, _predActSec, id: 12340u, actionId: AidEchoingOrbitAOE));
                        sink.SubmitHazard(HazardSpec.Cross(_predOrigin, Deg45, 40f, 4f, now, _predActSec, id: 12341u, actionId: AidEchoingEightAOE));
                    }
                    else if (_nextShape == 2)
                    {
                        sink.SubmitHazard(HazardSpec.Donut(_predOrigin, 8f, 60f, now, _predActSec, id: 12342u, actionId: AidEchoingOrbitAOE));
                    }
                }
            }
        }

        private sealed class LavaRectComponent(EncounterModule module) : EncounterComponent(module)
        {
            private bool _active;
            private float _endSec;

            public override void Reset()
            {
                _active = false;
                _endSec = 0f;
                if (Module is C012LoneSwordmasterModule ecs)
                    ecs.ClearArenaModifierSynced(ModIdLavaRect);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidSteelsbreathReleaseLavaCast && !_active)
                {
                    _active = true;
                    _endSec = cast.EndSec;
                }
            }

            public override void OnActorEAnim(in EncounterActor actor, ushort param1, ushort param2, float nowSec)
            {
                if (actor.DataId != OidLavaArena)
                    return;
                var state = PackEAnim(param1, param2);
                if (state == 0x00010002u)
                {
                    _active = false;
                    if (Module is C012LoneSwordmasterModule ecs)
                        ecs.SetArenaModifierSynced(ModIdLavaRect, ModPrioLavaRect, ArenaModifierOp.ReplaceOuter, in LavaBounds);
                }
                else if (state == 0x00040008u)
                {
                    _active = false;
                    if (Module is C012LoneSwordmasterModule ecs)
                        ecs.ClearArenaModifierSynced(ModIdLavaRect);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active || _endSec < world.NowSec - 0.5f)
                    return;
                var now = world.NowSec;
                sink.SubmitHazard(HazardSpec.Rect(ArenaCenter + new Vector2(10f, -10f), MathF.PI, 10f, 10f, now, _endSec, id: 12400u, actionId: AidSteelsbreathReleaseLavaCast));
                sink.SubmitHazard(HazardSpec.Rect(ArenaCenter + new Vector2(10f, 10f), HalfPi, 10f, 10f, now, _endSec, id: 12401u, actionId: AidSteelsbreathReleaseLavaCast));
                sink.SubmitHazard(HazardSpec.Rect(ArenaCenter + new Vector2(-10f, 10f), 0f, 10f, 10f, now, _endSec, id: 12402u, actionId: AidSteelsbreathReleaseLavaCast));
                sink.SubmitHazard(HazardSpec.Rect(ArenaCenter + new Vector2(-10f, -10f), -HalfPi, 10f, 10f, now, _endSec, id: 12403u, actionId: AidSteelsbreathReleaseLavaCast));
            }
        }

        private sealed class PlummetComponent(EncounterModule module) : EncounterComponent(module)
        {
            private struct Drop
            {
                public ulong CasterId;
                public Vector2 OriginXZ;
                public float Radius;
                public float EndSec;
                public uint ActionId;
            }

            private readonly Drop[] _drops = new Drop[16];
            private int _count;

            public override void Reset() => _count = 0;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidPlummetTiny);
                sink.RegisterOwnedActionId(AidPlummetSmall);
                sink.RegisterOwnedActionId(AidPlummetLarge);
                sink.RegisterOwnedActionId(AidPlummetMeteor);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                float r;
                switch (cast.ActionId)
                {
                    case AidPlummetTiny: r = 3f; break;
                    case AidPlummetSmall: r = 5f; break;
                    case AidPlummetLarge: r = 10f; break;
                    case AidPlummetMeteor: r = 30f; break;
                    default: return;
                }
                if (_count < _drops.Length)
                {
                    _drops[_count++] = new Drop
                    {
                        CasterId = caster.EntityId,
                        OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                        Radius = r,
                        EndSec = cast.EndSec,
                        ActionId = cast.ActionId
                    };
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is AidPlummetTiny or AidPlummetSmall or AidPlummetLarge or AidPlummetMeteor)
                {
                    for (var i = _count - 1; i >= 0; i--)
                    {
                        if (_drops[i].CasterId == caster.EntityId)
                            _drops[i] = _drops[--_count];
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var d = ref _drops[i];
                    if (d.EndSec >= world.NowSec - 0.5f)
                        sink.SubmitHazard(HazardSpec.Circle(d.OriginXZ, d.Radius, world.NowSec, d.EndSec, id: 12500u + (uint)i, actionId: d.ActionId));
                }
            }
        }

        private sealed class FromHeavenComponent(EncounterModule module) : EncounterComponent(module)
        {
            private int _count; // 1 spread, 2 stack
            private bool _orderKnown;
            private bool _nearFirst;
            private ulong _preyId;
            private ulong _firstId;
            private ulong _secondId;
            private PartyBitMask _forbidden;
            private bool _ssActive;
            private float _ssEndSec;
            private int _confStage; // 0 none, 1 first pending, 2 second pending
            private float _confEnd1;
            private float _confEnd2;

            public override void Reset()
            {
                _count = 0;
                _orderKnown = false;
                _nearFirst = false;
                _preyId = 0UL;
                _firstId = 0UL;
                _secondId = 0UL;
                _forbidden = PartyBitMask.Empty;
                _ssActive = false;
                _confStage = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidNearToHeavenOneCast);
                sink.RegisterOwnedActionId(AidFarFromHeavenOneCast);
                sink.RegisterOwnedActionId(AidNearToHeavenTwoCast);
                sink.RegisterOwnedActionId(AidFarFromHeavenTwoCast);
                sink.RegisterOwnedActionId(AidNearToHeavenOne);
                sink.RegisterOwnedActionId(AidFarFromHeavenOne);
                sink.RegisterOwnedActionId(AidNearToHeavenTwo);
                sink.RegisterOwnedActionId(AidFarFromHeavenTwo);
                sink.RegisterOwnedActionId(AidHeavensConfluenceCircle);
                sink.RegisterOwnedActionId(AidHeavensConfluenceDonut);
                sink.RegisterOwnedHeadmarkerId(IconFromHeaven1);
                sink.RegisterOwnedHeadmarkerId(IconFromHeaven2);
                sink.RegisterOwnedHeadmarkerId(IconPrey);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                switch (cast.ActionId)
                {
                    case AidNearToHeavenOneCast: _count = 1; _orderKnown = true; _nearFirst = true; TryInit(nowSec); break;
                    case AidFarFromHeavenOneCast: _count = 1; _orderKnown = true; _nearFirst = false; TryInit(nowSec); break;
                    case AidNearToHeavenTwoCast: _count = 2; _orderKnown = true; _nearFirst = true; TryInit(nowSec); break;
                    case AidFarFromHeavenTwoCast: _count = 2; _orderKnown = true; _nearFirst = false; TryInit(nowSec); break;
                }
            }

            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
            {
                switch (iconId)
                {
                    case IconPrey:
                        _preyId = targetEntityId;
                        TryInit(nowSec);
                        break;
                    case IconFromHeaven1:
                        _firstId = targetEntityId;
                        _pendingForbid1 = targetEntityId;
                        TryInit(nowSec);
                        break;
                    case IconFromHeaven2:
                        _secondId = targetEntityId;
                        _pendingForbid2 = targetEntityId;
                        TryInit(nowSec);
                        break;
                }
            }

            private ulong _pendingForbid1;
            private ulong _pendingForbid2;

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is AidNearToHeavenOne or AidNearToHeavenTwo or AidFarFromHeavenOne or AidFarFromHeavenTwo)
                {
                    _ssActive = false;
                }
                else if (cast.ActionId is AidHeavensConfluenceCircle or AidHeavensConfluenceDonut)
                {
                    if (_confStage == 1) _confStage = 2;
                    else if (_confStage == 2)
                    {
                        _confStage = 0;
                        _orderKnown = false;
                        _count = 0;
                        _preyId = 0UL;
                        _firstId = 0UL;
                        _secondId = 0UL;
                        _forbidden = PartyBitMask.Empty;
                    }
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_pendingForbid1 != 0UL)
                {
                    if (world.TryFindPartySlot(_pendingForbid1, out var s)) _forbidden = _forbidden.With(s);
                    _pendingForbid1 = 0UL;
                }
                if (_pendingForbid2 != 0UL)
                {
                    if (world.TryFindPartySlot(_pendingForbid2, out var s)) _forbidden = _forbidden.With(s);
                    _pendingForbid2 = 0UL;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var now = world.NowSec;
                var all = AllAlivePartyMask(in world);
                if (_ssActive && _ssEndSec >= now - 0.5f && world.TryFindActor(_preyId, out var prey))
                {
                    var preySlot = prey.PartySlot;
                    if (_count == 1)
                    {
                        var others = all.Without(preySlot);
                        if (!others.IsEmpty)
                            sink.SubmitHazard(HazardSpec.Circle(prey.PosXZ, 5f, now, _ssEndSec, HazardCertainty.AllyOwnedDynamic, _preyId, 12600u, targetPartyMask: others, actionId: _nearFirst ? AidNearToHeavenOne : AidFarFromHeavenOne));
                    }
                    else
                    {
                        var stackers = all & ~_forbidden;
                        if (!stackers.IsEmpty)
                            sink.SubmitGoal(new GoalHintSpec
                            {
                                Kind = GoalHintKind.StackOnAlly,
                                TargetXZ = prey.PosXZ,
                                RadiusYalms = 5f,
                                TargetEntityId = _preyId,
                                TargetPartyMask = stackers,
                                Weight = 1.6f,
                                StartSec = now,
                                EndSec = _ssEndSec,
                                IsMandatory = true
                            });
                    }
                }

                if (_confStage == 1 && world.TryFindActor(_firstId, out var t1))
                {
                    var others = all.Without(t1.PartySlot);
                    if (!others.IsEmpty)
                    {
                        var haz = _nearFirst
                            ? HazardSpec.Circle(t1.PosXZ, 8f, now, _confEnd1, HazardCertainty.AllyOwnedDynamic, _firstId, 12610u, targetPartyMask: others, actionId: AidHeavensConfluenceCircle)
                            : HazardSpec.Donut(t1.PosXZ, 8f, 60f, now, _confEnd1, HazardCertainty.AllyOwnedDynamic, _firstId, 12610u, targetPartyMask: others, actionId: AidHeavensConfluenceDonut);
                        sink.SubmitHazard(in haz);
                    }
                }
                else if (_confStage == 2 && world.TryFindActor(_secondId, out var t2))
                {
                    var others = all.Without(t2.PartySlot);
                    if (!others.IsEmpty)
                    {
                        var haz = _nearFirst
                            ? HazardSpec.Donut(t2.PosXZ, 8f, 60f, now, _confEnd2, HazardCertainty.AllyOwnedDynamic, _secondId, 12611u, targetPartyMask: others, actionId: AidHeavensConfluenceDonut)
                            : HazardSpec.Circle(t2.PosXZ, 8f, now, _confEnd2, HazardCertainty.AllyOwnedDynamic, _secondId, 12611u, targetPartyMask: others, actionId: AidHeavensConfluenceCircle);
                        sink.SubmitHazard(in haz);
                    }
                }
            }

            private void TryInit(float nowSec)
            {
                if (_orderKnown && _firstId != 0UL && _secondId != 0UL && _confStage == 0)
                {
                    _confStage = 1;
                    _confEnd1 = nowSec + 5.2f;
                    _confEnd2 = nowSec + 7.3f;
                }
                if (!_ssActive && _count != 0 && _preyId != 0UL && _firstId != 0UL && _secondId != 0UL)
                {
                    _ssActive = true;
                    _ssEndSec = nowSec + 5.2f;
                }
            }
        }

        private sealed class FangsOfTheUnderworldComponent(EncounterModule module) : EncounterComponent(module)
        {
            private bool _active;
            private ulong _targetId;
            private float _endSec;
            private int _hits;

            public override void Reset()
            {
                _active = false;
                _targetId = 0UL;
                _endSec = 0f;
                _hits = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidFangsOfTheUnderworldCast);
                sink.RegisterOwnedActionId(AidFangsOfTheUnderworldStack);
                sink.RegisterOwnedHeadmarkerId(IconFangs);
            }

            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
            {
                if (iconId == IconFangs)
                {
                    _active = true;
                    _targetId = targetEntityId;
                    _endSec = nowSec + 5.2f;
                    _hits = 0;
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidFangsOfTheUnderworldStack && ++_hits >= 3)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active || !world.HasPrimaryBoss || _targetId == world.Player.EntityId || !world.TryFindActor(_targetId, out var tgt) || tgt.IsDead)
                    return;
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.LineStack,
                    OriginXZ = world.PrimaryBoss.PosXZ,
                    TargetXZ = tgt.PosXZ,
                    RadiusYalms = 5f,
                    LengthYalms = 40f,
                    MinAlongYalms = 1.5f,
                    TargetEntityId = _targetId,
                    TargetPartyMask = AllAlivePartyMask(in world),
                    Weight = 1.8f,
                    StartSec = world.NowSec,
                    EndSec = _endSec,
                    IsMandatory = true
                });
            }
        }
    }
}
