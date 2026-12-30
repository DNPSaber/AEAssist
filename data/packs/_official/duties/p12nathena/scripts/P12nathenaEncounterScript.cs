using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.P12nathena;

/// <summary>
/// Encounter script for 'p12nathena' (Anabaseios: The Twelfth Circle Normal, T1153 / C942).
/// Grounded in live FFLogs kills (8HBt2gqrGfzFwnJM#15, CYdKcrbjN4W13Jfv#4) and Lumina CN rows.
/// Strictly excludes P12S Savage IDs (33498-33613, 34435, tether 9).
/// AutoHazardSensor retains Omen-backed Superchain Burst (33469) and Superchain Coil (33470).
/// </summary>
public sealed class P12nathenaEncounterScript : EcsEncounterModule
{
    public const string Key = "p12nathena";
    public const uint MapTerritoryId = 1153u;

    // Arena: 40x40 square centered at (100, 100), confirmed by planmap.lgb LVD_gimmick_00 2x4 tile grid.
    private static readonly ArenaBoundsSpec BaseArenaBounds =
        ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f);

    // Boss & NPC DataIds (verified in FFLogs actors).
    private const uint OidAthena = 0x3F23u; // 16163

    // Trinity of Souls (no-Omen 180-deg half-room cones, 60y, 3-hit sequential).
    private const uint AidTrinityFirstRight = 33473u;  // HM 422 (0x01A6)
    private const uint AidTrinityFirstLeft = 33474u;   // HM 421 (0x01A5)
    private const uint AidTrinitySecondRight = 33475u; // HM 424 (0x01A8)
    private const uint AidTrinitySecondLeft = 33476u;  // HM 423 (0x01A7)
    private const uint AidTrinityThirdRight = 33477u;  // HM 434 (0x01B2)
    private const uint AidTrinityThirdLeft = 33478u;   // HM 433 (0x01B1)

    private const uint HmTrinityFirstLeft = 421u;   // 0x01A5
    private const uint HmTrinityFirstRight = 422u;  // 0x01A6
    private const uint HmTrinitySecondLeft = 423u;  // 0x01A7
    private const uint HmTrinitySecondRight = 424u; // 0x01A8
    private const uint HmTrinityThirdLeft = 433u;   // 0x01B1
    private const uint HmTrinityThirdRight = 434u;  // 0x01B2

    // Paradeigma & White Flame (tethered line baits from Anthropos 16164).
    private const uint AidParadeigma = 33479u;
    private const uint AidRayOfLightParadeigma = 33480u; // CT=12, ER=60, XA=10, Omen=2, 5.0s
    private const uint AidWhiteFlamePrep = 33481u;
    private const uint AidWhiteFlame = 33482u;           // CT=12, ER=100, XA=4, ~5.95s after tether 17
    private const uint TetherWhiteFlame = 17u;           // 0x0011 NPC(16164) -> Player

    // Superchain Theory & Soulchain.
    private const uint AidSuperchainTheory = 33468u;
    private const uint AidSoulchain = 33471u;
    private const uint AidGluttonyTile = 33472u; // Instant 20x10 tile resolve after Soulchain
    private const uint TetherSuperchain = 232u;  // 0x00E8 NPC -> Boss

    // Palladion intermission (untargetable boss, 4 sequential dashes on HM 139 targets).
    private const uint AidUltimaBladePrep = 33483u;
    private const uint AidUltimaBladeRaidwide = 33484u;
    private const uint AidPalladionCast = 33485u;        // 8.0s cast
    private const uint AidPalladionCircle = 33486u;      // 6y circle on dash target
    private const uint AidPalladionShockwave = 33487u;   // 4y-wide dash line (XA=4 -> hw=2)
    private const uint AidPalladionEnd = 33488u;
    private const uint AidPalladionHalfSlam = 33489u;    // CT=12, ER=20, XA=40, Omen=2, 5.8s
    private const uint AidTheosUltima = 33490u;          // 7.0s raidwide
    private const uint AidAddHalfSlash = 33491u;         // CT=13, ER=4, Omen=15 (270 deg), 2.5s
    private const uint AidRayOfLightPalladion = 33492u;  // CT=12, ER=60, XA=10, Omen=2, 4.0s

    // Tankbuster, Dialogos stack/spread, Parthenos, On the Soul.
    private const uint AidGlaukopis = 33493u;     // CT=12, ER=60, XA=5, 5.0s line TB
    private const uint HmGlaukopis = 471u;        // 0x01D7
    private const uint AidDialogosStack = 33494u; // 5.0s, 6y stack
    private const uint HmDialogosStack = 62u;     // 0x003E
    private const uint AidDialogosSpread = 33495u;// 5.0s, 6y spread
    private const uint HmSharedLockon = 139u;     // 0x008B (shared: Palladion 1-by-1 & Dialogos 8x spread)
    private const uint AidParthenos = 33496u;     // CT=12, ER=120, XA=16, Omen=2, 7.0s
    private const uint AidOnTheSoul = 33497u;     // 5.0s raidwide (also rebuilds arena)

    // Helper visual actions observed in P12N kills.
    private const uint AidHelperSpawnIdea = 33556u;
    private const uint AidHelperSetup = 33557u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public P12nathenaEncounterScript()
        : base(BaseArenaBounds)
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(BaseArenaBounds);
        b.Oid(OidAthena, 10, isBoss: true);

        // Omen-backed lines & cones with verified Lumina cast durations and half-widths (XA * 0.5).
        b.SimpleAoe(AidParthenos, HazardShape.Rect, 120f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 7.0f);
        b.SimpleAoe(AidPalladionHalfSlam, HazardShape.Rect, 20f, 20f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5.8f);
        b.SimpleAoe(AidAddHalfSlash, HazardShape.Cone, 4f, 2.356f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 2.5f);
        b.SimpleAoe(AidRayOfLightPalladion, HazardShape.Rect, 60f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 4.0f);
        b.SimpleAoe(AidRayOfLightParadeigma, HazardShape.Rect, 60f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5.0f);

        // Raidwide mitigation hints (auto-registered as owned by CombatHintsComponent).
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidOnTheSoul, statusId: 0u, severity: 3, hintCode: "on_the_soul");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidTheosUltima, statusId: 0u, severity: 4, hintCode: "theos_ultima");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidUltimaBladeRaidwide, statusId: 0u, severity: 3, hintCode: "ultima_blade");

        // Unowned on purpose: 33469 (Superchain Burst, 7y circle, Omen 1) and 33470 (Superchain Coil, donut, Omen 360)
        // are handled natively by AutoHazardSensor using exact spawned helper positions.
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // Trinity of Souls: 3-hit sequential 180-deg left/right wing cleaves (no Omen, CT=13 ER=60).
        ActivatePersistentComponent(new TrinityOfSoulsComponent(this));

        // Palladion sequential dashes sharing HM 139 with Dialogos spread.
        ActivatePersistentComponent(new PalladionDashComponent(this));

        // Dialogos: stack (HM 62) and spread (HM 139 owned by PalladionDashComponent to avoid conflict).
        ActivatePersistentComponent(new SpreadFromCastComponent(
            this,
            AidDialogosSpread,
            6f,
            suppressHeadmarkerId: 0u,
            defaultDurationSec: 5.0f));
        ActivatePersistentComponent(new StackWithCastComponent(
            this,
            AidDialogosStack,
            6f,
            isDonutStack: false,
            donutInnerRadiusYalms: 0f,
            suppressHeadmarkerId: HmDialogosStack,
            defaultDurationSec: 5.0f));

        // Glaukopis: line tankbuster with HM 471 on primary tank (XA=5 -> halfWidth=2.5f, 5.0s).
        ActivatePersistentComponent(new BaitAwayComponent(
            this,
            HazardShape.Rect,
            60f,
            2.5f,
            actionId: AidGlaukopis,
            iconId: HmGlaukopis,
            tetherId: 0u,
            isTankBuster: true,
            defaultDurationSec: 5.0f));

        // White Flame: tethered line bait from Anthropos (16164); observed tether->cast is 5.94-5.96s.
        ActivatePersistentComponent(new BaitAwayComponent(
            this,
            HazardShape.Rect,
            100f,
            2f,
            actionId: AidWhiteFlame,
            iconId: 0u,
            tetherId: TetherWhiteFlame,
            isTankBuster: false,
            defaultDurationSec: 6.0f));

        // Explicit 3-bucket ownership for controller/instant/visual IDs and Superchain tether.
        ActivatePersistentComponent(new P12NOwnershipComponent(this));

        // 2x4 destructible tile grid (confirmed by planmap.lgb LVD_gimmick_00) for Gluttony / Palladion / On the Soul.
        ActivatePersistentComponent(new AthenaArenaTilesComponent(this));
    }

    /// <summary>
    /// Tracks Trinity of Souls 3-hit sequential 180-deg half-room cones (CT=13, ER=60, no Omen).
    /// Odd ActionIds (33473/33475/33477) and even HMs (422/424/434) hit boss's RIGHT (-pi/2).
    /// Even ActionIds (33474/33476/33478) and odd HMs (421/423/433) hit boss's LEFT (+pi/2).
    /// DirectionFromFacing(f) = (sin f, cos f), so f + pi/2 is left and f - pi/2 is right in XZ.
    /// </summary>
    private sealed class TrinityOfSoulsComponent : EncounterComponent
    {
        private const float RadiusYalms = 60f;
        private const float HalfAngleRad = MathF.PI * 0.5f;
        private const float FirstCastDurationSec = 10.0f;
        private const float StepIntervalSec = 2.6f;

        private readonly bool[] _hasStep = new bool[3];
        private readonly bool[] _stepIsRight = new bool[3];
        private readonly uint[] _stepActionId = new uint[3];
        private readonly float[] _stepEndSec = new float[3];
        private ulong _bossEntityId;
        private int _stepIndex;
        private bool _active;

        public TrinityOfSoulsComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _active = false;
            _bossEntityId = 0UL;
            _stepIndex = 0;
            for (var i = 0; i < 3; i++)
            {
                _hasStep[i] = false;
                _stepIsRight[i] = false;
                _stepActionId[i] = 0u;
                _stepEndSec[i] = 0f;
            }
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidTrinityFirstRight);
            sink.RegisterOwnedActionId(AidTrinityFirstLeft);
            sink.RegisterOwnedActionId(AidTrinitySecondRight);
            sink.RegisterOwnedActionId(AidTrinitySecondLeft);
            sink.RegisterOwnedActionId(AidTrinityThirdRight);
            sink.RegisterOwnedActionId(AidTrinityThirdLeft);

            sink.RegisterOwnedHeadmarkerId(HmTrinityFirstLeft);
            sink.RegisterOwnedHeadmarkerId(HmTrinityFirstRight);
            sink.RegisterOwnedHeadmarkerId(HmTrinitySecondLeft);
            sink.RegisterOwnedHeadmarkerId(HmTrinitySecondRight);
            sink.RegisterOwnedHeadmarkerId(HmTrinityThirdLeft);
            sink.RegisterOwnedHeadmarkerId(HmTrinityThirdRight);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is not (AidTrinityFirstRight or AidTrinityFirstLeft))
                return;

            Reset();
            _active = true;
            _bossEntityId = caster.EntityId;
            var end0 = cast.EndSec > nowSec ? cast.EndSec : nowSec + FirstCastDurationSec;
            SetStep(0, cast.ActionId == AidTrinityFirstRight, cast.ActionId, end0);
        }

        public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidTrinityFirstRight or AidTrinityFirstLeft)
                Reset();
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (!_active)
                return;
            if (cast.ActionId is AidTrinityFirstRight or AidTrinityFirstLeft && _stepIndex == 0)
                AdvanceStep(nowSec);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (!_active)
                return;
            switch (cast.ActionId)
            {
                case AidTrinityFirstRight:
                case AidTrinityFirstLeft:
                    if (_stepIndex == 0)
                        AdvanceStep(nowSec);
                    break;
                case AidTrinitySecondRight:
                case AidTrinitySecondLeft:
                    if (_stepIndex == 1)
                        AdvanceStep(nowSec);
                    break;
                case AidTrinityThirdRight:
                case AidTrinityThirdLeft:
                    if (_stepIndex == 2)
                        Reset();
                    break;
            }
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            switch (iconId)
            {
                case HmTrinityFirstRight:
                    EnsureActiveForIcon(nowSec);
                    if (!_hasStep[0])
                        SetStep(0, true, AidTrinityFirstRight, nowSec + FirstCastDurationSec - 0.9f);
                    break;
                case HmTrinityFirstLeft:
                    EnsureActiveForIcon(nowSec);
                    if (!_hasStep[0])
                        SetStep(0, false, AidTrinityFirstLeft, nowSec + FirstCastDurationSec - 0.9f);
                    break;
                case HmTrinitySecondRight:
                    EnsureActiveForIcon(nowSec);
                    SetStep(1, true, AidTrinitySecondRight, (_hasStep[0] ? _stepEndSec[0] : nowSec + 7.0f) + StepIntervalSec);
                    break;
                case HmTrinitySecondLeft:
                    EnsureActiveForIcon(nowSec);
                    SetStep(1, false, AidTrinitySecondLeft, (_hasStep[0] ? _stepEndSec[0] : nowSec + 7.0f) + StepIntervalSec);
                    break;
                case HmTrinityThirdRight:
                    EnsureActiveForIcon(nowSec);
                    SetStep(2, true, AidTrinityThirdRight, (_hasStep[0] ? _stepEndSec[0] : nowSec + 4.0f) + (StepIntervalSec * 2f));
                    break;
                case HmTrinityThirdLeft:
                    EnsureActiveForIcon(nowSec);
                    SetStep(2, false, AidTrinityThirdLeft, (_hasStep[0] ? _stepEndSec[0] : nowSec + 4.0f) + (StepIntervalSec * 2f));
                    break;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (!_active)
                return;

            var lastEnd = 0f;
            for (var i = _stepIndex; i < 3; i++)
            {
                if (_hasStep[i] && _stepEndSec[i] > lastEnd)
                    lastEnd = _stepEndSec[i];
            }

            if (lastEnd <= 0f || world.NowSec > lastEnd + 1.5f)
            {
                Reset();
                return;
            }

            if (_bossEntityId == 0UL && world.HasPrimaryBoss)
                _bossEntityId = world.PrimaryBoss.EntityId;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active || _stepIndex >= 3 || !_hasStep[_stepIndex])
                return;

            EncounterActor boss;
            if (!world.TryFindActor(_bossEntityId, out boss))
            {
                if (!world.HasPrimaryBoss)
                    return;
                boss = world.PrimaryBoss;
            }

            if (!boss.IsAlive)
                return;

            var curIdx = _stepIndex;
            var curFacing = boss.FacingRad + (_stepIsRight[curIdx] ? -HalfAngleRad : HalfAngleRad);
            sink.SubmitHazard(HazardSpec.Cone(
                boss.PosXZ,
                curFacing,
                RadiusYalms,
                HalfAngleRad,
                world.NowSec,
                MathF.Max(world.NowSec + 0.1f, _stepEndSec[curIdx]),
                ownerEntityId: boss.EntityId,
                actionId: _stepActionId[curIdx]));

            var prevEnd = MathF.Max(world.NowSec + 0.1f, _stepEndSec[curIdx]);
            for (var i = curIdx + 1; i < 3; i++)
            {
                if (!_hasStep[i])
                    continue;
                var end = MathF.Max(prevEnd + 0.5f, _stepEndSec[i]);
                var nextFacing = boss.FacingRad + (_stepIsRight[i] ? -HalfAngleRad : HalfAngleRad);
                sink.SubmitFutureHazard(HazardSpec.Cone(
                    boss.PosXZ,
                    nextFacing,
                    RadiusYalms,
                    HalfAngleRad,
                    prevEnd,
                    end,
                    ownerEntityId: boss.EntityId,
                    actionId: _stepActionId[i]));
                prevEnd = end;
            }
        }

        private void EnsureActiveForIcon(float nowSec)
        {
            if (!_active)
            {
                _active = true;
                _stepIndex = 0;
            }
        }

        private void SetStep(int index, bool isRight, uint actionId, float endSec)
        {
            _hasStep[index] = true;
            _stepIsRight[index] = isRight;
            _stepActionId[index] = actionId;
            _stepEndSec[index] = endSec;
        }

        private void AdvanceStep(float nowSec)
        {
            _stepIndex++;
            if (_stepIndex >= 3)
            {
                Reset();
                return;
            }
            for (var i = _stepIndex; i < 3; i++)
            {
                if (_hasStep[i])
                    _stepEndSec[i] = nowSec + (StepIntervalSec * (i - _stepIndex + 1));
            }
        }
    }

    /// <summary>
    /// Handles Palladion (33485) 4 sequential dashes targeting HM 139 (0x008B):
    /// each marker resolves after ~5.25s with a 6y circle (33486) and a 4y-wide dash line (33487).
    /// Also owns HM 139 globally so AutoHazardSensor does not emit generic circles during Dialogos spread.
    /// </summary>
    private sealed class PalladionDashComponent : EncounterComponent
    {
        private const float CircleRadiusYalms = 6f;
        private const float DashHalfWidthYalms = 2f;
        private const float DashLeadSec = 5.25f;
        private const float DefaultCastSec = 8.0f;

        private bool _active;
        private float _activeEndSec;
        private int _remainingDashes;
        private ulong _currentTargetId;
        private float _currentEndSec;
        private Vector2 _dashOriginXZ;
        private Vector2 _lastTargetXZ;
        private bool _hasOrigin;

        public PalladionDashComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _active = false;
            _activeEndSec = 0f;
            _remainingDashes = 0;
            _currentTargetId = 0UL;
            _currentEndSec = 0f;
            _dashOriginXZ = default;
            _lastTargetXZ = default;
            _hasOrigin = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidPalladionCast);
            sink.RegisterOwnedActionId(AidPalladionCircle);
            sink.RegisterOwnedActionId(AidPalladionShockwave);
            sink.RegisterOwnedActionId(AidPalladionEnd);
            sink.RegisterOwnedHeadmarkerId(HmSharedLockon);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidPalladionCast)
                return;

            _active = true;
            _remainingDashes = 4;
            _currentTargetId = 0UL;
            _currentEndSec = 0f;
            _activeEndSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + DefaultCastSec) + 12.0f;
            _dashOriginXZ = caster.PosXZ;
            _lastTargetXZ = caster.PosXZ;
            _hasOrigin = true;
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (!_active || iconId != HmSharedLockon || targetEntityId == 0UL)
                return;

            _currentTargetId = targetEntityId;
            _currentEndSec = nowSec + DashLeadSec;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (!_active)
                return;

            if (cast.ActionId == AidPalladionCircle)
            {
                if (_currentTargetId != 0UL)
                {
                    _dashOriginXZ = _lastTargetXZ;
                    _currentTargetId = 0UL;
                }
                _remainingDashes--;
                if (_remainingDashes <= 0)
                    Reset();
            }
            else if (cast.ActionId == AidPalladionEnd)
            {
                Reset();
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (!_active)
                return;
            if (world.NowSec > _activeEndSec)
            {
                Reset();
                return;
            }
            if (_currentTargetId != 0UL && world.NowSec > _currentEndSec + 0.5f)
                _currentTargetId = 0UL;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active || _currentTargetId == 0UL || world.NowSec > _currentEndSec)
                return;

            if (!world.TryFindActor(_currentTargetId, out var target) || !target.IsAlive)
                return;

            _lastTargetXZ = target.PosXZ;
            if (target.EntityId == world.Player.EntityId)
                return;

            var endSec = MathF.Max(world.NowSec + 0.1f, _currentEndSec);
            sink.SubmitHazard(HazardSpec.Circle(
                target.PosXZ,
                CircleRadiusYalms,
                world.NowSec,
                endSec,
                ownerEntityId: target.EntityId,
                actionId: AidPalladionCircle));

            if (_hasOrigin)
            {
                var delta = target.PosXZ - _dashOriginXZ;
                var dist = delta.Length();
                if (dist > 0.5f)
                {
                    var facing = MechanicsMath.FacingFromDirection(delta);
                    sink.SubmitHazard(HazardSpec.Rect(
                        _dashOriginXZ,
                        facing,
                        dist + 2f,
                        DashHalfWidthYalms,
                        world.NowSec,
                        endSec,
                        actionId: AidPalladionShockwave));
                }
            }
        }
    }

    /// <summary>
    /// Explicitly registers controller, instant visual, and Superchain tether IDs observed in P12N kills.
    /// Keeps 33469 (Superchain Burst) and 33470 (Superchain Coil) unowned for AutoHazardSensor.
    /// </summary>
    private sealed class P12NOwnershipComponent : EncounterComponent
    {
        public P12NOwnershipComponent(EncounterModule module) : base(module) { }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidSuperchainTheory);
            sink.RegisterOwnedActionId(AidSoulchain);
            sink.RegisterOwnedActionId(AidGluttonyTile);
            sink.RegisterOwnedActionId(AidParadeigma);
            sink.RegisterOwnedActionId(AidWhiteFlamePrep);
            sink.RegisterOwnedActionId(AidUltimaBladePrep);
            sink.RegisterOwnedActionId(AidHelperSpawnIdea);
            sink.RegisterOwnedActionId(AidHelperSetup);

            sink.RegisterOwnedTetherId(TetherSuperchain);
        }
    }

    /// <summary>
    /// Tracks P12N 2x4 destructible arena tiles (X={90,110}, Z={85,95,105,115}, each hw=10, hl=5):
    /// carves cutouts on GluttonyTile (33472) and PalladionHalfSlam (33489),
    /// and restores full 40x40 bounds on OnTheSoul (33497), wipe, boss death, or leaving combat.
    /// </summary>
    private sealed class AthenaArenaTilesComponent : EncounterComponent
    {
        private const ushort ModIdTiles = 10;
        private const short ModPrioTiles = 20;
        private static readonly Vector2 BaseCenter = new(100f, 100f);
        private static readonly Vector2[] TileCenters =
        [
            new(90f, 85f), new(110f, 85f),
            new(90f, 95f), new(110f, 95f),
            new(90f, 105f), new(110f, 105f),
            new(90f, 115f), new(110f, 115f)
        ];

        private readonly ArenaCutout[] _cutoutScratch = new ArenaCutout[8];
        private byte _brokenMask;

        public AthenaArenaTilesComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _brokenMask = 0;
            Module.ClearArenaModifier(ModIdTiles);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec) =>
            HandleTileEvent(in caster, in cast);

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec) =>
            HandleTileEvent(in caster, in cast);

        public override void Update(in EncounterWorldView world)
        {
            if (_brokenMask != 0 && (!world.HasPrimaryBoss || world.PrimaryBoss.IsDead || !world.Player.InCombat))
                Reset();
        }

        private void HandleTileEvent(in EncounterActor caster, in ActorCastInfo cast)
        {
            switch (cast.ActionId)
            {
                case AidGluttonyTile:
                {
                    var loc = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    if (MathF.Abs(loc.X - BaseCenter.X) > 22f || MathF.Abs(loc.Y - BaseCenter.Y) > 22f)
                        return;
                    var col = loc.X < BaseCenter.X ? 0 : 1;
                    var row = Math.Clamp((int)MathF.Floor((loc.Y - 80f) / 10f), 0, 3);
                    var nextMask = (byte)(_brokenMask | (1 << (row * 2 + col)));
                    if (nextMask == 0xFF || nextMask == _brokenMask)
                        return;
                    _brokenMask = nextMask;
                    ApplyBounds();
                    break;
                }
                case AidPalladionHalfSlam:
                {
                    var loc = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    var slamMask = loc.Y < BaseCenter.Y ? (byte)0x0F : (byte)0xF0;
                    var nextMask = (byte)(_brokenMask | slamMask);
                    if (nextMask == 0xFF || nextMask == _brokenMask)
                        return;
                    _brokenMask = nextMask;
                    ApplyBounds();
                    break;
                }
                case AidOnTheSoul:
                    if (_brokenMask != 0)
                        Reset();
                    break;
            }
        }

        private void ApplyBounds()
        {
            if (_brokenMask == 0 || _brokenMask == 0xFF)
            {
                Module.ClearArenaModifier(ModIdTiles);
                return;
            }

            var count = 0;
            for (var i = 0; i < 8; i++)
            {
                if ((_brokenMask & (1 << i)) != 0)
                    _cutoutScratch[count++] = ArenaCutout.Rect(TileCenters[i], 10f, 5f);
            }

            var spec = ArenaBoundsSpec.CustomMultiDiff(BaseCenter, 20f, 20f, _cutoutScratch.AsSpan(0, count));
            Module.SetArenaModifier(ModIdTiles, ModPrioTiles, ArenaModifierOp.ReplaceOuter, in spec);
        }
    }
}
