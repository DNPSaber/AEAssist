using System;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T06arkveld;

/// <summary>
/// Hand-authored ECS encounter script for T06Arkveld (duty 't06arkveld', Territory 1300, CFC 1043).
/// Covers rotating laser sweep, sweeping line curtains, triple-charge rush with staged concentric rings,
/// role-filtered dual towers with puddle bait gating, Wyvern's Vengeance trailing waves and cracked crystals,
/// Siegeflight wave staging, and spread/stack icon suppression.
/// </summary>
public sealed class T06arkveldEncounterScript : EcsEncounterModule
{
    public const string Key = "t06arkveld";
    public const uint MapTerritoryId = 1300u;
    public static readonly Vector2 ArenaCenterXZ = new(100f, 100f);
    public const float ArenaRadiusYalms = 20f;

    internal const uint OidBoss = 0x48E2u;
    internal const uint OidCrackedCrystalSmall = 0x48E3u;
    internal const uint OidCrackedCrystalBig = 0x48E4u;

    // Rotating laser sweep (Incident #3)
    internal const uint IconTurnRight = 501u;
    internal const uint IconTurnLeft = 502u;
    internal const uint AidLaserVisual = 45046u;
    internal const uint AidLaserFirst = 45048u;
    internal const uint AidLaserTick = 43875u;
    internal const uint AidLaserEnd = 43873u;

    // Exaflare curtain 1 (8x40 advancing wall)
    internal const uint AidExaflare1Visual = 43876u;
    internal const uint AidExaflare1First = 43877u;
    internal const uint AidExaflare1Rest = 43878u;

    // Sweeping line curtain 2 (40x8 center + 40x4 outward/inward bouncing lanes, Incidents #4 & #5)
    internal const uint AidCurtain2Visual = 43879u;
    internal const uint AidCurtain2Center = 43880u;
    internal const uint AidCurtain2Line = 43881u;
    internal const uint AidCurtain2Bounce = 43882u;
    internal const uint MapEffectCurtainBounceState = 524292u;

    // Triple-charge rush + concentric rings (Incidents #6 & #7)
    internal const uint AidRushTelegraph = 43841u;
    internal const uint AidRushFirst = 43842u;
    internal const uint AidRushRest = 43843u;
    internal const uint AidConcentricTelegraph = 45075u;
    internal const uint AidConcentric1 = 43844u;
    internal const uint AidConcentric2 = 43845u;
    internal const uint AidConcentric3 = 43846u;
    internal const uint AidConcentric4 = 43847u;

    // Dual towers + puddle baits (Incidents #1 & #8)
    internal const uint AidAethericResonance = 43852u;
    internal const uint AidTowerParty = 43853u;
    internal const uint AidTowerTank = 43854u;
    internal const uint AidGreaterResonance = 43855u;
    internal const uint AidTowerPuddle = 43856u;

    // Wyvern's Vengeance trailing circles + cracked crystal explosions
    internal const uint AidVengeanceFirst = 43860u;
    internal const uint AidVengeanceRest = 43861u;
    internal const uint AidCrystalSmallVisual = 43857u;
    internal const uint AidCrystalBigVisual = 43858u;
    internal const uint AidCrystalSmall = 44807u;
    internal const uint AidCrystalBig = 44808u;

    // Siegeflight + Wyvern's Radiance Sides (2-wave combo)
    internal const uint AidSiegeflightVisual1 = 43834u;
    internal const uint AidSiegeflightVisual2 = 43837u;
    internal const uint AidSiegeflightVisual3 = 45067u;
    internal const uint AidSiegeflightVisual4 = 45068u;
    internal const uint AidSiegeflightCenter1 = 43835u;
    internal const uint AidSiegeflightCenter2 = 43838u;
    internal const uint AidSiegeflightCenter3 = 45069u;
    internal const uint AidSiegeflightCenter4 = 45071u;
    internal const uint AidSiegeflightEcho1 = 45074u;
    internal const uint AidSiegeflightEcho2 = 45076u;
    internal const uint AidSiegeflightEcho3 = 45123u;
    internal const uint AidSiegeflightEcho4 = 45124u;
    internal const uint AidResonanceWide1 = 43836u;
    internal const uint AidResonanceWide2 = 45070u;
    internal const uint AidRadianceSides1 = 43839u;
    internal const uint AidRadianceSides2 = 43840u;
    internal const uint AidRadianceSides3 = 45072u;
    internal const uint AidRadianceSides4 = 45073u;

    // Spread / Stack
    internal const uint IconChainbladeCharge = 100u;
    internal const uint IconWildEnergy = 101u;
    internal const uint AidChainbladeChargeResolve = 44811u;
    internal const uint AidWildEnergy = 43866u;

    internal const float DegToRad = MathF.PI / 180f;
    internal const float RadToDeg = 180f / MathF.PI;

    public T06arkveldEncounterScript()
        : base(ArenaBoundsSpec.Circle(ArenaCenterXZ, ArenaRadiusYalms))
    {
        RegisterComponents();
    }

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(ArenaBoundsSpec.Circle(ArenaCenterXZ, ArenaRadiusYalms));
        b.Oid(OidBoss, 10, isBoss: true);

        // Raidwides (real AoE hazards are registered as explicit SimpleAoeComponents in RegisterComponents)
        b.CombatHint(CombatHintKind.Raidwide, actionId: 43869u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 43870u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 44790u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 44791u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 43886u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 45201u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // Explicit SimpleAoeComponents aligned with CN Lumina cast durations (CastLocation preserves offset helper origins and falls back to SourceActor when HasLocation is false).
        // Steeltail Thrust (60x3)
        ActivatePersistentComponent(new SimpleAoeComponent(this, 44804u, HazardShape.Rect, 60f, 3f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 3.6f, dangerWeight: 3f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 45064u, HazardShape.Rect, 60f, 3f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 3.0f, dangerWeight: 3f));

        // Wyvern's Ouroblade (180-deg cones)
        ActivatePersistentComponent(new SimpleAoeComponent(this, 43849u, HazardShape.Cone, 40f, 1.571f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 7.0f, dangerWeight: 3f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 43851u, HazardShape.Cone, 40f, 1.571f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 7.0f, dangerWeight: 3f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 45061u, HazardShape.Cone, 40f, 1.571f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 6.0f, dangerWeight: 3f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 45063u, HazardShape.Cone, 40f, 1.571f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 6.0f, dangerWeight: 3f));

        // Wyvern's Radiance Cleave (80x14)
        ActivatePersistentComponent(new SimpleAoeComponent(this, 43832u, HazardShape.Rect, 80f, 14f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 7.2f, dangerWeight: 3.5f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 43833u, HazardShape.Rect, 80f, 14f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 7.2f, dangerWeight: 3.5f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 45056u, HazardShape.Rect, 80f, 14f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 6.2f, dangerWeight: 3.5f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 45059u, HazardShape.Rect, 80f, 14f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 6.2f, dangerWeight: 3.5f));

        // Chainblade Blow (40x2)
        ActivatePersistentComponent(new SimpleAoeComponent(this, 43830u, HazardShape.Rect, 40f, 2f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 6.2f, dangerWeight: 3f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 43831u, HazardShape.Rect, 40f, 2f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 6.6f, dangerWeight: 3f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 45050u, HazardShape.Rect, 40f, 2f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 6.2f, dangerWeight: 3f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 45051u, HazardShape.Rect, 40f, 2f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 6.6f, dangerWeight: 3f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 45054u, HazardShape.Rect, 40f, 2f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 5.2f, dangerWeight: 3f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 45055u, HazardShape.Rect, 40f, 2f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 5.6f, dangerWeight: 3f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 45057u, HazardShape.Rect, 40f, 2f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 5.2f, dangerWeight: 3f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 45058u, HazardShape.Rect, 40f, 2f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 5.6f, dangerWeight: 3f));

        ActivatePersistentComponent(new WyvernsLaserSweepComponent(this));
        ActivatePersistentComponent(new WyvernsRadianceExaflare1Component(this));
        ActivatePersistentComponent(new WyvernsRadianceCurtain2Component(this));
        ActivatePersistentComponent(new WyvernsRadianceRushAndRingsComponent(this));
        ActivatePersistentComponent(new GuardianResonanceTowersComponent(this));
        ActivatePersistentComponent(new WyvernsVengeanceAndCrystalsComponent(this));
        ActivatePersistentComponent(new GuardianSiegeflightComponent(this));
        ActivatePersistentComponent(new StackWithIconComponent(this, IconChainbladeCharge, AidChainbladeChargeResolve, 6f, durationSec: 8.4f));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, AidWildEnergy, 6f, suppressHeadmarkerId: IconWildEnergy));
    }

    internal static Vector2 OrthoL(Vector2 v) => new(v.Y, -v.X);

    /// <summary>
    /// Tracks rotating beam sweep (Headmarker 501 CW / 502 CCW, 45046/45048 initial 60x3 beam,
    /// and 19 uncast 43875 sweep pulses at ~0.445s cadence and 0.0975 rad/step).
    /// Emits active beam plus immediate upcoming sweep steps so the solver moves behind the beam
    /// even when concurrent 43866 spreads are active.
    /// </summary>
    private sealed class WyvernsLaserSweepComponent : EncounterComponent
    {
        private const float BeamLengthYalms = 60f;
        private const float BeamHalfWidthYalms = 3.2f;
        private const float FirstTickDelaySec = 0.50f;
        private const float TickIntervalSec = 0.445f;
        private const float FirstTickJumpRad = 0.186f;
        private const float TickStepRad = 0.0975f;
        private const int TotalRepeatTicks = 19;
        private const int PreSweepActiveTicks = 6;
        private const int SweepingActiveTicks = 3;
        private const int TotalLookaheadTicks = TotalRepeatTicks;

        private bool _active;
        private bool _sweeping;
        private int _dirSign; // -1 = CW (Icon 501), +1 = CCW (Icon 502)
        private Vector2 _originXZ;
        private float _initialFacingRad;
        private float _currentFacingRad;
        private float _initialEndSec;
        private float _nextTickSec;
        private int _remainingTicks;

        public WyvernsLaserSweepComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _active = false;
            _sweeping = false;
            _dirSign = 0;
            _originXZ = Vector2.Zero;
            _initialFacingRad = 0f;
            _currentFacingRad = 0f;
            _initialEndSec = 0f;
            _nextTickSec = 0f;
            _remainingTicks = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedHeadmarkerId(IconTurnRight);
            sink.RegisterOwnedHeadmarkerId(IconTurnLeft);
            sink.RegisterOwnedActionId(AidLaserVisual);
            sink.RegisterOwnedActionId(AidLaserFirst);
            sink.RegisterOwnedActionId(AidLaserTick);
            sink.RegisterOwnedActionId(AidLaserEnd);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId == IconTurnRight)
                _dirSign = -1;
            else if (iconId == IconTurnLeft)
                _dirSign = 1;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidLaserFirst)
            {
                _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _initialFacingRad = cast.RotationRad;
                _currentFacingRad = cast.RotationRad;
                _initialEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 7.95f;
                _nextTickSec = _initialEndSec + FirstTickDelaySec;
                _remainingTicks = TotalRepeatTicks;
                _active = true;
                _sweeping = false;
            }
            else if (cast.ActionId == AidLaserVisual && !_active)
            {
                _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _initialFacingRad = cast.RotationRad;
                _currentFacingRad = cast.RotationRad;
                _initialEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 7.95f;
                _nextTickSec = _initialEndSec + FirstTickDelaySec;
                _remainingTicks = TotalRepeatTicks;
                _active = true;
                _sweeping = false;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidLaserFirst)
                BeginSweepAfterInitial(nowSec);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidLaserFirst)
            {
                BeginSweepAfterInitial(nowSec);
                return;
            }

            if (cast.ActionId == AidLaserEnd)
            {
                _active = false;
                _sweeping = false;
                _dirSign = 0;
                return;
            }

            if (cast.ActionId != AidLaserTick)
                return;

            var observedRot = cast.RotationRad;
            if (!_active)
            {
                _active = true;
                _sweeping = true;
                _originXZ = caster.PosXZ;
                _initialFacingRad = observedRot;
                _currentFacingRad = observedRot;
                _remainingTicks = TotalRepeatTicks;
            }

            if (_dirSign == 0)
            {
                var delta = MechanicsMath.NormalizeSignedAngle(observedRot - _initialFacingRad);
                if (MathF.Abs(delta) > 0.02f)
                    _dirSign = delta < 0f ? -1 : 1;
            }

            _sweeping = true;
            if (_remainingTicks > 0)
                _remainingTicks--;

            if (_remainingTicks <= 0)
            {
                _active = false;
                _sweeping = false;
                _dirSign = 0;
                return;
            }

            var dir = _dirSign != 0 ? _dirSign : -1;
            _currentFacingRad = MechanicsMath.NormalizeSignedAngle(observedRot + (TickStepRad * dir));
            _nextTickSec = nowSec + TickIntervalSec;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (!_active)
                return;

            var deadline = _sweeping ? _nextTickSec + 2.5f : _initialEndSec + 3.0f;
            if (world.NowSec > deadline)
            {
                _active = false;
                _sweeping = false;
                _dirSign = 0;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;

            var now = world.NowSec;
            if (!_sweeping)
            {
                var initEnd = MathF.Max(_initialEndSec, now + 0.30f);
                var initStart = MathF.Max(now, initEnd - 0.50f);
                sink.SubmitHazard(HazardSpec.Rect(
                    _originXZ, _initialFacingRad, BeamLengthYalms, BeamHalfWidthYalms,
                    initStart, initEnd, id: AidLaserFirst, dangerWeight: 4.5f, actionId: AidLaserFirst));

                if (_dirSign != 0)
                {
                    var dir = _dirSign;
                    var lookCount = Math.Min(TotalLookaheadTicks, _remainingTicks);
                    for (var k = 0; k < lookCount; k++)
                    {
                        var tickHit = initEnd + FirstTickDelaySec + (k * TickIntervalSec);
                        var tickFacing = MechanicsMath.NormalizeSignedAngle(
                            _initialFacingRad + ((FirstTickJumpRad + (k * TickStepRad)) * dir));
                        var startSec = MathF.Max(now, tickHit - 0.50f);
                        var spec = HazardSpec.Rect(
                            _originXZ, tickFacing, BeamLengthYalms, BeamHalfWidthYalms,
                            startSec, tickHit, id: AidLaserTick ^ (uint)(k + 1), dangerWeight: 4.5f, actionId: AidLaserTick) with
                        {
                            IsTrailingWave = true
                        };

                        if (k < PreSweepActiveTicks)
                            sink.SubmitHazard(in spec);
                        else
                            sink.SubmitFutureHazard(in spec);
                    }
                }
                return;
            }

            var sweepDir = _dirSign != 0 ? _dirSign : -1;
            var baseTickSec = MathF.Max(_nextTickSec, now + 0.25f);
            var totalEmit = Math.Min(TotalLookaheadTicks, _remainingTicks);
            for (var k = 0; k < totalEmit; k++)
            {
                var tickHit = baseTickSec + (k * TickIntervalSec);
                var tickFacing = MechanicsMath.NormalizeSignedAngle(_currentFacingRad + (k * TickStepRad * sweepDir));
                var startSec = MathF.Max(now, tickHit - 0.35f);
                var spec = HazardSpec.Rect(
                    _originXZ, tickFacing, BeamLengthYalms, BeamHalfWidthYalms,
                    startSec, tickHit, id: AidLaserTick ^ (uint)(k + 1), dangerWeight: 4.5f, actionId: AidLaserTick) with
                {
                    IsTrailingWave = true
                };

                if (k < SweepingActiveTicks)
                    sink.SubmitHazard(in spec);
                else
                    sink.SubmitFutureHazard(in spec);
            }
        }

        private void BeginSweepAfterInitial(float nowSec)
        {
            if (!_active || _sweeping)
                return;

            _sweeping = true;
            _nextTickSec = nowSec + FirstTickDelaySec;
            if (_dirSign != 0)
                _currentFacingRad = MechanicsMath.NormalizeSignedAngle(_initialFacingRad + (FirstTickJumpRad * _dirSign));
        }
    }

    /// <summary>
    /// Tracks advancing 8x40 wall waves (43876 visual, 43877 first cast, 43878 repeat 0.7s casts,
    /// 5 total steps at 8y advance and 2.6s cadence).
    /// </summary>
    private sealed class WyvernsRadianceExaflare1Component : EncounterComponent
    {
        private const int MaxLines = 4;
        private const float StepDistYalms = 8f;
        private const float StepIntervalSec = 2.6f;

        private struct ExaLine
        {
            public uint Id;
            public Vector2 NextPosXZ;
            public Vector2 AdvanceDirXZ;
            public float FacingRad;
            public float NextHitSec;
            public int Remaining;
        }

        private readonly ExaLine[] _lines = new ExaLine[MaxLines];
        private int _count;
        private uint _seq = 1u;

        public WyvernsRadianceExaflare1Component(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_lines, 0, _count);
            _count = 0;
            _seq = 1u;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidExaflare1Visual);
            sink.RegisterOwnedActionId(AidExaflare1First);
            sink.RegisterOwnedActionId(AidExaflare1Rest);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidExaflare1First)
            {
                if (_count >= MaxLines)
                    return;
                var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                var roundedDeg = MathF.Round(cast.RotationRad * RadToDeg);
                var dir = MechanicsMath.DirectionFromFacing(roundedDeg * DegToRad);
                _lines[_count++] = new ExaLine
                {
                    Id = AidExaflare1First ^ (_seq++ * 2654435761u),
                    NextPosXZ = pos,
                    AdvanceDirXZ = dir,
                    FacingRad = cast.RotationRad,
                    NextHitSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 2.5f,
                    Remaining = 5
                };
            }
            else if (cast.ActionId == AidExaflare1Rest)
            {
                var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 0.98f;
                for (var i = 0; i < _count; i++)
                {
                    if (Vector2.DistanceSquared(_lines[i].NextPosXZ, pos) <= 2.25f)
                    {
                        _lines[i].NextPosXZ = pos;
                        _lines[i].NextHitSec = MathF.Max(endSec, nowSec + 0.90f);
                        return;
                    }
                }
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is not (AidExaflare1First or AidExaflare1Rest))
                return;
            AdvanceLine(caster.PosXZ, cast, nowSec);
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is not (AidExaflare1First or AidExaflare1Rest))
                return;
            AdvanceLine(caster.PosXZ, cast, nowSec);
        }

        private void AdvanceLine(Vector2 casterPos, in ActorCastInfo cast, float nowSec)
        {
            var pos = cast.HasLocation ? cast.LocationXZ : casterPos;
            for (var i = 0; i < _count; i++)
            {
                if (Vector2.DistanceSquared(_lines[i].NextPosXZ, pos) <= 2.25f)
                {
                    _lines[i].Remaining--;
                    if (_lines[i].Remaining <= 0)
                    {
                        RemoveAt(i);
                    }
                    else
                    {
                        _lines[i].NextPosXZ = pos + (_lines[i].AdvanceDirXZ * StepDistYalms);
                        _lines[i].NextHitSec = nowSec + StepIntervalSec;
                    }
                    return;
                }
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _lines[i].NextHitSec + 4.0f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var now = world.NowSec;
            for (var i = 0; i < _count; i++)
            {
                ref readonly var l = ref _lines[i];
                var hitEnd = MathF.Max(l.NextHitSec, now + 0.25f);
                var startSec = MathF.Max(now, hitEnd - 0.50f);
                sink.SubmitHazard(HazardSpec.Rect(
                    l.NextPosXZ, l.FacingRad, 8f, 20f, startSec, hitEnd,
                    id: l.Id, dangerWeight: 3.5f, actionId: AidExaflare1First) with
                {
                    IsTrailingWave = true
                });

                var steps = Math.Min(2, l.Remaining - 1);
                for (var s = 1; s <= steps; s++)
                {
                    var hitAt = hitEnd + (s * StepIntervalSec);
                    sink.SubmitFutureHazard(HazardSpec.Rect(
                        l.NextPosXZ + (l.AdvanceDirXZ * (StepDistYalms * s)), l.FacingRad, 8f, 20f,
                        MathF.Max(now, hitAt - 0.50f), hitAt,
                        id: unchecked(l.Id + (uint)s), dangerWeight: 3f, actionId: AidExaflare1Rest));
                }
            }
        }

        private void RemoveAt(int index)
        {
            var rem = _count - index - 1;
            if (rem > 0) Array.Copy(_lines, index + 1, _lines, index, rem);
            _lines[--_count] = default;
        }
    }

    /// <summary>
    /// Tracks sweeping line curtains (43879 visual, 43880 40x8 center cast, 43881 40x4 0.7s sweeping pairs,
    /// 43882 40x4 bounce pair, and MapEffect state 524292 reversal).
    /// Anchors live casts at castPos (avoiding helper actorPos=(100,100) bug), holds live casts until
    /// ActionEffect/CastFinished (preventing 300ms premature expiry), and predicts upcoming waves ahead of 0.7s casts.
    /// </summary>
    private sealed class WyvernsRadianceCurtain2Component : EncounterComponent
    {
        private const int MaxLive = 8;
        private const int MaxSequences = 2;

        // Symmetric lateral offsets (yalms) from the 43880 center axis and cumulative hit delays from 43880 resolution.
        private static readonly float[] WaveOffsets =
        [
            0f,
            6f, 10f, 14f, 18f,
            18f, 14f, 10f, 6f, 2f,
            2f, 6f, 10f, 14f, 18f
        ];

        private static readonly float[] WaveDelaysSec =
        [
            0.0f,
            2.6f, 5.2f, 7.8f, 10.4f,
            13.0f, 15.1f, 17.7f, 20.3f, 22.9f,
            25.5f, 28.1f, 30.7f, 33.3f, 35.9f
        ];

        private struct LiveCast
        {
            public ulong CasterId;
            public uint ActionId;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float HalfWidth;
            public float EndSec;
        }

        private struct CurtainSeq
        {
            public Vector2 BaseOriginXZ;
            public Vector2 SideDirXZ;
            public float FacingRad;
            public float BaseEndSec;
            public int NextWaveIndex;
        }

        private readonly LiveCast[] _live = new LiveCast[MaxLive];
        private int _liveCount;
        private readonly CurtainSeq[] _seqs = new CurtainSeq[MaxSequences];
        private int _seqCount;

        public WyvernsRadianceCurtain2Component(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_live, 0, _liveCount);
            _liveCount = 0;
            Array.Clear(_seqs, 0, _seqCount);
            _seqCount = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidCurtain2Visual);
            sink.RegisterOwnedActionId(AidCurtain2Center);
            sink.RegisterOwnedActionId(AidCurtain2Line);
            sink.RegisterOwnedActionId(AidCurtain2Bounce);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var id = cast.ActionId;
            if (id is not (AidCurtain2Center or AidCurtain2Line or AidCurtain2Bounce))
                return;

            var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var halfWidth = id == AidCurtain2Center ? 4f : 2f;
            var fallbackDur = id == AidCurtain2Center ? 3.48f : (id == AidCurtain2Bounce ? 1.98f : 0.98f);
            var endSec = cast.EndSec > nowSec ? MathF.Max(cast.EndSec, nowSec + fallbackDur - 0.15f) : nowSec + fallbackDur;

            UpsertLive(caster.EntityId, id, origin, cast.RotationRad, halfWidth, endSec);

            if (id == AidCurtain2Center)
            {
                var dir = MechanicsMath.DirectionFromFacing(cast.RotationRad);
                var side = OrthoL(dir);
                var idx = FindSeqByFacing(cast.RotationRad);
                var seq = new CurtainSeq
                {
                    BaseOriginXZ = origin,
                    SideDirXZ = side,
                    FacingRad = cast.RotationRad,
                    BaseEndSec = endSec,
                    NextWaveIndex = 0
                };
                if (idx >= 0)
                    _seqs[idx] = seq;
                else if (_seqCount < MaxSequences)
                    _seqs[_seqCount++] = seq;
            }
            else
            {
                var idx = FindSeqByFacing(cast.RotationRad);
                if (idx >= 0)
                    ResyncSequenceToObservedCast(ref _seqs[idx], id, origin, endSec);
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var id = cast.ActionId;
            if (id is not (AidCurtain2Center or AidCurtain2Line or AidCurtain2Bounce))
                return;

            RemoveLive(caster.EntityId, id);

            for (var s = _seqCount - 1; s >= 0; s--)
            {
                if (MathF.Abs(MechanicsMath.NormalizeSignedAngle(_seqs[s].FacingRad - cast.RotationRad)) > 0.35f)
                    continue;

                if (id == AidCurtain2Center)
                {
                    _seqs[s].BaseEndSec = nowSec;
                    if (_seqs[s].NextWaveIndex < 1)
                        _seqs[s].NextWaveIndex = 1;
                }
                else
                {
                    var w = _seqs[s].NextWaveIndex;
                    if (w < WaveDelaysSec.Length)
                    {
                        var expected = _seqs[s].BaseEndSec + WaveDelaysSec[w];
                        if (MathF.Abs(nowSec - expected) <= 1.0f)
                            _seqs[s].BaseEndSec += (nowSec - expected) * 0.5f;
                        if (_liveCount == 0 && nowSec >= expected - 0.5f)
                            _seqs[s].NextWaveIndex++;
                    }
                    AdvanceSequence(_seqs, ref _seqCount, s, nowSec + 0.08f);
                }
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var id = cast.ActionId;
            if (id is not (AidCurtain2Center or AidCurtain2Line or AidCurtain2Bounce))
                return;
            RemoveLive(caster.EntityId, id);
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            if (mapEffect.State != MapEffectCurtainBounceState)
                return;

            for (var s = 0; s < _seqCount; s++)
            {
                if (_seqs[s].NextWaveIndex < 5)
                {
                    _seqs[s].NextWaveIndex = 5;
                    _seqs[s].BaseEndSec = (mapEffect.ObservedAtSec + 2.04f) - WaveDelaysSec[5];
                }
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            var now = world.NowSec;
            for (var i = _liveCount - 1; i >= 0; i--)
            {
                if (now > _live[i].EndSec + 1.2f)
                    RemoveLiveAt(i);
            }

            for (var s = _seqCount - 1; s >= 0; s--)
            {
                AdvanceSequence(_seqs, ref _seqCount, s, now);
                if (s < _seqCount && now > _seqs[s].BaseEndSec + WaveDelaysSec[WaveDelaysSec.Length - 1] + 2.0f)
                    RemoveSeqAt(s);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var now = world.NowSec;

            // 1. Always emit active live casts anchored at exact castPos.
            for (var i = 0; i < _liveCount; i++)
            {
                ref readonly var c = ref _live[i];
                var endSec = MathF.Max(c.EndSec, now + 0.25f);
                var startSec = MathF.Max(now, endSec - 0.50f);
                sink.SubmitHazard(HazardSpec.Rect(
                    c.OriginXZ, c.FacingRad, 40f, c.HalfWidth, startSec, endSec,
                    id: c.ActionId ^ (uint)(i + 1), dangerWeight: 4f, actionId: c.ActionId));
            }

            // 2. Emit predictive upcoming waves so the solver leaves lanes well ahead of 0.7s casts.
            for (var s = 0; s < _seqCount; s++)
            {
                ref readonly var seq = ref _seqs[s];
                for (var step = 0; step < 2; step++)
                {
                    var w = seq.NextWaveIndex + step;
                    if (w < 0 || w >= WaveOffsets.Length)
                        break;

                    var hitAt = seq.BaseEndSec + WaveDelaysSec[w];
                    if (hitAt <= now + 0.05f)
                        continue;

                    var endSec = MathF.Max(hitAt, now + 0.25f);
                    var offset = WaveOffsets[w];
                    var halfWidth = w == 0 ? 4f : 2f;
                    var actionId = w == 0 ? AidCurtain2Center : (w == 5 ? AidCurtain2Bounce : AidCurtain2Line);
                    var isImminent = step == 0 && (endSec - now) <= 2.4f;
                    var startSec = MathF.Max(now, endSec - (isImminent ? 1.8f : 0.6f));

                    if (offset < 0.1f)
                    {
                        if (!HasMatchingLive(seq.BaseOriginXZ, seq.FacingRad))
                        {
                            var spec = HazardSpec.Rect(
                                seq.BaseOriginXZ, seq.FacingRad, 40f, halfWidth, startSec, endSec,
                                id: actionId ^ (uint)((s * 64) + w + 100), dangerWeight: isImminent ? 3.8f : 2.5f, actionId: actionId);
                            if (isImminent)
                                sink.SubmitHazard(in spec);
                            else
                                sink.SubmitFutureHazard(in spec);
                        }
                    }
                    else
                    {
                        var posL = seq.BaseOriginXZ + (seq.SideDirXZ * offset);
                        var posR = seq.BaseOriginXZ - (seq.SideDirXZ * offset);
                        if (!HasMatchingLive(posL, seq.FacingRad))
                        {
                            var specL = HazardSpec.Rect(
                                posL, seq.FacingRad, 40f, halfWidth, startSec, endSec,
                                id: actionId ^ (uint)((s * 64) + (w * 2) + 200), dangerWeight: isImminent ? 3.8f : 2.5f, actionId: actionId);
                            if (isImminent)
                                sink.SubmitHazard(in specL);
                            else
                                sink.SubmitFutureHazard(in specL);
                        }
                        if (!HasMatchingLive(posR, seq.FacingRad))
                        {
                            var specR = HazardSpec.Rect(
                                posR, seq.FacingRad, 40f, halfWidth, startSec, endSec,
                                id: actionId ^ (uint)((s * 64) + (w * 2) + 201), dangerWeight: isImminent ? 3.8f : 2.5f, actionId: actionId);
                            if (isImminent)
                                sink.SubmitHazard(in specR);
                            else
                                sink.SubmitFutureHazard(in specR);
                        }
                    }
                }
            }
        }

        private void ResyncSequenceToObservedCast(ref CurtainSeq seq, uint actionId, Vector2 originXZ, float endSec)
        {
            var lateral = MathF.Abs(Vector2.Dot(originXZ - seq.BaseOriginXZ, seq.SideDirXZ));
            var startW = Math.Max(1, seq.NextWaveIndex);
            var endW = Math.Min(WaveOffsets.Length - 1, startW + 2);
            var bestW = -1;
            var bestErr = float.MaxValue;
            for (var w = startW; w <= endW; w++)
            {
                if (actionId == AidCurtain2Bounce && w != 5)
                    continue;
                var offErr = MathF.Abs(WaveOffsets[w] - lateral);
                var timeErr = MathF.Abs((seq.BaseEndSec + WaveDelaysSec[w]) - endSec);
                if (offErr <= 1.5f && timeErr < bestErr && timeErr <= 2.5f)
                {
                    bestErr = timeErr;
                    bestW = w;
                }
            }

            if (bestW >= 0)
            {
                seq.NextWaveIndex = bestW;
                seq.BaseEndSec = endSec - WaveDelaysSec[bestW];
            }
        }

        private static void AdvanceSequence(CurtainSeq[] seqs, ref int count, int idx, float nowSec)
        {
            while (seqs[idx].NextWaveIndex < WaveDelaysSec.Length
                && nowSec > seqs[idx].BaseEndSec + WaveDelaysSec[seqs[idx].NextWaveIndex] + 0.35f)
            {
                seqs[idx].NextWaveIndex++;
            }

            if (seqs[idx].NextWaveIndex >= WaveDelaysSec.Length)
            {
                var rem = count - idx - 1;
                if (rem > 0) Array.Copy(seqs, idx + 1, seqs, idx, rem);
                seqs[--count] = default;
            }
        }

        private int FindSeqByFacing(float facingRad)
        {
            for (var i = 0; i < _seqCount; i++)
            {
                if (MathF.Abs(MechanicsMath.NormalizeSignedAngle(_seqs[i].FacingRad - facingRad)) <= 0.35f)
                    return i;
            }
            return -1;
        }

        private bool HasMatchingLive(Vector2 originXZ, float facingRad)
        {
            for (var i = 0; i < _liveCount; i++)
            {
                if (MathF.Abs(MechanicsMath.NormalizeSignedAngle(_live[i].FacingRad - facingRad)) <= 0.35f
                    && Vector2.DistanceSquared(_live[i].OriginXZ, originXZ) <= 2.25f)
                {
                    return true;
                }
            }
            return false;
        }

        private void UpsertLive(ulong casterId, uint actionId, Vector2 origin, float facing, float halfWidth, float endSec)
        {
            for (var i = 0; i < _liveCount; i++)
            {
                if (_live[i].CasterId == casterId && _live[i].ActionId == actionId)
                {
                    _live[i].OriginXZ = origin;
                    _live[i].FacingRad = facing;
                    _live[i].HalfWidth = halfWidth;
                    _live[i].EndSec = endSec;
                    return;
                }
            }
            if (_liveCount < MaxLive)
            {
                _live[_liveCount++] = new LiveCast
                {
                    CasterId = casterId,
                    ActionId = actionId,
                    OriginXZ = origin,
                    FacingRad = facing,
                    HalfWidth = halfWidth,
                    EndSec = endSec
                };
            }
        }

        private void RemoveLive(ulong casterId, uint actionId)
        {
            for (var i = _liveCount - 1; i >= 0; i--)
            {
                if (_live[i].CasterId == casterId && _live[i].ActionId == actionId)
                    RemoveLiveAt(i);
            }
        }

        private void RemoveLiveAt(int index)
        {
            var rem = _liveCount - index - 1;
            if (rem > 0) Array.Copy(_live, index + 1, _live, index, rem);
            _live[--_liveCount] = default;
        }

        private void RemoveSeqAt(int index)
        {
            var rem = _seqCount - index - 1;
            if (rem > 0) Array.Copy(_seqs, index + 1, _seqs, index, rem);
            _seqs[--_seqCount] = default;
        }
    }

    /// <summary>
    /// Tracks triple-charge Rush (43841 2.2s telegraph -> delayed 43842/43843 resolution +6.05s later, xa=12)
    /// and staged concentric rings (45075 visual telegraph, 43844 r=8, 43845 8..14, 43846 14..20, 43847 20..26).
    /// Stages rings into imminent SubmitHazard vs future SubmitFutureHazard to prevent 12-donut ping-pong,
    /// and retains hazards until ActionEffect/CastFinished to eliminate ~300ms premature expiry.
    /// </summary>
    private sealed class WyvernsRadianceRushAndRingsComponent : EncounterComponent
    {
        private const int MaxCharges = 6;
        private const int MaxRings = 16;
        private const float ChargeHalfWidthYalms = 6f;
        private const float ChargeResolveDelayFromTelegraphStartSec = 6.05f;

        private struct ChargeEntry
        {
            public Vector2 OriginXZ;
            public Vector2 TargetXZ;
            public float FacingRad;
            public float Length;
            public float EndSec;
            public bool IsFirst;
        }

        private struct RingEntry
        {
            public ulong CasterId;
            public uint ActionId;
            public Vector2 CenterXZ;
            public float InnerRadius;
            public float OuterRadius;
            public float EndSec;
        }

        private readonly ChargeEntry[] _charges = new ChargeEntry[MaxCharges];
        private int _chargeCount;

        private readonly RingEntry[] _rings = new RingEntry[MaxRings];
        private int _ringCount;

        public WyvernsRadianceRushAndRingsComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_charges, 0, _chargeCount);
            _chargeCount = 0;
            Array.Clear(_rings, 0, _ringCount);
            _ringCount = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidRushTelegraph);
            sink.RegisterOwnedActionId(AidRushFirst);
            sink.RegisterOwnedActionId(AidRushRest);
            sink.RegisterOwnedActionId(AidConcentricTelegraph);
            sink.RegisterOwnedActionId(AidConcentric1);
            sink.RegisterOwnedActionId(AidConcentric2);
            sink.RegisterOwnedActionId(AidConcentric3);
            sink.RegisterOwnedActionId(AidConcentric4);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var id = cast.ActionId;
            if (id == AidRushTelegraph)
            {
                var target = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                var delta = target - caster.PosXZ;
                var len = delta.Length();
                if (len < 0.5f)
                    return;

                for (var i = 0; i < _chargeCount; i++)
                {
                    if (Vector2.DistanceSquared(_charges[i].OriginXZ, caster.PosXZ) <= 4f
                        && Vector2.DistanceSquared(_charges[i].TargetXZ, target) <= 4f)
                    {
                        return;
                    }
                }

                if (_chargeCount >= MaxCharges)
                    return;
                var isFirst = _chargeCount == 0;
                _charges[_chargeCount++] = new ChargeEntry
                {
                    OriginXZ = caster.PosXZ,
                    TargetXZ = target,
                    FacingRad = MechanicsMath.FacingFromDirection(delta),
                    Length = len,
                    EndSec = nowSec + ChargeResolveDelayFromTelegraphStartSec,
                    IsFirst = isFirst
                };
                return;
            }

            if (id == AidRushFirst)
            {
                var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5.97f;
                if (_chargeCount > 0 && _charges[0].IsFirst)
                {
                    _charges[0].EndSec = endSec;
                }
                else if (_chargeCount == 0)
                {
                    var target = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    var delta = target - caster.PosXZ;
                    var len = delta.Length();
                    if (len >= 0.5f)
                    {
                        _charges[_chargeCount++] = new ChargeEntry
                        {
                            OriginXZ = caster.PosXZ,
                            TargetXZ = target,
                            FacingRad = MechanicsMath.FacingFromDirection(delta),
                            Length = len,
                            EndSec = endSec,
                            IsFirst = true
                        };
                    }
                }
                return;
            }

            if (TryGetRingRadii(id, out var inner, out var outer, out var defaultDur))
            {
                var center = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                var endSec = cast.EndSec > nowSec ? MathF.Max(cast.EndSec, nowSec + defaultDur - 0.15f) : nowSec + defaultDur;
                UpsertRing(caster.EntityId, id, center, inner, outer, endSec);
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var id = cast.ActionId;
            if (id is AidRushFirst or AidRushRest)
            {
                if (_chargeCount > 0)
                    RemoveChargeAt(0);
                return;
            }

            if (id is AidConcentric1 or AidConcentric2 or AidConcentric3 or AidConcentric4)
            {
                var center = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                RemoveRing(caster.EntityId, id, center);
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var id = cast.ActionId;
            if (id is AidConcentric1 or AidConcentric2 or AidConcentric3 or AidConcentric4)
            {
                var center = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                RemoveRing(caster.EntityId, id, center);
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            var now = world.NowSec;
            for (var i = _chargeCount - 1; i >= 0; i--)
            {
                if (now > _charges[i].EndSec + 1.5f)
                    RemoveChargeAt(i);
            }
            for (var i = _ringCount - 1; i >= 0; i--)
            {
                if (now > _rings[i].EndSec + 1.5f)
                    RemoveRingAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var now = world.NowSec;

            for (var i = 0; i < _chargeCount; i++)
            {
                ref readonly var c = ref _charges[i];
                var endSec = MathF.Max(c.EndSec, now + 0.25f);
                var startSec = MathF.Max(now, endSec - 0.50f);
                var actionId = c.IsFirst ? AidRushFirst : AidRushRest;
                var spec = HazardSpec.Rect(
                    c.OriginXZ, c.FacingRad, c.Length, ChargeHalfWidthYalms,
                    startSec, endSec, id: AidRushFirst ^ (uint)(i + 1), dangerWeight: 4.5f, actionId: actionId);
                if (i == 0)
                    sink.SubmitHazard(in spec);
                else
                    sink.SubmitFutureHazard(in spec);
            }

            if (_ringCount == 0)
                return;

            var earliestRingEnd = MathF.Max(_rings[0].EndSec, now + 0.25f);
            for (var i = 0; i < _ringCount; i++)
            {
                ref readonly var r = ref _rings[i];
                var endSec = MathF.Max(r.EndSec, now + 0.25f);
                var startSec = MathF.Max(now, endSec - 0.45f);
                var id = r.ActionId ^ unchecked((uint)r.CasterId * 2654435761u) ^ (uint)(i + 1);
                var isImminent = (endSec <= earliestRingEnd + 0.65f) || (endSec <= now + 2.5f);

                var spec = r.InnerRadius > 0.1f
                    ? HazardSpec.Donut(r.CenterXZ, r.InnerRadius, r.OuterRadius, startSec, endSec, id: id, dangerWeight: 3.5f, actionId: r.ActionId)
                    : HazardSpec.Circle(r.CenterXZ, r.OuterRadius, startSec, endSec, id: id, dangerWeight: 3.5f, actionId: r.ActionId);

                if (isImminent)
                    sink.SubmitHazard(in spec);
                else if (endSec <= earliestRingEnd + 4.5f)
                    sink.SubmitFutureHazard(in spec);
            }
        }

        private static bool TryGetRingRadii(uint actionId, out float inner, out float outer, out float defaultDur)
        {
            switch (actionId)
            {
                case AidConcentric1:
                    inner = 0f; outer = 8f; defaultDur = 7.47f; return true;
                case AidConcentric2:
                    inner = 8f; outer = 14f; defaultDur = 9.47f; return true;
                case AidConcentric3:
                    inner = 14f; outer = 20f; defaultDur = 11.47f; return true;
                case AidConcentric4:
                    inner = 20f; outer = 26f; defaultDur = 13.47f; return true;
                default:
                    inner = 0f; outer = 0f; defaultDur = 0f; return false;
            }
        }

        private void UpsertRing(ulong casterId, uint actionId, Vector2 center, float inner, float outer, float endSec)
        {
            for (var i = 0; i < _ringCount; i++)
            {
                if (_rings[i].CasterId == casterId && casterId != 0UL && _rings[i].ActionId == actionId)
                {
                    _rings[i].CenterXZ = center;
                    _rings[i].EndSec = endSec;
                    SortRings();
                    return;
                }
            }
            if (_ringCount >= MaxRings)
                return;
            _rings[_ringCount++] = new RingEntry
            {
                CasterId = casterId,
                ActionId = actionId,
                CenterXZ = center,
                InnerRadius = inner,
                OuterRadius = outer,
                EndSec = endSec
            };
            SortRings();
        }

        private void SortRings()
        {
            for (var i = 1; i < _ringCount; i++)
            {
                var key = _rings[i];
                var j = i - 1;
                while (j >= 0 && _rings[j].EndSec > key.EndSec)
                {
                    _rings[j + 1] = _rings[j];
                    j--;
                }
                _rings[j + 1] = key;
            }
        }

        private void RemoveRing(ulong casterId, uint actionId, Vector2 centerXZ)
        {
            for (var i = _ringCount - 1; i >= 0; i--)
            {
                if (_rings[i].ActionId != actionId)
                    continue;
                if (casterId != 0UL && _rings[i].CasterId == casterId)
                {
                    RemoveRingAt(i);
                    return;
                }
            }
            for (var i = _ringCount - 1; i >= 0; i--)
            {
                if (_rings[i].ActionId == actionId && Vector2.DistanceSquared(_rings[i].CenterXZ, centerXZ) <= 2.25f)
                {
                    RemoveRingAt(i);
                    return;
                }
            }
        }

        private void RemoveChargeAt(int index)
        {
            var rem = _chargeCount - index - 1;
            if (rem > 0) Array.Copy(_charges, index + 1, _charges, index, rem);
            _charges[--_chargeCount] = default;
        }

        private void RemoveRingAt(int index)
        {
            var rem = _ringCount - index - 1;
            if (rem > 0) Array.Copy(_rings, index + 1, _rings, index, rem);
            _rings[--_ringCount] = default;
        }
    }

    /// <summary>
    /// Unified role-filtered dual-tower component for T06Arkveld:
    /// Tank towers (43854, r=4, non-tanks forbidden) and Party towers (43853, r=2, tanks forbidden),
    /// paired with 43856 bait puddles (r=6, 2 waves) and soak blocking from tower spawn until
    /// Wave 2 puddles lock. Emits a single unified SlotAssignmentSpec with inner soak margin so
    /// tanks never stop at r=3.998y or ping-pong into non-tank towers.
    /// </summary>
    private sealed class GuardianResonanceTowersComponent : EncounterComponent
    {
        private const int MaxTowers = 8;
        private const int MaxPuddles = 24;
        private const float SoakInnerMarginYalms = 0.75f;
        private const float PuddleRadiusYalms = 6f;
        private const float PuddleDurationSec = 3.98f;
        private const float FirstBaitLeadSec = 3.0f;
        private const float NextBaitCadenceSec = 3.1f;
        private const float WaveMergeGapSec = 1.2f;
        private const float Wave2SettleGraceSec = 0.12f;
        private const float BaitFallbackRemainingSec = 5.5f;
        private const float TankTowerBlockRadiusYalms = 5.0f;
        private const float PartyTowerBlockRadiusYalms = 4.5f;

        private struct TowerEntry
        {
            public ulong CasterId;
            public uint ActionId;
            public Vector2 PosXZ;
            public float Radius;
            public float EndSec;
            public bool IsTankTower;
        }

        private struct PuddleEntry
        {
            public ulong CasterId;
            public Vector2 PosXZ;
            public float EndSec;
        }

        private readonly TowerEntry[] _towers = new TowerEntry[MaxTowers];
        private int _towerCount;
        private readonly PuddleEntry[] _puddles = new PuddleEntry[MaxPuddles];
        private int _puddleCount;
        private float _phaseStartSec;
        private int _puddleWaveCount;
        private float _lastWaveStartSec = float.NegativeInfinity;
        private int _currentWaveCastCount;
        private bool _puddlesBaitEnded;

        public GuardianResonanceTowersComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_towers, 0, _towerCount);
            _towerCount = 0;
            Array.Clear(_puddles, 0, _puddleCount);
            _puddleCount = 0;
            ResetBaitPhaseState();
        }

        private void ResetBaitPhaseState()
        {
            _phaseStartSec = 0f;
            _puddleWaveCount = 0;
            _lastWaveStartSec = float.NegativeInfinity;
            _currentWaveCastCount = 0;
            _puddlesBaitEnded = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidAethericResonance);
            sink.RegisterOwnedActionId(AidTowerParty);
            sink.RegisterOwnedActionId(AidTowerTank);
            sink.RegisterOwnedActionId(AidGreaterResonance);
            sink.RegisterOwnedActionId(AidTowerPuddle);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var id = cast.ActionId;
            if (id is AidTowerTank or AidTowerParty)
            {
                if (_towerCount == 0)
                {
                    ResetBaitPhaseState();
                    _phaseStartSec = nowSec;
                }

                var entry = new TowerEntry
                {
                    CasterId = caster.EntityId,
                    ActionId = id,
                    PosXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                    Radius = id == AidTowerTank ? 4f : 2f,
                    EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 12.98f,
                    IsTankTower = id == AidTowerTank
                };
                UpsertTower(in entry);
            }
            else if (id == AidTowerPuddle)
            {
                var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + PuddleDurationSec;
                UpsertPuddle(caster.EntityId, pos, endSec);

                if (_puddleWaveCount == 0 || (nowSec - _lastWaveStartSec) > WaveMergeGapSec)
                {
                    _puddleWaveCount++;
                    _lastWaveStartSec = nowSec;
                    _currentWaveCastCount = 1;
                }
                else
                {
                    _currentWaveCastCount++;
                }

                if (!_puddlesBaitEnded && _towerCount > 0 && _puddleWaveCount >= 2 && _currentWaveCastCount >= 8)
                {
                    _puddlesBaitEnded = true;
                }
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var id = cast.ActionId;
            if (id is AidTowerTank or AidTowerParty)
                RemoveTowerByCaster(caster.EntityId);
            else if (id == AidTowerPuddle)
                RemovePuddleByCaster(caster.EntityId);
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var id = cast.ActionId;
            if (id is AidTowerTank or AidTowerParty)
                RemoveTowerByCaster(caster.EntityId);
            else if (id == AidTowerPuddle)
                RemovePuddleByCaster(caster.EntityId);
        }

        public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var id = cast.ActionId;
            if (id is AidTowerTank or AidTowerParty)
                RemoveTowerByCaster(caster.EntityId);
            else if (id == AidTowerPuddle)
                RemovePuddleByCaster(caster.EntityId);
        }

        public override void Update(in EncounterWorldView world)
        {
            var now = world.NowSec;
            for (var i = _towerCount - 1; i >= 0; i--)
            {
                if (now > _towers[i].EndSec + 1.2f)
                    RemoveTowerAt(i);
            }
            for (var i = _puddleCount - 1; i >= 0; i--)
            {
                if (now > _puddles[i].EndSec + 1.0f)
                    RemovePuddleAt(i);
            }
            if (_towerCount == 0)
            {
                ResetBaitPhaseState();
            }
            else if (!_puddlesBaitEnded && HasBaitPhaseCompleted(now, GetEarliestTowerEndSec(now)))
            {
                _puddlesBaitEnded = true;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var now = world.NowSec;

            // Emit active 43856 puddle hazards first.
            for (var i = 0; i < _puddleCount; i++)
            {
                ref readonly var p = ref _puddles[i];
                var endSec = MathF.Max(p.EndSec, now + 0.25f);
                var startSec = MathF.Max(now, endSec - 0.35f);
                sink.SubmitHazard(HazardSpec.Circle(
                    p.PosXZ, PuddleRadiusYalms, startSec, endSec,
                    id: AidTowerPuddle ^ unchecked((uint)p.CasterId * 2654435761u) ^ (uint)(i + 1),
                    dangerWeight: 4.5f, actionId: AidTowerPuddle));
            }

            if (_towerCount == 0)
                return;

            var tankMask = PartyBitMask.Empty;
            for (var i = 0; i < world.Party.Length; i++)
            {
                if (world.Party[i].Role == JobRole.Tank)
                    tankMask = tankMask.With(i);
            }
            var hasTanks = !tankMask.IsEmpty;
            var nonTankMask = PartyBitMask.All8 & ~tankMask;
            var earliestRaw = GetEarliestTowerEndSec(now);
            var blockAll = !HasBaitPhaseCompleted(now, earliestRaw);
            var nextBaitSec = _puddleWaveCount == 0
                ? _phaseStartSec + FirstBaitLeadSec
                : _lastWaveStartSec + NextBaitCadenceSec;
            var selfSlot = world.PlayerSlot;

            var slots = default(SlotCandidateBuffer8);
            byte slotCount = 0;
            var earliest = float.MaxValue;

            for (var i = 0; i < _towerCount; i++)
            {
                ref readonly var t = ref _towers[i];
                var endSec = MathF.Max(t.EndSec, now + 0.25f);
                if (endSec < earliest)
                    earliest = endSec;

                var forbidden = blockAll
                    ? PartyBitMask.All8
                    : (hasTanks ? (t.IsTankTower ? nonTankMask : tankMask) : PartyBitMask.Empty);

                var selfForbidden = selfSlot >= 0 && forbidden.Has(selfSlot);
                if (selfForbidden)
                {
                    var hazRadius = blockAll
                        ? (t.IsTankTower ? TankTowerBlockRadiusYalms : PartyTowerBlockRadiusYalms)
                        : t.Radius;
                    var hazStart = blockAll
                        ? MathF.Min(endSec, MathF.Max(now + 0.15f, nextBaitSec - 0.35f))
                        : MathF.Max(now, endSec - 0.50f);
                    var hazActionId = blockAll ? AidTowerPuddle : t.ActionId;
                    sink.SubmitHazard(HazardSpec.Circle(
                        t.PosXZ, hazRadius, hazStart, endSec,
                        id: t.ActionId ^ (uint)(i + 1), dangerWeight: 4f, actionId: hazActionId));
                }

                if (slotCount < 8)
                {
                    var innerCoreR = MathF.Max(0.8f, t.Radius - SoakInnerMarginYalms);
                    slots[slotCount] = new SlotCandidateSpec
                    {
                        SlotIndex = slotCount,
                        AnchorXZ = t.PosXZ,
                        CoreRadiusYalms = innerCoreR,
                        AllowedPositions = PartyPositionMask.All,
                        ForbiddenPartyMask = forbidden,
                        IsVitalSlot = true
                    };
                    slotCount++;
                }
            }

            if (slotCount > 0 && !blockAll)
            {
                sink.SubmitSlotAssignment(new SlotAssignmentSpec
                {
                    RuleId = AidTowerTank,
                    StageIndex = 0,
                    Mode = SlotAssignmentMode.PriorityQueue,
                    SlotCount = slotCount,
                    Slots = slots,
                    ResolveAtSec = earliest,
                    AllowedPartyMask = PartyBitMask.All8,
                    IsSingleSoakerTowerSet = true
                });
            }
        }

        private bool HasBaitPhaseCompleted(float nowSec, float earliestTowerEndSec) =>
            _puddlesBaitEnded
            || (_puddleWaveCount >= 2
                && (_currentWaveCastCount >= 8 || (nowSec - _lastWaveStartSec) >= Wave2SettleGraceSec))
            || (earliestTowerEndSec - nowSec) <= BaitFallbackRemainingSec;

        private float GetEarliestTowerEndSec(float fallbackNowSec)
        {
            var earliest = float.MaxValue;
            for (var i = 0; i < _towerCount; i++)
            {
                if (_towers[i].EndSec < earliest)
                    earliest = _towers[i].EndSec;
            }
            return earliest < float.MaxValue ? earliest : fallbackNowSec;
        }

        private void UpsertTower(in TowerEntry entry)
        {
            for (var i = 0; i < _towerCount; i++)
            {
                if (_towers[i].CasterId == entry.CasterId && entry.CasterId != 0UL)
                {
                    _towers[i] = entry;
                    return;
                }
            }
            if (_towerCount < MaxTowers)
                _towers[_towerCount++] = entry;
        }

        private void UpsertPuddle(ulong casterId, Vector2 posXZ, float endSec)
        {
            if (casterId != 0UL)
            {
                for (var i = 0; i < _puddleCount; i++)
                {
                    if (_puddles[i].CasterId == casterId)
                    {
                        _puddles[i] = new PuddleEntry { CasterId = casterId, PosXZ = posXZ, EndSec = endSec };
                        return;
                    }
                }
            }
            if (_puddleCount < MaxPuddles)
            {
                _puddles[_puddleCount++] = new PuddleEntry
                {
                    CasterId = casterId,
                    PosXZ = posXZ,
                    EndSec = endSec
                };
            }
        }

        private void RemoveTowerByCaster(ulong casterId)
        {
            for (var i = _towerCount - 1; i >= 0; i--)
            {
                if (_towers[i].CasterId == casterId)
                    RemoveTowerAt(i);
            }
            if (_towerCount == 0)
                ResetBaitPhaseState();
        }

        private void RemovePuddleByCaster(ulong casterId)
        {
            for (var i = _puddleCount - 1; i >= 0; i--)
            {
                if (_puddles[i].CasterId == casterId)
                    RemovePuddleAt(i);
            }
        }

        private void RemoveTowerAt(int index)
        {
            var rem = _towerCount - index - 1;
            if (rem > 0) Array.Copy(_towers, index + 1, _towers, index, rem);
            _towers[--_towerCount] = default;
        }

        private void RemovePuddleAt(int index)
        {
            var rem = _puddleCount - index - 1;
            if (rem > 0) Array.Copy(_puddles, index + 1, _puddles, index, rem);
            _puddles[--_puddleCount] = default;
        }
    }

    /// <summary>
    /// Tracks Wyvern's Vengeance trailing circle lines (43860 initial + uncast 43861 repeats,
    /// r=6, 8y step, 1.55s cadence, 3 steps) and Cracked Crystal explosions (43857/43858 visuals,
    /// 44807 r=6 and 44808 r=12 real casts).
    /// </summary>
    private sealed class WyvernsVengeanceAndCrystalsComponent : EncounterComponent
    {
        private const int MaxLines = 16;
        private const int MaxCrystals = 16;
        private const float StepDistYalms = 8f;
        private const float StepIntervalSec = 1.55f;

        private struct VengeanceLine
        {
            public uint Id;
            public Vector2 NextPosXZ;
            public Vector2 DirXZ;
            public float NextHitSec;
            public int Remaining;
        }

        private struct CrystalCast
        {
            public ulong CasterId;
            public uint ActionId;
            public Vector2 PosXZ;
            public float Radius;
            public float EndSec;
        }

        private readonly VengeanceLine[] _lines = new VengeanceLine[MaxLines];
        private int _lineCount;
        private uint _seq = 1u;

        private readonly CrystalCast[] _crystals = new CrystalCast[MaxCrystals];
        private int _crystalCount;

        public WyvernsVengeanceAndCrystalsComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_lines, 0, _lineCount);
            _lineCount = 0;
            _seq = 1u;
            Array.Clear(_crystals, 0, _crystalCount);
            _crystalCount = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidVengeanceFirst);
            sink.RegisterOwnedActionId(AidVengeanceRest);
            sink.RegisterOwnedActionId(AidCrystalSmallVisual);
            sink.RegisterOwnedActionId(AidCrystalBigVisual);
            sink.RegisterOwnedActionId(AidCrystalSmall);
            sink.RegisterOwnedActionId(AidCrystalBig);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var id = cast.ActionId;
            if (id == AidVengeanceFirst)
            {
                if (_lineCount < MaxLines)
                {
                    var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    var roundedDeg = MathF.Round(cast.RotationRad * RadToDeg);
                    _lines[_lineCount++] = new VengeanceLine
                    {
                        Id = id ^ (_seq++ * 2654435761u),
                        NextPosXZ = pos,
                        DirXZ = MechanicsMath.DirectionFromFacing(roundedDeg * DegToRad),
                        NextHitSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4.98f,
                        Remaining = 3
                    };
                }
            }
            else if (id is AidCrystalSmall or AidCrystalBig)
            {
                var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                var radius = id == AidCrystalBig ? 12f : 6f;
                var endSec = cast.EndSec > nowSec ? MathF.Max(cast.EndSec, nowSec + 1.85f) : nowSec + 1.97f;
                for (var i = 0; i < _crystalCount; i++)
                {
                    if (_crystals[i].CasterId == caster.EntityId && caster.EntityId != 0UL)
                    {
                        _crystals[i].PosXZ = pos;
                        _crystals[i].EndSec = endSec;
                        return;
                    }
                }
                if (_crystalCount < MaxCrystals)
                {
                    _crystals[_crystalCount++] = new CrystalCast
                    {
                        CasterId = caster.EntityId,
                        ActionId = id,
                        PosXZ = pos,
                        Radius = radius,
                        EndSec = endSec
                    };
                }
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var id = cast.ActionId;
            if (id is AidVengeanceFirst or AidVengeanceRest)
            {
                var loc = id == AidVengeanceFirst ? caster.PosXZ : (cast.HasLocation ? cast.LocationXZ : caster.PosXZ);
                for (var i = 0; i < _lineCount; i++)
                {
                    if (Vector2.DistanceSquared(_lines[i].NextPosXZ, loc) <= 2.25f)
                    {
                        _lines[i].Remaining--;
                        if (_lines[i].Remaining <= 0)
                        {
                            RemoveLineAt(i);
                        }
                        else
                        {
                            _lines[i].NextPosXZ = loc + (_lines[i].DirXZ * StepDistYalms);
                            _lines[i].NextHitSec = nowSec + StepIntervalSec;
                        }
                        return;
                    }
                }
            }
            else if (id is AidCrystalSmall or AidCrystalBig)
            {
                RemoveCrystalByCaster(caster.EntityId);
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidCrystalSmall or AidCrystalBig)
                RemoveCrystalByCaster(caster.EntityId);
        }

        public override void Update(in EncounterWorldView world)
        {
            var now = world.NowSec;
            for (var i = _lineCount - 1; i >= 0; i--)
            {
                if (now > _lines[i].NextHitSec + 2.5f)
                    RemoveLineAt(i);
            }
            for (var i = _crystalCount - 1; i >= 0; i--)
            {
                if (now > _crystals[i].EndSec + 1.2f)
                    RemoveCrystalAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var now = world.NowSec;

            for (var i = 0; i < _lineCount; i++)
            {
                ref readonly var l = ref _lines[i];
                var hitEnd = MathF.Max(l.NextHitSec, now + 0.25f);
                sink.SubmitTrailingWave(new TrailingWaveSpec
                {
                    WaveId = l.Id,
                    OriginXZ = l.NextPosXZ,
                    DirectionXZ = l.DirXZ,
                    RadiusYalms = 6f,
                    StepDistanceYalms = StepDistYalms,
                    IntervalSec = StepIntervalSec,
                    FirstHitAtSec = hitEnd,
                    RemainingSteps = l.Remaining
                });

                var startSec = MathF.Max(now, hitEnd - 0.45f);
                sink.SubmitHazard(HazardSpec.Circle(
                    l.NextPosXZ, 6f, startSec, hitEnd,
                    id: l.Id, dangerWeight: 3.5f, isTrailingWave: true, actionId: AidVengeanceFirst));

                var steps = Math.Min(2, l.Remaining - 1);
                for (var s = 1; s <= steps; s++)
                {
                    var hitAt = hitEnd + (s * StepIntervalSec);
                    sink.SubmitFutureHazard(HazardSpec.Circle(
                        l.NextPosXZ + (l.DirXZ * (StepDistYalms * s)), 6f,
                        MathF.Max(now, hitAt - 0.45f), hitAt,
                        id: unchecked(l.Id + (uint)s), dangerWeight: 3f, isTrailingWave: true, actionId: AidVengeanceRest));
                }
            }

            for (var i = 0; i < _crystalCount; i++)
            {
                ref readonly var c = ref _crystals[i];
                var endSec = MathF.Max(c.EndSec, now + 0.25f);
                var startSec = MathF.Max(now, endSec - 0.45f);
                sink.SubmitHazard(HazardSpec.Circle(
                    c.PosXZ, c.Radius, startSec, endSec,
                    id: c.ActionId ^ (uint)(i + 1), dangerWeight: 4f, actionId: c.ActionId));
            }
        }

        private void RemoveCrystalByCaster(ulong casterId)
        {
            for (var i = _crystalCount - 1; i >= 0; i--)
            {
                if (_crystals[i].CasterId == casterId)
                    RemoveCrystalAt(i);
            }
        }

        private void RemoveLineAt(int index)
        {
            var rem = _lineCount - index - 1;
            if (rem > 0) Array.Copy(_lines, index + 1, _lines, index, rem);
            _lines[--_lineCount] = default;
        }

        private void RemoveCrystalAt(int index)
        {
            var rem = _crystalCount - index - 1;
            if (rem > 0) Array.Copy(_crystals, index + 1, _crystals, index, rem);
            _crystals[--_crystalCount] = default;
        }
    }

    /// <summary>
    /// Tracks Guardian/Wyvern Siegeflight 2-wave combos (center 40x4 -> wide 40x8 or sides 40x9),
    /// staging Wave 1 via SubmitHazard and Wave 2 via SubmitFutureHazard so concurrent center + sides
    /// do not simultaneously block the entire arena.
    /// </summary>
    private sealed class GuardianSiegeflightComponent : EncounterComponent
    {
        private const int MaxEntries = 8;

        private struct Entry
        {
            public ulong CasterId;
            public uint ActionId;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float HalfWidth;
            public float EndSec;
        }

        private readonly Entry[] _entries = new Entry[MaxEntries];
        private int _count;

        public GuardianSiegeflightComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_entries, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidSiegeflightVisual1);
            sink.RegisterOwnedActionId(AidSiegeflightVisual2);
            sink.RegisterOwnedActionId(AidSiegeflightVisual3);
            sink.RegisterOwnedActionId(AidSiegeflightVisual4);
            sink.RegisterOwnedActionId(AidSiegeflightCenter1);
            sink.RegisterOwnedActionId(AidSiegeflightCenter2);
            sink.RegisterOwnedActionId(AidSiegeflightCenter3);
            sink.RegisterOwnedActionId(AidSiegeflightCenter4);
            sink.RegisterOwnedActionId(AidSiegeflightEcho1);
            sink.RegisterOwnedActionId(AidSiegeflightEcho2);
            sink.RegisterOwnedActionId(AidSiegeflightEcho3);
            sink.RegisterOwnedActionId(AidSiegeflightEcho4);
            sink.RegisterOwnedActionId(AidResonanceWide1);
            sink.RegisterOwnedActionId(AidResonanceWide2);
            sink.RegisterOwnedActionId(AidRadianceSides1);
            sink.RegisterOwnedActionId(AidRadianceSides2);
            sink.RegisterOwnedActionId(AidRadianceSides3);
            sink.RegisterOwnedActionId(AidRadianceSides4);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var id = cast.ActionId;
            float halfWidth;
            float defaultDur;
            switch (id)
            {
                case AidSiegeflightCenter1:
                case AidSiegeflightCenter2:
                case AidSiegeflightCenter3:
                case AidSiegeflightCenter4:
                    halfWidth = 4f;
                    defaultDur = 5.5f;
                    break;
                case AidResonanceWide1:
                case AidResonanceWide2:
                    halfWidth = 8f;
                    defaultDur = 9.0f;
                    break;
                case AidRadianceSides1:
                case AidRadianceSides2:
                case AidRadianceSides3:
                case AidRadianceSides4:
                    halfWidth = 9f;
                    defaultDur = 9.0f;
                    break;
                default:
                    return;
            }

            if (_count >= MaxEntries)
                return;

            var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + defaultDur;
            _entries[_count++] = new Entry
            {
                CasterId = caster.EntityId,
                ActionId = id,
                OriginXZ = origin,
                FacingRad = cast.RotationRad,
                HalfWidth = halfWidth,
                EndSec = endSec
            };

            for (var i = 1; i < _count; i++)
            {
                var key = _entries[i];
                var j = i - 1;
                while (j >= 0 && _entries[j].EndSec > key.EndSec)
                {
                    _entries[j + 1] = _entries[j];
                    j--;
                }
                _entries[j + 1] = key;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec) =>
            RemoveByCasterAndAction(caster.EntityId, cast.ActionId);

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec) =>
            RemoveByCasterAndAction(caster.EntityId, cast.ActionId);

        public override void Update(in EncounterWorldView world)
        {
            var now = world.NowSec;
            for (var i = _count - 1; i >= 0; i--)
            {
                if (now > _entries[i].EndSec + 1.2f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0)
                return;

            var now = world.NowSec;
            var earliestEnd = MathF.Max(_entries[0].EndSec, now + 0.25f);
            for (var i = 0; i < _count; i++)
            {
                ref readonly var e = ref _entries[i];
                var endSec = MathF.Max(e.EndSec, now + 0.25f);
                var startSec = MathF.Max(now, endSec - 0.50f);
                var spec = HazardSpec.Rect(
                    e.OriginXZ, e.FacingRad, 40f, e.HalfWidth, startSec, endSec,
                    id: e.ActionId ^ (uint)(i + 1), dangerWeight: 3.5f, actionId: e.ActionId);
                if (endSec <= earliestEnd + 0.35f)
                    sink.SubmitHazard(in spec);
                else
                    sink.SubmitFutureHazard(in spec);
            }
        }

        private void RemoveByCasterAndAction(ulong casterId, uint actionId)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (_entries[i].CasterId == casterId && _entries[i].ActionId == actionId)
                    RemoveAt(i);
            }
        }

        private void RemoveAt(int index)
        {
            var rem = _count - index - 1;
            if (rem > 0) Array.Copy(_entries, index + 1, _entries, index, rem);
            _entries[--_count] = default;
        }
    }
}
