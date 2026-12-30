using System;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.M10s;

/// <summary>
/// Encounter script for M10S The Xtremes (Territory 1323, CFC 1071).
/// Translated from BossModReborn Dawntrail/Savage/M10STheXtremes with zero hot-path allocations.
/// </summary>
public sealed class M10sEncounterScript : EcsEncounterModule
{
    public const string Key = "m10s";
    public const uint MapTerritoryId = 1323u;
    public static readonly Vector2 ArenaCenterXZ = new(100f, 100f);
    public const float ArenaHalfExtentYalms = 20f;
    public const float ArenaCircleRadiusYalms = 20f;

    internal const ushort ModIdCircleArena = 10;
    internal const short ModPrioCircleArena = 20;

    public static readonly ArenaBoundsSpec DefaultArena = ArenaBoundsSpec.Rect(ArenaCenterXZ, ArenaHalfExtentYalms, ArenaHalfExtentYalms);
    public static readonly ArenaBoundsSpec CircleArena = ArenaBoundsSpec.Circle(ArenaCenterXZ, ArenaCircleRadiusYalms);

    public const uint OidRedHot = 0x4B57u;
    public const uint OidDeepBlue = 0x4B58u;
    public const uint OidSickSwell = 0x4B5Au;
    public const uint OidWateryGrave = 0x4B5Cu;
    public const uint OidPuddleFlameFloater = 0x1EBF30u;
    public const uint OidPuddleAlleyOopInferno = 0x1EBF31u;
    public const uint OidPuddlePyrorotation = 0x1EBF32u;
    public const uint OidPuddleCutbackBlaze = 0x1EBF33u;
    public const uint OidPuddleInsaneAirCone = 0x1EBFCEu;

    public const uint AidHotImpact = 46518u;
    public const uint AidFlameFloaterCast = 46522u;
    public const uint AidFlameFloater1 = 46523u;
    public const uint AidFlameFloater2 = 46524u;
    public const uint AidFlameFloater3 = 46525u;
    public const uint AidFlameFloater4 = 46526u;
    public const uint AidAlleyOopInfernoCast = 46528u;
    public const uint AidAlleyOopInferno = 46529u;
    public const uint AidCutbackBlazeCast = 46537u;
    public const uint AidCutbackBlaze = 46538u;
    public const uint AidPyrotationCast = 46530u;
    public const uint AidPyrotation = 46531u;
    public const uint AidDiversDareRed = 46520u;

    public const uint AidSickestTakeOff = 46542u;
    public const uint AidSickSwell1 = 46540u;
    public const uint AidAwesomeSplash = 46543u;
    public const uint AidAwesomeSlab = 46544u;
    public const uint AidAlleyOopDoubleDipCast = 46557u;
    public const uint AidAlleyOopDoubleDip1 = 46558u;
    public const uint AidAlleyOopDoubleDip2 = 46559u;
    public const uint AidReverseAlleyOopCast = 46560u;
    public const uint AidReverseAlleyOop1 = 46561u;
    public const uint AidReverseAlleyOop2 = 46562u;
    public const uint AidDeepImpactCast = 46519u;
    public const uint AidDeepImpact = 44486u;
    public const uint AidDiversDareBlue = 46521u;
    public const uint AidXtremeSpectacularCastRed = 46553u;
    public const uint AidXtremeSpectacularCastBlue = 46554u;
    public const uint AidXtremeSpectacular = 46500u;
    public const uint AidXtremeSpectacularRest = 46556u;
    public const uint AidXtremeSpectacularLast = 47050u;

    public const uint AidInsaneAirRed = 47255u;
    public const uint AidInsaneAirBlue = 47256u;
    public const uint AidInsaneAirRedRest = 47257u;
    public const uint AidInsaneAirBlueRest = 47258u;
    public const uint AidBlastingSnap = 46577u;
    public const uint AidPlungingSnap = 46578u;
    public const uint AidReEntryBlast = 46581u;
    public const uint AidReEntryPlunge = 46582u;
    public const uint AidVerticalBlast = 46585u;
    public const uint AidVerticalPlunge = 46586u;
    public const uint AidFiresnaking = 45953u;
    public const uint AidWatersnaking = 45954u;
    public const uint AidSteamBurst = 46587u;
    public const uint AidHotImpact2 = 46464u;
    public const uint AidDeepVarialCast = 47249u;
    public const uint AidDeepVarial = 46547u;
    public const uint AidAwesomeSplashAerial = 46551u;
    public const uint AidAwesomeSlabAerial = 46552u;
    public const uint AidHotAeriaCast = 46532u;
    public const uint AidHotAerialJump = 47389u;
    public const uint AidHotAerial1 = 47390u;
    public const uint AidHotAerial2 = 47391u;
    public const uint AidHotAerial3 = 47392u;
    public const uint AidHotAerial4 = 47393u;
    public const uint AidDeepAerialCast = 46563u;
    public const uint AidDeepAerial = 46564u;
    public const uint AidXtremeWaveRedFirstCast = 46533u;
    public const uint AidXtremeWaveBlueFirstCast = 46534u;
    public const uint AidXtremeWaveRedRestCast = 46535u;
    public const uint AidXtremeWaveBlueRestCast = 46536u;
    public const uint AidXtremeWaveRed = 46545u;
    public const uint AidXtremeWaveBlue = 46546u;
    public const uint AidScathingSteam = 44487u;
    public const uint AidImpactZoneWipe = 46572u;
    public const uint AidImpactZoneWipe1 = 46571u;
    public const uint AidFlameFloaterSplitCast = 46548u;
    public const uint AidFlameFloaterSplit = 46527u;
    public const uint AidFreakyPyrotationCast = 46486u;
    public const uint AidFreakyPyrotation = 46487u;
    public const uint AidXtremeWatersnaking = 46511u;
    public const uint AidXtremeFiresnaking = 46510u;
    public const uint AidXtremeInsaneAirRed = 46566u;
    public const uint AidXtremeInsaneAirBlue = 46567u;
    public const uint AidXtremeInsaneAirRedRest = 46568u;
    public const uint AidXtremeInsaneAirBlueRest = 46569u;
    public const uint AidBailout1 = 46512u;
    public const uint AidBailout2 = 46513u;
    public const uint AidOverTheFallsRed = 46588u;
    public const uint AidOverTheFallsBlue = 46589u;

    public const uint SidFirstInLine = 3004u;
    public const uint SidSecondInLine = 3005u;
    public const uint SidThirdInLine = 3006u;
    public const uint SidFourthInLine = 3451u;
    public const uint SidBurns1 = 3065u;
    public const uint SidBurns2 = 3066u;
    public const uint SidAwesomeSignal = 2056u;
    public const uint SidBrotherlyLove = 4972u;
    public const uint SidWatersnaking = 4975u;
    public const uint SidFiresnaking = 4974u;
    public const uint SidWateryGrave = 4829u;
    public const uint SidXtremeFiresnaking = 4827u;
    public const uint SidXtremeWatersnaking = 4828u;

    public const uint IconSharedTankbuster = 259u;
    public const uint IconAlleyOopInferno = 660u;
    public const uint IconPyrorotationStack = 666u;
    public const uint IconTetherBlue = 635u;
    public const uint IconTetherRed = 636u;
    public const uint IconFreakyPyrotation = 659u;

    public const uint TetherFlameShort = 378u;
    public const uint TetherFlameLong = 379u;
    public const uint TetherSickSwell = 372u;
    public const uint TetherShort = 57u;
    public const uint TetherLong = 17u;

    public const float Deg7_5Rad = 7.5f * (MathF.PI / 180f);
    public const float Deg15Rad = 15f * (MathF.PI / 180f);
    public const float Deg22_5Rad = 22.5f * (MathF.PI / 180f);
    public const float Deg60Rad = 60f * (MathF.PI / 180f);
    public const float Deg165Rad = 165f * (MathF.PI / 180f);

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public M10sEncounterScript()
        : base(DefaultArena)
    {
        RegisterComponents();
    }

    public override void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(DefaultArena);

        b.SimpleAoe(AidSickestTakeOff, HazardShape.Rect, 50f, 7.5f, 0f, origin: AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 7.0f);
        b.SimpleAoe(AidXtremeSpectacular, HazardShape.Rect, 50f, 18f, 0f, origin: AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 7.4f);
        b.SimpleAoe(AidSteamBurst, HazardShape.Circle, 9f, 0f, 0f, origin: AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3.0f);

        b.CombatHint(CombatHintKind.Raidwide, actionId: AidDiversDareRed, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidDiversDareBlue, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidFiresnaking, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidWatersnaking, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidXtremeFiresnaking, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidXtremeWatersnaking, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidScathingSteam, severity: 4, hintCode: "raidwide_orb");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidXtremeSpectacularRest, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidXtremeSpectacularLast, severity: 4, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Mitigation, actionId: AidXtremeSpectacularCastRed, severity: 3, hintCode: "raidwide_prep");
        b.CombatHint(CombatHintKind.Mitigation, actionId: AidXtremeSpectacularCastBlue, severity: 3, hintCode: "raidwide_prep");
        b.CombatHint(CombatHintKind.Mitigation, actionId: AidPyrotationCast, severity: 3, hintCode: "stack_prep");
        b.CombatHint(CombatHintKind.Mitigation, actionId: AidFreakyPyrotationCast, severity: 3, hintCode: "stack_prep");
        b.CombatHint(CombatHintKind.Mitigation, actionId: AidAlleyOopInfernoCast, severity: 2, hintCode: "spread_prep");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidImpactZoneWipe, severity: 5, hintCode: "raidwide_wipe");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidImpactZoneWipe1, severity: 5, hintCode: "raidwide_wipe");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidOverTheFallsRed, severity: 5, hintCode: "enrage");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidOverTheFallsBlue, severity: 5, hintCode: "enrage");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        var pyrotationStack = new StackWithIconComponent(this, IconPyrorotationStack, AidPyrotation, 6f, durationSec: 5f, repeatCount: 3, forbiddenStatusId: SidWatersnaking);
        var freakyPyrotationStack = new StrategyAwareFreakyPyrotationComponent(this);
        var debuffs = new DebuffTrackerComponent(this, pyrotationStack, freakyPyrotationStack);
        ActivatePersistentComponent(debuffs);
        ActivatePersistentComponent(new ArenaChangesComponent(this));
        ActivatePersistentComponent(new M10sVoidzonesComponent(this));

        ActivatePersistentComponent(new HotImpactTankbusterComponent(this));
        ActivatePersistentComponent(pyrotationStack);
        ActivatePersistentComponent(freakyPyrotationStack);

        ActivatePersistentComponent(new FlameFloaterComponent(this, debuffs));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, AidAlleyOopInferno, 5f, suppressHeadmarkerId: IconAlleyOopInferno));
        ActivatePersistentComponent(new CutbackBlazeComponent(this, debuffs));
        ActivatePersistentComponent(new HotAerialComponent(this, debuffs));

        ActivatePersistentComponent(new KnockbackComponent(this, AidSickSwell1, 10f, isRadial: false, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new AwesomeSplashSlabComponent(this, debuffs));
        ActivatePersistentComponent(new AlleyOopWaterComponent(this, debuffs));
        ActivatePersistentComponent(new DeepImpactComponent(this, debuffs));
        ActivatePersistentComponent(new DeepVarialComponent(this));

        ActivatePersistentComponent(new InsaneAirComponent(this, debuffs));
        ActivatePersistentComponent(new BailoutComponent(this, debuffs));
        ActivatePersistentComponent(new DeepAerialTetherComponent(this, debuffs));
        ActivatePersistentComponent(new DeepAerialTowerComponent(this, debuffs));
    }

    private static Vector2 ResolveClockDirection(PartyPosition pos, string option)
    {
        const float InvSqrt2 = 0.70710678f;
        const float Sin22_5 = 0.38268343f;
        const float Cos22_5 = 0.92387953f;
        if (string.Equals(option, "jp_clock", StringComparison.OrdinalIgnoreCase))
        {
            return pos switch
            {
                PartyPosition.MT => new Vector2(0f, -1f),
                PartyPosition.D4 => new Vector2(InvSqrt2, -InvSqrt2),
                PartyPosition.D2 => new Vector2(1f, 0f),
                PartyPosition.H2 => new Vector2(InvSqrt2, InvSqrt2),
                PartyPosition.ST => new Vector2(0f, 1f),
                PartyPosition.H1 => new Vector2(-InvSqrt2, InvSqrt2),
                PartyPosition.D1 => new Vector2(-1f, 0f),
                PartyPosition.D3 => new Vector2(-InvSqrt2, -InvSqrt2),
                _ => PartyGroupHelper.GetStandardClockDirectionXZ(pos)
            };
        }

        if (string.Equals(option, "cn_moogle_hemi", StringComparison.OrdinalIgnoreCase))
        {
            // CN Moogle hemisphere split: G1 West (MT NNW, D3 WNW, H1 WSW, D1 SSW), G2 East (D4 NNE, H2 ENE, D2 ESE, ST SSE).
            return pos switch
            {
                PartyPosition.MT => new Vector2(-Sin22_5, -Cos22_5),
                PartyPosition.D3 => new Vector2(-Cos22_5, -Sin22_5),
                PartyPosition.H1 => new Vector2(-Cos22_5, Sin22_5),
                PartyPosition.D1 => new Vector2(-Sin22_5, Cos22_5),
                PartyPosition.D4 => new Vector2(Sin22_5, -Cos22_5),
                PartyPosition.H2 => new Vector2(Cos22_5, -Sin22_5),
                PartyPosition.D2 => new Vector2(Cos22_5, Sin22_5),
                PartyPosition.ST => new Vector2(Sin22_5, Cos22_5),
                _ => PartyGroupHelper.GetStandardClockDirectionXZ(pos)
            };
        }

        return PartyGroupHelper.GetStandardClockDirectionXZ(pos);
    }

    private static PartyBitMask BuildPartyMaskByPositions(in EncounterWorldView world, PartyPositionMask posMask)
    {
        var mask = PartyBitMask.Empty;
        for (var i = 0; i < world.Party.Length; i++)
        {
            ref readonly var m = ref world.Party[i];
            var slot = m.PartySlot >= 0 ? m.PartySlot : i;
            if ((uint)slot >= 8u || m.PartyPosition == PartyPosition.None)
                continue;
            if ((posMask & m.PartyPosition.ToMask()) != PartyPositionMask.None)
                mask = mask.With(slot);
        }
        return mask;
    }

    /// <summary>
    /// Strategy-aware Freaky Pyrotation wrapper binding PartnerPairPreset to p3.snaking option (jp_pair_swap -> ClockAdjacent).
    /// </summary>
    private sealed class StrategyAwareFreakyPyrotationComponent : EncounterComponent
    {
        private readonly StackWithIconComponent _supportMelee;
        private readonly StackWithIconComponent _clockAdjacent;

        public StrategyAwareFreakyPyrotationComponent(EncounterModule module) : base(module)
        {
            _supportMelee = new StackWithIconComponent(
                module, IconFreakyPyrotation, AidFreakyPyrotation, 6f,
                durationSec: 5f, repeatCount: 1,
                groupingMode: PartyGroupingMode.PartnerPairs,
                partnerPreset: PartnerPairPreset.SupportMelee,
                forbiddenStatusId: SidWatersnaking);
            _clockAdjacent = new StackWithIconComponent(
                module, IconFreakyPyrotation, AidFreakyPyrotation, 6f,
                durationSec: 5f, repeatCount: 1,
                groupingMode: PartyGroupingMode.PartnerPairs,
                partnerPreset: PartnerPairPreset.ClockAdjacent,
                forbiddenStatusId: SidWatersnaking);
        }

        public void SetForbiddenPlayers(PartyBitMask mask)
        {
            _supportMelee.SetForbiddenPlayers(mask);
            _clockAdjacent.SetForbiddenPlayers(mask);
        }

        public override void Reset()
        {
            _supportMelee.Reset();
            _clockAdjacent.Reset();
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            _supportMelee.RegisterOwnedIds(sink);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            _supportMelee.OnEventIcon(in actor, iconId, targetEntityId, nowSec);
            _clockAdjacent.OnEventIcon(in actor, iconId, targetEntityId, nowSec);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            _supportMelee.OnEventCast(in caster, in cast, nowSec);
            _clockAdjacent.OnEventCast(in caster, in cast, nowSec);
        }

        public override void Update(in EncounterWorldView world)
        {
            _supportMelee.Update(in world);
            _clockAdjacent.Update(in world);
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var opt = Module.ActiveStrategy.GetOption("p3.snaking", "std_lp");
            var active = string.Equals(opt, "jp_pair_swap", StringComparison.OrdinalIgnoreCase)
                ? _clockAdjacent
                : _supportMelee;
            active.Emit(in world, sink);
        }
    }

    /// <summary>
    /// Unified Hot Impact (46518 / 46464) shared tankbuster owning Icon 259 without cross-phase ghost overlap.
    /// </summary>
    private sealed class HotImpactTankbusterComponent : EncounterComponent
    {
        private bool _active;
        private ulong _sourceId;
        private ulong _targetId;
        private uint _activeActionId;
        private float _startSec;
        private float _endSec;

        public HotImpactTankbusterComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _active = false;
            _sourceId = 0UL;
            _targetId = 0UL;
            _activeActionId = 0u;
            _startSec = 0f;
            _endSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidHotImpact);
            sink.RegisterOwnedActionId(AidHotImpact2);
            sink.RegisterOwnedHeadmarkerId(IconSharedTankbuster);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId != IconSharedTankbuster || targetEntityId == 0UL)
                return;
            _active = true;
            _sourceId = actor.EntityId == targetEntityId || !actor.IsHostile ? 0UL : actor.EntityId;
            _targetId = targetEntityId;
            if (_activeActionId == 0u)
                _activeActionId = AidHotImpact;
            _startSec = nowSec;
            _endSec = nowSec + 5.0f;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidHotImpact && cast.ActionId != AidHotImpact2)
                return;
            _active = true;
            _sourceId = caster.EntityId;
            _targetId = cast.TargetEntityId != 0UL ? cast.TargetEntityId : caster.CastTargetId;
            _activeActionId = cast.ActionId;
            _startSec = nowSec;
            _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5.0f;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidHotImpact || cast.ActionId == AidHotImpact2)
                Clear();
        }

        public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidHotImpact || cast.ActionId == AidHotImpact2)
                Clear();
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidHotImpact || cast.ActionId == AidHotImpact2)
                Clear();
        }

        public override void OnActorDeath(in EncounterActor actor, float nowSec)
        {
            if (_active && (_sourceId == actor.EntityId || _targetId == actor.EntityId))
                Clear();
        }

        public override void Update(in EncounterWorldView world)
        {
            if (!_active)
                return;
            if (world.NowSec > _endSec + 0.15f)
            {
                Clear();
                return;
            }
            if (_sourceId == 0UL && world.HasPrimaryBoss && world.PrimaryBoss.IsAlive && world.PrimaryBoss.EntityId != _targetId)
                _sourceId = world.PrimaryBoss.EntityId;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active || _targetId == 0UL || !world.TryFindActor(_targetId, out var target) || target.IsDead)
                return;

            var aid = _activeActionId != 0u ? _activeActionId : AidHotImpact;
            var tbMask = world.TryFindPartySlot(_targetId, out var tbSlot) ? PartyBitMask.FromSlot(tbSlot) : PartyBitMask.Empty;
            sink.SubmitCombatHint(new CombatHintSpec
            {
                Kind = CombatHintKind.TankBuster,
                SourceEntityId = _sourceId,
                TargetEntityId = _targetId,
                TargetPartyMask = tbMask,
                ActionOrStatusId = aid,
                TriggerAtSec = _endSec,
                Severity = 4,
                HintCode = "shared_tb"
            });

            if (world.Player.EntityId == _targetId)
                return;

            if (world.Player.Role == JobRole.Tank)
            {
                var selfMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8;
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.StackOnAlly,
                    TargetXZ = target.PosXZ,
                    RadiusYalms = 5f,
                    TargetEntityId = _targetId,
                    TargetPartyMask = selfMask,
                    Weight = 5f,
                    StartSec = _startSec,
                    EndSec = _endSec,
                    IsMandatory = true
                });
                return;
            }

            var hazStart = MathF.Max(world.NowSec, _endSec - 0.35f);
            sink.SubmitHazard(HazardSpec.Circle(
                target.PosXZ, 6f, hazStart, _endSec,
                HazardCertainty.AllyOwnedDynamic, _targetId, aid ^ unchecked((uint)_targetId),
                dangerWeight: 3f, actionId: aid));
        }

        private void Clear()
        {
            _active = false;
            _sourceId = 0UL;
            _targetId = 0UL;
            _activeActionId = 0u;
        }
    }

    /// <summary>
    /// Tracks P3 fire/water snaking debuffs separately from P4 Xtreme fire/water snaking debuffs,
    /// watery grave imprisonment, flame floater line order, and burn DoTs.
    /// </summary>
    private sealed class DebuffTrackerComponent : EncounterComponent
    {
        private readonly StackWithIconComponent _pyrotationStack;
        private readonly StrategyAwareFreakyPyrotationComponent _freakyPyrotationStack;
        private readonly ulong[] _fireIds = new ulong[8];
        private int _fireCount;
        private readonly ulong[] _waterIds = new ulong[8];
        private int _waterCount;
        private readonly ulong[] _xtremeFireIds = new ulong[8];
        private int _xtremeFireCount;
        private readonly ulong[] _xtremeWaterIds = new ulong[8];
        private int _xtremeWaterCount;
        private readonly ulong[] _wateryGraveIds = new ulong[8];
        private int _wateryGraveCount;
        private readonly ulong[] _lineOrderIds = new ulong[4];
        private readonly ulong[] _burnIds = new ulong[8];
        private int _burnCount;
        private bool _brotherlyLoveActive;

        public PartyBitMask FireMask { get; private set; }
        public PartyBitMask WaterMask { get; private set; }
        public PartyBitMask XtremeFireMask { get; private set; }
        public PartyBitMask XtremeWaterMask { get; private set; }
        public PartyBitMask WateryGraveMask { get; private set; }
        public PartyBitMask BurnMask { get; private set; }
        public bool BrotherlyLoveActive => _brotherlyLoveActive;

        public DebuffTrackerComponent(
            EncounterModule module,
            StackWithIconComponent pyrotationStack,
            StrategyAwareFreakyPyrotationComponent freakyPyrotationStack) : base(module)
        {
            _pyrotationStack = pyrotationStack;
            _freakyPyrotationStack = freakyPyrotationStack;
        }

        public override void Reset()
        {
            Array.Clear(_fireIds, 0, _fireIds.Length);
            Array.Clear(_waterIds, 0, _waterIds.Length);
            Array.Clear(_xtremeFireIds, 0, _xtremeFireIds.Length);
            Array.Clear(_xtremeWaterIds, 0, _xtremeWaterIds.Length);
            Array.Clear(_wateryGraveIds, 0, _wateryGraveIds.Length);
            Array.Clear(_lineOrderIds, 0, _lineOrderIds.Length);
            Array.Clear(_burnIds, 0, _burnIds.Length);
            _fireCount = 0;
            _waterCount = 0;
            _xtremeFireCount = 0;
            _xtremeWaterCount = 0;
            _wateryGraveCount = 0;
            _burnCount = 0;
            _brotherlyLoveActive = false;
            FireMask = PartyBitMask.Empty;
            WaterMask = PartyBitMask.Empty;
            XtremeFireMask = PartyBitMask.Empty;
            XtremeWaterMask = PartyBitMask.Empty;
            WateryGraveMask = PartyBitMask.Empty;
            BurnMask = PartyBitMask.Empty;
        }

        public ulong GetLineOrderEntity(int order) =>
            (uint)order < 4u ? _lineOrderIds[order] : 0UL;

        public bool HasAnyLineOrder() =>
            _lineOrderIds[0] != 0UL || _lineOrderIds[1] != 0UL || _lineOrderIds[2] != 0UL || _lineOrderIds[3] != 0UL;

        public bool HasFire(ulong entityId) => Contains(_fireIds, _fireCount, entityId);
        public bool HasWater(ulong entityId) => Contains(_waterIds, _waterCount, entityId);
        public bool HasXtremeFire(ulong entityId) => Contains(_xtremeFireIds, _xtremeFireCount, entityId);
        public bool HasXtremeWater(ulong entityId) => Contains(_xtremeWaterIds, _xtremeWaterCount, entityId);
        public bool HasWateryGrave(ulong entityId) => Contains(_wateryGraveIds, _wateryGraveCount, entityId);

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            switch (status.StatusId)
            {
                case SidFiresnaking:
                    AddUnique(_fireIds, ref _fireCount, actor.EntityId);
                    break;
                case SidWatersnaking:
                    AddUnique(_waterIds, ref _waterCount, actor.EntityId);
                    break;
                case SidXtremeFiresnaking:
                    AddUnique(_xtremeFireIds, ref _xtremeFireCount, actor.EntityId);
                    break;
                case SidXtremeWatersnaking:
                    AddUnique(_xtremeWaterIds, ref _xtremeWaterCount, actor.EntityId);
                    break;
                case SidWateryGrave:
                    AddUnique(_wateryGraveIds, ref _wateryGraveCount, actor.EntityId);
                    break;
                case SidFirstInLine:
                    _lineOrderIds[0] = actor.EntityId;
                    break;
                case SidSecondInLine:
                    _lineOrderIds[1] = actor.EntityId;
                    break;
                case SidThirdInLine:
                    _lineOrderIds[2] = actor.EntityId;
                    break;
                case SidFourthInLine:
                    _lineOrderIds[3] = actor.EntityId;
                    break;
                case SidBurns1:
                case SidBurns2:
                    AddUnique(_burnIds, ref _burnCount, actor.EntityId);
                    break;
                case SidBrotherlyLove:
                    _brotherlyLoveActive = true;
                    break;
            }
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            switch (status.StatusId)
            {
                case SidFiresnaking:
                    Remove(_fireIds, ref _fireCount, actor.EntityId);
                    break;
                case SidWatersnaking:
                    Remove(_waterIds, ref _waterCount, actor.EntityId);
                    break;
                case SidXtremeFiresnaking:
                    Remove(_xtremeFireIds, ref _xtremeFireCount, actor.EntityId);
                    break;
                case SidXtremeWatersnaking:
                    Remove(_xtremeWaterIds, ref _xtremeWaterCount, actor.EntityId);
                    break;
                case SidWateryGrave:
                    Remove(_wateryGraveIds, ref _wateryGraveCount, actor.EntityId);
                    break;
                case SidFirstInLine:
                    if (_lineOrderIds[0] == actor.EntityId) _lineOrderIds[0] = 0UL;
                    break;
                case SidSecondInLine:
                    if (_lineOrderIds[1] == actor.EntityId) _lineOrderIds[1] = 0UL;
                    break;
                case SidThirdInLine:
                    if (_lineOrderIds[2] == actor.EntityId) _lineOrderIds[2] = 0UL;
                    break;
                case SidFourthInLine:
                    if (_lineOrderIds[3] == actor.EntityId) _lineOrderIds[3] = 0UL;
                    break;
                case SidBurns1:
                case SidBurns2:
                    Remove(_burnIds, ref _burnCount, actor.EntityId);
                    break;
                case SidBrotherlyLove:
                    _brotherlyLoveActive = false;
                    break;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            var fire = PartyBitMask.Empty;
            var water = PartyBitMask.Empty;
            var xtremeFire = PartyBitMask.Empty;
            var xtremeWater = PartyBitMask.Empty;
            var grave = PartyBitMask.Empty;
            var burn = PartyBitMask.Empty;

            for (var i = 0; i < world.Party.Length; i++)
            {
                var member = world.Party[i];
                var slot = member.PartySlot >= 0 ? member.PartySlot : i;
                if (member.EntityId == 0UL || (uint)slot >= 8u)
                    continue;
                if (HasFire(member.EntityId) || world.HasStatus(member.EntityId, SidFiresnaking))
                    fire = fire.With(slot);
                if (HasWater(member.EntityId) || world.HasStatus(member.EntityId, SidWatersnaking))
                    water = water.With(slot);
                if (HasXtremeFire(member.EntityId) || world.HasStatus(member.EntityId, SidXtremeFiresnaking))
                    xtremeFire = xtremeFire.With(slot);
                if (HasXtremeWater(member.EntityId) || world.HasStatus(member.EntityId, SidXtremeWatersnaking))
                    xtremeWater = xtremeWater.With(slot);
                if (HasWateryGrave(member.EntityId) || world.HasStatus(member.EntityId, SidWateryGrave))
                    grave = grave.With(slot);
                if (Contains(_burnIds, _burnCount, member.EntityId)
                    || world.HasStatus(member.EntityId, SidBurns1)
                    || world.HasStatus(member.EntityId, SidBurns2))
                    burn = burn.With(slot);
            }

            FireMask = fire;
            WaterMask = water;
            XtremeFireMask = xtremeFire;
            XtremeWaterMask = xtremeWater;
            WateryGraveMask = grave;
            BurnMask = burn;

            // Keep Watersnaking / Xtreme Watersnaking players out of Fire Pyrotation stacks.
            var forbiddenWater = water | xtremeWater;
            _pyrotationStack.SetForbiddenPlayers(forbiddenWater);
            _freakyPyrotationStack.SetForbiddenPlayers(forbiddenWater);
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (world.PlayerSlot >= 0 && BurnMask.Has(world.PlayerSlot))
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Mitigation,
                    TargetEntityId = world.Player.EntityId,
                    TargetPartyMask = PartyBitMask.FromSlot(world.PlayerSlot),
                    ActionOrStatusId = SidBurns1,
                    TriggerAtSec = world.NowSec + 1f,
                    Severity = 2,
                    HintCode = "burns_dot"
                });
            }
        }

        private static bool Contains(ulong[] arr, int count, ulong id)
        {
            for (var i = 0; i < count; i++)
            {
                if (arr[i] == id)
                    return true;
            }
            return false;
        }

        private static void AddUnique(ulong[] arr, ref int count, ulong id)
        {
            if (id == 0UL || Contains(arr, count, id) || count >= arr.Length)
                return;
            arr[count++] = id;
        }

        private static void Remove(ulong[] arr, ref int count, ulong id)
        {
            for (var i = count - 1; i >= 0; i--)
            {
                if (arr[i] == id)
                {
                    count--;
                    arr[i] = arr[count];
                    arr[count] = 0UL;
                    return;
                }
            }
        }
    }

    /// <summary>
    /// Handles square-to-circle arena transitions and donut killzone telegraphs on MapEffect index 0x01.
    /// </summary>
    private sealed class ArenaChangesComponent : EncounterComponent
    {
        private readonly M10sEncounterScript _script;
        private bool _donutActive;
        private float _donutStartSec;
        private float _donutEndSec;

        public ArenaChangesComponent(M10sEncounterScript module) : base(module)
        {
            _script = module;
        }

        public override void Reset()
        {
            _donutActive = false;
            _donutStartSec = 0f;
            _donutEndSec = 0f;
            _script.ClearArenaModifier(ModIdCircleArena);
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            if (mapEffect.Index != 0x01)
                return;
            switch (mapEffect.State)
            {
                case 0x00020001u:
                    _donutActive = false;
                    _script.ClearArenaModifier(ModIdCircleArena);
                    break;
                case 0x00200010u:
                    _donutActive = true;
                    _donutStartSec = mapEffect.ObservedAtSec;
                    _donutEndSec = mapEffect.ObservedAtSec + 5f;
                    break;
                case 0x00800040u:
                    _donutActive = false;
                    _script.SetArenaModifier(ModIdCircleArena, ModPrioCircleArena, ArenaModifierOp.ReplaceOuter, in CircleArena);
                    break;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_donutActive && world.NowSec > _donutEndSec + 0.5f)
                _donutActive = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_donutActive)
                return;
            var hazStart = MathF.Max(world.NowSec, _donutEndSec - 0.35f);
            sink.SubmitHazard(HazardSpec.Donut(
                ArenaCenterXZ, ArenaCircleRadiusYalms, 30f, hazStart, _donutEndSec,
                HazardCertainty.DeterministicStatic, 0UL, 0x01200010u, dangerWeight: 5f, actionId: 0u));
        }
    }

    /// <summary>
    /// Scans all five M10S EventObj puddle voidzone types and emits static ground hazards while active.
    /// </summary>
    private sealed class M10sVoidzonesComponent : EncounterComponent
    {
        private const int MaxPuddles = 32;

        private struct PuddleEntry
        {
            public ulong EntityId;
            public uint DataId;
            public Vector2 PosXZ;
            public float FacingRad;
        }

        private readonly PuddleEntry[] _puddles = new PuddleEntry[MaxPuddles];
        private int _count;

        public M10sVoidzonesComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_puddles, 0, _count);
            _count = 0;
        }

        public override void Update(in EncounterWorldView world)
        {
            _count = 0;
            for (var i = 0; i < world.Actors.Length && _count < MaxPuddles; i++)
            {
                var actor = world.Actors[i];
                if (actor.EventState == 7)
                    continue;
                if (actor.DataId != OidPuddleFlameFloater
                    && actor.DataId != OidPuddleAlleyOopInferno
                    && actor.DataId != OidPuddlePyrorotation
                    && actor.DataId != OidPuddleCutbackBlaze
                    && actor.DataId != OidPuddleInsaneAirCone)
                    continue;
                _puddles[_count++] = new PuddleEntry
                {
                    EntityId = actor.EntityId,
                    DataId = actor.DataId,
                    PosXZ = actor.PosXZ,
                    FacingRad = actor.FacingRad
                };
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var startSec = world.NowSec;
            var endSec = world.NowSec + 1.5f;
            for (var i = 0; i < _count; i++)
            {
                ref readonly var p = ref _puddles[i];
                switch (p.DataId)
                {
                    case OidPuddleFlameFloater:
                        sink.SubmitHazard(HazardSpec.Rect(
                            p.PosXZ, p.FacingRad, 60f, 4f, startSec, endSec, 0f,
                            HazardCertainty.DeterministicStatic, p.EntityId, OidPuddleFlameFloater, dangerWeight: 2.5f, actionId: AidFlameFloater1));
                        break;
                    case OidPuddleAlleyOopInferno:
                        sink.SubmitHazard(HazardSpec.Circle(
                            p.PosXZ, 5f, startSec, endSec,
                            HazardCertainty.DeterministicStatic, p.EntityId, OidPuddleAlleyOopInferno, dangerWeight: 2.5f, actionId: AidAlleyOopInferno));
                        break;
                    case OidPuddlePyrorotation:
                        sink.SubmitHazard(HazardSpec.Circle(
                            p.PosXZ, 6f, startSec, endSec,
                            HazardCertainty.DeterministicStatic, p.EntityId, OidPuddlePyrorotation, dangerWeight: 2.5f, actionId: AidPyrotation));
                        break;
                    case OidPuddleCutbackBlaze:
                        sink.SubmitHazard(HazardSpec.Cone(
                            p.PosXZ, p.FacingRad, 60f, Deg165Rad, startSec, endSec,
                            HazardCertainty.DeterministicStatic, p.EntityId, OidPuddleCutbackBlaze, dangerWeight: 2.5f, actionId: AidCutbackBlaze));
                        break;
                    case OidPuddleInsaneAirCone:
                        sink.SubmitHazard(HazardSpec.Cone(
                            p.PosXZ, p.FacingRad, 60f, Deg22_5Rad, startSec, endSec,
                            HazardCertainty.DeterministicStatic, p.EntityId, OidPuddleInsaneAirCone, dangerWeight: 2.5f, actionId: AidInsaneAirRed));
                        break;
                }
            }
        }
    }

    /// <summary>
    /// Handles Flame Floater 4-hit line-order tether baits (SIDs 3004..3006/3451) and Flame Floater Split.
    /// </summary>
    private sealed class FlameFloaterComponent : EncounterComponent
    {
        private const float TetherSafeDistYalms = 13.5f;

        private readonly DebuffTrackerComponent _debuffs;
        private bool _active;
        private ulong _bossId;
        private float _startSec;
        private float _hitEndSec;
        private float _endSec;
        private int _numCasts;
        private int _voidSpawned;

        private bool _splitActive;
        private Vector2 _splitOriginXZ;
        private float _splitFacingRad;
        private float _splitStartSec;
        private float _splitEndSec;
        private ulong _splitCasterId;

        public FlameFloaterComponent(EncounterModule module, DebuffTrackerComponent debuffs) : base(module)
        {
            _debuffs = debuffs;
        }

        public override void Reset()
        {
            _active = false;
            _bossId = 0UL;
            _startSec = 0f;
            _hitEndSec = 0f;
            _endSec = 0f;
            _numCasts = 0;
            _voidSpawned = 0;
            _splitActive = false;
            _splitOriginXZ = Vector2.Zero;
            _splitFacingRad = 0f;
            _splitStartSec = 0f;
            _splitEndSec = 0f;
            _splitCasterId = 0UL;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidFlameFloaterCast);
            sink.RegisterOwnedActionId(AidFlameFloater1);
            sink.RegisterOwnedActionId(AidFlameFloater2);
            sink.RegisterOwnedActionId(AidFlameFloater3);
            sink.RegisterOwnedActionId(AidFlameFloater4);
            sink.RegisterOwnedActionId(AidFlameFloaterSplitCast);
            sink.RegisterOwnedActionId(AidFlameFloaterSplit);
            sink.RegisterOwnedTetherId(TetherFlameShort);
            sink.RegisterOwnedTetherId(TetherFlameLong);
        }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId == OidPuddleFlameFloater && _active)
                _voidSpawned++;
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId == TetherFlameShort || tether.TetherId == TetherFlameLong)
            {
                // Gate on active LineOrder debuffs so P4 Split Tether 379 does not falsely activate 4-hit line mode.
                if (!_active && !_splitActive && _debuffs.HasAnyLineOrder())
                {
                    _bossId = source.EntityId;
                    _startSec = nowSec;
                    _hitEndSec = nowSec + 7f;
                    _endSec = nowSec + 19f;
                    _active = true;
                }
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidFlameFloaterCast)
            {
                _active = true;
                _bossId = caster.EntityId;
                _numCasts = 0;
                _voidSpawned = 0;
                _startSec = nowSec;
                _hitEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 7f;
                _endSec = _hitEndSec + 12f;
            }
            else if (cast.ActionId == AidFlameFloaterSplitCast)
            {
                _splitActive = true;
                _splitCasterId = caster.EntityId;
                _splitOriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _splitFacingRad = cast.RotationRad;
                _splitStartSec = nowSec;
                _splitEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
            }
            else if (cast.ActionId == AidFlameFloaterSplit)
            {
                _splitActive = true;
                _splitCasterId = caster.EntityId;
                _splitOriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _splitFacingRad = cast.RotationRad;
                _splitStartSec = nowSec;
                _splitEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 1.5f;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidFlameFloater1:
                case AidFlameFloater2:
                case AidFlameFloater3:
                case AidFlameFloater4:
                    _numCasts++;
                    _hitEndSec = nowSec + 2.6f;
                    if (_numCasts >= 4)
                        _active = false;
                    break;
                case AidFlameFloaterSplit:
                    _splitActive = false;
                    break;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && world.NowSec > _endSec + 1f)
                _active = false;
            if (_splitActive && world.NowSec > _splitEndSec + 0.5f)
                _splitActive = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_splitActive)
            {
                var splitHazStart = MathF.Max(world.NowSec, _splitEndSec - 0.35f);
                sink.SubmitHazard(HazardSpec.Rect(
                    _splitOriginXZ, _splitFacingRad, 60f, 4f, splitHazStart, _splitEndSec, 0f,
                    HazardCertainty.DeterministicStatic, _splitCasterId, AidFlameFloaterSplit, dangerWeight: 3f, actionId: AidFlameFloaterSplit));
            }

            var order = Math.Max(_numCasts, _voidSpawned);
            if (!_active || order >= 4)
                return;

            var baiterId = _debuffs.GetLineOrderEntity(order);
            if (baiterId == 0UL || !world.TryFindActor(baiterId, out var baiter) || baiter.IsDead)
                return;

            Vector2 originXZ;
            ulong anchorEntityId;
            if (world.TryFindActor(_bossId, out var boss) && boss.IsValid)
            {
                originXZ = boss.PosXZ;
                anchorEntityId = boss.EntityId;
            }
            else if (order > 0 && _debuffs.GetLineOrderEntity(order - 1) != 0UL && world.TryFindActor(_debuffs.GetLineOrderEntity(order - 1), out var prev))
            {
                originXZ = prev.PosXZ;
                anchorEntityId = prev.EntityId;
            }
            else
            {
                originXZ = world.PrimaryBoss.PosXZ;
                anchorEntityId = world.PrimaryBoss.EntityId;
            }

            var hitEnd = MathF.Max(world.NowSec + 0.2f, _hitEndSec);
            var isPlayerBaiter = baiterId == world.Player.EntityId;
            if (isPlayerBaiter)
            {
                sink.SubmitCoupledBand(new CoupledBandSpec
                {
                    RuleId = AidFlameFloaterCast,
                    Kind = CoupledBandKind.ExtremumBait,
                    PartnerEntityId = anchorEntityId,
                    AnchorXZ = originXZ,
                    MinDistanceYalms = TetherSafeDistYalms,
                    MaxDistanceYalms = 0f,
                    StartSec = _startSec,
                    EndSec = hitEnd,
                    Weight = 4f
                });
                return;
            }

            var facing = MechanicsMath.FacingBetween(originXZ, baiter.PosXZ);
            var targetMask = world.TryFindPartySlot(baiterId, out var baitSlot)
                ? ~PartyBitMask.FromSlot(baitSlot) & PartyBitMask.All8
                : PartyBitMask.All8;
            var hazStart = MathF.Max(world.NowSec, hitEnd - 0.35f);

            sink.SubmitHazard(HazardSpec.Rect(
                originXZ, facing, 60f, 4f, hazStart, hitEnd, 0f,
                HazardCertainty.AllyOwnedDynamic, baiterId, AidFlameFloater1 + (uint)order,
                dangerWeight: 2.5f, targetPartyMask: targetMask, actionId: AidFlameFloater1 + (uint)order));
        }
    }

    /// <summary>
    /// Handles Cutback Blaze 330-degree cone baited on the furthest fire-debuffed (or alive) player.
    /// </summary>
    private sealed class CutbackBlazeComponent : EncounterComponent
    {
        private readonly DebuffTrackerComponent _debuffs;
        private bool _active;
        private ulong _sourceId;
        private float _startSec;
        private float _endSec;

        public CutbackBlazeComponent(EncounterModule module, DebuffTrackerComponent debuffs) : base(module)
        {
            _debuffs = debuffs;
        }

        public override void Reset()
        {
            _active = false;
            _sourceId = 0UL;
            _startSec = 0f;
            _endSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidCutbackBlazeCast);
            sink.RegisterOwnedActionId(AidCutbackBlaze);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidCutbackBlazeCast)
                return;
            _active = true;
            _sourceId = caster.EntityId;
            _startSec = nowSec;
            // Impact 46538 lands +0.9..1.2s after 46537 cast end; extend window by +1.3s so hazard never expires early.
            _endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 4.3f) + 1.3f;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidCutbackBlaze)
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

            var source = world.TryFindActor(_sourceId, out var found) ? found : world.PrimaryBoss;
            if (!source.IsValid)
                return;

            var filterFire = !_debuffs.FireMask.IsEmpty;
            var bestIdx = -1;
            var bestDistSq = -1f;
            for (var i = 0; i < world.Party.Length; i++)
            {
                var m = world.Party[i];
                var slot = m.PartySlot >= 0 ? m.PartySlot : i;
                if (!m.IsAlive)
                    continue;
                if (filterFire && !_debuffs.FireMask.Has(slot))
                    continue;
                var dSq = Vector2.DistanceSquared(m.PosXZ, source.PosXZ);
                if (dSq > bestDistSq)
                {
                    bestDistSq = dSq;
                    bestIdx = i;
                }
            }
            if (bestIdx < 0)
                return;

            var target = world.Party[bestIdx];
            var facing = MechanicsMath.FacingBetween(source.PosXZ, target.PosXZ);
            if (target.EntityId != world.Player.EntityId)
            {
                var hazStart = MathF.Max(world.NowSec, _endSec - 0.35f);
                sink.SubmitHazard(HazardSpec.Cone(
                    source.PosXZ, facing, 60f, Deg165Rad, hazStart, _endSec,
                    HazardCertainty.AllyOwnedDynamic, target.EntityId, AidCutbackBlaze, dangerWeight: 2.5f, actionId: AidCutbackBlaze));
            }
            else
            {
                // Compute bait direction opposite the party centroid relative to source.PosXZ, avoiding active puddles.
                var partySum = Vector2.Zero;
                var partyCount = 0;
                for (var i = 0; i < world.Party.Length; i++)
                {
                    ref readonly var m = ref world.Party[i];
                    if (!m.IsAlive || m.EntityId == world.Player.EntityId)
                        continue;
                    partySum += m.PosXZ;
                    partyCount++;
                }

                Vector2 baseDir;
                if (partyCount > 0)
                {
                    var awayFromParty = source.PosXZ - (partySum / partyCount);
                    var awayLen = awayFromParty.Length();
                    if (awayLen > 1f)
                    {
                        baseDir = awayFromParty / awayLen;
                    }
                    else
                    {
                        var opt = Module.ActiveStrategy.GetOption("p1.alley_oop", "std_cw");
                        baseDir = string.Equals(opt, "cn_moogle_hemi", StringComparison.OrdinalIgnoreCase)
                            ? new Vector2(-1f, 0f)
                            : new Vector2(0f, -1f);
                    }
                }
                else
                {
                    var opt = Module.ActiveStrategy.GetOption("p1.alley_oop", "std_cw");
                    baseDir = string.Equals(opt, "cn_moogle_hemi", StringComparison.OrdinalIgnoreCase)
                        ? new Vector2(-1f, 0f)
                        : new Vector2(0f, -1f);
                }

                var arenaBounds = world.Arena.ToArenaBounds();
                var bestBaitPos = ClampInsideArena(arenaBounds, source.PosXZ + (baseDir * 12f));
                var bestClearance = MinPuddleClearance(in world, bestBaitPos);
                if (bestClearance < 0.5f)
                {
                    // Try small angular nudges (+-22.5 deg, +-45 deg) to step clear of P3 puddles.
                    ReadOnlySpan<float> offsets = [Deg22_5Rad, -Deg22_5Rad, Deg22_5Rad * 2f, -Deg22_5Rad * 2f];
                    for (var k = 0; k < offsets.Length; k++)
                    {
                        var c = MathF.Cos(offsets[k]);
                        var s = MathF.Sin(offsets[k]);
                        var rot = new Vector2((baseDir.X * c) - (baseDir.Y * s), (baseDir.X * s) + (baseDir.Y * c));
                        var cand = ClampInsideArena(arenaBounds, source.PosXZ + (rot * 12f));
                        var clr = MinPuddleClearance(in world, cand);
                        if (clr > bestClearance)
                        {
                            bestClearance = clr;
                            bestBaitPos = cand;
                        }
                    }
                }

                var selfMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8;
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = bestBaitPos,
                    RadiusYalms = 2.5f,
                    TargetPartyMask = selfMask,
                    Weight = 2.5f,
                    StartSec = _startSec,
                    EndSec = _endSec,
                    IsMandatory = false
                });
            }
        }

        private static Vector2 ClampInsideArena(in ArenaBounds bounds, Vector2 raw) =>
            bounds.IsUnbounded ? raw : bounds.ClampInside(raw, applyPlayerInset: true, extraMargin: 1f);

        private static float MinPuddleClearance(in EncounterWorldView world, Vector2 pt)
        {
            var minClr = 100f;
            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var a = ref world.Actors[i];
                if (a.EventState == 7)
                    continue;
                var r = a.DataId switch
                {
                    OidPuddleAlleyOopInferno => 5.5f,
                    OidPuddlePyrorotation => 6.5f,
                    OidPuddleFlameFloater => 4.5f,
                    _ => 0f
                };
                if (r <= 0f)
                    continue;
                var clr = Vector2.Distance(pt, a.PosXZ) - r;
                if (clr < minClr)
                    minClr = clr;
            }
            return minClr;
        }
    }

    /// <summary>
    /// Tracks Hot Aerial 4-jump bait onto the furthest fire-debuffed player until HotAerial4 resolves.
    /// </summary>
    private sealed class HotAerialComponent : EncounterComponent
    {
        private readonly DebuffTrackerComponent _debuffs;
        private bool _active;
        private ulong _sourceId;
        private ulong _targetId;
        private float _startSec;
        private float _nextHitEndSec;
        private float _endSec;
        private int _hits;

        public HotAerialComponent(EncounterModule module, DebuffTrackerComponent debuffs) : base(module)
        {
            _debuffs = debuffs;
        }

        public override void Reset()
        {
            _active = false;
            _sourceId = 0UL;
            _targetId = 0UL;
            _startSec = 0f;
            _nextHitEndSec = 0f;
            _endSec = 0f;
            _hits = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidHotAeriaCast);
            sink.RegisterOwnedActionId(AidHotAerialJump);
            sink.RegisterOwnedActionId(AidHotAerial1);
            sink.RegisterOwnedActionId(AidHotAerial2);
            sink.RegisterOwnedActionId(AidHotAerial3);
            sink.RegisterOwnedActionId(AidHotAerial4);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidHotAeriaCast)
                return;
            _active = true;
            _sourceId = caster.EntityId;
            _startSec = nowSec;
            _nextHitEndSec = cast.EndSec > nowSec ? cast.EndSec + 2.5f : nowSec + 7.5f;
            _endSec = cast.EndSec > nowSec ? cast.EndSec + 14f : nowSec + 19f;
            _hits = 0;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidHotAerialJump:
                    _active = true;
                    _sourceId = caster.EntityId;
                    _nextHitEndSec = nowSec + 2.5f;
                    break;
                case AidHotAerial1:
                case AidHotAerial2:
                case AidHotAerial3:
                    _hits++;
                    _nextHitEndSec = nowSec + 3.0f;
                    break;
                case AidHotAerial4:
                    _hits = 4;
                    _active = false;
                    _targetId = 0UL;
                    break;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (!_active)
                return;
            if (world.NowSec > _endSec + 1f)
            {
                _active = false;
                _targetId = 0UL;
                return;
            }

            var source = world.TryFindActor(_sourceId, out var found) ? found : world.PrimaryBoss;
            if (!source.IsValid)
            {
                _targetId = 0UL;
                return;
            }

            var filterFire = !_debuffs.FireMask.IsEmpty;
            ulong bestId = 0UL;
            var bestDistSq = -1f;
            for (var i = 0; i < world.Party.Length; i++)
            {
                var m = world.Party[i];
                var slot = m.PartySlot >= 0 ? m.PartySlot : i;
                if (!m.IsAlive)
                    continue;
                if (filterFire && !_debuffs.FireMask.Has(slot))
                    continue;
                var dSq = Vector2.DistanceSquared(m.PosXZ, source.PosXZ);
                if (dSq > bestDistSq)
                {
                    bestDistSq = dSq;
                    bestId = m.EntityId;
                }
            }
            _targetId = bestId;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active || _targetId == 0UL || !world.TryFindActor(_targetId, out var target) || target.IsDead)
                return;

            var hitEnd = MathF.Max(world.NowSec + 0.25f, _nextHitEndSec > 0f ? _nextHitEndSec : _endSec);
            var aid = AidHotAerial1 + (uint)Math.Clamp(_hits, 0, 3);
            if (_targetId != world.Player.EntityId)
            {
                var hazStart = MathF.Max(world.NowSec, hitEnd - 0.35f);
                sink.SubmitHazard(HazardSpec.Circle(
                    target.PosXZ, 6f, hazStart, hitEnd,
                    HazardCertainty.AllyOwnedDynamic, _targetId, aid,
                    dangerWeight: 2.5f, actionId: aid));
            }
            else
            {
                var selfMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8;
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Mitigation,
                    SourceEntityId = _sourceId,
                    TargetEntityId = _targetId,
                    TargetPartyMask = selfMask,
                    ActionOrStatusId = aid,
                    TriggerAtSec = hitEnd,
                    Severity = 3,
                    HintCode = "hot_aerial_bait"
                });

                // Guide baiter to the arena edge away from the party centroid.
                var partySum = Vector2.Zero;
                var partyCount = 0;
                for (var i = 0; i < world.Party.Length; i++)
                {
                    ref readonly var m = ref world.Party[i];
                    if (!m.IsAlive || m.EntityId == world.Player.EntityId)
                        continue;
                    partySum += m.PosXZ;
                    partyCount++;
                }
                var away = partyCount > 0 ? (world.Player.PosXZ - (partySum / partyCount)) : (world.Player.PosXZ - ArenaCenterXZ);
                var awayLen = away.Length();
                var edgeDir = awayLen > 0.5f ? (away / awayLen) : new Vector2(-1f, 0f);
                var rawEdge = ArenaCenterXZ + (edgeDir * 16f);
                var bounds = world.Arena.ToArenaBounds();
                var edgePos = bounds.IsUnbounded ? rawEdge : bounds.ClampInside(rawEdge, applyPlayerInset: true, extraMargin: 1f);
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = edgePos,
                    RadiusYalms = 2.5f,
                    TargetPartyMask = selfMask,
                    Weight = 3.5f,
                    StartSec = _startSec,
                    EndSec = hitEnd,
                    IsMandatory = false
                });
            }
        }
    }

    /// <summary>
    /// Handles Awesome Splash/Slab stack or spread signaled by status 2056 (delaying LP stack during Freaky Pyrotation)
    /// and the aerial variant triggered by MapEffect index 0x02/0x04.
    /// </summary>
    private sealed class AwesomeSplashSlabComponent : EncounterComponent
    {
        private enum Kind : byte
        {
            None = 0,
            Stack = 1,
            Spread = 2
        }

        private readonly DebuffTrackerComponent _debuffs;
        private Kind _activeKind;
        private bool _watersnakingScoped;
        private float _startSec;
        private float _endSec;
        private int _resolveCasts;

        private bool _delayedPending;
        private float _delayedStartSec;
        private float _delayedEndSec;

        private bool _freakyActive;
        private float _freakyEndSec;

        public AwesomeSplashSlabComponent(EncounterModule module, DebuffTrackerComponent debuffs) : base(module)
        {
            _debuffs = debuffs;
        }

        public override void Reset()
        {
            _activeKind = Kind.None;
            _watersnakingScoped = false;
            _startSec = 0f;
            _endSec = 0f;
            _resolveCasts = 0;
            _delayedPending = false;
            _delayedStartSec = 0f;
            _delayedEndSec = 0f;
            _freakyActive = false;
            _freakyEndSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidAwesomeSplash);
            sink.RegisterOwnedActionId(AidAwesomeSlab);
            sink.RegisterOwnedActionId(AidAwesomeSplashAerial);
            sink.RegisterOwnedActionId(AidAwesomeSlabAerial);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId == IconFreakyPyrotation)
            {
                _freakyActive = true;
                _freakyEndSec = nowSec + 5.5f;
            }
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId != SidAwesomeSignal)
                return;

            var act = nowSec + 15.8f;
            switch (status.ExtraParam)
            {
                case 0x3ED:
                    if (_freakyActive)
                    {
                        _delayedPending = true;
                        _delayedStartSec = nowSec;
                        _delayedEndSec = act;
                    }
                    else
                    {
                        _activeKind = Kind.Stack;
                        _watersnakingScoped = false;
                        _startSec = nowSec;
                        _endSec = act;
                        _resolveCasts = 0;
                    }
                    break;
                case 0x3EE:
                    _activeKind = Kind.Spread;
                    _watersnakingScoped = false;
                    _startSec = nowSec;
                    _endSec = act;
                    _resolveCasts = 0;
                    break;
                case 0x3EF:
                    _activeKind = Kind.Stack;
                    _watersnakingScoped = true;
                    _startSec = nowSec;
                    _endSec = act;
                    _resolveCasts = 0;
                    break;
                case 0x3F0:
                    _activeKind = Kind.Spread;
                    _watersnakingScoped = true;
                    _startSec = nowSec;
                    _endSec = act;
                    _resolveCasts = 0;
                    break;
            }
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            if (mapEffect.Index != 0x02 && mapEffect.Index != 0x04)
                return;
            if (mapEffect.State == 0x00800040u)
            {
                _activeKind = Kind.Stack;
                _watersnakingScoped = true;
                _startSec = mapEffect.ObservedAtSec;
                _endSec = mapEffect.ObservedAtSec + 4.7f;
                _resolveCasts = 0;
            }
            else if (mapEffect.State == 0x08000400u)
            {
                _activeKind = Kind.Spread;
                _watersnakingScoped = true;
                _startSec = mapEffect.ObservedAtSec;
                _endSec = mapEffect.ObservedAtSec + 4.7f;
                _resolveCasts = 0;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidAwesomeSlab:
                case AidAwesomeSlabAerial:
                {
                    var expected = _watersnakingScoped ? 1 : 2;
                    _resolveCasts++;
                    if (_resolveCasts >= expected)
                    {
                        _activeKind = Kind.None;
                        _delayedPending = false;
                        _resolveCasts = 0;
                    }
                    else
                    {
                        _endSec = MathF.Min(_endSec, nowSec + 0.4f);
                    }
                    break;
                }
                case AidAwesomeSplash:
                case AidAwesomeSplashAerial:
                {
                    var expected = _watersnakingScoped ? 4 : 8;
                    _resolveCasts++;
                    if (_resolveCasts >= expected)
                    {
                        _activeKind = Kind.None;
                        _delayedPending = false;
                        _resolveCasts = 0;
                    }
                    else
                    {
                        _endSec = MathF.Min(_endSec, nowSec + 0.4f);
                    }
                    break;
                }
                case AidFreakyPyrotation:
                    _freakyActive = false;
                    PromoteDelayed();
                    break;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_freakyActive && world.NowSec > _freakyEndSec + 0.5f)
            {
                _freakyActive = false;
                PromoteDelayed();
            }
            if (_activeKind != Kind.None && world.NowSec > _endSec + 1f)
            {
                _activeKind = Kind.None;
                _resolveCasts = 0;
            }
            if (_delayedPending && world.NowSec > _delayedEndSec + 1f)
                _delayedPending = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_activeKind == Kind.None)
                return;

            var useWater = _watersnakingScoped && !_debuffs.WaterMask.IsEmpty;
            var forbidden = _watersnakingScoped ? _debuffs.FireMask : PartyBitMask.Empty;
            var allowed = ~forbidden & PartyBitMask.All8;
            var selfId = world.Player.EntityId;
            var selfSlot = world.PlayerSlot;
            var selfForbidden = selfSlot >= 0 && forbidden.Has(selfSlot);

            if (_activeKind == Kind.Stack)
            {
                Span<ulong> carrierIds = stackalloc ulong[8];
                Span<Vector2> carrierPos = stackalloc Vector2[8];
                Span<PartyPosition> carrierPositions = stackalloc PartyPosition[8];
                var carrierMask = PartyBitMask.Empty;
                var count = 0;
                var selfCarrierIdx = -1;

                for (var i = 0; i < world.Party.Length && count < 8; i++)
                {
                    var m = world.Party[i];
                    var slot = m.PartySlot >= 0 ? m.PartySlot : i;
                    if (!m.IsAlive || m.Role != JobRole.Healer)
                        continue;
                    if (useWater && (uint)slot < 8u && !_debuffs.WaterMask.Has(slot))
                        continue;
                    if ((uint)slot < 8u)
                        carrierMask = carrierMask.With(slot);
                    if (m.EntityId == selfId)
                        selfCarrierIdx = count;
                    carrierIds[count] = m.EntityId;
                    carrierPos[count] = m.PosXZ;
                    carrierPositions[count] = m.PartyPosition;
                    count++;
                }

                if (count == 0)
                    return;

                var actionId = _watersnakingScoped ? AidAwesomeSlabAerial : AidAwesomeSlab;
                var snakingOpt = Module.ActiveStrategy.GetOption("p3.snaking", "std_lp");
                var groupingMode = string.Equals(snakingOpt, "jp_pair_swap", StringComparison.OrdinalIgnoreCase)
                    ? PartyGroupingMode.Auto
                    : string.Equals(snakingOpt, "cn_lp_side", StringComparison.OrdinalIgnoreCase)
                        ? PartyGroupingMode.LightParty
                        : PartyGroupingMode.LightParty;

                if (selfForbidden)
                {
                    var hazStart = MathF.Max(world.NowSec, _endSec - 0.35f);
                    for (var i = 0; i < count; i++)
                    {
                        sink.SubmitHazard(HazardSpec.Circle(
                            carrierPos[i], 6f, hazStart, _endSec,
                            HazardCertainty.DeterministicStatic, carrierIds[i],
                            actionId ^ unchecked((uint)carrierIds[i]),
                            dangerWeight: 2.5f, targetPartyMask: forbidden, actionId: actionId));
                    }
                    return;
                }

                if (selfCarrierIdx >= 0)
                {
                    Span<Vector2> otherCenters = stackalloc Vector2[8];
                    var otherCount = 0;
                    var hazStart = MathF.Max(world.NowSec, _endSec - 0.35f);
                    for (var i = 0; i < count; i++)
                    {
                        if (i == selfCarrierIdx)
                            continue;
                        otherCenters[otherCount++] = carrierPos[i];
                        sink.SubmitHazard(HazardSpec.Circle(
                            carrierPos[i], 6f, hazStart, _endSec,
                            HazardCertainty.DeterministicStatic, carrierIds[i],
                            actionId ^ unchecked((uint)carrierIds[i]),
                            dangerWeight: 2.5f, actionId: actionId));
                    }

                    var selfAllowedGroup = PartyGroupHelper.TryResolveCarrierGroupMask(
                        groupingMode, carrierPositions[..count], selfCarrierIdx, out var selfGm)
                        ? selfGm
                        : PartyPositionMask.All;
                    if (StackGatherHelper.TryResolveSelfGatherTarget(
                            in world,
                            6f,
                            forbidden,
                            carrierIds[..count],
                            out var gatherCenter,
                            out var gatherRadius,
                            avoidOtherStackCenters: otherCenters[..otherCount],
                            allowedPositions: selfAllowedGroup))
                    {
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.StackOnAlly,
                            TargetXZ = gatherCenter,
                            RadiusYalms = gatherRadius,
                            TargetEntityId = 0UL,
                            TargetPartyMask = selfSlot >= 0 ? PartyBitMask.FromSlot(selfSlot) : allowed,
                            Weight = 4.5f,
                            StartSec = _startSec,
                            EndSec = _endSec,
                            IsMandatory = true
                        });
                    }
                    return;
                }

                var nonCarrierAllowed = allowed & ~carrierMask;
                if (count == 1)
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.StackOnAlly,
                        TargetXZ = carrierPos[0],
                        RadiusYalms = 4.5f,
                        TargetEntityId = carrierIds[0],
                        TargetPartyMask = nonCarrierAllowed,
                        Weight = 5f,
                        StartSec = _startSec,
                        EndSec = _endSec,
                        IsMandatory = true
                    });
                    return;
                }

                var slots = default(SlotCandidateBuffer8);
                var selfPosBit = world.Player.PartyPosition != PartyPosition.None
                    ? world.Player.PartyPosition.ToMask()
                    : PartyPositionMask.None;
                for (var i = 0; i < count; i++)
                {
                    var hasGroup = PartyGroupHelper.TryResolveCarrierGroupMask(
                        groupingMode, carrierPositions[..count], i, out var gm);
                    var allowedPos = hasGroup ? gm : PartyPositionMask.All;
                    slots[i] = new SlotCandidateSpec
                    {
                        SlotIndex = (byte)i,
                        AnchorXZ = carrierPos[i],
                        CoreRadiusYalms = 4.5f,
                        AllowedPositions = allowedPos,
                        ForbiddenPartyMask = forbidden | carrierMask,
                        IsVitalSlot = true,
                        MinSoakers = 3,
                        MaxSoakers = 3
                    };

                    if (hasGroup && selfPosBit != PartyPositionMask.None && (allowedPos & selfPosBit) == PartyPositionMask.None)
                    {
                        var hazStart = MathF.Max(world.NowSec, _endSec - 0.35f);
                        sink.SubmitHazard(HazardSpec.Circle(
                            carrierPos[i], 6f, hazStart, _endSec,
                            HazardCertainty.DeterministicStatic, carrierIds[i],
                            actionId ^ unchecked((uint)carrierIds[i]),
                            dangerWeight: 2.5f, actionId: actionId));
                    }
                }

                sink.SubmitSlotAssignment(new SlotAssignmentSpec
                {
                    RuleId = 0x10501u,
                    StageIndex = 0,
                    Mode = SlotAssignmentMode.RoleBalancedPairStack,
                    SlotCount = (byte)count,
                    Slots = slots,
                    ResolveAtSec = _endSec,
                    AllowedPartyMask = nonCarrierAllowed
                });
            }
            else
            {
                var actionId = _watersnakingScoped ? AidAwesomeSplashAerial : AidAwesomeSplash;
                var hazStart = MathF.Max(world.NowSec, _endSec - 0.35f);
                for (var i = 0; i < world.Party.Length; i++)
                {
                    var m = world.Party[i];
                    var slot = m.PartySlot >= 0 ? m.PartySlot : i;
                    if (!m.IsAlive || m.EntityId == selfId)
                        continue;
                    if (useWater && (uint)slot < 8u && !_debuffs.WaterMask.Has(slot))
                        continue;

                    sink.SubmitHazard(HazardSpec.Circle(
                        m.PosXZ, 5f, hazStart, _endSec,
                        HazardCertainty.AllyOwnedDynamic, m.EntityId,
                        actionId ^ unchecked((uint)m.EntityId),
                        dangerWeight: 2.5f, targetPartyMask: PartyBitMask.All8, actionId: actionId));
                }

                if (!selfForbidden && world.Player.PartyPosition != PartyPosition.None)
                {
                    var clockOpt = Module.ActiveStrategy.GetOption("p1.alley_oop", "std_cw");
                    var dir = ResolveClockDirection(world.Player.PartyPosition, clockOpt);
                    var anchorPos = ArenaCenterXZ + (dir * 12f);
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = anchorPos,
                        RadiusYalms = 2f,
                        TargetPartyMask = selfSlot >= 0 ? PartyBitMask.FromSlot(selfSlot) : allowed,
                        Weight = 2.5f,
                        StartSec = _startSec,
                        EndSec = _endSec,
                        IsMandatory = false
                    });
                }
            }
        }

        private void PromoteDelayed()
        {
            if (!_delayedPending)
                return;
            _activeKind = Kind.Stack;
            _watersnakingScoped = false;
            _startSec = _delayedStartSec;
            _endSec = _delayedEndSec;
            _resolveCasts = 0;
            _delayedPending = false;
        }
    }

    /// <summary>
    /// Handles Double Dip and Reverse Alley-Oop baited cones and their 2.8s delayed followup cones.
    /// </summary>
    private sealed class AlleyOopWaterComponent : EncounterComponent
    {
        private const int MaxAfterCones = 16;
        private const float FollowupDelaySec = 2.8f;

        private struct AfterCone
        {
            public Vector2 OriginXZ;
            public float FacingRad;
            public float HalfAngleRad;
            public float StartSec;
            public float EndSec;
            public uint ActionId;
        }

        private readonly DebuffTrackerComponent _debuffs;
        private bool _baitActive;
        private bool _isReverse;
        private ulong _casterId;
        private float _baitStartSec;
        private float _baitEndSec;

        private readonly AfterCone[] _afterCones = new AfterCone[MaxAfterCones];
        private int _afterCount;

        public AlleyOopWaterComponent(EncounterModule module, DebuffTrackerComponent debuffs) : base(module)
        {
            _debuffs = debuffs;
        }

        public override void Reset()
        {
            _baitActive = false;
            _isReverse = false;
            _casterId = 0UL;
            _baitStartSec = 0f;
            _baitEndSec = 0f;
            Array.Clear(_afterCones, 0, _afterCount);
            _afterCount = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidAlleyOopDoubleDipCast);
            sink.RegisterOwnedActionId(AidAlleyOopDoubleDip1);
            sink.RegisterOwnedActionId(AidAlleyOopDoubleDip2);
            sink.RegisterOwnedActionId(AidReverseAlleyOopCast);
            sink.RegisterOwnedActionId(AidReverseAlleyOop1);
            sink.RegisterOwnedActionId(AidReverseAlleyOop2);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidAlleyOopDoubleDipCast && cast.ActionId != AidReverseAlleyOopCast)
                return;
            _baitActive = true;
            _isReverse = cast.ActionId == AidReverseAlleyOopCast;
            _casterId = caster.EntityId;
            _baitStartSec = nowSec;
            _baitEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidAlleyOopDoubleDip1:
                    _baitActive = false;
                    AddAfterCone(caster.PosXZ, cast.RotationRad, Deg15Rad, nowSec + 0.1f, nowSec + FollowupDelaySec, AidAlleyOopDoubleDip2);
                    break;
                case AidReverseAlleyOop1:
                    _baitActive = false;
                    AddAfterCone(caster.PosXZ, cast.RotationRad + Deg22_5Rad, Deg7_5Rad, nowSec + 0.1f, nowSec + FollowupDelaySec, AidReverseAlleyOop2);
                    AddAfterCone(caster.PosXZ, cast.RotationRad - Deg22_5Rad, Deg7_5Rad, nowSec + 0.1f, nowSec + FollowupDelaySec, AidReverseAlleyOop2);
                    break;
                case AidAlleyOopDoubleDip2:
                case AidReverseAlleyOop2:
                    for (var i = _afterCount - 1; i >= 0; i--)
                    {
                        // Angle tolerance 0.08 rad (~4.6 deg) < Deg7_5Rad (~7.5 deg) to avoid pruning neighbor Reverse cones.
                        if (_afterCones[i].ActionId == cast.ActionId
                            && MathF.Abs(MechanicsMath.WrapAngleRad(_afterCones[i].FacingRad - cast.RotationRad)) < 0.08f)
                        {
                            _afterCount--;
                            _afterCones[i] = _afterCones[_afterCount];
                        }
                        else if (_afterCones[i].EndSec > nowSec + 0.35f)
                        {
                            _afterCones[i].EndSec = nowSec + 0.35f;
                        }
                    }
                    break;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_baitActive && world.NowSec > _baitEndSec + 1f)
                _baitActive = false;
            for (var i = _afterCount - 1; i >= 0; i--)
            {
                if (world.NowSec > _afterCones[i].EndSec + 0.5f)
                {
                    _afterCount--;
                    _afterCones[i] = _afterCones[_afterCount];
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_baitActive)
            {
                var source = world.TryFindActor(_casterId, out var found) ? found : world.PrimaryBoss;
                if (source.IsValid)
                {
                    var filterWater = !_debuffs.WaterMask.IsEmpty;
                    for (var i = 0; i < world.Party.Length; i++)
                    {
                        var m = world.Party[i];
                        var slot = m.PartySlot >= 0 ? m.PartySlot : i;
                        if (!m.IsAlive || (uint)slot >= 8u)
                            continue;
                        if (filterWater && !_debuffs.WaterMask.Has(slot))
                            continue;

                        var facing = MechanicsMath.FacingBetween(source.PosXZ, m.PosXZ);
                        var mask = ~PartyBitMask.FromSlot(slot) & PartyBitMask.All8;
                        var actionId = _isReverse ? AidReverseAlleyOop1 : AidAlleyOopDoubleDip1;
                        var hazId = actionId ^ unchecked((uint)m.EntityId);
                        var baitHazStart = MathF.Max(world.NowSec, _baitEndSec - 0.35f);
                        sink.SubmitHazard(HazardSpec.Cone(
                            source.PosXZ, facing, 60f, Deg15Rad, baitHazStart, _baitEndSec,
                            HazardCertainty.AllyOwnedDynamic, m.EntityId, hazId,
                            dangerWeight: 2.5f, targetPartyMask: mask, actionId: actionId));

                        if (_isReverse)
                        {
                            sink.SubmitFutureHazard(HazardSpec.Cone(
                                source.PosXZ, facing + Deg22_5Rad, 60f, Deg7_5Rad, _baitEndSec, _baitEndSec + FollowupDelaySec,
                                HazardCertainty.AllyOwnedDynamic, m.EntityId, AidReverseAlleyOop2 ^ unchecked((uint)m.EntityId), dangerWeight: 2f, actionId: AidReverseAlleyOop2));
                            sink.SubmitFutureHazard(HazardSpec.Cone(
                                source.PosXZ, facing - Deg22_5Rad, 60f, Deg7_5Rad, _baitEndSec, _baitEndSec + FollowupDelaySec,
                                HazardCertainty.AllyOwnedDynamic, m.EntityId, (AidReverseAlleyOop2 + 1u) ^ unchecked((uint)m.EntityId), dangerWeight: 2f, actionId: AidReverseAlleyOop2));
                        }
                        else
                        {
                            sink.SubmitFutureHazard(HazardSpec.Cone(
                                source.PosXZ, facing, 60f, Deg15Rad, _baitEndSec, _baitEndSec + FollowupDelaySec,
                                HazardCertainty.AllyOwnedDynamic, m.EntityId, AidAlleyOopDoubleDip2 ^ unchecked((uint)m.EntityId), dangerWeight: 2f, actionId: AidAlleyOopDoubleDip2));
                        }
                    }

                    var selfSlot = world.PlayerSlot;
                    var selfBaiting = !filterWater || (selfSlot >= 0 && _debuffs.WaterMask.Has(selfSlot));
                    if (selfBaiting && world.Player.PartyPosition != PartyPosition.None)
                    {
                        var clockOpt = Module.ActiveStrategy.GetOption("p1.alley_oop", "std_cw");
                        var dir = ResolveClockDirection(world.Player.PartyPosition, clockOpt);
                        var anchorPos = source.PosXZ + (dir * 8f);
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.PointAnchor,
                            TargetXZ = anchorPos,
                            RadiusYalms = 2f,
                            TargetPartyMask = selfSlot >= 0 ? PartyBitMask.FromSlot(selfSlot) : PartyBitMask.All8,
                            Weight = 2f,
                            StartSec = _baitStartSec,
                            EndSec = _baitEndSec,
                            IsMandatory = false
                        });
                    }
                }
            }

            for (var i = 0; i < _afterCount; i++)
            {
                ref readonly var c = ref _afterCones[i];
                var afterStart = MathF.Max(world.NowSec, c.EndSec - 0.35f);
                sink.SubmitHazard(HazardSpec.Cone(
                    c.OriginXZ, c.FacingRad, 60f, c.HalfAngleRad, afterStart, c.EndSec,
                    HazardCertainty.DeterministicStatic, 0UL, c.ActionId ^ (uint)(i * 31 + 7), dangerWeight: 3f, actionId: c.ActionId));
            }
        }

        private void AddAfterCone(Vector2 originXZ, float facingRad, float halfAngleRad, float startSec, float endSec, uint actionId)
        {
            if (_afterCount >= MaxAfterCones)
                return;
            _afterCones[_afterCount++] = new AfterCone
            {
                OriginXZ = originXZ,
                FacingRad = facingRad,
                HalfAngleRad = halfAngleRad,
                StartSec = startSec,
                EndSec = endSec,
                ActionId = actionId
            };
        }
    }

    /// <summary>
    /// Handles Deep Impact proximity tankbuster bait (furthest non-fire player) and its 10y radial knockback.
    /// </summary>
    private sealed class DeepImpactComponent : EncounterComponent
    {
        private readonly DebuffTrackerComponent _debuffs;
        private bool _active;
        private ulong _sourceId;
        private Vector2 _sourcePosXZ;
        private ulong _baitTargetId;
        private float _startSec;
        private float _endSec;

        public DeepImpactComponent(EncounterModule module, DebuffTrackerComponent debuffs) : base(module)
        {
            _debuffs = debuffs;
        }

        public override void Reset()
        {
            _active = false;
            _sourceId = 0UL;
            _sourcePosXZ = Vector2.Zero;
            _baitTargetId = 0UL;
            _startSec = 0f;
            _endSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidDeepImpactCast);
            sink.RegisterOwnedActionId(AidDeepImpact);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidDeepImpactCast)
                return;
            _active = true;
            _sourceId = caster.EntityId;
            _sourcePosXZ = caster.PosXZ;
            _startSec = nowSec;
            _endSec = cast.EndSec > nowSec ? cast.EndSec + 0.3f : nowSec + 5.2f;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidDeepImpact)
            {
                _active = false;
                _baitTargetId = 0UL;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (!_active)
                return;
            if (world.NowSec > _endSec + 1f)
            {
                _active = false;
                _baitTargetId = 0UL;
                return;
            }

            if (world.TryFindActor(_sourceId, out var src))
                _sourcePosXZ = src.PosXZ;

            ulong bestId = 0UL;
            var bestDistSq = -1f;
            for (var i = 0; i < world.Party.Length; i++)
            {
                var m = world.Party[i];
                var slot = m.PartySlot >= 0 ? m.PartySlot : i;
                if (!m.IsAlive || _debuffs.FireMask.Has(slot))
                    continue;
                var dSq = Vector2.DistanceSquared(m.PosXZ, _sourcePosXZ);
                if (dSq > bestDistSq)
                {
                    bestDistSq = dSq;
                    bestId = m.EntityId;
                }
            }
            _baitTargetId = bestId;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active || _baitTargetId == 0UL || !world.TryFindActor(_baitTargetId, out var target) || target.IsDead)
                return;

            sink.SubmitCombatHint(new CombatHintSpec
            {
                Kind = CombatHintKind.TankBuster,
                SourceEntityId = _sourceId,
                TargetEntityId = _baitTargetId,
                ActionOrStatusId = AidDeepImpact,
                TriggerAtSec = _endSec,
                Severity = 5,
                HintCode = "deep_impact_tb"
            });

            if (world.TryFindPartySlot(_baitTargetId, out var baitSlot))
            {
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Knockback,
                    OriginXZ = _sourcePosXZ,
                    DistanceYalms = 10f,
                    StartSec = _startSec,
                    EndSec = _endSec,
                    IsRadial = true,
                    ImmuneCanNegate = true,
                    TargetPartyMask = PartyBitMask.FromSlot(baitSlot)
                });
            }

            if (_baitTargetId != world.Player.EntityId)
            {
                var hazStart = MathF.Max(world.NowSec, _endSec - 0.35f);
                sink.SubmitHazard(HazardSpec.Circle(
                    target.PosXZ, 6f, hazStart, _endSec,
                    HazardCertainty.AllyOwnedDynamic, _baitTargetId, AidDeepImpact, dangerWeight: 4f, actionId: AidDeepImpact));
            }

            var selfSlot = world.PlayerSlot;
            var selfEligibleTank = world.Player.Role == JobRole.Tank
                && (selfSlot < 0 || !_debuffs.FireMask.Has(selfSlot))
                && (world.Player.PartyPosition == PartyPosition.ST
                    || (selfSlot >= 0 && _debuffs.WaterMask.Has(selfSlot))
                    || _baitTargetId == world.Player.EntityId);
            if (selfEligibleTank)
            {
                var kbOpt = Module.ActiveStrategy.GetOption("p2.sick_swell", "std_kb");
                Vector2 baitDir;
                if (string.Equals(kbOpt, "jp_north_kb", StringComparison.OrdinalIgnoreCase))
                    baitDir = new Vector2(0f, -1f);
                else if (string.Equals(kbOpt, "cn_center_kb", StringComparison.OrdinalIgnoreCase))
                    baitDir = new Vector2(-0.70710678f, 0.70710678f);
                else
                    baitDir = new Vector2(0f, 1f);
                var anchorPos = ArenaCenterXZ + (baitDir * 15f);
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = anchorPos,
                    RadiusYalms = 2.5f,
                    TargetPartyMask = selfSlot >= 0 ? PartyBitMask.FromSlot(selfSlot) : PartyBitMask.All8,
                    Weight = 3f,
                    StartSec = _startSec,
                    EndSec = _endSec,
                    IsMandatory = false
                });
            }
        }
    }

    /// <summary>
    /// Tracks Deep Varial early warning via SickSwell action timeline 0x2487 and active 120-degree cone cast.
    /// </summary>
    private sealed class DeepVarialComponent : EncounterComponent
    {
        private bool _hasEarly;
        private bool _active;
        private bool _hasAuthoritativeCast;
        private ulong _sourceId;
        private Vector2 _originXZ;
        private float _facingRad;
        private float _startSec;
        private float _endSec;

        public DeepVarialComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _hasEarly = false;
            _active = false;
            _hasAuthoritativeCast = false;
            _sourceId = 0UL;
            _originXZ = Vector2.Zero;
            _facingRad = 0f;
            _startSec = 0f;
            _endSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidDeepVarialCast);
            sink.RegisterOwnedActionId(AidDeepVarial);
        }

        public override void OnActorPlayActionTimeline(in EncounterActor actor, ushort timelineId, float nowSec)
        {
            if (actor.DataId != OidSickSwell || timelineId != 0x2487)
                return;
            var rotation = MechanicsMath.NormalizeSignedAngle(actor.FacingRad + MathF.PI);
            _originXZ = ArenaCenterXZ - MechanicsMath.DirectionFromFacing(rotation) * 20f;
            _facingRad = rotation;
            _startSec = nowSec;
            _endSec = nowSec + 14.2f;
            _hasEarly = true;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidDeepVarialCast)
            {
                // Never allow shorter visual wrapper 47249 (5.3s) to overwrite authoritative 46547 (6.8s) cast.
                if (_hasAuthoritativeCast)
                    return;
                _active = true;
                _sourceId = caster.EntityId;
                if (!_hasEarly)
                {
                    _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    _facingRad = cast.RotationRad;
                }
                _startSec = nowSec;
                var wrapperEnd = cast.EndSec > nowSec ? cast.EndSec + 1.5f : nowSec + 6.8f;
                _endSec = MathF.Max(_endSec, wrapperEnd);
                return;
            }

            if (cast.ActionId == AidDeepVarial)
            {
                _active = true;
                _hasAuthoritativeCast = true;
                _sourceId = caster.EntityId;
                _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _facingRad = cast.RotationRad;
                _startSec = nowSec;
                _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6.8f;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidDeepVarial)
            {
                _active = false;
                _hasEarly = false;
                _hasAuthoritativeCast = false;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidDeepVarial)
            {
                _active = false;
                _hasEarly = false;
                _hasAuthoritativeCast = false;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if ((_active || _hasEarly) && world.NowSec > _endSec + 0.5f)
            {
                _active = false;
                _hasEarly = false;
                _hasAuthoritativeCast = false;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active && !_hasEarly)
                return;
            var hazStart = MathF.Max(world.NowSec, _endSec - 0.35f);
            sink.SubmitHazard(HazardSpec.Cone(
                _originXZ, _facingRad, 60f, Deg60Rad, hazStart, _endSec,
                HazardCertainty.DeterministicStatic, _sourceId, AidDeepVarial, dangerWeight: 3.5f, actionId: AidDeepVarial));
        }
    }

    /// <summary>
    /// Zero-alloc Insane Air surfboard MapEffect queue (indices 0x0E..0x16), displaying up to 2 upcoming baits.
    /// </summary>
    private sealed class InsaneAirComponent : EncounterComponent
    {
        private const int MaxQueue = 16;
        private const int MaxActive = 2;

        private enum MechKind : byte
        {
            Spread = 0,
            Stack = 1,
            Tankbuster = 2
        }

        private struct SurfEntry
        {
            public byte Index;
            public bool IsBlue;
            public MechKind Kind;
            public Vector2 PosXZ;
            public float ObservedSec;
            public int ResolvedHits;
        }

        private readonly DebuffTrackerComponent _debuffs;
        private readonly SurfEntry[] _queue = new SurfEntry[MaxQueue];
        private int _queueHead;
        private int _queueTail;
        private readonly SurfEntry[] _active = new SurfEntry[MaxActive];
        private int _activeCount;

        public InsaneAirComponent(EncounterModule module, DebuffTrackerComponent debuffs) : base(module)
        {
            _debuffs = debuffs;
        }

        public override void Reset()
        {
            Array.Clear(_queue, 0, _queue.Length);
            Array.Clear(_active, 0, _active.Length);
            _queueHead = 0;
            _queueTail = 0;
            _activeCount = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidBlastingSnap);
            sink.RegisterOwnedActionId(AidPlungingSnap);
            sink.RegisterOwnedActionId(AidReEntryBlast);
            sink.RegisterOwnedActionId(AidReEntryPlunge);
            sink.RegisterOwnedActionId(AidVerticalBlast);
            sink.RegisterOwnedActionId(AidVerticalPlunge);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidInsaneAirRed
                || cast.ActionId == AidInsaneAirBlue
                || cast.ActionId == AidXtremeInsaneAirRed
                || cast.ActionId == AidXtremeInsaneAirBlue)
            {
                _queueHead = 0;
                _queueTail = 0;
                _activeCount = 0;
            }
            else if (cast.ActionId == AidInsaneAirRedRest
                || cast.ActionId == AidInsaneAirBlueRest
                || cast.ActionId == AidXtremeInsaneAirRedRest
                || cast.ActionId == AidXtremeInsaneAirBlueRest)
            {
                Promote();
            }
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            if (mapEffect.Index < 0x0E || mapEffect.Index > 0x16)
                return;

            var num = mapEffect.Index - 0x0E;
            var row = num / 3;
            var col = num % 3;
            var pos = new Vector2(87f + col * 13f, 87f + row * 13f);

            if (mapEffect.State == 0x00080004u)
            {
                RemoveActiveNear(pos, 1.5f);
                Promote();
                return;
            }

            bool isBlue;
            MechKind kind;
            switch (mapEffect.State)
            {
                case 0x00020001u: isBlue = true; kind = MechKind.Spread; break;
                case 0x00200010u: isBlue = true; kind = MechKind.Stack; break;
                case 0x00800040u: isBlue = true; kind = MechKind.Tankbuster; break;
                case 0x02000100u: isBlue = false; kind = MechKind.Spread; break;
                case 0x08000400u: isBlue = false; kind = MechKind.Stack; break;
                case 0x20001000u: isBlue = false; kind = MechKind.Tankbuster; break;
                default: return;
            }

            if (_queueTail >= MaxQueue)
                return;
            _queue[_queueTail++] = new SurfEntry
            {
                Index = mapEffect.Index,
                IsBlue = isBlue,
                Kind = kind,
                PosXZ = pos,
                ObservedSec = mapEffect.ObservedAtSec
            };
            Promote();
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidBlastingSnap:
                case AidPlungingSnap:
                    if (AdvanceSpreadOrRemoveNear(caster.PosXZ, 2.5f))
                        Promote();
                    break;
                case AidReEntryBlast:
                case AidReEntryPlunge:
                case AidVerticalBlast:
                case AidVerticalPlunge:
                    if (RemoveActiveNear(caster.PosXZ, 2.5f))
                        Promote();
                    break;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            var removed = false;
            for (var i = _activeCount - 1; i >= 0; i--)
            {
                if (world.NowSec > _active[i].ObservedSec + 15f)
                {
                    _activeCount--;
                    for (var j = i; j < _activeCount; j++)
                        _active[j] = _active[j + 1];
                    removed = true;
                }
            }
            if (removed)
                Promote();
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_activeCount == 0)
                return;

            Span<int> nearestIdx = stackalloc int[4];
            Span<float> nearestDist = stackalloc float[4];

            var selfId = world.Player.EntityId;
            var selfSlot = world.PlayerSlot;
            var hasXtremeDebuffs = !_debuffs.XtremeFireMask.IsEmpty || !_debuffs.XtremeWaterMask.IsEmpty;
            var hasP3Debuffs = !_debuffs.FireMask.IsEmpty || !_debuffs.WaterMask.IsEmpty;
            var snakingOpt = Module.ActiveStrategy.GetOption("p3.snaking", "std_lp");
            var lp1Mask = BuildPartyMaskByPositions(in world, ChoreographyParsing.Group1Mask);
            var lp2Mask = BuildPartyMaskByPositions(in world, ChoreographyParsing.Group2Mask);
            var supportMask = BuildPartyMaskByPositions(in world, PartyGroupHelper.SupportsMask);
            var dpsMask = BuildPartyMaskByPositions(in world, PartyGroupHelper.DpsMask);
            var useRoleFallback = string.Equals(snakingOpt, "jp_pair_swap", StringComparison.OrdinalIgnoreCase);

            Span<Vector2> activeStackCenters = stackalloc Vector2[MaxActive];
            Span<ulong> activeStackIds = stackalloc ulong[MaxActive];
            var activeStackCount = 0;

            for (var a = 0; a < _activeCount; a++)
            {
                ref readonly var entry = ref _active[a];
                if (entry.Kind != MechKind.Stack)
                    continue;
                var elemMask = ResolveElementMask(entry.IsBlue, hasXtremeDebuffs, hasP3Debuffs, useRoleFallback, lp1Mask, lp2Mask, supportMask, dpsMask);
                if (FindNearestAlive(world.Party, entry.PosXZ, 1, elemMask, nearestIdx, nearestDist) > 0)
                {
                    var t = world.Party[nearestIdx[0]];
                    activeStackCenters[activeStackCount] = t.PosXZ;
                    activeStackIds[activeStackCount] = t.EntityId;
                    activeStackCount++;
                }
            }

            var selfGoalSubmitted = false;

            for (var a = 0; a < _activeCount; a++)
            {
                ref readonly var entry = ref _active[a];
                var startSec = entry.ObservedSec;
                var endSec = MathF.Max(world.NowSec + 1.5f, entry.ObservedSec + 9f);
                var hazStart = MathF.Max(world.NowSec, endSec - 0.35f);
                var actionId = entry.Kind switch
                {
                    MechKind.Spread => entry.IsBlue ? AidPlungingSnap : AidBlastingSnap,
                    MechKind.Stack => entry.IsBlue ? AidReEntryPlunge : AidReEntryBlast,
                    _ => entry.IsBlue ? AidVerticalPlunge : AidVerticalBlast
                };

                var elemMask = ResolveElementMask(entry.IsBlue, hasXtremeDebuffs, hasP3Debuffs, useRoleFallback, lp1Mask, lp2Mask, supportMask, dpsMask);
                var selfInElement = selfSlot < 0 || elemMask.IsEmpty || elemMask.Has(selfSlot);

                var needed = entry.Kind == MechKind.Spread ? 4 : 1;
                var foundCount = FindNearestAlive(world.Party, entry.PosXZ, needed, elemMask, nearestIdx, nearestDist);

                if (entry.Kind == MechKind.Tankbuster)
                {
                    if (foundCount <= 0)
                        continue;
                    var t = world.Party[nearestIdx[0]];
                    sink.SubmitCombatHint(new CombatHintSpec
                    {
                        Kind = CombatHintKind.TankBuster,
                        TargetEntityId = t.EntityId,
                        ActionOrStatusId = actionId,
                        TriggerAtSec = endSec,
                        Severity = 4,
                        HintCode = "insane_air_tb"
                    });
                    if (t.EntityId != selfId)
                    {
                        sink.SubmitHazard(HazardSpec.Circle(
                            t.PosXZ, 6f, hazStart, endSec,
                            HazardCertainty.AllyOwnedDynamic, t.EntityId,
                            actionId ^ unchecked((uint)t.EntityId), dangerWeight: 3.5f, actionId: actionId));
                    }
                    if (!selfGoalSubmitted && selfInElement && world.Player.Role == JobRole.Tank)
                    {
                        var towardSurf = entry.PosXZ - ArenaCenterXZ;
                        var len = towardSurf.Length();
                        var baitPos = len > 0.5f ? entry.PosXZ - ((towardSurf / len) * 2.5f) : entry.PosXZ;
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.PointAnchor,
                            TargetXZ = baitPos,
                            RadiusYalms = 2.5f,
                            TargetPartyMask = selfSlot >= 0 ? PartyBitMask.FromSlot(selfSlot) : elemMask,
                            Weight = 3.5f,
                            StartSec = startSec,
                            EndSec = endSec,
                            IsMandatory = false
                        });
                        selfGoalSubmitted = true;
                    }
                }
                else if (entry.Kind == MechKind.Stack)
                {
                    if (foundCount <= 0)
                        continue;
                    var t = world.Party[nearestIdx[0]];
                    sink.SubmitCombatHint(new CombatHintSpec
                    {
                        Kind = CombatHintKind.Mitigation,
                        TargetEntityId = t.EntityId,
                        ActionOrStatusId = actionId,
                        TriggerAtSec = endSec,
                        Severity = 3,
                        HintCode = "insane_air_stack"
                    });

                    if (!selfInElement)
                    {
                        // Lumina 46581/46582 (Re-Entry Blast/Plunge) are CastType=13, R=60 Cones, not 6y circles.
                        var facing = MechanicsMath.FacingBetween(entry.PosXZ, t.PosXZ);
                        sink.SubmitHazard(HazardSpec.Cone(
                            entry.PosXZ, facing, 60f, Deg22_5Rad, hazStart, endSec,
                            HazardCertainty.AllyOwnedDynamic, t.EntityId,
                            actionId ^ unchecked((uint)t.EntityId),
                            dangerWeight: 2.8f,
                            targetPartyMask: PartyBitMask.All8 & ~elemMask,
                            actionId: actionId));
                        continue;
                    }

                    if (!selfGoalSubmitted)
                    {
                        if (t.EntityId == selfId)
                        {
                            Span<Vector2> otherCenters = stackalloc Vector2[MaxActive];
                            var otherCount = 0;
                            for (var k = 0; k < activeStackCount; k++)
                            {
                                if (activeStackIds[k] != selfId)
                                    otherCenters[otherCount++] = activeStackCenters[k];
                            }

                            var forbiddenMask = PartyBitMask.All8 & ~elemMask;
                            if (StackGatherHelper.TryResolveSelfGatherTarget(
                                    in world,
                                    5f,
                                    forbiddenMask,
                                    activeStackIds[..activeStackCount],
                                    out var gatherCenter,
                                    out var gatherRadius,
                                    avoidOtherStackCenters: otherCenters[..otherCount]))
                            {
                                sink.SubmitGoal(new GoalHintSpec
                                {
                                    Kind = GoalHintKind.StackOnAlly,
                                    TargetXZ = gatherCenter,
                                    RadiusYalms = gatherRadius,
                                    TargetEntityId = 0UL,
                                    TargetPartyMask = selfSlot >= 0 ? PartyBitMask.FromSlot(selfSlot) : elemMask,
                                    Weight = 4.5f,
                                    StartSec = startSec,
                                    EndSec = endSec,
                                    IsMandatory = true
                                });
                                selfGoalSubmitted = true;
                            }
                        }
                        else
                        {
                            sink.SubmitGoal(new GoalHintSpec
                            {
                                Kind = GoalHintKind.StackOnAlly,
                                TargetXZ = t.PosXZ,
                                RadiusYalms = 4.5f,
                                TargetEntityId = t.EntityId,
                                TargetPartyMask = elemMask,
                                Weight = 4.5f,
                                StartSec = startSec,
                                EndSec = endSec,
                                IsMandatory = true
                            });
                            selfGoalSubmitted = true;
                        }
                    }
                }
                else
                {
                    for (var k = 0; k < foundCount; k++)
                    {
                        var t = world.Party[nearestIdx[k]];
                        var slot = t.PartySlot >= 0 ? t.PartySlot : nearestIdx[k];
                        var facing = MechanicsMath.FacingBetween(entry.PosXZ, t.PosXZ);
                        var mask = (uint)slot < 8u ? ~PartyBitMask.FromSlot(slot) & PartyBitMask.All8 : PartyBitMask.All8;
                        sink.SubmitHazard(HazardSpec.Cone(
                            entry.PosXZ, facing, 60f, Deg22_5Rad, hazStart, endSec,
                            HazardCertainty.AllyOwnedDynamic, t.EntityId,
                            actionId ^ unchecked((uint)t.EntityId),
                            dangerWeight: 2.5f, targetPartyMask: mask, actionId: actionId));
                    }
                }
            }
        }

        private PartyBitMask ResolveElementMask(
            bool isBlue,
            bool hasXtremeDebuffs,
            bool hasP3Debuffs,
            bool useRoleFallback,
            PartyBitMask lp1Mask,
            PartyBitMask lp2Mask,
            PartyBitMask supportMask,
            PartyBitMask dpsMask)
        {
            if (hasXtremeDebuffs)
            {
                // P4 Xtreme Snaking cleanse-swap: Xtreme Firesnaking (4827) takes Blue; Xtreme Watersnaking (4828) takes Red.
                var cleanseMask = isBlue ? _debuffs.XtremeFireMask : _debuffs.XtremeWaterMask;
                if (!cleanseMask.IsEmpty)
                    return cleanseMask;
            }

            if (hasP3Debuffs)
            {
                var elem = isBlue ? _debuffs.WaterMask : _debuffs.FireMask;
                if (!elem.IsEmpty)
                    return elem;
            }

            if (_activeCount >= 2)
            {
                if (useRoleFallback && !supportMask.IsEmpty && !dpsMask.IsEmpty)
                    return isBlue ? dpsMask : supportMask;
                if (!lp1Mask.IsEmpty && !lp2Mask.IsEmpty)
                    return isBlue ? lp2Mask : lp1Mask;
            }

            return PartyBitMask.All8;
        }

        private bool AdvanceSpreadOrRemoveNear(Vector2 pos, float eps)
        {
            var epsSq = eps * eps;
            for (var i = 0; i < _activeCount; i++)
            {
                if (Vector2.DistanceSquared(_active[i].PosXZ, pos) <= epsSq)
                {
                    _active[i].ResolvedHits++;
                    if (_active[i].Kind != MechKind.Spread || _active[i].ResolvedHits >= 4)
                    {
                        _activeCount--;
                        for (var j = i; j < _activeCount; j++)
                            _active[j] = _active[j + 1];
                        return true;
                    }
                    return false;
                }
            }
            return false;
        }

        private void Promote()
        {
            while (_activeCount < MaxActive && _queueHead < _queueTail)
                _active[_activeCount++] = _queue[_queueHead++];
            if (_queueHead == _queueTail)
            {
                _queueHead = 0;
                _queueTail = 0;
            }
        }

        private bool RemoveActiveNear(Vector2 pos, float eps)
        {
            var epsSq = eps * eps;
            for (var i = 0; i < _activeCount; i++)
            {
                if (Vector2.DistanceSquared(_active[i].PosXZ, pos) <= epsSq)
                {
                    _activeCount--;
                    for (var j = i; j < _activeCount; j++)
                        _active[j] = _active[j + 1];
                    return true;
                }
            }
            return false;
        }

        private static int FindNearestAlive(
            ReadOnlySpan<EncounterActor> party,
            Vector2 origin,
            int needed,
            PartyBitMask allowedMask,
            Span<int> outIdx,
            Span<float> outDistSq)
        {
            var count = 0;
            for (var i = 0; i < party.Length; i++)
            {
                if (!party[i].IsAlive)
                    continue;
                var slot = party[i].PartySlot >= 0 ? party[i].PartySlot : i;
                if (!allowedMask.IsEmpty && (uint)slot < 8u && !allowedMask.Has(slot))
                    continue;
                var dSq = Vector2.DistanceSquared(party[i].PosXZ, origin);
                var pos = count;
                while (pos > 0 && dSq < outDistSq[pos - 1])
                {
                    if (pos < needed)
                    {
                        outDistSq[pos] = outDistSq[pos - 1];
                        outIdx[pos] = outIdx[pos - 1];
                    }
                    pos--;
                }
                if (pos < needed)
                {
                    outDistSq[pos] = dSq;
                    outIdx[pos] = i;
                    if (count < needed)
                        count++;
                }
            }
            return count;
        }
    }

    /// <summary>
    /// Handles Watery Grave orb tracking and Red/Blue Xtreme Wave tethers (Red through orb, Blue away from orb).
    /// </summary>
    private sealed class DeepAerialTetherComponent : EncounterComponent
    {
        private const int MaxBaits = 8;
        private const float TetherStretchDistYalms = 30f;

        private struct BaitEntry
        {
            public bool IsRed;
            public ulong SourceId;
            public ulong TargetId;
            public float StartSec;
            public float EndSec;
        }

        private readonly DebuffTrackerComponent _debuffs;
        private readonly BaitEntry[] _baits = new BaitEntry[MaxBaits];
        private int _baitCount;
        private ulong _orbId;
        private Vector2 _orbPosXZ;
        private bool _hasOrb;
        private float _waveHintEndSec;

        public DeepAerialTetherComponent(EncounterModule module, DebuffTrackerComponent debuffs) : base(module)
        {
            _debuffs = debuffs;
        }

        public override void Reset()
        {
            Array.Clear(_baits, 0, _baits.Length);
            _baitCount = 0;
            _orbId = 0UL;
            _orbPosXZ = Vector2.Zero;
            _hasOrb = false;
            _waveHintEndSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedHeadmarkerId(IconTetherRed);
            sink.RegisterOwnedHeadmarkerId(IconTetherBlue);
            sink.RegisterOwnedActionId(AidDeepAerialCast);
            sink.RegisterOwnedActionId(AidXtremeWaveRedFirstCast);
            sink.RegisterOwnedActionId(AidXtremeWaveBlueFirstCast);
            sink.RegisterOwnedActionId(AidXtremeWaveRedRestCast);
            sink.RegisterOwnedActionId(AidXtremeWaveBlueRestCast);
            sink.RegisterOwnedActionId(AidXtremeWaveRed);
            sink.RegisterOwnedActionId(AidXtremeWaveBlue);
            sink.RegisterOwnedTetherId(TetherSickSwell);
            sink.RegisterOwnedTetherId(TetherShort);
            sink.RegisterOwnedTetherId(TetherLong);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId != IconTetherRed && iconId != IconTetherBlue)
                return;
            if (_baitCount >= MaxBaits)
                return;
            var resolvedTarget = targetEntityId != 0UL ? targetEntityId : actor.EntityId;
            _baits[_baitCount++] = new BaitEntry
            {
                IsRed = iconId == IconTetherRed,
                SourceId = actor.EntityId,
                TargetId = resolvedTarget,
                StartSec = nowSec,
                EndSec = nowSec + 5.3f
            };
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId == TetherSickSwell || tether.TetherId == TetherShort || tether.TetherId == TetherLong)
                _waveHintEndSec = MathF.Max(_waveHintEndSec, nowSec + 5.3f);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidDeepAerialCast:
                    _waveHintEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
                    break;
                case AidXtremeWaveRedFirstCast:
                case AidXtremeWaveRedRestCast:
                {
                    var syncedEnd = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f) + 0.3f;
                    _waveHintEndSec = syncedEnd;
                    for (var i = 0; i < _baitCount; i++)
                    {
                        if (_baits[i].IsRed)
                            _baits[i].EndSec = syncedEnd;
                    }
                    break;
                }
                case AidXtremeWaveBlueFirstCast:
                case AidXtremeWaveBlueRestCast:
                {
                    var syncedEnd = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f) + 0.3f;
                    _waveHintEndSec = syncedEnd;
                    for (var i = 0; i < _baitCount; i++)
                    {
                        if (!_baits[i].IsRed)
                            _baits[i].EndSec = syncedEnd;
                    }
                    break;
                }
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidXtremeWaveRed)
                RemoveByTargetOrFirst(isRed: true, cast.TargetEntityId);
            else if (cast.ActionId == AidXtremeWaveBlue)
                RemoveByTargetOrFirst(isRed: false, cast.TargetEntityId);
        }

        public override void Update(in EncounterWorldView world)
        {
            _hasOrb = false;
            _orbId = 0UL;
            for (var i = 0; i < world.Actors.Length; i++)
            {
                var a = world.Actors[i];
                if (a.DataId == OidWateryGrave && a.IsAlive)
                {
                    _hasOrb = true;
                    _orbId = a.EntityId;
                    _orbPosXZ = a.PosXZ;
                    break;
                }
            }

            for (var i = _baitCount - 1; i >= 0; i--)
            {
                if (world.NowSec > _baits[i].EndSec + 1f
                    || (world.TryFindActor(_baits[i].TargetId, out var t) && t.IsDead))
                {
                    RemoveAt(i);
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_hasOrb)
            {
                sink.SubmitPriorityTarget(new PriorityTargetSpec
                {
                    EntityId = _orbId,
                    DataId = OidWateryGrave,
                    Kind = PriorityTargetKind.FocusAdd,
                    Priority = 5,
                    ReasonCode = "watery_grave_orb"
                });
                sink.SubmitRadarMarker(new RadarMarkerSpec
                {
                    Id = OidWateryGrave,
                    Kind = RadarMarkerKind.CircleRing,
                    PosXZ = _orbPosXZ,
                    RadiusYalms = 4f,
                    Label = "orb"
                });
            }

            if (_baitCount == 0)
                return;

            var playerInGrave = _debuffs.HasWateryGrave(world.Player.EntityId);
            for (var i = 0; i < _baitCount; i++)
            {
                ref readonly var b = ref _baits[i];
                if (!world.TryFindActor(b.TargetId, out var target) || target.IsDead)
                    continue;

                var source = ResolveBoss(world, b.IsRed);
                if (!source.IsValid)
                    continue;

                if (b.TargetId == world.Player.EntityId)
                {
                    if (playerInGrave)
                        continue;
                    sink.SubmitCoupledBand(new CoupledBandSpec
                    {
                        RuleId = b.IsRed ? AidXtremeWaveRed : AidXtremeWaveBlue,
                        Kind = CoupledBandKind.ExtremumBait,
                        PartnerEntityId = source.EntityId,
                        AnchorXZ = source.PosXZ,
                        MinDistanceYalms = TetherStretchDistYalms,
                        MaxDistanceYalms = 0f,
                        StartSec = b.StartSec,
                        EndSec = b.EndSec,
                        Weight = 4f
                    });
                    if (_hasOrb)
                    {
                        var selfMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8;
                        var toOrb = _orbPosXZ - source.PosXZ;
                        var toOrbLen = toOrb.Length();
                        if (toOrbLen > 0.5f)
                        {
                            var unitToOrb = toOrb / toOrbLen;
                            Vector2 rawAnchor;
                            if (b.IsRed)
                            {
                                // Red tether slices through Watery Grave orb while stretching >= 30y from boss.
                                rawAnchor = source.PosXZ + (unitToOrb * (TetherStretchDistYalms + 2f));
                            }
                            else
                            {
                                // Blue tether aims into opposite hemisphere offset +-30 deg from unitToOrb (~33-34y chord > 30y stretch, clears R=4y orb).
                                const float Cos30 = 0.8660254f;
                                const float Sin30 = 0.5f;
                                var dirL = new Vector2(
                                    (unitToOrb.X * Cos30) - (unitToOrb.Y * Sin30),
                                    (unitToOrb.X * Sin30) + (unitToOrb.Y * Cos30));
                                var dirR = new Vector2(
                                    (unitToOrb.X * Cos30) + (unitToOrb.Y * Sin30),
                                    -(unitToOrb.X * Sin30) + (unitToOrb.Y * Cos30));
                                var candL = source.PosXZ + (dirL * 36f);
                                var candR = source.PosXZ + (dirR * 36f);
                                rawAnchor = Vector2.DistanceSquared(world.Player.PosXZ, candL) <= Vector2.DistanceSquared(world.Player.PosXZ, candR)
                                    ? candL
                                    : candR;
                            }
                            var arenaBounds = world.Arena.ToArenaBounds();
                            var anchor = arenaBounds.IsUnbounded
                                ? rawAnchor
                                : arenaBounds.ClampInside(rawAnchor, applyPlayerInset: true, extraMargin: 0.5f);
                            sink.SubmitGoal(new GoalHintSpec
                            {
                                Kind = GoalHintKind.PointAnchor,
                                TargetXZ = anchor,
                                RadiusYalms = b.IsRed ? 2.5f : 3f,
                                TargetPartyMask = selfMask,
                                Weight = b.IsRed ? 5f : 4.5f,
                                StartSec = b.StartSec,
                                EndSec = b.EndSec,
                                IsMandatory = true
                            });
                        }

                        sink.SubmitCombatHint(new CombatHintSpec
                        {
                            Kind = CombatHintKind.Mitigation,
                            SourceEntityId = source.EntityId,
                            TargetEntityId = _orbId,
                            ActionOrStatusId = b.IsRed ? AidXtremeWaveRed : AidXtremeWaveBlue,
                            TriggerAtSec = b.EndSec,
                            Severity = b.IsRed ? (byte)4 : (byte)3,
                            HintCode = b.IsRed ? "bait_through_orb" : "bait_away_orb"
                        });
                    }
                    continue;
                }

                var facing = MechanicsMath.FacingBetween(source.PosXZ, target.PosXZ);
                var waveAid = b.IsRed ? AidXtremeWaveRed : AidXtremeWaveBlue;
                var hazStart = MathF.Max(world.NowSec, b.EndSec - 0.35f);
                sink.SubmitHazard(HazardSpec.Rect(
                    source.PosXZ, facing, 60f, 4f, hazStart, b.EndSec, 0f,
                    HazardCertainty.AllyOwnedDynamic, b.TargetId, waveAid ^ unchecked((uint)b.TargetId),
                    dangerWeight: 3f, actionId: waveAid));
            }
        }

        private EncounterActor ResolveBoss(in EncounterWorldView world, bool isRed)
        {
            var dataId = isRed ? OidRedHot : OidDeepBlue;
            for (var i = 0; i < world.Actors.Length; i++)
            {
                if (world.Actors[i].DataId == dataId)
                    return world.Actors[i];
            }
            return isRed ? world.PrimaryBoss : default;
        }

        private void RemoveByTargetOrFirst(bool isRed, ulong targetEntityId)
        {
            if (targetEntityId != 0UL)
            {
                for (var i = 0; i < _baitCount; i++)
                {
                    if (_baits[i].IsRed == isRed && _baits[i].TargetId == targetEntityId)
                    {
                        RemoveAt(i);
                        return;
                    }
                }
            }
            for (var i = 0; i < _baitCount; i++)
            {
                if (_baits[i].IsRed == isRed)
                {
                    RemoveAt(i);
                    return;
                }
            }
        }

        private void RemoveAt(int index)
        {
            _baitCount--;
            for (var i = index; i < _baitCount; i++)
                _baits[i] = _baits[i + 1];
        }
    }

    /// <summary>
    /// Handles Deep Aerial 2-man Watery Grave towers with role/element filtering and capacity-aware soaker assignment.
    /// </summary>
    private sealed class DeepAerialTowerComponent : EncounterComponent
    {
        private struct TowerEntry
        {
            public ulong CasterId;
            public Vector2 PosXZ;
            public float StartSec;
            public float EndSec;
        }

        private readonly DebuffTrackerComponent _debuffs;
        private readonly TowerEntry[] _towers = new TowerEntry[4];
        private int _count;

        public DeepAerialTowerComponent(EncounterModule module, DebuffTrackerComponent debuffs) : base(module)
        {
            _debuffs = debuffs;
        }

        public override void Reset()
        {
            Array.Clear(_towers, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidDeepAerial);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidDeepAerial || _count >= _towers.Length)
                return;

            var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            for (var i = 0; i < _count; i++)
            {
                if (_towers[i].CasterId == caster.EntityId)
                {
                    _towers[i].PosXZ = pos;
                    _towers[i].StartSec = nowSec;
                    _towers[i].EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
                    return;
                }
            }

            _towers[_count++] = new TowerEntry
            {
                CasterId = caster.EntityId,
                PosXZ = pos,
                StartSec = nowSec,
                EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f
            };
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidDeepAerial)
                return;
            for (var i = _count - 1; i >= 0; i--)
            {
                if (_towers[i].CasterId == caster.EntityId)
                    RemoveAt(i);
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _towers[i].EndSec + 0.5f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0)
                return;

            // Deep Aerial traps 2 designated players (PF standard: Healers; forbid Firesnaking and Tanks).
            // Require >= 2 alive non-Fire healers before locking tower to healers so a dead healer lets DPS flex-soak.
            var forbidden = _debuffs.FireMask;
            var healerMask = PartyBitMask.Empty;
            var aliveHealers = 0;
            for (var i = 0; i < world.Party.Length; i++)
            {
                ref readonly var m = ref world.Party[i];
                var slot = m.PartySlot >= 0 ? m.PartySlot : i;
                if ((uint)slot >= 8u)
                    continue;
                if (m.Role == JobRole.Tank)
                    forbidden = forbidden.With(slot);
                else if (m.IsAlive && m.Role == JobRole.Healer && !_debuffs.FireMask.Has(slot))
                {
                    healerMask = healerMask.With(slot);
                    aliveHealers++;
                }
            }

            var lockToHealers = aliveHealers >= 2 && _count == 1;
            var allowedMask = lockToHealers
                ? healerMask
                : (PartyBitMask.All8 & ~forbidden);
            var allowedPositions = lockToHealers
                ? (PartyPositionMask.H1 | PartyPositionMask.H2)
                : (PartyPositionMask.All & ~(PartyPositionMask.MT | PartyPositionMask.ST));

            var selfSlot = world.PlayerSlot;
            var selfAllowed = selfSlot < 0 || allowedMask.Has(selfSlot);

            if (!selfAllowed)
            {
                var selfMask = selfSlot >= 0 ? PartyBitMask.FromSlot(selfSlot) : forbidden;
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var t = ref _towers[i];
                    var hazStart = MathF.Max(world.NowSec, t.EndSec - 0.35f);
                    sink.SubmitHazard(HazardSpec.Circle(
                        t.PosXZ, 6f, hazStart, t.EndSec,
                        HazardCertainty.DeterministicStatic, t.CasterId,
                        AidDeepAerial ^ unchecked((uint)t.CasterId),
                        dangerWeight: 2.5f, targetPartyMask: selfMask, actionId: AidDeepAerial));
                }
                return;
            }

            if (_count == 1)
            {
                ref readonly var t = ref _towers[0];
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.SoakDisk,
                    TargetXZ = t.PosXZ,
                    RadiusYalms = 6f,
                    TargetPartyMask = allowedMask,
                    Weight = 6.5f,
                    StartSec = t.StartSec,
                    EndSec = t.EndSec,
                    IsMandatory = true
                });
                return;
            }

            var slots = default(SlotCandidateBuffer8);
            var n = _count < 8 ? _count : 8;
            var earliestEnd = float.PositiveInfinity;
            for (var i = 0; i < n; i++)
            {
                ref readonly var t = ref _towers[i];
                if (t.EndSec < earliestEnd)
                    earliestEnd = t.EndSec;
                slots[i] = new SlotCandidateSpec
                {
                    SlotIndex = (byte)i,
                    AnchorXZ = t.PosXZ,
                    CoreRadiusYalms = 6f,
                    AllowedPositions = allowedPositions,
                    ForbiddenPartyMask = PartyBitMask.All8 & ~allowedMask,
                    IsVitalSlot = true,
                    MinSoakers = 2,
                    MaxSoakers = 2
                };
            }

            sink.SubmitSlotAssignment(new SlotAssignmentSpec
            {
                RuleId = AidDeepAerial,
                StageIndex = 0,
                Mode = SlotAssignmentMode.RoleBalancedPairStack,
                SlotCount = (byte)n,
                Slots = slots,
                ResolveAtSec = earliestEnd,
                AllowedPartyMask = allowedMask
            });
        }

        private void RemoveAt(int index)
        {
            var remaining = _count - index - 1;
            if (remaining > 0)
                Array.Copy(_towers, index + 1, _towers, index, remaining);
            _towers[--_count] = default;
        }
    }

    /// <summary>
    /// Handles Bailout (46512/46513, CastType=2, R=15y, 1.0s cast) 15y defamation explosions on cleansing players.
    /// Non-carriers immediately avoid the full 15y radius; carriers spread away from the opposite carrier and party.
    /// </summary>
    private sealed class BailoutComponent : EncounterComponent
    {
        private const float BailoutRadiusYalms = 15f;
        private const int MaxCasts = 4;

        private struct BailoutCast
        {
            public bool Active;
            public uint ActionId;
            public ulong TargetId;
            public Vector2 FallbackPosXZ;
            public float StartSec;
            public float EndSec;
        }

        private readonly BailoutCast[] _casts = new BailoutCast[MaxCasts];
        private int _count;

        public BailoutComponent(EncounterModule module, DebuffTrackerComponent debuffs) : base(module)
        {
            _ = debuffs;
        }

        public override void Reset()
        {
            Array.Clear(_casts, 0, _casts.Length);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidBailout1);
            sink.RegisterOwnedActionId(AidBailout2);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidBailout1 && cast.ActionId != AidBailout2)
                return;

            var targetId = cast.TargetEntityId != 0UL ? cast.TargetEntityId : caster.CastTargetId;
            var entry = new BailoutCast
            {
                Active = true,
                ActionId = cast.ActionId,
                TargetId = targetId,
                FallbackPosXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                StartSec = nowSec,
                EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 1.0f
            };

            for (var i = 0; i < _count; i++)
            {
                if (_casts[i].ActionId == cast.ActionId && _casts[i].TargetId == targetId)
                {
                    _casts[i] = entry;
                    return;
                }
            }
            if (_count < MaxCasts)
                _casts[_count++] = entry;
        }

        public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            ClearByActionAndTarget(cast.ActionId, cast.TargetEntityId);
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            ClearByActionAndTarget(cast.ActionId, cast.TargetEntityId);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            ClearByActionAndTarget(cast.ActionId, cast.TargetEntityId);
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (!_casts[i].Active || world.NowSec > _casts[i].EndSec + 0.5f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0)
                return;

            var nowSec = world.NowSec;
            var selfId = world.Player.EntityId;
            var selfSlot = world.PlayerSlot;
            var selfMask = selfSlot >= 0 ? PartyBitMask.FromSlot(selfSlot) : PartyBitMask.All8;

            var selfIsCarrier = false;
            var selfCastIndex = -1;
            Span<Vector2> resolvedPos = stackalloc Vector2[MaxCasts];
            Span<bool> valid = stackalloc bool[MaxCasts];

            for (var i = 0; i < _count; i++)
            {
                valid[i] = TryResolveCarrier(in world, in _casts[i], out resolvedPos[i]);
                if (!valid[i])
                    continue;

                ref readonly var c = ref _casts[i];
                var endSec = MathF.Max(c.EndSec, nowSec + 0.1f);

                if (c.TargetId != 0UL && c.TargetId == selfId)
                {
                    selfIsCarrier = true;
                    selfCastIndex = i;
                    sink.SubmitCombatHint(new CombatHintSpec
                    {
                        Kind = CombatHintKind.PersonalDamage,
                        TargetEntityId = selfId,
                        TargetPartyMask = selfMask,
                        ActionOrStatusId = c.ActionId,
                        TriggerAtSec = endSec,
                        Severity = 4,
                        HintCode = "bailout_defamation"
                    });
                    continue;
                }

                // 1.0s cast with 15y radius: start hazard immediately at nowSec so allies have full time to escape.
                sink.SubmitHazard(HazardSpec.Circle(
                    resolvedPos[i],
                    BailoutRadiusYalms,
                    nowSec,
                    endSec,
                    HazardCertainty.AllyOwnedDynamic,
                    c.TargetId,
                    c.ActionId ^ unchecked((uint)c.TargetId),
                    dangerWeight: 4.0f,
                    targetPartyMask: selfMask,
                    actionId: c.ActionId));
            }

            if (!selfIsCarrier || selfCastIndex < 0)
                return;

            // Carrier spreads toward the arena edge away from opposite carrier(s) and party centroid.
            var repelSum = Vector2.Zero;
            var repelCount = 0;
            for (var i = 0; i < _count; i++)
            {
                if (i == selfCastIndex || !valid[i])
                    continue;
                repelSum += resolvedPos[i] * 2f;
                repelCount += 2;
            }
            for (var i = 0; i < world.Party.Length; i++)
            {
                ref readonly var m = ref world.Party[i];
                if (!m.IsAlive || m.EntityId == selfId)
                    continue;
                repelSum += m.PosXZ;
                repelCount++;
            }

            var selfPos = world.Player.PosXZ;
            var away = repelCount > 0 ? (selfPos - (repelSum / repelCount)) : (selfPos - ArenaCenterXZ);
            var awayLen = away.Length();
            var dir = awayLen > 0.5f ? (away / awayLen) : new Vector2(0f, -1f);
            var rawAnchor = ArenaCenterXZ + (dir * 17.5f);
            var bounds = world.Arena.ToArenaBounds();
            var safeAnchor = bounds.IsUnbounded ? rawAnchor : bounds.ClampInside(rawAnchor, applyPlayerInset: true, extraMargin: 0.75f);

            ref readonly var selfCast = ref _casts[selfCastIndex];
            sink.SubmitGoal(new GoalHintSpec
            {
                Kind = GoalHintKind.PointAnchor,
                TargetXZ = safeAnchor,
                RadiusYalms = 2.5f,
                TargetPartyMask = selfMask,
                Weight = 4.5f,
                StartSec = nowSec,
                EndSec = MathF.Max(selfCast.EndSec, nowSec + 0.1f),
                IsMandatory = true
            });
        }

        private static bool TryResolveCarrier(in EncounterWorldView world, in BailoutCast entry, out Vector2 posXZ)
        {
            if (entry.TargetId != 0UL)
            {
                if (entry.TargetId == world.Player.EntityId)
                {
                    posXZ = world.Player.PosXZ;
                    return !world.Player.IsDead;
                }
                if (world.TryFindActor(entry.TargetId, out var target))
                {
                    posXZ = target.PosXZ;
                    return !target.IsDead;
                }
            }
            posXZ = entry.FallbackPosXZ;
            return true;
        }

        private void ClearByActionAndTarget(uint actionId, ulong targetEntityId)
        {
            if (actionId != AidBailout1 && actionId != AidBailout2)
                return;
            for (var i = _count - 1; i >= 0; i--)
            {
                if (_casts[i].ActionId == actionId && (targetEntityId == 0UL || _casts[i].TargetId == targetEntityId))
                    RemoveAt(i);
            }
        }

        private void RemoveAt(int index)
        {
            var remaining = _count - index - 1;
            if (remaining > 0)
                Array.Copy(_casts, index + 1, _casts, index, remaining);
            _casts[--_count] = default;
        }
    }
}
