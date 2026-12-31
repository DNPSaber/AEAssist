using System;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.M5s;

/// <summary>
/// AAC Cruiserweight M1 (Savage) - Dancing Green (Territory 1257, CFC 1020).
/// Complete zero-allocation encounter script covering all M05SDancingGreen mechanics.
/// </summary>
public sealed class M5sEncounterScript : EcsEncounterModule
{
    public const string Key = "m5s";
    public const uint MapTerritoryId = 1257u;
    public static readonly Vector2 ArenaCenterXZ = new(100f, 100f);
    public const float ArenaHalfExtentYalms = 20f;
    private const float DegToRad = MathF.PI / 180f;

    // Object IDs (BMR M05SDancingGreenEnums.cs)
    public const uint OidBoss = 0x47B9u;
    public const uint OidFrogtourage = 0x47BAu;
    public const uint OidSpotlight = 0x47BBu;

    // Action IDs (BMR M05SDancingGreenEnums.cs)
    public const uint AidDeepCutVisual = 42785u;
    public const uint AidDeepCut = 42786u;

    public const uint AidTwoSnapTwistFirst1 = 42792u;
    public const uint AidTwoSnapTwistFirst2 = 42793u;
    public const uint AidTwoSnapTwistFirst3 = 42794u;
    public const uint AidTwoSnapTwistFirst4 = 42795u;
    public const uint AidTwoSnapTwistFirst5 = 42796u;
    public const uint AidTwoSnapTwistFirst6 = 42797u;
    public const uint AidTwoSnapTwistFirst7 = 42203u;
    public const uint AidTwoSnapTwistFirst8 = 42204u;
    public const uint AidTwoSnapTwist2 = 42798u;
    public const uint AidTwoSnapTwist3 = 42799u;

    public const uint AidThreeSnapTwistFirst1 = 42205u;
    public const uint AidThreeSnapTwistFirst2 = 42206u;
    public const uint AidThreeSnapTwistFirst3 = 42800u;
    public const uint AidThreeSnapTwistFirst4 = 42801u;
    public const uint AidThreeSnapTwistFirst5 = 42802u;
    public const uint AidThreeSnapTwistFirst6 = 42803u;
    public const uint AidThreeSnapTwistFirst7 = 42804u;
    public const uint AidThreeSnapTwistFirst8 = 42805u;
    public const uint AidThreeSnapTwist2 = 42806u;
    public const uint AidThreeSnapTwist3 = 42807u;
    public const uint AidThreeSnapTwist4 = 42808u;

    public const uint AidFourSnapTwistFirst1 = 42207u;
    public const uint AidFourSnapTwistFirst2 = 42208u;
    public const uint AidFourSnapTwistFirst3 = 42809u;
    public const uint AidFourSnapTwistFirst4 = 42810u;
    public const uint AidFourSnapTwistFirst5 = 42811u;
    public const uint AidFourSnapTwistFirst6 = 42812u;
    public const uint AidFourSnapTwistFirst7 = 42813u;
    public const uint AidFourSnapTwistFirst8 = 42814u;
    public const uint AidFourSnapTwist2 = 42815u;
    public const uint AidFourSnapTwist3 = 42816u;
    public const uint AidFourSnapTwist4 = 42817u;
    public const uint AidFourSnapTwist5 = 42818u;

    public const uint AidFlipToASide = 42880u;
    public const uint AidPlayASide = 42883u;
    public const uint AidFlipToBSide = 42881u;
    public const uint AidPlayBSide = 42884u;

    public const uint AidCelebrateGoodTimes = 42787u;
    public const uint AidDiscoInfernal = 42838u;

    public const uint AidFunkyFloorVisual = 42834u;
    public const uint AidFunkyFloor = 42835u;

    public const uint AidInsideOutVisual1 = 42876u;
    public const uint AidOutsideInVisual1 = 42878u;
    public const uint AidInsideOutCircle = 37826u;
    public const uint AidInsideOutDonut = 37827u;
    public const uint AidOutsideInDonut = 37828u;
    public const uint AidOutsideInCircle = 37829u;

    public const uint AidEnsembleAssemble = 39474u;
    public const uint AidArcadyNightFever = 42848u;
    public const uint AidGetDownBait = 42852u;
    public const uint AidGetDownCone = 42853u;
    public const uint AidGetDownDonut = 42851u;
    public const uint AidGetDownCircle1 = 39908u;
    public const uint AidGetDownCircle2 = 42850u;

    public const uint AidLetsDance = 39901u;
    public const uint AidLetsPose = 42863u;

    public const uint AidRideTheWavesVisual = 42836u;
    public const uint AidRideTheWaves = 42837u;

    public const uint AidEighthBeats = 42846u;
    public const uint AidQuarterBeats = 42844u;

    public const uint AidMoonburn1 = 42867u;
    public const uint AidMoonburn2 = 42868u;
    public const uint AidBackUpDanceVisual = 42871u;
    public const uint AidBackUpDance = 42872u;

    public const uint AidArcadyNightEncore = 41840u;
    public const uint AidLetsPoseRemix = 42864u;
    public const uint AidLetsDanceRemix = 41877u;

    public const uint AidDoTheHustle1 = 42869u;
    public const uint AidDoTheHustle2 = 42870u;
    public const uint AidDoTheHustle3 = 42789u;
    public const uint AidDoTheHustle4 = 42788u;

    public const uint AidHiNRGFever = 42873u;

    // Headmarker Icon IDs
    public const uint IconDeepCut = 471u;

    // Status IDs
    public const uint SidBurnBabyBurn = 4461u;
    public const uint SidWavelengthAlpha = 4462u;
    public const uint SidWavelengthBeta = 4463u;

    // Action timeline event IDs
    private const ushort TimelineSpotlightAppear = 0x11DC;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public M5sEncounterScript()
        : base(ArenaBoundsSpec.Rect(ArenaCenterXZ, ArenaHalfExtentYalms, ArenaHalfExtentYalms))
    {
        RegisterComponents();
    }

    public override void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(ArenaBoundsSpec.Rect(ArenaCenterXZ, ArenaHalfExtentYalms, ArenaHalfExtentYalms));

        b.SimpleAoe(AidGetDownCone, HazardShape.Cone, 40f, 22.5f * DegToRad, 0f, origin: AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 2.5f, dangerWeight: 3.0f);
        b.SimpleAoe(AidMoonburn1, HazardShape.Rect, 40f, 7.5f, 0f, origin: AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 10.5f);
        b.SimpleAoe(AidMoonburn2, HazardShape.Rect, 40f, 7.5f, 0f, origin: AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 10.5f);

        b.CombatHint(CombatHintKind.Raidwide, actionId: AidCelebrateGoodTimes, severity: 3, hintCode: "celebrate_good_times");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidDiscoInfernal, severity: 3, hintCode: "disco_infernal");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidLetsPose, severity: 3, hintCode: "lets_pose");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidLetsPoseRemix, severity: 3, hintCode: "lets_pose_remix");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidHiNRGFever, severity: 5, hintCode: "enrage");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // Standard built-in components
        ActivatePersistentComponent(new BaitAwayComponent(
            this, HazardShape.Cone, 60f, 22.5f * DegToRad,
            actionId: AidDeepCut, iconId: IconDeepCut, tetherId: 0u,
            isTankBuster: true, defaultDurationSec: 5.7f));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, AidEighthBeats, 5f));
        ActivatePersistentComponent(new StackWithCastComponent(this, AidQuarterBeats, 4f, isDonutStack: false, donutInnerRadiusYalms: 0f, minSize: 2, maxSize: 2, groupingMode: PartyGroupingMode.PartnerPairs));

        // Custom zero-allocation components
        var getDownBait = ActivatePersistentComponent(new GetDownBaitComponent(this));
        ActivatePersistentComponent(new SnapTwistDropTheNeedleComponent(this));
        ActivatePersistentComponent(new FlipToABSideComponent(this));
        ActivatePersistentComponent(new SpotlightsComponent(this));
        ActivatePersistentComponent(new FunkyFloorComponent(this));
        ActivatePersistentComponent(new InsideOutOutsideInComponent(this));
        ActivatePersistentComponent(new GetDownOutInComponent(this));
        ActivatePersistentComponent(new WavelengthAlphaBetaComponent(this));
        ActivatePersistentComponent(new LetsDanceComponent(this, getDownBait));
        ActivatePersistentComponent(new RideTheWavesComponent(this));
        ActivatePersistentComponent(new BackUpDanceComponent(this));
        ActivatePersistentComponent(new DoTheHustleComponent(this));
    }

    private static bool IsTwoSnapTwistFirst(uint actionId) => actionId is
        AidTwoSnapTwistFirst1 or AidTwoSnapTwistFirst2 or AidTwoSnapTwistFirst3 or AidTwoSnapTwistFirst4 or
        AidTwoSnapTwistFirst5 or AidTwoSnapTwistFirst6 or AidTwoSnapTwistFirst7 or AidTwoSnapTwistFirst8;

    private static bool IsThreeSnapTwistFirst(uint actionId) => actionId is
        AidThreeSnapTwistFirst1 or AidThreeSnapTwistFirst2 or AidThreeSnapTwistFirst3 or AidThreeSnapTwistFirst4 or
        AidThreeSnapTwistFirst5 or AidThreeSnapTwistFirst6 or AidThreeSnapTwistFirst7 or AidThreeSnapTwistFirst8;

    private static bool IsFourSnapTwistFirst(uint actionId) => actionId is
        AidFourSnapTwistFirst1 or AidFourSnapTwistFirst2 or AidFourSnapTwistFirst3 or AidFourSnapTwistFirst4 or
        AidFourSnapTwistFirst5 or AidFourSnapTwistFirst6 or AidFourSnapTwistFirst7 or AidFourSnapTwistFirst8;

    private static bool IsSnapTwistIntermediate(uint actionId) => actionId is
        AidThreeSnapTwist2 or AidFourSnapTwist2 or AidFourSnapTwist3;

    private static bool IsSnapTwistFinalFirstSide(uint actionId) => actionId is
        AidTwoSnapTwist2 or AidThreeSnapTwist3 or AidFourSnapTwist4;

    private static bool IsSnapTwistOpposite(uint actionId) => actionId is
        AidTwoSnapTwist3 or AidThreeSnapTwist4 or AidFourSnapTwist5;

    private static Vector2 ClampToArena(Vector2 posXZ, float margin = 2.0f)
    {
        var min = ArenaCenterXZ.X - ArenaHalfExtentYalms + margin;
        var max = ArenaCenterXZ.X + ArenaHalfExtentYalms - margin;
        return new Vector2(Math.Clamp(posXZ.X, min, max), Math.Clamp(posXZ.Y, min, max));
    }

    private static bool IsSameDirection(float a, float b)
    {
        var diff = MathF.Abs(MechanicsMath.NormalizeSignedAngle(a - b));
        return diff < DegToRad;
    }

    /// <summary>
    /// 2/3/4-Snap Twist &amp; Drop the Needle alternating half-room rect cleaves.
    /// Extends first-side EndSec across intermediate 3-Snap/4-Snap casts (42806/42815/42816)
    /// and unshifts the opposite side deterministically on transition.
    /// </summary>
    private sealed class SnapTwistDropTheNeedleComponent : EncounterComponent
    {
        private struct PendingRect
        {
            public Vector2 OriginXZ;
            public float FacingRad;
            public float StartSec;
            public float EndSec;
            public uint ActionId;
            public bool IsOpposite;
            public bool IsShifted;
        }

        private readonly PendingRect[] _queue = new PendingRect[4];
        private int _count;

        public SnapTwistDropTheNeedleComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_queue, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidDeepCutVisual);
            sink.RegisterOwnedActionId(AidTwoSnapTwistFirst1);
            sink.RegisterOwnedActionId(AidTwoSnapTwistFirst2);
            sink.RegisterOwnedActionId(AidTwoSnapTwistFirst3);
            sink.RegisterOwnedActionId(AidTwoSnapTwistFirst4);
            sink.RegisterOwnedActionId(AidTwoSnapTwistFirst5);
            sink.RegisterOwnedActionId(AidTwoSnapTwistFirst6);
            sink.RegisterOwnedActionId(AidTwoSnapTwistFirst7);
            sink.RegisterOwnedActionId(AidTwoSnapTwistFirst8);
            sink.RegisterOwnedActionId(AidTwoSnapTwist2);
            sink.RegisterOwnedActionId(AidTwoSnapTwist3);
            sink.RegisterOwnedActionId(AidThreeSnapTwistFirst1);
            sink.RegisterOwnedActionId(AidThreeSnapTwistFirst2);
            sink.RegisterOwnedActionId(AidThreeSnapTwistFirst3);
            sink.RegisterOwnedActionId(AidThreeSnapTwistFirst4);
            sink.RegisterOwnedActionId(AidThreeSnapTwistFirst5);
            sink.RegisterOwnedActionId(AidThreeSnapTwistFirst6);
            sink.RegisterOwnedActionId(AidThreeSnapTwistFirst7);
            sink.RegisterOwnedActionId(AidThreeSnapTwistFirst8);
            sink.RegisterOwnedActionId(AidThreeSnapTwist2);
            sink.RegisterOwnedActionId(AidThreeSnapTwist3);
            sink.RegisterOwnedActionId(AidThreeSnapTwist4);
            sink.RegisterOwnedActionId(AidFourSnapTwistFirst1);
            sink.RegisterOwnedActionId(AidFourSnapTwistFirst2);
            sink.RegisterOwnedActionId(AidFourSnapTwistFirst3);
            sink.RegisterOwnedActionId(AidFourSnapTwistFirst4);
            sink.RegisterOwnedActionId(AidFourSnapTwistFirst5);
            sink.RegisterOwnedActionId(AidFourSnapTwistFirst6);
            sink.RegisterOwnedActionId(AidFourSnapTwistFirst7);
            sink.RegisterOwnedActionId(AidFourSnapTwistFirst8);
            sink.RegisterOwnedActionId(AidFourSnapTwist2);
            sink.RegisterOwnedActionId(AidFourSnapTwist3);
            sink.RegisterOwnedActionId(AidFourSnapTwist4);
            sink.RegisterOwnedActionId(AidFourSnapTwist5);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var loc = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var rot = cast.RotationRad;

            if (IsTwoSnapTwistFirst(cast.ActionId) || IsThreeSnapTwistFirst(cast.ActionId) || IsFourSnapTwistFirst(cast.ActionId))
            {
                if (_count > _queue.Length - 2)
                    Reset();

                var firstEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5.0f;
                var extraSameSideSec = IsFourSnapTwistFirst(cast.ActionId)
                    ? 4.8f
                    : (IsThreeSnapTwistFirst(cast.ActionId) ? 3.4f : 1.7f);
                var sameSideEnd = firstEnd + extraSameSideSec;
                var oppRot = MechanicsMath.NormalizeSignedAngle(rot + MathF.PI);
                var oppDir = MechanicsMath.DirectionFromFacing(oppRot);

                _queue[_count++] = new PendingRect
                {
                    OriginXZ = loc,
                    FacingRad = rot,
                    StartSec = nowSec,
                    EndSec = sameSideEnd,
                    ActionId = cast.ActionId,
                    IsOpposite = false,
                    IsShifted = false
                };
                _queue[_count++] = new PendingRect
                {
                    OriginXZ = loc + (5f * oppDir),
                    FacingRad = oppRot,
                    StartSec = sameSideEnd,
                    EndSec = sameSideEnd + 3.5f,
                    ActionId = cast.ActionId,
                    IsOpposite = true,
                    IsShifted = true
                };
                return;
            }

            if (IsSnapTwistIntermediate(cast.ActionId))
            {
                var castEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + 1.5f;
                var tailSameSide = cast.ActionId switch
                {
                    AidThreeSnapTwist2 => 2.1f,
                    AidFourSnapTwist2 => 3.7f,
                    AidFourSnapTwist3 => 2.2f,
                    _ => 2.0f
                };
                var targetEnd = castEnd + tailSameSide;
                if (_count > 0 && !_queue[0].IsOpposite)
                {
                    _queue[0].OriginXZ = loc;
                    _queue[0].FacingRad = rot;
                    _queue[0].ActionId = cast.ActionId;
                    _queue[0].EndSec = MathF.Max(_queue[0].EndSec, targetEnd);
                    if (_count >= 2 && _queue[1].IsOpposite)
                    {
                        _queue[1].StartSec = _queue[0].EndSec;
                        _queue[1].EndSec = _queue[0].EndSec + 3.5f;
                    }
                }
                return;
            }

            if (IsSnapTwistFinalFirstSide(cast.ActionId))
            {
                var castEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + 2.0f;
                if (_count > 0 && !_queue[0].IsOpposite)
                {
                    _queue[0].OriginXZ = loc;
                    _queue[0].FacingRad = rot;
                    _queue[0].ActionId = cast.ActionId;
                    _queue[0].EndSec = castEnd;
                    if (_count >= 2 && _queue[1].IsOpposite)
                    {
                        _queue[1].StartSec = castEnd;
                        _queue[1].EndSec = castEnd + 3.5f;
                    }
                }
                return;
            }

            if (IsSnapTwistOpposite(cast.ActionId))
            {
                var castEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + 3.5f;
                if (_count > 0 && !_queue[0].IsOpposite)
                    PopFrontAndUnshift();

                if (_count > 0)
                {
                    _queue[0].OriginXZ = loc;
                    _queue[0].FacingRad = rot;
                    _queue[0].StartSec = nowSec;
                    _queue[0].EndSec = castEnd;
                    _queue[0].ActionId = cast.ActionId;
                    _queue[0].IsOpposite = true;
                    _queue[0].IsShifted = false;
                }
                else
                {
                    _queue[_count++] = new PendingRect
                    {
                        OriginXZ = loc,
                        FacingRad = rot,
                        StartSec = nowSec,
                        EndSec = castEnd,
                        ActionId = cast.ActionId,
                        IsOpposite = true,
                        IsShifted = false
                    };
                }
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (_count == 0)
                return;

            if (IsSnapTwistFinalFirstSide(cast.ActionId) && !_queue[0].IsOpposite)
            {
                PopFrontAndUnshift();
                if (_count > 0 && _queue[0].IsOpposite)
                {
                    _queue[0].StartSec = nowSec;
                    _queue[0].EndSec = MathF.Max(_queue[0].EndSec, nowSec + 3.5f);
                }
            }
            else if (IsSnapTwistOpposite(cast.ActionId) && _queue[0].IsOpposite)
            {
                PopFrontAndUnshift();
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            while (_count > 0 && world.NowSec > _queue[0].EndSec + 1.5f)
                PopFrontAndUnshift();
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0)
                return;

            ref readonly var cur = ref _queue[0];
            sink.SubmitHazard(HazardSpec.Rect(
                cur.OriginXZ, cur.FacingRad, 25f, 25f,
                cur.StartSec, cur.EndSec, backLengthYalms: 0f,
                id: 0x51000001u, dangerWeight: 2f, actionId: cur.ActionId));

            if (_count >= 2)
            {
                ref readonly var next = ref _queue[1];
                sink.SubmitFutureHazard(HazardSpec.Rect(
                    next.OriginXZ, next.FacingRad, 25f, 25f,
                    next.StartSec, next.EndSec, backLengthYalms: 0f,
                    id: 0x51000002u, dangerWeight: 2f, actionId: next.ActionId));
            }
        }

        private void PopFrontAndUnshift()
        {
            for (var i = 1; i < _count; i++)
                _queue[i - 1] = _queue[i];
            _queue[--_count] = default;

            if (_count > 0 && _queue[0].IsShifted)
            {
                var dir = MechanicsMath.DirectionFromFacing(_queue[0].FacingRad);
                _queue[0].OriginXZ -= 5f * dir;
                _queue[0].IsShifted = false;
            }
        }
    }

    /// <summary>
    /// Flip to A-Side (role cone stacks) / Flip to B-Side (light party line stacks).
    /// Tracks stored stack mode across snap/twist, disco, and ride-the-waves sequences.
    /// </summary>
    private sealed class FlipToABSideComponent : EncounterComponent
    {
        private bool _hasStored;
        private bool _isLightParty;
        private ulong _sourceEntityId;
        private float _storedAtSec;
        private float _resolveAtSec;
        private bool _duringDisco;
        private bool _duringWaves;
        private bool _activeWindow;
        private int _resolveHits;
        private float _resolveFirstHitSec;

        public FlipToABSideComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _hasStored = false;
            _isLightParty = false;
            _sourceEntityId = 0UL;
            _storedAtSec = 0f;
            _resolveAtSec = 0f;
            _duringDisco = false;
            _duringWaves = false;
            _activeWindow = false;
            _resolveHits = 0;
            _resolveFirstHitSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidFlipToASide);
            sink.RegisterOwnedActionId(AidFlipToBSide);
            sink.RegisterOwnedActionId(AidPlayASide);
            sink.RegisterOwnedActionId(AidPlayBSide);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidDiscoInfernal:
                    _duringDisco = true;
                    break;
                case AidRideTheWavesVisual:
                    _duringWaves = true;
                    break;
                case AidFlipToASide:
                    _hasStored = true;
                    _isLightParty = false;
                    _sourceEntityId = caster.EntityId;
                    _storedAtSec = nowSec;
                    _activeWindow = false;
                    _resolveHits = 0;
                    _resolveFirstHitSec = 0f;
                    _resolveAtSec = nowSec + (_duringWaves ? 53.4f : (_duringDisco ? 26.3f : 16.2f));
                    _duringDisco = false;
                    _duringWaves = false;
                    break;
                case AidFlipToBSide:
                    _hasStored = true;
                    _isLightParty = true;
                    _sourceEntityId = caster.EntityId;
                    _storedAtSec = nowSec;
                    _activeWindow = false;
                    _resolveHits = 0;
                    _resolveFirstHitSec = 0f;
                    _resolveAtSec = nowSec + (_duringWaves ? 53.4f : (_duringDisco ? 26.3f : 16.2f));
                    _duringDisco = false;
                    _duringWaves = false;
                    break;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidPlayASide or AidPlayBSide && _hasStored)
            {
                if (_resolveHits == 0)
                    _resolveFirstHitSec = nowSec;
                _resolveHits++;
                var expected = _isLightParty ? 2 : 3;
                if (_resolveHits >= expected)
                {
                    _hasStored = false;
                    _activeWindow = false;
                    _sourceEntityId = 0UL;
                    _resolveHits = 0;
                    _resolveFirstHitSec = 0f;
                }
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (!_hasStored)
                return;

            if (_resolveHits > 0 && world.NowSec > _resolveFirstHitSec + 0.5f)
            {
                _hasStored = false;
                _activeWindow = false;
                _sourceEntityId = 0UL;
                _resolveHits = 0;
                _resolveFirstHitSec = 0f;
                return;
            }

            var remaining = _resolveAtSec - world.NowSec;
            if (!_activeWindow && remaining <= 5.1f)
                _activeWindow = true;
            if (remaining < -2.0f)
            {
                _hasStored = false;
                _activeWindow = false;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_hasStored)
                return;

            sink.SubmitCombatHint(new CombatHintSpec
            {
                Kind = CombatHintKind.Mitigation,
                SourceEntityId = _sourceEntityId,
                ActionOrStatusId = _isLightParty ? AidFlipToBSide : AidFlipToASide,
                TriggerAtSec = _resolveAtSec,
                Severity = _activeWindow ? (byte)4 : (byte)2,
                HintCode = _isLightParty ? "flip_b_light_party_stack" : "flip_a_role_stack"
            });

            if (!_activeWindow)
                return;

            var srcPos = world.HasPrimaryBoss ? world.PrimaryBoss.PosXZ : ArenaCenterXZ;
            if (world.TryFindActor(_sourceEntityId, out var src))
                srcPos = src.PosXZ;
            var hazStart = MathF.Max(world.NowSec, _resolveAtSec - 0.35f);
            var selfId = world.Player.EntityId;
            var selfSlot = world.PlayerSlot;

            var splitOpt = Module.ActiveStrategy.GetOption("ab_side.split", "std_lp");
            var flipLpSide = string.Equals(splitOpt, "game8_lp_flip", StringComparison.OrdinalIgnoreCase);

            if (_isLightParty)
            {
                Span<int> healerIdx = stackalloc int[2];
                Span<PartyPosition> healerPositions = stackalloc PartyPosition[2];
                var healerCount = 0;
                var selfHealerIdx = -1;

                for (var i = 0; i < world.Party.Length && healerCount < 2; i++)
                {
                    ref readonly var member = ref world.Party[i];
                    if (member.IsDead || member.Role != JobRole.Healer)
                        continue;
                    if (member.EntityId == selfId)
                        selfHealerIdx = healerCount;
                    healerIdx[healerCount] = i;
                    healerPositions[healerCount] = member.PartyPosition;
                    healerCount++;
                }

                if (healerCount == 0)
                    return;

                if (selfHealerIdx >= 0)
                {
                    var isLp1Healer = world.Player.PartyPosition == PartyPosition.H1
                        || (world.Player.PartyPosition == PartyPosition.None && selfHealerIdx == 0);
                    var westSide = flipLpSide ? !isLp1Healer : isLp1Healer;
                    var sideAnchor = ClampToArena(srcPos + new Vector2(westSide ? -8f : 8f, 0f));

                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = sideAnchor,
                        RadiusYalms = 3.0f,
                        TargetPartyMask = (uint)selfSlot < 8u ? PartyBitMask.FromSlot(selfSlot) : PartyBitMask.All8,
                        Weight = 3.5f,
                        StartSec = world.NowSec,
                        EndSec = _resolveAtSec,
                        IsMandatory = true
                    });

                    if (healerCount == 2)
                    {
                        ref readonly var other = ref world.Party[healerIdx[1 - selfHealerIdx]];
                        var facing = MechanicsMath.FacingBetween(srcPos, other.PosXZ);
                        sink.SubmitHazard(HazardSpec.Rect(
                            srcPos, facing, 60f, 3.5f, hazStart, _resolveAtSec,
                            backLengthYalms: 0f,
                            certainty: HazardCertainty.AllyOwnedDynamic,
                            ownerEntityId: other.EntityId,
                            id: AidPlayBSide ^ unchecked((uint)other.EntityId),
                            dangerWeight: 2.5f, actionId: AidPlayBSide));
                    }
                    return;
                }

                if (healerCount == 1)
                {
                    ref readonly var sole = ref world.Party[healerIdx[0]];
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.StackOnAlly,
                        TargetXZ = sole.PosXZ,
                        RadiusYalms = 3.5f,
                        TargetEntityId = sole.EntityId,
                        TargetPartyMask = PartyBitMask.All8,
                        Weight = 4.5f,
                        StartSec = world.NowSec,
                        EndSec = _resolveAtSec,
                        IsMandatory = true
                    });
                    return;
                }

                var slots = default(SlotCandidateBuffer8);
                var slotAllowed = PartyBitMask.All8;
                var selfPosBit = world.Player.PartyPosition != PartyPosition.None
                    ? world.Player.PartyPosition.ToMask()
                    : PartyPositionMask.None;
                var myGroupIdx = -1;
                var hasGrouping = false;

                for (var k = 0; k < healerCount; k++)
                {
                    ref readonly var anchor = ref world.Party[healerIdx[k]];
                    var anchorSlot = anchor.PartySlot >= 0 ? anchor.PartySlot : healerIdx[k];
                    if ((uint)anchorSlot < 8u && anchorSlot != selfSlot)
                        slotAllowed = slotAllowed.Without(anchorSlot);

                    var resolved = PartyGroupHelper.TryResolveCarrierGroupMask(
                        PartyGroupingMode.LightParty, healerPositions[..healerCount], k, out var lpMask);
                    if (resolved)
                    {
                        hasGrouping = true;
                        if (selfPosBit != PartyPositionMask.None && (lpMask & selfPosBit) != PartyPositionMask.None)
                            myGroupIdx = k;
                    }

                    slots[k] = new SlotCandidateSpec
                    {
                        SlotIndex = (byte)k,
                        AnchorXZ = anchor.PosXZ,
                        CoreRadiusYalms = 3.5f,
                        PairGroupId = (byte)(k + 1),
                        AllowedPositions = resolved ? lpMask : PartyPositionMask.All,
                        IsVitalSlot = true,
                        MinSoakers = 3,
                        MaxSoakers = 3
                    };
                }

                // Fallback when PartyPosition is unassigned: deterministically pick the closer healer
                // so non-healers STILL receive the opposite-LP line exclusion hazard.
                if (!hasGrouping || myGroupIdx < 0)
                {
                    var d0 = Vector2.DistanceSquared(world.Player.PosXZ, world.Party[healerIdx[0]].PosXZ);
                    var d1 = Vector2.DistanceSquared(world.Player.PosXZ, world.Party[healerIdx[1]].PosXZ);
                    myGroupIdx = d0 <= d1 ? 0 : 1;
                }

                {
                    ref readonly var other = ref world.Party[healerIdx[1 - myGroupIdx]];
                    var facing = MechanicsMath.FacingBetween(srcPos, other.PosXZ);
                    sink.SubmitHazard(HazardSpec.Rect(
                        srcPos, facing, 60f, 3.5f, hazStart, _resolveAtSec,
                        backLengthYalms: 0f,
                        certainty: HazardCertainty.AllyOwnedDynamic,
                        ownerEntityId: other.EntityId,
                        id: AidPlayBSide ^ unchecked((uint)other.EntityId),
                        dangerWeight: 2.5f, actionId: AidPlayBSide));
                }

                sink.SubmitSlotAssignment(new SlotAssignmentSpec
                {
                    RuleId = AidPlayBSide,
                    StageIndex = 0,
                    Mode = SlotAssignmentMode.RoleBalancedPairStack,
                    SlotCount = (byte)healerCount,
                    Slots = slots,
                    ResolveAtSec = _resolveAtSec,
                    AllowedPartyMask = slotAllowed
                });
            }
            else
            {
                var tankMask = PartyBitMask.Empty;
                var healMask = PartyBitMask.Empty;
                var dpsMask = PartyBitMask.Empty;
                var tankIdx = -1;
                var healIdx = -1;
                var dpsIdx = -1;

                for (var i = 0; i < world.Party.Length; i++)
                {
                    ref readonly var member = ref world.Party[i];
                    var pSlot = member.PartySlot >= 0 ? member.PartySlot : i;
                    if (member.IsDead)
                        continue;
                    if (member.Role == JobRole.Tank)
                    {
                        tankMask = tankMask.With(pSlot);
                        if (tankIdx < 0) tankIdx = i;
                    }
                    else if (member.Role == JobRole.Healer)
                    {
                        healMask = healMask.With(pSlot);
                        if (healIdx < 0) healIdx = i;
                    }
                    else
                    {
                        dpsMask = dpsMask.With(pSlot);
                        if (dpsIdx < 0) dpsIdx = i;
                    }
                }

                var selfRole = world.Player.Role;
                var halfCone = 22.5f * DegToRad;
                if (tankIdx >= 0 && selfRole != JobRole.Tank)
                {
                    var facing = MechanicsMath.FacingBetween(srcPos, world.Party[tankIdx].PosXZ);
                    sink.SubmitHazard(HazardSpec.Cone(srcPos, facing, 60f, halfCone, hazStart, _resolveAtSec,
                        HazardCertainty.AllyOwnedDynamic, world.Party[tankIdx].EntityId, AidPlayASide ^ 1u, dangerWeight: 2.5f, actionId: AidPlayASide));
                }
                if (healIdx >= 0 && selfRole != JobRole.Healer)
                {
                    var facing = MechanicsMath.FacingBetween(srcPos, world.Party[healIdx].PosXZ);
                    sink.SubmitHazard(HazardSpec.Cone(srcPos, facing, 60f, halfCone, hazStart, _resolveAtSec,
                        HazardCertainty.AllyOwnedDynamic, world.Party[healIdx].EntityId, AidPlayASide ^ 2u, dangerWeight: 2.5f, actionId: AidPlayASide));
                }
                if (dpsIdx >= 0 && (selfRole == JobRole.Tank || selfRole == JobRole.Healer))
                {
                    var facing = MechanicsMath.FacingBetween(srcPos, world.Party[dpsIdx].PosXZ);
                    sink.SubmitHazard(HazardSpec.Cone(srcPos, facing, 60f, halfCone, hazStart, _resolveAtSec,
                        HazardCertainty.AllyOwnedDynamic, world.Party[dpsIdx].EntityId, AidPlayASide ^ 3u, dangerWeight: 2.5f, actionId: AidPlayASide));
                }

                var matchMask = selfRole == JobRole.Tank ? tankMask : (selfRole == JobRole.Healer ? healMask : dpsMask);
                var matchIdx = selfRole == JobRole.Tank ? tankIdx : (selfRole == JobRole.Healer ? healIdx : dpsIdx);
                var swapHealerDpsSide = string.Equals(splitOpt, "game8_lp", StringComparison.OrdinalIgnoreCase);
                var roleOffset = selfRole switch
                {
                    JobRole.Tank => new Vector2(0f, -7f),
                    JobRole.Healer => new Vector2(swapHealerDpsSide ? 7f : -7f, 0f),
                    _ => new Vector2(swapHealerDpsSide ? -7f : 7f, 0f)
                };

                if (matchIdx >= 0 && !matchMask.IsEmpty && world.Party[matchIdx].EntityId != selfId)
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.StackOnAlly,
                        TargetXZ = world.Party[matchIdx].PosXZ,
                        RadiusYalms = 3f,
                        TargetEntityId = world.Party[matchIdx].EntityId,
                        TargetPartyMask = matchMask,
                        Weight = 4.5f,
                        StartSec = world.NowSec,
                        EndSec = _resolveAtSec,
                        IsMandatory = true
                    });
                }
                else
                {
                    // Role anchor player also gets clock/side positioning guidance away from other role cones.
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = ClampToArena(srcPos + roleOffset),
                        RadiusYalms = 3.0f,
                        TargetPartyMask = (uint)selfSlot < 8u ? PartyBitMask.FromSlot(selfSlot) : PartyBitMask.All8,
                        Weight = 3.5f,
                        StartSec = world.NowSec,
                        EndSec = _resolveAtSec,
                        IsMandatory = true
                    });
                }
            }
        }
    }

    /// <summary>
    /// Spotlights 1 (Disco Infernal 1) and Spotlights 2 (Disco Infernal 2) order-gated tower soaking.
    /// Zero-alloc fixed arrays matching BMR Spotlights1/Spotlights2 coordinates.
    /// </summary>
    private sealed class SpotlightsComponent : EncounterComponent
    {
        private static readonly Vector2[] Set1Coords =
        [
            new(87.48f, 112.474f), new(107.5f, 102.495f), new(92.485f, 97.49f), new(112.474f, 87.48f),
            new(102.495f, 92.485f), new(87.48f, 87.48f), new(97.49f, 107.5f), new(112.474f, 112.474f)
        ];

        private static readonly Vector2[] Set2Coords =
        [
            new(87.48f, 112.474f), new(97.49f, 92.49f), new(112.474f, 87.48f), new(102.495f, 107.5f),
            new(107.5f, 97.49f), new(112.474f, 112.474f), new(87.48f, 87.48f), new(92.485f, 102.495f)
        ];

        private static readonly Vector2[] Phase2Set1 =
        [
            new(84.977f, 84.977f), new(114.977f, 84.977f), new(84.977f, 114.977f), new(114.977f, 114.977f)
        ];

        private static readonly Vector2[] Phase2Set2 =
        [
            new(84.977f, 99.992f), new(99.992f, 84.977f), new(99.992f, 114.977f), new(114.977f, 99.992f)
        ];

        private struct TowerEntry
        {
            public Vector2 PosXZ;
            public float ActivationSec;
            public int Order;
            public bool Active;
        }

        private readonly int[] _orders = new int[8];
        private readonly float[] _expireAt = new float[8];
        private readonly TowerEntry[] _towers = new TowerEntry[8];
        private int _towerCount;
        private int _discoPhase;
        private bool _hasPattern;
        private bool _pattern;
        private bool _hasSet;
        private bool _set;

        public SpotlightsComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_orders, 0, _orders.Length);
            Array.Clear(_expireAt, 0, _expireAt.Length);
            Array.Clear(_towers, 0, _towers.Length);
            _towerCount = 0;
            _discoPhase = 0;
            _hasPattern = false;
            _pattern = false;
            _hasSet = false;
            _set = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidDiscoInfernal);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidDiscoInfernal)
            {
                _discoPhase++;
                _towerCount = 0;
                _hasPattern = false;
                _hasSet = false;
                Array.Clear(_orders, 0, _orders.Length);
                Array.Clear(_expireAt, 0, _expireAt.Length);
            }
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId != SidBurnBabyBurn)
                return;
            var slot = actor.PartySlot;
            if ((uint)slot >= 8u)
                return;
            var threshold = _discoPhase >= 2 ? 15f : 30f;
            var order = status.RemainingSec < threshold ? 1 : 2;
            _orders[slot] = order;
            _expireAt[slot] = nowSec + status.RemainingSec;
            SyncWaveActivationFromStatuses(order, _expireAt[slot]);
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId != SidBurnBabyBurn)
                return;
            var slot = actor.PartySlot;
            var lostOrder = 0;
            if ((uint)slot < 8u)
            {
                lostOrder = _orders[slot];
                _orders[slot] = 0;
                _expireAt[slot] = 0f;
            }

            if (lostOrder is 1 or 2)
                TryDeactivateWaveIfEmpty(lostOrder);
        }

        public override void OnActorPlayActionTimeline(in EncounterActor actor, ushort timelineId, float nowSec)
        {
            if (timelineId != TimelineSpotlightAppear || actor.DataId != OidSpotlight || _hasSet)
                return;

            TryInferSetFromSpotlightPos(actor.PosXZ, nowSec);
        }

        private void TryInferSetFromSpotlightPos(Vector2 pos, float nowSec)
        {
            if (_hasSet)
                return;

            if (_discoPhase >= 2)
            {
                if (Vector2.DistanceSquared(pos, new Vector2(115f, 115f)) < 1.5f)
                {
                    _hasSet = true;
                    _set = true;
                }
                else if (Vector2.DistanceSquared(pos, new Vector2(115f, 100f)) < 1.5f)
                {
                    _hasSet = true;
                    _set = false;
                }

                if (_hasSet)
                {
                    var w1 = _set ? Phase2Set2 : Phase2Set1;
                    var w2 = _set ? Phase2Set1 : Phase2Set2;
                    var act1 = FindWaveStatusExpiry(1, nowSec + 9.5f);
                    var act2 = FindWaveStatusExpiry(2, nowSec + 19.5f);
                    PopulateTowers(w1, w2, act1, act2);
                }
            }
            else
            {
                if (Vector2.DistanceSquared(pos, new Vector2(102.5f, 107.5f)) < 1.5f)
                {
                    _hasSet = true;
                    _set = true;
                }
                else if (Vector2.DistanceSquared(pos, new Vector2(102.5f, 92.5f)) < 1.5f)
                {
                    _hasSet = true;
                    _set = false;
                }
                TryPopulatePhase1(nowSec);
            }
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            if (_discoPhase >= 2 || mapEffect.Index != 0x03 || _hasPattern)
                return;

            if (mapEffect.State == 0x00020001u)
            {
                _hasPattern = true;
                _pattern = false;
            }
            else if (mapEffect.State == 0x00200010u)
            {
                _hasPattern = true;
                _pattern = true;
            }

            TryPopulatePhase1(mapEffect.ObservedAtSec);
        }

        private float FindWaveStatusExpiry(int order, float fallbackSec)
        {
            var earliest = float.MaxValue;
            for (var s = 0; s < 8; s++)
            {
                if (_orders[s] == order && _expireAt[s] > 0f && _expireAt[s] < earliest)
                    earliest = _expireAt[s];
            }
            return earliest < float.MaxValue ? earliest : fallbackSec;
        }

        private void SyncWaveActivationFromStatuses(int order, float expireSec)
        {
            if (expireSec <= 0f)
                return;
            for (var i = 0; i < _towerCount; i++)
            {
                if (_towers[i].Active && _towers[i].Order == order)
                    _towers[i].ActivationSec = expireSec;
            }
        }

        private void TryDeactivateWaveIfEmpty(int order)
        {
            var remaining = 0;
            for (var s = 0; s < 8; s++)
            {
                if (_orders[s] == order)
                    remaining++;
            }
            if (remaining == 0)
            {
                for (var i = 0; i < _towerCount; i++)
                {
                    if (_towers[i].Order == order)
                        _towers[i].Active = false;
                }
            }
        }

        private void TryPopulatePhase1(float nowSec)
        {
            if (!_hasPattern || !_hasSet || _towerCount > 0)
                return;

            var offset = _pattern ? 0 : 4;
            var src1 = _set ? Set1Coords : Set2Coords;
            var src2 = _set ? Set2Coords : Set1Coords;
            var act1 = FindWaveStatusExpiry(1, nowSec + 22f);
            var act2 = FindWaveStatusExpiry(2, nowSec + 33.6f);

            _towerCount = 0;
            for (var i = 0; i < 4; i++)
                _towers[_towerCount++] = new TowerEntry { PosXZ = src2[offset + i], ActivationSec = act2, Order = 2, Active = true };
            for (var i = 0; i < 4; i++)
                _towers[_towerCount++] = new TowerEntry { PosXZ = src1[offset + i], ActivationSec = act1, Order = 1, Active = true };
        }

        private void PopulateTowers(Vector2[] wave1, Vector2[] wave2, float act1, float act2)
        {
            _towerCount = 0;
            for (var i = 0; i < 4; i++)
                _towers[_towerCount++] = new TowerEntry { PosXZ = wave2[i], ActivationSec = act2, Order = 2, Active = true };
            for (var i = 0; i < 4; i++)
                _towers[_towerCount++] = new TowerEntry { PosXZ = wave1[i], ActivationSec = act1, Order = 1, Active = true };
        }

        public override void Update(in EncounterWorldView world)
        {
            // Fallback when OnActorPlayActionTimeline(0x11DC) was missed: infer set from live OidSpotlight actors.
            if (_discoPhase > 0 && !_hasSet)
            {
                Span<EncounterActor> lights = stackalloc EncounterActor[8];
                var count = world.FindActorsByDataId(OidSpotlight, lights);
                for (var i = 0; i < count && !_hasSet; i++)
                    TryInferSetFromSpotlightPos(lights[i].PosXZ, world.NowSec);
            }

            if (_towerCount == 0)
                return;

            var now = world.NowSec;
            var wave1Alive = false;
            var wave2Alive = false;
            var wave1MinExp = float.MaxValue;
            var wave2MinExp = float.MaxValue;

            for (var i = 0; i < world.Party.Length; i++)
            {
                ref readonly var member = ref world.Party[i];
                var slot = member.PartySlot >= 0 ? member.PartySlot : i;
                if ((uint)slot >= 8u)
                    continue;

                if (member.IsDead)
                {
                    _orders[slot] = 0;
                    _expireAt[slot] = 0f;
                    continue;
                }

                if (world.TryGetStatus(member.EntityId, SidBurnBabyBurn, out var st) && st.RemainingSec > 0f)
                {
                    var liveExp = now + st.RemainingSec;
                    if (_orders[slot] == 0)
                    {
                        var threshold = _discoPhase >= 2 ? 15f : 30f;
                        _orders[slot] = st.RemainingSec < threshold ? 1 : 2;
                    }
                    _expireAt[slot] = liveExp;
                }
                else if (_orders[slot] != 0 && _expireAt[slot] > 0f && now > _expireAt[slot] + 1.0f)
                {
                    _orders[slot] = 0;
                    _expireAt[slot] = 0f;
                }

                if (_orders[slot] == 1)
                {
                    wave1Alive = true;
                    if (_expireAt[slot] > 0f && _expireAt[slot] < wave1MinExp)
                        wave1MinExp = _expireAt[slot];
                }
                else if (_orders[slot] == 2)
                {
                    wave2Alive = true;
                    if (_expireAt[slot] > 0f && _expireAt[slot] < wave2MinExp)
                        wave2MinExp = _expireAt[slot];
                }
            }

            if (wave1MinExp < float.MaxValue)
                SyncWaveActivationFromStatuses(1, wave1MinExp);
            if (wave2MinExp < float.MaxValue)
                SyncWaveActivationFromStatuses(2, wave2MinExp);

            // Resilient wave clearing: deactivate wave-1 / wave-2 on timeout or when all alive wave members cleared.
            var anyActive = false;
            for (var i = 0; i < _towerCount; i++)
            {
                if (!_towers[i].Active)
                    continue;
                var expired = now > _towers[i].ActivationSec + 1.5f;
                var orderEmpty = (_towers[i].Order == 1 && !wave1Alive && now > _towers[i].ActivationSec - 8f)
                    || (_towers[i].Order == 2 && !wave2Alive && now > _towers[i].ActivationSec - 8f);
                if (expired || orderEmpty)
                    _towers[i].Active = false;
                else
                    anyActive = true;
            }

            if (!anyActive)
                _towerCount = 0;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_towerCount == 0)
                return;

            var now = world.NowSec;
            var activeWave = 0;
            var activeResolve = float.MaxValue;
            for (var i = 0; i < _towerCount; i++)
            {
                ref readonly var t = ref _towers[i];
                if (!t.Active)
                    continue;
                var rem = t.ActivationSec - now;
                if (rem <= 10f && rem >= -1.5f && t.ActivationSec < activeResolve)
                {
                    activeResolve = t.ActivationSec;
                    activeWave = t.Order;
                }
            }

            if (activeWave == 0)
                return;

            var selfSlot = world.PlayerSlot;
            var selfOrder = (uint)selfSlot < 8u ? _orders[selfSlot] : 0;
            var spotsOpt = Module.ActiveStrategy.GetOption("disco.spots", "clock_cw");
            var preferCw = Module.ActiveStrategy.PreferClockwise && !string.Equals(spotsOpt, "game8_clock", StringComparison.OrdinalIgnoreCase);

            // Non-active wave players must stay out of active spotlights so they do not clip or steal towers.
            if (selfOrder != activeWave)
            {
                for (var i = 0; i < _towerCount; i++)
                {
                    ref readonly var t = ref _towers[i];
                    if (!t.Active || t.Order != activeWave)
                        continue;
                    var start = MathF.Max(now, t.ActivationSec - 4.0f);
                    sink.SubmitHazard(HazardSpec.Circle(
                        t.PosXZ, 2.8f, start, t.ActivationSec,
                        id: 0x51800000u | (uint)i, dangerWeight: 2.0f, actionId: AidDiscoInfernal));
                }
                return;
            }

            var allowed = PartyBitMask.Empty;
            for (var s = 0; s < 8; s++)
            {
                if (_orders[s] == activeWave)
                    allowed = allowed.With(s);
            }
            if (allowed.IsEmpty && (uint)selfSlot < 8u)
                allowed = PartyBitMask.FromSlot(selfSlot);

            var slots = default(SlotCandidateBuffer8);
            byte slotCount = 0;
            var resolveAt = activeResolve;

            for (var i = 0; i < _towerCount && slotCount < 4; i++)
            {
                ref readonly var t = ref _towers[i];
                if (!t.Active || t.Order != activeWave)
                    continue;

                var prefPos = ResolvePreferredSpotlightPosition(t.PosXZ, preferCw);
                resolveAt = t.ActivationSec;
                slots[slotCount] = new SlotCandidateSpec
                {
                    SlotIndex = slotCount,
                    AnchorXZ = t.PosXZ,
                    CoreRadiusYalms = 2.5f,
                    PreferredPosition = prefPos,
                    AllowedPositions = PartyPositionMask.All,
                    ForbiddenPartyMask = ~allowed,
                    IsVitalSlot = true,
                    MinSoakers = 1,
                    MaxSoakers = 1
                };
                slotCount++;
            }

            if (slotCount > 0)
            {
                sink.SubmitSlotAssignment(new SlotAssignmentSpec
                {
                    RuleId = SidBurnBabyBurn,
                    StageIndex = (byte)(activeWave - 1),
                    Mode = SlotAssignmentMode.PriorityQueue,
                    SlotCount = slotCount,
                    Slots = slots,
                    ResolveAtSec = resolveAt,
                    AllowedPartyMask = allowed,
                    IsSingleSoakerTowerSet = true
                });
            }
        }

        private static PartyPosition ResolvePreferredSpotlightPosition(Vector2 towerXZ, bool preferCw)
        {
            var dx = towerXZ.X - ArenaCenterXZ.X;
            var dz = towerXZ.Y - ArenaCenterXZ.Y;
            if (dz < 0f && dx <= 0f)
                return preferCw ? PartyPosition.MT : PartyPosition.D3;
            if (dz <= 0f && dx > 0f)
                return preferCw ? PartyPosition.H2 : PartyPosition.D4;
            if (dz > 0f && dx >= 0f)
                return preferCw ? PartyPosition.ST : PartyPosition.D2;
            return preferCw ? PartyPosition.H1 : PartyPosition.D1;
        }
    }

    /// <summary>
    /// Funky Floor alternating 32-tile checkerboard (5y x 5y squares).
    /// </summary>
    private sealed class FunkyFloorComponent : EncounterComponent
    {
        private readonly Vector2[] _setA = new Vector2[32];
        private readonly Vector2[] _setB = new Vector2[32];
        private bool _active;
        private bool _useSetA;
        private float _activationSec;
        private int _numCasts;

        public FunkyFloorComponent(EncounterModule module) : base(module)
        {
            FillCheckerboard(_setA, 0);
            FillCheckerboard(_setB, 1);
        }

        private static void FillCheckerboard(Vector2[] dest, int offset)
        {
            var idx = 0;
            for (var i = 0; i < 8; i++)
            {
                var z = 82.5f + (i * 5f);
                var start = (i + offset) & 1;
                for (var j = start; j < 8; j += 2)
                    dest[idx++] = new Vector2(82.5f + (j * 5f), z);
            }
        }

        public override void Reset()
        {
            _active = false;
            _useSetA = false;
            _activationSec = 0f;
            _numCasts = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidFunkyFloor);
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            if (mapEffect.Index != 0x03 || _active)
                return;

            if (mapEffect.State == 0x00020001u)
            {
                _active = true;
                _useSetA = true;
                _activationSec = mapEffect.ObservedAtSec + 3.2f;
                _numCasts = 0;
            }
            else if (mapEffect.State == 0x00200010u)
            {
                _active = true;
                _useSetA = false;
                _activationSec = mapEffect.ObservedAtSec + 3.2f;
                _numCasts = 0;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidFunkyFloor)
                return;

            _numCasts++;
            _useSetA = !_useSetA;
            _activationSec = nowSec + 4.0f;
            if (_numCasts >= 10)
                _active = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && world.NowSec > _activationSec + 3.0f)
                _active = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;

            var tiles = _useSetA ? _setA : _setB;
            var start = MathF.Max(world.NowSec, _activationSec - 4.0f);
            for (var i = 0; i < 32; i++)
            {
                sink.SubmitHazard(HazardSpec.Rect(
                    tiles[i], 0f, 2.5f, 2.5f,
                    start, _activationSec, backLengthYalms: 2.5f,
                    id: 0x52000000u | (uint)i, dangerWeight: 1.5f, actionId: AidFunkyFloor));
            }
        }
    }

    /// <summary>
    /// Inside Out / Outside In two-step circle/donut sequence.
    /// </summary>
    private sealed class InsideOutOutsideInComponent : EncounterComponent
    {
        private struct Entry
        {
            public bool IsCircle;
            public Vector2 OriginXZ;
            public float StartSec;
            public float EndSec;
            public uint ActionId;
        }

        private readonly Entry[] _queue = new Entry[2];
        private int _count;

        public InsideOutOutsideInComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_queue, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidInsideOutVisual1);
            sink.RegisterOwnedActionId(AidOutsideInVisual1);
            sink.RegisterOwnedActionId(AidInsideOutCircle);
            sink.RegisterOwnedActionId(AidInsideOutDonut);
            sink.RegisterOwnedActionId(AidOutsideInDonut);
            sink.RegisterOwnedActionId(AidOutsideInCircle);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            bool firstCircle;
            if (cast.ActionId == AidInsideOutVisual1)
                firstCircle = true;
            else if (cast.ActionId == AidOutsideInVisual1)
                firstCircle = false;
            else
                return;

            var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var baseEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
            _queue[0] = new Entry { IsCircle = firstCircle, OriginXZ = origin, StartSec = nowSec, EndSec = baseEnd + 0.1f, ActionId = firstCircle ? AidInsideOutCircle : AidOutsideInDonut };
            _queue[1] = new Entry { IsCircle = !firstCircle, OriginXZ = origin, StartSec = baseEnd + 0.1f, EndSec = baseEnd + 2.6f, ActionId = firstCircle ? AidInsideOutDonut : AidOutsideInCircle };
            _count = 2;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (_count == 0)
                return;
            if (cast.ActionId is AidInsideOutCircle or AidInsideOutDonut or AidOutsideInDonut or AidOutsideInCircle)
            {
                _queue[0] = _queue[1];
                _queue[1] = default;
                _count--;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            while (_count > 0 && world.NowSec > _queue[0].EndSec + 1.0f)
            {
                _queue[0] = _queue[1];
                _queue[1] = default;
                _count--;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0)
                return;

            ref readonly var cur = ref _queue[0];
            sink.SubmitHazard(cur.IsCircle
                ? HazardSpec.Circle(cur.OriginXZ, 7f, cur.StartSec, cur.EndSec, id: 0x53000001u, dangerWeight: 2f, actionId: cur.ActionId)
                : HazardSpec.Donut(cur.OriginXZ, 5f, 40f, cur.StartSec, cur.EndSec, id: 0x53000001u, dangerWeight: 2f, actionId: cur.ActionId));

            if (_count >= 2)
            {
                ref readonly var next = ref _queue[1];
                sink.SubmitFutureHazard(next.IsCircle
                    ? HazardSpec.Circle(next.OriginXZ, 7f, next.StartSec, next.EndSec, id: 0x53000002u, dangerWeight: 2f, actionId: next.ActionId)
                    : HazardSpec.Donut(next.OriginXZ, 5f, 40f, next.StartSec, next.EndSec, id: 0x53000002u, dangerWeight: 2f, actionId: next.ActionId));
            }
        }
    }

    /// <summary>
    /// Get Down alternating 8-hit circle (7y) and donut (5-40y) sequence.
    /// </summary>
    private sealed class GetDownOutInComponent : EncounterComponent
    {
        private struct Entry
        {
            public bool IsCircle;
            public Vector2 OriginXZ;
            public float StartSec;
            public float EndSec;
            public uint ActionId;
        }

        private readonly Entry[] _queue = new Entry[8];
        private int _count;

        public GetDownOutInComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_queue, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidGetDownCircle1);
            sink.RegisterOwnedActionId(AidGetDownCircle2);
            sink.RegisterOwnedActionId(AidGetDownDonut);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidGetDownCircle1)
                return;

            var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var baseEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5.2f;
            _count = 0;
            for (var i = 0; i < 4; i++)
            {
                var delay = i * 5f;
                var cEnd = baseEnd + delay;
                var dEnd = cEnd + 2.5f;
                _queue[_count++] = new Entry { IsCircle = true, OriginXZ = origin, StartSec = cEnd - 2.5f, EndSec = cEnd, ActionId = i == 0 ? AidGetDownCircle1 : AidGetDownCircle2 };
                _queue[_count++] = new Entry { IsCircle = false, OriginXZ = origin, StartSec = cEnd, EndSec = dEnd, ActionId = AidGetDownDonut };
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (_count == 0)
                return;
            if (cast.ActionId is AidGetDownCircle1 or AidGetDownCircle2 or AidGetDownDonut)
                PopFront();
        }

        public override void Update(in EncounterWorldView world)
        {
            while (_count > 0 && world.NowSec > _queue[0].EndSec + 1.0f)
                PopFront();
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0)
                return;

            ref readonly var cur = ref _queue[0];
            sink.SubmitHazard(cur.IsCircle
                ? HazardSpec.Circle(cur.OriginXZ, 7f, cur.StartSec, cur.EndSec, id: 0x54000001u, dangerWeight: 2f, actionId: cur.ActionId)
                : HazardSpec.Donut(cur.OriginXZ, 5f, 40f, cur.StartSec, cur.EndSec, id: 0x54000001u, dangerWeight: 2f, actionId: cur.ActionId));

            if (_count >= 2)
            {
                ref readonly var next = ref _queue[1];
                sink.SubmitFutureHazard(next.IsCircle
                    ? HazardSpec.Circle(next.OriginXZ, 7f, next.StartSec, next.EndSec, id: 0x54000002u, dangerWeight: 2f, actionId: next.ActionId)
                    : HazardSpec.Donut(next.OriginXZ, 5f, 40f, next.StartSec, next.EndSec, id: 0x54000002u, dangerWeight: 2f, actionId: next.ActionId));
            }
        }

        private void PopFront()
        {
            for (var i = 1; i < _count; i++)
                _queue[i - 1] = _queue[i];
            _queue[--_count] = default;
        }
    }

    /// <summary>
    /// Get Down 8-player cone bait tracker (40y, 45-degree cone).
    /// First round removes players gaining Wavelength debuffs; Remix removes cast target/closest player.
    /// </summary>
    private sealed class GetDownBaitComponent : EncounterComponent
    {
        private readonly ulong[] _pendingEntityIds = new ulong[8];
        private int _baitCount;
        private int _numCasts;
        private float _activationSec;
        private bool _firstRound = true;
        private bool _waitingPopulate;
        private bool _hasPendingAngleRemove;
        private float _pendingAngleRad;

        public bool HasActiveBaits => _baitCount > 0;

        public GetDownBaitComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_pendingEntityIds, 0, _pendingEntityIds.Length);
            _baitCount = 0;
            _numCasts = 0;
            _activationSec = 0f;
            _firstRound = true;
            _waitingPopulate = false;
            _hasPendingAngleRemove = false;
            _pendingAngleRad = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidGetDownBait);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidArcadyNightEncore)
            {
                _firstRound = false;
            }
            else if (cast.ActionId == AidGetDownCircle1)
            {
                _numCasts = 0;
                _baitCount = 0;
                _waitingPopulate = true;
                _activationSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5.2f) + 0.3f;
            }
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (!_firstRound || status.StatusId is not (SidWavelengthAlpha or SidWavelengthBeta))
                return;

            RemoveEntity(actor.EntityId);
            _activationSec = nowSec + 2.5f;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidGetDownBait)
                return;

            _numCasts++;
            // Refresh activation timer on every bait (essential during Remix where Wavelength statuses do not fire).
            _activationSec = nowSec + 2.6f;

            if (_numCasts >= 8)
            {
                _baitCount = 0;
                return;
            }

            if (cast.TargetEntityId != 0UL)
            {
                RemoveEntity(cast.TargetEntityId);
            }
            else if (_baitCount > 0)
            {
                _hasPendingAngleRemove = true;
                _pendingAngleRad = cast.RotationRad;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_waitingPopulate)
            {
                _waitingPopulate = false;
                _baitCount = 0;
                for (var i = 0; i < world.Party.Length && _baitCount < 8; i++)
                {
                    if (!world.Party[i].IsDead && world.Party[i].EntityId != 0UL)
                        _pendingEntityIds[_baitCount++] = world.Party[i].EntityId;
                }
            }

            if (_hasPendingAngleRemove && _baitCount > 0 && world.HasPrimaryBoss)
            {
                _hasPendingAngleRemove = false;
                var bossPos = world.PrimaryBoss.PosXZ;
                var bestIdx = -1;
                var bestDiff = float.MaxValue;
                for (var i = 0; i < _baitCount; i++)
                {
                    if (!world.TryFindActor(_pendingEntityIds[i], out var actor))
                        continue;
                    var ang = MechanicsMath.FacingBetween(bossPos, actor.PosXZ);
                    var diff = MathF.Abs(MechanicsMath.NormalizeSignedAngle(ang - _pendingAngleRad));
                    if (diff < bestDiff)
                    {
                        bestDiff = diff;
                        bestIdx = i;
                    }
                }
                if (bestIdx >= 0)
                    RemoveEntity(_pendingEntityIds[bestIdx]);
            }

            if (_baitCount > 0 && world.NowSec > _activationSec + 6.0f)
                _baitCount = 0;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_baitCount == 0 || !world.HasPrimaryBoss)
                return;

            var bossPos = world.PrimaryBoss.PosXZ;
            var selfId = world.Player.EntityId;
            var selfSlot = world.PlayerSlot;
            var halfCone = 22.5f * DegToRad;
            var start = MathF.Max(world.NowSec, _activationSec - 2.5f);
            var selfPending = false;

            for (var i = 0; i < _baitCount; i++)
            {
                var id = _pendingEntityIds[i];
                if (id == selfId)
                {
                    selfPending = true;
                    continue;
                }
                if (!world.TryFindActor(id, out var target) || target.IsDead)
                    continue;

                var facing = MechanicsMath.FacingBetween(bossPos, target.PosXZ);
                sink.SubmitHazard(HazardSpec.Cone(
                    bossPos, facing, 40f, halfCone,
                    start, _activationSec,
                    HazardCertainty.AllyOwnedDynamic, id, 0x55000000u ^ (uint)i, dangerWeight: 0.75f, actionId: AidGetDownBait));
            }

            if (selfPending && world.Player.PartyPosition != PartyPosition.None)
            {
                var orderOpt = Module.ActiveStrategy.GetOption("get_down.order", "th_first_cw");
                var mirrorX = string.Equals(orderOpt, "dps_first_ccw", StringComparison.OrdinalIgnoreCase);
                var clockDir = PartyGroupHelper.GetStandardClockDirectionXZ(world.Player.PartyPosition);
                if (mirrorX)
                    clockDir = new Vector2(-clockDir.X, clockDir.Y);
                var baitAnchor = ClampToArena(bossPos + (clockDir * 6.5f));
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = baitAnchor,
                    RadiusYalms = 2.5f,
                    TargetPartyMask = (uint)selfSlot < 8u ? PartyBitMask.FromSlot(selfSlot) : PartyBitMask.All8,
                    Weight = 2.0f,
                    StartSec = world.NowSec,
                    EndSec = _activationSec,
                    IsMandatory = false
                });
            }
        }

        private bool RemoveEntity(ulong entityId)
        {
            for (var i = 0; i < _baitCount; i++)
            {
                if (_pendingEntityIds[i] != entityId)
                    continue;
                for (var j = i + 1; j < _baitCount; j++)
                    _pendingEntityIds[j - 1] = _pendingEntityIds[j];
                _pendingEntityIds[--_baitCount] = 0UL;
                return true;
            }
            return false;
        }
    }

    /// <summary>
    /// Wavelength Alpha/Beta partner stack timing tracker (orders 1..4).
    /// After all 8 Get Down baits resolve, guides matching-order partners together.
    /// </summary>
    private sealed class WavelengthAlphaBetaComponent : EncounterComponent
    {
        private readonly sbyte[] _polarity = new sbyte[8]; // +1 = Alpha, -1 = Beta
        private readonly float[] _expireAt = new float[8];
        private int _numBaits;

        public WavelengthAlphaBetaComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_polarity, 0, _polarity.Length);
            Array.Clear(_expireAt, 0, _expireAt.Length);
            _numBaits = 0;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidEnsembleAssemble)
                _numBaits = 0;
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId is not (SidWavelengthAlpha or SidWavelengthBeta))
                return;
            var slot = actor.PartySlot;
            if ((uint)slot >= 8u)
                return;

            _polarity[slot] = status.StatusId == SidWavelengthAlpha ? (sbyte)1 : (sbyte)-1;
            _expireAt[slot] = nowSec + status.RemainingSec;
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId is not (SidWavelengthAlpha or SidWavelengthBeta))
                return;
            var slot = actor.PartySlot;
            if ((uint)slot < 8u)
            {
                _polarity[slot] = 0;
                _expireAt[slot] = 0f;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidGetDownBait)
                _numBaits++;
        }

        public override void Update(in EncounterWorldView world)
        {
            var now = world.NowSec;
            for (var i = 0; i < world.Party.Length; i++)
            {
                ref readonly var member = ref world.Party[i];
                var slot = member.PartySlot >= 0 ? member.PartySlot : i;
                if ((uint)slot >= 8u)
                    continue;
                if (member.IsDead)
                {
                    _polarity[slot] = 0;
                    _expireAt[slot] = 0f;
                    continue;
                }
                if (world.TryGetStatus(member.EntityId, SidWavelengthAlpha, out var aSt) && aSt.RemainingSec > 0f)
                {
                    _polarity[slot] = 1;
                    _expireAt[slot] = now + aSt.RemainingSec;
                }
                else if (world.TryGetStatus(member.EntityId, SidWavelengthBeta, out var bSt) && bSt.RemainingSec > 0f)
                {
                    _polarity[slot] = -1;
                    _expireAt[slot] = now + bSt.RemainingSec;
                }
                else if (_polarity[slot] != 0 && now > _expireAt[slot] + 1.0f)
                {
                    _polarity[slot] = 0;
                    _expireAt[slot] = 0f;
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var selfSlot = world.PlayerSlot;
            if ((uint)selfSlot >= 8u || _polarity[selfSlot] == 0)
                return;

            var myPolarity = _polarity[selfSlot];
            var myExpire = _expireAt[selfSlot];
            var now = world.NowSec;
            if (myExpire <= now || (_numBaits < 8 && myExpire - now > 5.5f))
                return;

            for (var i = 0; i < world.Party.Length; i++)
            {
                ref readonly var member = ref world.Party[i];
                var slot = member.PartySlot >= 0 ? member.PartySlot : i;
                if (slot == selfSlot || (uint)slot >= 8u || _polarity[slot] == 0 || member.IsDead)
                    continue;

                var expireAt = _expireAt[slot];
                var remaining = expireAt - now;
                if (remaining > 5.5f || remaining <= 0f)
                    continue;

                var isPartner = _polarity[slot] == -myPolarity && MathF.Abs(expireAt - myExpire) < 2.2f;
                if (isPartner)
                {
                    sink.SubmitCoupledBand(new CoupledBandSpec
                    {
                        RuleId = SidWavelengthAlpha,
                        Kind = CoupledBandKind.PairDistanceBand,
                        PartnerEntityId = member.EntityId,
                        AnchorXZ = member.PosXZ,
                        MinDistanceYalms = 0f,
                        MaxDistanceYalms = 2f,
                        StartSec = now,
                        EndSec = expireAt,
                        Weight = 2.5f,
                        ActionId = SidWavelengthAlpha,
                        IsContinuous = true
                    });
                }
                else
                {
                    sink.SubmitHazard(HazardSpec.Circle(
                        member.PosXZ, 2.5f, MathF.Max(now, expireAt - 0.35f), expireAt,
                        HazardCertainty.AllyOwnedDynamic, member.EntityId, 0x56000000u ^ (uint)slot, dangerWeight: 2f, actionId: 0u));
                }
            }
        }
    }

    /// <summary>
    /// Let's Dance and Let's Dance Remix (half-room rect sequence driven by Frogtourage model states).
    /// BMR AnglesCardinals: [0]=-90deg(West), [1]=0deg(South), [2]=180deg(North), [3]=+90deg(East).
    /// </summary>
    private sealed class LetsDanceComponent : EncounterComponent
    {
        private struct Step
        {
            public Vector2 OriginXZ;
            public float FacingRad;
            public float EndSec;
            public bool IsShifted;
        }

        private readonly GetDownBaitComponent _bait;
        private readonly Step[] _queue = new Step[8];
        private int _count;
        private bool _isRemix;

        public LetsDanceComponent(EncounterModule module, GetDownBaitComponent bait) : base(module)
        {
            _bait = bait;
        }

        public override void Reset()
        {
            Array.Clear(_queue, 0, _queue.Length);
            _count = 0;
            _isRemix = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidLetsDance);
            sink.RegisterOwnedActionId(AidLetsDanceRemix);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidArcadyNightFever)
            {
                _isRemix = false;
                _count = 0;
            }
            else if (cast.ActionId == AidArcadyNightEncore)
            {
                _isRemix = true;
                _count = 0;
            }
        }

        public override void OnActorModelStateChanged(in EncounterActor actor, ushort oldState, ushort newState, float nowSec)
        {
            if (actor.DataId != OidFrogtourage || _count >= _queue.Length)
                return;

            float rot;
            if (newState == 5)
                rot = 89.999f * DegToRad;       // East
            else if (newState == 7)
                rot = -90.004f * DegToRad;      // West
            else if (_isRemix && newState == 31)
                rot = -0.003f * DegToRad;       // South
            else if (_isRemix && newState == 32)
                rot = MathF.PI;                 // North
            else
                return;

            var stepInterval = _isRemix ? 1.5f : 2.4f;
            var end = _count > 0 ? _queue[_count - 1].EndSec + stepInterval : nowSec + (_isRemix ? 26f : 26.1f);
            var pos = ArenaCenterXZ;
            var isShifted = false;
            var isOpposite = _count > 0 && IsSameDirection(_queue[0].FacingRad + MathF.PI, rot);

            if (_count == 1 && isOpposite)
            {
                pos += 5f * MechanicsMath.DirectionFromFacing(rot);
                isShifted = true;
            }

            _queue[_count++] = new Step { OriginXZ = pos, FacingRad = rot, EndSec = end, IsShifted = isShifted };
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is not (AidLetsDance or AidLetsDanceRemix) || _count == 0)
                return;

            PopFrontAndResync(nowSec);
        }

        public override void Update(in EncounterWorldView world)
        {
            while (_count > 0 && world.NowSec > _queue[0].EndSec + 1.5f)
                PopFrontAndResync(world.NowSec);
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0 || _bait.HasActiveBaits)
                return;

            ref readonly var cur = ref _queue[0];
            sink.SubmitHazard(HazardSpec.Rect(
                cur.OriginXZ, cur.FacingRad, 25f, 25f,
                MathF.Max(world.NowSec, cur.EndSec - 2.5f), cur.EndSec, backLengthYalms: 0f,
                id: 0x57000001u, dangerWeight: 2f, actionId: _isRemix ? AidLetsDanceRemix : AidLetsDance));

            if (_count >= 2)
            {
                ref readonly var next = ref _queue[1];
                sink.SubmitFutureHazard(HazardSpec.Rect(
                    next.OriginXZ, next.FacingRad, 25f, 25f,
                    cur.EndSec, next.EndSec, backLengthYalms: 0f,
                    id: 0x57000002u, dangerWeight: 2f, actionId: _isRemix ? AidLetsDanceRemix : AidLetsDance));
            }
        }

        private void PopFrontAndResync(float nowSec)
        {
            for (var i = 1; i < _count; i++)
                _queue[i - 1] = _queue[i];
            _queue[--_count] = default;

            if (_count == 0)
                return;

            var stepInterval = _isRemix ? 1.5f : 2.4f;
            for (var k = 0; k < _count; k++)
                _queue[k].EndSec = nowSec + ((k + 1) * stepInterval);

            var rot0 = _queue[0].FacingRad;
            if (_queue[0].IsShifted)
            {
                _queue[0].OriginXZ -= 5f * MechanicsMath.DirectionFromFacing(rot0);
                _queue[0].IsShifted = false;
            }

            // Only shift future _queue[1] when it is OPPOSITE to _queue[0] (never on consecutive same-side steps).
            if (_count >= 2 && !_queue[1].IsShifted)
            {
                var rot1 = _queue[1].FacingRad;
                if (IsSameDirection(rot0, rot1 + MathF.PI))
                {
                    _queue[1].OriginXZ += 5f * MechanicsMath.DirectionFromFacing(rot1);
                    _queue[1].IsShifted = true;
                }
            }
        }
    }

    /// <summary>
    /// Ride the Waves 8-lane moving exaflare rects.
    /// </summary>
    private sealed class RideTheWavesComponent : EncounterComponent
    {
        private struct Lane
        {
            public Vector2 OriginXZ;
            public float Length;
        }

        private static readonly float[] LaneX = [82.5f, 87.5f, 92.5f, 97.5f, 102.5f, 107.5f, 112.5f, 117.5f];
        private static readonly float[] LaneZ = [80f, 80f, 100f, 80f, 80f, 100f, 80f, 80f];
        private static readonly float[] LaneLen = [40f, 40f, 20f, 15f, 40f, 20f, 15f, 40f];

        private readonly Lane[] _lanes = new Lane[8];
        private bool _active;
        private float _activationSec;
        private int _numCasts;

        public RideTheWavesComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_lanes, 0, _lanes.Length);
            _active = false;
            _activationSec = 0f;
            _numCasts = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidRideTheWaves);
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            if (mapEffect.Index != 0x04 || _active)
                return;

            bool mirror;
            if (mapEffect.State == 0x02000200u)
                mirror = false;
            else if (mapEffect.State == 0x00800080u)
                mirror = true;
            else
                return;

            for (var i = 0; i < 8; i++)
            {
                var x = mirror ? (200f - LaneX[i]) : LaneX[i];
                _lanes[i] = new Lane { OriginXZ = new Vector2(x, LaneZ[i] - 35f), Length = LaneLen[i] };
            }
            _active = true;
            _activationSec = mapEffect.ObservedAtSec + 3.1f;
            _numCasts = 0;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (!_active || cast.ActionId != AidRideTheWaves)
                return;

            _numCasts++;
            _activationSec = nowSec + 2.0f;
            for (var i = 0; i < 8; i++)
                _lanes[i].OriginXZ += new Vector2(0f, 5f);

            if (_numCasts >= 16)
                _active = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && world.NowSec > _activationSec + 4.0f)
                _active = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;

            var start = MathF.Max(world.NowSec, _activationSec - 2.0f);
            for (var i = 0; i < 8; i++)
            {
                ref readonly var lane = ref _lanes[i];
                sink.SubmitHazard(HazardSpec.Rect(
                    lane.OriginXZ, 0f, lane.Length, 2.5f,
                    start, _activationSec, backLengthYalms: 0f,
                    id: 0x58000000u | (uint)i, dangerWeight: 2f, actionId: AidRideTheWaves));
                sink.SubmitFutureHazard(HazardSpec.Rect(
                    lane.OriginXZ + new Vector2(0f, 5f), 0f, lane.Length, 2.5f,
                    _activationSec, _activationSec + 2.0f, backLengthYalms: 0f,
                    id: 0x58000100u | (uint)i, dangerWeight: 2f, actionId: AidRideTheWaves));
            }
        }
    }

    /// <summary>
    /// Back-Up Dance frog cone baits (closest alive player per casting Frogtourage).
    /// </summary>
    private sealed class BackUpDanceComponent : EncounterComponent
    {
        private readonly ulong[] _sources = new ulong[4];
        private int _sourceCount;
        private float _activationSec;

        public BackUpDanceComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_sources, 0, _sources.Length);
            _sourceCount = 0;
            _activationSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidBackUpDanceVisual);
            sink.RegisterOwnedActionId(AidBackUpDance);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidBackUpDanceVisual)
                return;

            for (var i = 0; i < _sourceCount; i++)
            {
                if (_sources[i] == caster.EntityId)
                {
                    _activationSec = MathF.Max(_activationSec, (cast.EndSec > nowSec ? cast.EndSec : nowSec + 8.9f) + 0.6f);
                    return;
                }
            }

            if (_sourceCount < _sources.Length)
                _sources[_sourceCount++] = caster.EntityId;
            _activationSec = MathF.Max(_activationSec, (cast.EndSec > nowSec ? cast.EndSec : nowSec + 8.9f) + 0.6f);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidBackUpDance)
                return;

            // Remove only the resolving Frogtourage caster (never wipe remaining frogs on the first hit).
            for (var i = _sourceCount - 1; i >= 0; i--)
            {
                if (_sources[i] == caster.EntityId)
                {
                    _sources[i] = _sources[--_sourceCount];
                    _sources[_sourceCount] = 0UL;
                    break;
                }
            }
            if (_sourceCount == 0)
                _activationSec = 0f;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_sourceCount > 0 && world.NowSec > _activationSec + 1.5f)
            {
                _sourceCount = 0;
                _activationSec = 0f;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_sourceCount == 0)
                return;

            var selfId = world.Player.EntityId;
            var halfCone = 22.5f * DegToRad;
            var start = MathF.Max(world.NowSec, _activationSec - 3.0f);

            for (var i = 0; i < _sourceCount; i++)
            {
                if (!world.TryFindActor(_sources[i], out var src))
                    continue;

                var bestIdx = -1;
                var bestDistSq = float.MaxValue;
                for (var j = 0; j < world.Party.Length; j++)
                {
                    ref readonly var p = ref world.Party[j];
                    if (p.IsDead)
                        continue;
                    var dSq = Vector2.DistanceSquared(p.PosXZ, src.PosXZ);
                    if (dSq < bestDistSq)
                    {
                        bestDistSq = dSq;
                        bestIdx = j;
                    }
                }

                if (bestIdx < 0)
                    continue;
                ref readonly var closest = ref world.Party[bestIdx];
                if (closest.EntityId == selfId)
                    continue;

                var facing = MechanicsMath.FacingBetween(src.PosXZ, closest.PosXZ);
                sink.SubmitHazard(HazardSpec.Cone(
                    src.PosXZ, facing, 60f, halfCone,
                    start, _activationSec,
                    HazardCertainty.AllyOwnedDynamic, closest.EntityId, 0x59000000u ^ (uint)i, dangerWeight: 2f, actionId: AidBackUpDance));
            }
        }
    }

    /// <summary>
    /// Tracks Do the Hustle left/right half-room cone cleaves (42869/42870/42789/42788).
    /// </summary>
    private sealed class DoTheHustleComponent : EncounterComponent
    {
        private const int MaxCasts = 8;

        private struct HustleEntry
        {
            public bool Active;
            public ulong OwnerEntityId;
            public uint ActionId;
            public HazardSpec Spec;
        }

        private readonly HustleEntry[] _casts = new HustleEntry[MaxCasts];

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public DoTheHustleComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_casts, 0, _casts.Length);
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidDoTheHustle1);
            sink.RegisterOwnedActionId(AidDoTheHustle2);
            sink.RegisterOwnedActionId(AidDoTheHustle3);
            sink.RegisterOwnedActionId(AidDoTheHustle4);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is not (AidDoTheHustle1 or AidDoTheHustle2 or AidDoTheHustle3 or AidDoTheHustle4))
                return;

            var offset = cast.ActionId is AidDoTheHustle1 or AidDoTheHustle4 ? -MathF.PI * 0.5f : MathF.PI * 0.5f;
            var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var end = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5.0f;

            var slot = -1;
            for (var i = 0; i < MaxCasts; i++)
            {
                if (_casts[i].Active && _casts[i].OwnerEntityId == caster.EntityId && _casts[i].ActionId == cast.ActionId)
                {
                    slot = i;
                    break;
                }
                if (!_casts[i].Active && slot < 0)
                    slot = i;
            }
            if (slot < 0)
                return;

            _casts[slot] = new HustleEntry
            {
                Active = true,
                OwnerEntityId = caster.EntityId,
                ActionId = cast.ActionId,
                Spec = HazardSpec.Cone(
                    origin,
                    cast.RotationRad + offset,
                    50f,
                    90f * DegToRad,
                    nowSec,
                    end,
                    ownerEntityId: caster.EntityId,
                    id: cast.ActionId ^ ((uint)slot << 20),
                    dangerWeight: 2.0f,
                    actionId: cast.ActionId)
            };
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is not (AidDoTheHustle1 or AidDoTheHustle2 or AidDoTheHustle3 or AidDoTheHustle4))
                return;

            for (var i = 0; i < MaxCasts; i++)
            {
                if (_casts[i].Active && _casts[i].OwnerEntityId == caster.EntityId && _casts[i].ActionId == cast.ActionId)
                    _casts[i].Active = false;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = 0; i < MaxCasts; i++)
            {
                if (_casts[i].Active && world.NowSec > _casts[i].Spec.EndSec + 0.25f)
                    _casts[i].Active = false;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var earliestEnd = float.MaxValue;
            for (var i = 0; i < MaxCasts; i++)
            {
                if (_casts[i].Active && _casts[i].Spec.EndSec < earliestEnd)
                    earliestEnd = _casts[i].Spec.EndSec;
            }
            if (earliestEnd == float.MaxValue)
                return;

            for (var i = 0; i < MaxCasts; i++)
            {
                if (!_casts[i].Active)
                    continue;
                if (_casts[i].Spec.EndSec <= earliestEnd + 0.5f)
                {
                    sink.SubmitHazard(in _casts[i].Spec);
                }
                else
                {
                    var futureSpec = _casts[i].Spec with { StartSec = MathF.Max(world.NowSec, earliestEnd) };
                    sink.SubmitFutureHazard(in futureSpec);
                }
            }
        }
    }
}
