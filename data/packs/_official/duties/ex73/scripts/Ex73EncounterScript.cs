using System;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Ex73;

/// <summary>
/// Hand-authored encounter script for Ex5Necron (duty 'ex73', Territory 1296, CFC 1062).
/// Ported from BossModReborn Dawntrail/Extreme/Ex5Necron and Trial/T05Necron/Necron.
/// </summary>
public sealed class Ex73EncounterScript : EcsEncounterModule
{
    public const string Key = "ex73";
    public const uint MapTerritoryId = 1296u;
    public static readonly Vector2 ArenaCenterXZ = new(100f, 100f);

    private const ushort TagMementoCast = 10;
    private const ushort TagMementoSplit = 11;
    private const ushort TagMementoRestore = 12;
    private const ushort TagGrandCrossArena = 13;
    private const ushort TagDefaultArena = 14;
    private const ushort TagArenaChangeVisual = 15;
    private const ushort TagNeutronRing = 16;

    internal const ushort ModIdMementoSplit = 10;
    internal const short ModPrioMementoSplit = 20;
    internal const ushort ModIdGrandCross = 20;
    internal const short ModPrioGrandCross = 30;
    internal const ushort ModIdPrisonIsland = 30;
    internal const short ModPrioPrisonIsland = 50;
    internal const float PrisonPlayerYBelowThreshold = -50f;
    private const float PrisonDistanceThresholdSq = 80f * 80f;

    internal static bool IsOnPrisonIsland(Vector3 pos) =>
        pos.Y < -100f || Vector2.DistanceSquared(new Vector2(pos.X, pos.Z), ArenaCenterXZ) > PrisonDistanceThresholdSq;

    internal static bool IsOnPrisonIslandForArena(Vector3 pos) =>
        pos.Y < PrisonPlayerYBelowThreshold || Vector2.DistanceSquared(new Vector2(pos.X, pos.Z), ArenaCenterXZ) > PrisonDistanceThresholdSq;

    public static readonly ArenaBoundsSpec DefaultRectArena =
        ArenaBoundsSpec.Rect(ArenaCenterXZ, 18f, 15f);

    public static readonly ArenaBoundsSpec GrandCrossCircleArena =
        ArenaBoundsSpec.Circle(ArenaCenterXZ, 9f);

    public static readonly ArenaBoundsSpec MementoMoriSplitArena =
        ArenaBoundsSpec.CustomDiff(ArenaCenterXZ, 18f, 15f, ArenaCenterXZ, 6f, 15f);

    internal const uint OidLoomingSpecter1 = 0x49DDu;
    internal const uint OidBeckoningHands = 0x4912u;
    internal const uint OidAzureAether1 = 0x4949u;
    internal const uint OidAzureAether2 = 0x4914u;
    internal const uint OidIcyHands1 = 0x490Cu;
    internal const uint OidIcyHands2 = 0x4911u;
    internal const uint OidIcyHands3 = 0x490Du;
    internal const uint OidIcyHands5 = 0x490Fu;
    internal const uint OidIcyHands6 = 0x490Eu;

    internal const uint AidBlueShockwaveVisual1 = 44592u;
    internal const uint AidBlueShockwaveVisual2 = 44594u;
    internal const uint AidBlueShockwave = 44593u;

    internal const uint AidFearOfDeath = 44550u;
    internal const uint AidFearOfDeathAoe1 = 44551u;
    internal const uint AidFearOfDeathAoe2 = 44577u;

    internal const uint AidChokingGraspBait = 44552u;
    internal const uint AidChokingGraspAoe1 = 44567u;
    internal const uint AidChokingGraspAoe2 = 44579u;
    internal const uint AidChokingGraspAoe3 = 44584u;
    internal const uint AidChokingGraspTb = 44587u;

    internal const uint AidColdGripVisual1 = 44553u;
    internal const uint AidColdGripVisual2 = 44554u;
    internal const uint AidColdGrip = 44612u;
    internal const uint AidExistentialDread = 44555u;

    internal const uint AidMementoMori1 = 44566u;
    internal const uint AidMementoMori2 = 44565u;

    internal const uint AidSmiteOfGloomVisual = 44601u;
    internal const uint AidSmiteOfGloom = 44602u;

    internal const uint AidTwofoldBlight = 44557u;
    internal const uint AidFourfoldBlight = 44558u;
    internal const uint AidTheSecondSeason = 45167u;
    internal const uint AidTheFourthSeason = 45168u;
    internal const uint AidShockwaveLp = 44559u;
    internal const uint AidShockwavePs = 44560u;

    internal const uint AidSoulReaping = 44556u;
    internal const uint AidRelentlessReaping = 44564u;
    internal const uint AidCropRotation = 44610u;
    internal const uint AidAetherblightVisualRect1 = 44607u;
    internal const uint AidAetherblightRect1 = 44608u;
    internal const uint AidAetherblightVisualRect2 = 44563u;
    internal const uint AidAetherblightRect2 = 45185u;
    internal const uint AidAetherblightVisualCircle = 44561u;
    internal const uint AidAetherblightCircle = 45183u;
    internal const uint AidAetherblightVisualDonut = 44562u;
    internal const uint AidAetherblightDonut = 45184u;

    internal const uint AidTheEndsEmbraceVisual = 44597u;
    internal const uint AidTheEndsEmbrace = 44598u;

    internal const uint AidArenaChangeVisual = 44604u;
    internal const uint AidGrandCross = 44568u;
    internal const uint AidGrandCrossBait = 44571u;
    internal const uint AidGrandCrossRect = 44569u;
    internal const uint AidGrandCrossSpread = 44572u;

    internal const uint AidShock = 44573u;
    internal const uint AidElectrify = 44574u;

    internal const uint AidGrandCrossProximity = 44570u;
    internal const uint AidNeutronRingVisual = 44575u;
    internal const uint AidNeutronRing = 44576u;

    internal const uint AidDarknessOfEternityVisual = 44580u;
    internal const uint AidDarknessOfEternity = 44581u;
    internal const uint AidInevitability = 44583u;

    internal const uint AidSpecterOfDeath = 44606u;
    internal const uint AidInvitationVisual = 44591u;
    internal const uint AidInvitation = 44818u;

    internal const uint AidCircleOfLivesVisual = 44599u;
    internal const uint AidCircleOfLives = 44600u;
    internal const uint AidMassMacabre = 44595u;
    internal const uint AidMacabreMark = 44819u;

    internal const uint AidMutedStruggle = 44578u;
    internal const uint AidSpreadingFear1 = 44585u;
    internal const uint AidSpreadingFear2 = 44586u;
    internal const uint AidChillingFingers = 44589u;
    internal const uint AidChokingGraspHealer = 44590u;

    internal const uint AidDarknessOfEternityEnrage = 44613u;
    internal const uint AidDarknessOfEternityEnrageRepeat = 44582u;

    internal const uint IconAetherblightCircle = 604u;
    internal const uint IconAetherblightDonut = 605u;
    internal const uint IconAetherblightRectDouble = 606u;
    internal const uint IconAetherblightRectSingle = 607u;
    internal const uint IconGrandCross = 611u;
    internal const uint IconSmiteOfGloom = 612u;
    internal const uint IconTheEndsEmbrace = 614u;
    internal const uint IconBlueShockwave = 615u;
    internal const uint IconMutedStruggle = 381u;
    internal const uint IconPrisonTank = 218u;

    internal const uint TetherInvitation = 102u;
    internal const uint TetherGrandCross1 = 343u;
    internal const uint TetherGrandCross2 = 344u;
    internal const uint TetherReaping1 = 347u;
    internal const uint TetherReaping2 = 348u;
    internal const uint TetherReaping3 = 349u;
    internal const uint TetherReaping4 = 350u;

    internal const PartyPositionMask Group1Mask =
        PartyPositionMask.MT | PartyPositionMask.H1 | PartyPositionMask.D1 | PartyPositionMask.D3;
    internal const PartyPositionMask Group2Mask =
        PartyPositionMask.ST | PartyPositionMask.H2 | PartyPositionMask.D2 | PartyPositionMask.D4;

    internal const uint SidMagicVulnerabilityUp = 2941u;
    internal const uint SidDoom = 4683u;
    internal const uint SidSlow = 3464u;

    internal const float DegToRad = MathF.PI / 180f;

    private InvitationComponent? _invitationComponent;
    private MassMacabreComponent? _massMacabreComponent;

    public Ex73EncounterScript()
        : base(DefaultRectArena)
    {
        RegisterComponents();
    }

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public override void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(DefaultRectArena);

        b.SimpleAoe(AidMutedStruggle, HazardShape.Rect, 40f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5.0f);
        b.SimpleAoe(AidChokingGraspTb, HazardShape.Rect, 24f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5.0f);
        b.SimpleAoe(AidChokingGraspHealer, HazardShape.Rect, 24f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5.0f);
        b.SimpleAoe(AidChillingFingers, HazardShape.Rect, 24f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5.0f);

        // Fact-only entries for arena/intermission casts whose hazards are managed by IntermissionAndArenaComponent.
        b.Action(AidMementoMori1, TagMementoCast);
        b.Action(AidMementoMori2, TagMementoCast);
        b.Action(AidArenaChangeVisual, TagArenaChangeVisual);
        b.Action(AidNeutronRing, TagNeutronRing);

        b.MapEffect(0x18, 0x00020001u, TagMementoSplit);
        b.MapEffect(0x18, 0x00080004u, TagMementoRestore);
        b.DirectorUpdate(0x8000000Du, 0x2u, TagGrandCrossArena);
        b.DirectorUpdate(0x8000000Du, 0x1u, TagDefaultArena);

        b.On(MechEventKind.MapEffect, TagMementoSplit)
            .ClearArenaModifier(ModIdGrandCross);
        b.On(MechEventKind.MapEffect, TagMementoSplit)
            .SetArenaModifier(ModIdMementoSplit, ModPrioMementoSplit, ArenaModifierOp.ReplaceOuter, MementoMoriSplitArena);
        b.On(MechEventKind.MapEffect, TagMementoRestore)
            .ClearArenaModifier(ModIdMementoSplit);
        b.On(MechEventKind.MapEffect, TagMementoRestore)
            .ClearArenaModifier(ModIdGrandCross);

        b.On(MechEventKind.DirectorUpdate, TagGrandCrossArena)
            .SetArenaModifier(ModIdGrandCross, ModPrioGrandCross, ArenaModifierOp.ReplaceOuter, GrandCrossCircleArena);
        b.On(MechEventKind.DirectorUpdate, TagDefaultArena)
            .ClearArenaModifier(ModIdGrandCross);
        b.On(MechEventKind.DirectorUpdate, TagDefaultArena)
            .ClearArenaModifier(ModIdMementoSplit);

        b.On(MechEventKind.CastFinished, TagArenaChangeVisual)
            .SetArenaModifier(ModIdGrandCross, ModPrioGrandCross, ArenaModifierOp.ReplaceOuter, GrandCrossCircleArena);
        b.On(MechEventKind.CastFinished, TagMementoCast)
            .ClearArenaModifier(ModIdGrandCross);
        b.On(MechEventKind.CastFinished, TagMementoCast)
            .SetArenaModifier(ModIdMementoSplit, ModPrioMementoSplit, ArenaModifierOp.ReplaceOuter, MementoMoriSplitArena);
        b.On(MechEventKind.CastFinished, TagNeutronRing)
            .ClearArenaModifier(ModIdGrandCross);
        b.On(MechEventKind.EventCast, TagNeutronRing)
            .ClearArenaModifier(ModIdGrandCross);

        b.CombatHint(CombatHintKind.TankSwap, actionId: AidBlueShockwaveVisual1, severity: 5, hintCode: "tank_swap");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidFearOfDeath, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidGrandCross, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidGrandCrossProximity, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidNeutronRingVisual, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidNeutronRing, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidDarknessOfEternityVisual, severity: 4, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidDarknessOfEternity, severity: 4, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidInevitability, severity: 4, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidTheEndsEmbraceVisual, severity: 2, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidCircleOfLivesVisual, severity: 2, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidSpreadingFear1, severity: 5, hintCode: "enrage");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidDarknessOfEternityEnrage, severity: 5, hintCode: "enrage");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidDarknessOfEternityEnrageRepeat, severity: 5, hintCode: "enrage");
        b.CombatHint(CombatHintKind.Cleanse, statusId: SidSlow, severity: 4, hintCode: "cleanse");
        b.CombatHint(CombatHintKind.Interrupt, actionId: AidSpreadingFear2, severity: 4, hintCode: "interrupt");

        b.Transformer(new Ex73ArenaRuleTransformer());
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
        _invitationComponent = new InvitationComponent(this);
        _massMacabreComponent = new MassMacabreComponent(this);

        ActivatePersistentComponent(new IntermissionAndArenaComponent(this));
        ActivatePersistentComponent(new BlueShockwaveComponent(this));
        ActivatePersistentComponent(new FearOfDeathAndGraspComponent(this));
        ActivatePersistentComponent(new ColdGripExistentialDreadComponent(this));
        ActivatePersistentComponent(new SmiteOfGloomComponent(this));
        ActivatePersistentComponent(new CircleOfLivesComponent(this));
        ActivatePersistentComponent(new AetherblightComponent(this));
        ActivatePersistentComponent(new ShockwaveComponent(this));
        ActivatePersistentComponent(new GrandCrossComponent(this));
        ActivatePersistentComponent(_invitationComponent);
        ActivatePersistentComponent(_massMacabreComponent);
        ActivatePersistentComponent(new PrisonsAndAddsComponent(this));
        ActivatePersistentComponent(new SpreadFromIconComponent(
            this, IconTheEndsEmbrace, 3f, durationSec: 4.1f, clearActionId: AidTheEndsEmbrace));
    }

    internal static Vector2 OrthoL(Vector2 v) => new(v.Y, -v.X);
    internal static Vector2 OrthoR(Vector2 v) => new(-v.Y, v.X);

    internal static bool InSquare(Vector2 point, Vector2 center, float halfSize) =>
        MathF.Abs(point.X - center.X) <= halfSize && MathF.Abs(point.Y - center.Y) <= halfSize;

    /// <summary>
    /// Tracks Intermission director update, MementoMori split arena, GrandCross circle arena,
    /// NeutronRing arena restore, and MementoMori center line hazard.
    /// </summary>
    private sealed class IntermissionAndArenaComponent : EncounterComponent
    {
        private bool _intermissionStarted;
        private bool _mementoActive;
        private uint _mementoActionId;
        private Vector2 _mementoOrigin;
        private float _mementoFacing;
        private float _mementoEndSec;
        private float _lastMassMacabreSec = -1000f;

        private bool _arenaChangeActive;
        private float _arenaChangeEndSec;

        private bool _neutronPendingRestore;
        private float _neutronRestoreAtSec;

        private readonly Ex73EncounterScript _script;

        public IntermissionAndArenaComponent(Ex73EncounterScript module) : base(module)
        {
            _script = module;
        }

        public bool IntermissionStarted => _intermissionStarted;

        public override void Reset()
        {
            _intermissionStarted = false;
            _mementoActive = false;
            _mementoActionId = 0u;
            _lastMassMacabreSec = -1000f;
            _arenaChangeActive = false;
            _neutronPendingRestore = false;
            _neutronRestoreAtSec = 0f;
            _script.ClearArenaModifierSynced(ModIdMementoSplit);
            _script.ClearArenaModifierSynced(ModIdGrandCross);
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidMementoMori1);
            sink.RegisterOwnedActionId(AidMementoMori2);
            sink.RegisterOwnedActionId(AidArenaChangeVisual);
        }

        public override void OnDirectorUpdate(in DirectorUpdateEvent directorUpdate)
        {
            if (directorUpdate.UpdateId == 0x8000000Cu && directorUpdate.Param2 == 0u)
            {
                _intermissionStarted = true;
            }
            else if (directorUpdate.UpdateId == 0x8000000Du && directorUpdate.Param1 == 0x2u)
            {
                _script.SetArenaModifierSynced(ModIdGrandCross, ModPrioGrandCross, ArenaModifierOp.ReplaceOuter, in GrandCrossCircleArena);
                _arenaChangeActive = false;
                _mementoActive = false;
                _neutronPendingRestore = false;
            }
            else if (directorUpdate.UpdateId == 0x8000000Du && directorUpdate.Param1 == 0x1u)
            {
                _script.ClearArenaModifierSynced(ModIdGrandCross);
                _script.ClearArenaModifierSynced(ModIdMementoSplit);
                _arenaChangeActive = false;
                _mementoActive = false;
                _neutronPendingRestore = false;
            }
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            if (mapEffect.Index == 0x18)
            {
                if (mapEffect.State == 0x00020001u)
                {
                    _script.SetArenaModifierSynced(ModIdMementoSplit, ModPrioMementoSplit, ArenaModifierOp.ReplaceOuter, in MementoMoriSplitArena);
                    _mementoActive = false;
                }
                else if (mapEffect.State == 0x00080004u)
                {
                    _script.ClearArenaModifierSynced(ModIdMementoSplit);
                    _script.ClearArenaModifierSynced(ModIdGrandCross);
                    _mementoActive = false;
                    _neutronPendingRestore = false;
                }
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidMassMacabre:
                    _lastMassMacabreSec = nowSec;
                    break;
                case AidMementoMori1:
                case AidMementoMori2:
                    _mementoActive = true;
                    _mementoActionId = cast.ActionId;
                    _mementoOrigin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    _mementoFacing = cast.RotationRad;
                    _mementoEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
                    break;
                case AidArenaChangeVisual:
                    _arenaChangeActive = true;
                    _arenaChangeEndSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 7f) + 1.1f;
                    break;
                case AidNeutronRingVisual:
                    _neutronPendingRestore = true;
                    _neutronRestoreAtSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 7f) + 2.6f;
                    break;
                case AidCircleOfLives:
                    _script.ClearArenaModifierSynced(ModIdMementoSplit);
                    break;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidArenaChangeVisual:
                    if (_arenaChangeActive)
                    {
                        _script.ClearArenaModifierSynced(ModIdMementoSplit);
                        _script.SetArenaModifierSynced(ModIdGrandCross, ModPrioGrandCross, ArenaModifierOp.ReplaceOuter, in GrandCrossCircleArena);
                        _arenaChangeActive = false;
                    }
                    break;
                case AidMementoMori1:
                case AidMementoMori2:
                    if (_mementoActive)
                    {
                        _script.SetArenaModifierSynced(ModIdMementoSplit, ModPrioMementoSplit, ArenaModifierOp.ReplaceOuter, in MementoMoriSplitArena);
                        _mementoActive = false;
                    }
                    break;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidNeutronRing)
            {
                _neutronPendingRestore = false;
                _script.ClearArenaModifierSynced(ModIdMementoSplit);
                _script.ClearArenaModifierSynced(ModIdGrandCross);
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_mementoActive && world.NowSec > _mementoEndSec + 1.5f)
                _mementoActive = false;
            if (_arenaChangeActive && world.NowSec >= _arenaChangeEndSec)
            {
                _script.SetArenaModifierSynced(ModIdGrandCross, ModPrioGrandCross, ArenaModifierOp.ReplaceOuter, in GrandCrossCircleArena);
                _arenaChangeActive = false;
            }
            if (_neutronPendingRestore && world.NowSec >= _neutronRestoreAtSec)
            {
                _neutronPendingRestore = false;
                _script.ClearArenaModifierSynced(ModIdMementoSplit);
                _script.ClearArenaModifierSynced(ModIdGrandCross);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_mementoActive)
            {
                var mementoAid = _mementoActionId != 0u ? _mementoActionId : AidMementoMori1;
                var startSec = MathF.Max(world.NowSec, _mementoEndSec - 0.5f);
                var mementoSpec = HazardSpec.Rect(
                    _mementoOrigin, _mementoFacing, 100f, 6f, startSec, _mementoEndSec, id: mementoAid, dangerWeight: 3f, actionId: mementoAid);
                var holdForFirstMmTowers = _script._massMacabreComponent?.ShouldHoldCenterForFirstTowers(in world) == true
                    && (_mementoEndSec - world.NowSec) > 2.2f;
                if (holdForFirstMmTowers)
                    sink.SubmitFutureHazard(in mementoSpec);
                else
                    sink.SubmitHazard(in mementoSpec);

                // Outside MassMacabre, 44565 puts Light (1 hand) on West and Dark (4 hands) on East;
                // 44566 puts Light on East and Dark on West. Tanks take Dark side, non-tanks take Light side.
                if (world.NowSec - _lastMassMacabreSec > 15f && _mementoActionId is AidMementoMori1 or AidMementoMori2)
                {
                    var lightIsWest = _mementoActionId == AidMementoMori2;
                    var isTank = world.Player.Role == JobRole.Tank
                        || world.Player.PartyPosition is PartyPosition.MT or PartyPosition.ST;
                    var targetWest = isTank ? !lightIsWest : lightIsWest;
                    var targetX = targetWest ? 88.5f : 111.5f;
                    var targetZ = Math.Clamp(world.Player.PosXZ.Y, 88f, 112f);
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = new Vector2(targetX, targetZ),
                        RadiusYalms = 4.5f,
                        TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                        Weight = 5f,
                        StartSec = world.NowSec,
                        EndSec = _mementoEndSec,
                        IsMandatory = true
                    });
                }
            }
            if (_arenaChangeActive)
            {
                var startSec = MathF.Max(world.NowSec, _arenaChangeEndSec - 1.5f);
                sink.SubmitHazard(HazardSpec.Donut(
                    ArenaCenterXZ, 9f, 60f, startSec, _arenaChangeEndSec, id: AidArenaChangeVisual, dangerWeight: 4f, actionId: AidArenaChangeVisual));
            }
        }
    }

    /// <summary>
    /// Tracks BlueShockwave two-hit tank swap cone tankbuster (44592 / 44593 / 44594).
    /// </summary>
    private sealed class BlueShockwaveComponent : EncounterComponent
    {
        // 50-degree base cone + 3-degree buffer for minor tank movement without closing the center safe wedge.
        private const float ConeHalfAngleRad = 53f * DegToRad;

        private bool _active;
        private ulong _sourceId;
        private ulong _targetId;
        private ulong _firstHitTargetId;
        private float _endSec;
        private int _hitsRemaining;

        public BlueShockwaveComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _active = false;
            _sourceId = 0UL;
            _targetId = 0UL;
            _firstHitTargetId = 0UL;
            _hitsRemaining = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedHeadmarkerId(IconBlueShockwave);
            sink.RegisterOwnedActionId(AidBlueShockwaveVisual1);
            sink.RegisterOwnedActionId(AidBlueShockwave);
            sink.RegisterOwnedActionId(AidBlueShockwaveVisual2);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId != IconBlueShockwave)
                return;
            var resolved = EncounterWorldView.ResolveIconTargetEntityId(in actor, targetEntityId);
            if (resolved != 0UL && resolved != actor.EntityId)
                _targetId = resolved;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidBlueShockwaveVisual1)
                return;
            _active = true;
            _sourceId = caster.EntityId;
            _firstHitTargetId = 0UL;
            // 44592/44594 are self-targeted casts on the boss; never treat the boss itself as the tankbuster target.
            var resolvedTarget = cast.TargetEntityId != 0UL && cast.TargetEntityId != caster.EntityId
                ? cast.TargetEntityId
                : (caster.TargetId != caster.EntityId ? caster.TargetId : 0UL);
            if (resolvedTarget != 0UL)
                _targetId = resolvedTarget;
            else if (_targetId == caster.EntityId)
                _targetId = 0UL;
            _endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 6f) + 1.2f;
            _hitsRemaining = 2;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (!_active)
                return;
            if (cast.ActionId == AidBlueShockwave)
            {
                if (_hitsRemaining >= 2)
                {
                    _firstHitTargetId = cast.TargetEntityId != 0UL && cast.TargetEntityId != _sourceId
                        ? cast.TargetEntityId
                        : _targetId;
                }
                _hitsRemaining--;
                if (_hitsRemaining <= 0)
                {
                    _active = false;
                    _targetId = 0UL;
                    _firstHitTargetId = 0UL;
                }
                else
                {
                    _endSec = nowSec + 4.1f;
                }
            }
            else if (cast.ActionId == AidBlueShockwaveVisual2 && cast.TargetEntityId != 0UL && cast.TargetEntityId != _sourceId)
            {
                _targetId = cast.TargetEntityId;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (!_active)
                return;
            if (world.NowSec > _endSec + 1.5f)
            {
                _active = false;
                return;
            }
            if (_targetId == _sourceId)
                _targetId = 0UL;
            if (_sourceId != 0UL && world.TryFindActor(_sourceId, out var boss) && boss.TargetId != 0UL && boss.TargetId != _sourceId)
                _targetId = boss.TargetId;
            if (_targetId != 0UL && world.TryFindActor(_targetId, out var tgt))
            {
                if (tgt.IsDead || IsOnPrisonIsland(tgt.PositionYalms))
                    _active = false;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active || _targetId == 0UL)
                return;
            if (!world.TryFindActor(_sourceId, out var boss))
                return;

            var otherTankId = FindOtherLivingTank(in world, _hitsRemaining == 1 && _firstHitTargetId != 0UL ? _firstHitTargetId : _targetId);
            var activeHintTarget = _hitsRemaining == 1 && _firstHitTargetId != 0UL && _targetId == _firstHitTargetId && otherTankId != 0UL
                ? otherTankId
                : _targetId;

            sink.SubmitCombatHint(new CombatHintSpec
            {
                Kind = CombatHintKind.TankBuster,
                SourceEntityId = _sourceId,
                TargetEntityId = activeHintTarget,
                ActionOrStatusId = AidBlueShockwave,
                TriggerAtSec = _endSec,
                Severity = 5,
                HintCode = "blue_shockwave"
            });

            var selfId = world.Player.EntityId;
            // Instant-snapshot cone: use delayed StartSec (EndSec - 0.5f) so solver sees it across L0HorizonSafeSec
            // without falsely marking it as alreadyMissedSnapshot -> Unavoidable while >0.5s remain.
            var startSec = MathF.Max(world.NowSec, _endSec - 0.5f);

            if (_hitsRemaining >= 2)
            {
                if (_targetId != selfId && world.TryFindActor(_targetId, out var hit1Target) && !hit1Target.IsDead)
                {
                    var facing1 = MechanicsMath.FacingBetween(boss.PosXZ, hit1Target.PosXZ);
                    sink.SubmitHazard(HazardSpec.Cone(
                        boss.PosXZ, facing1, 100f, ConeHalfAngleRad, startSec, _endSec,
                        HazardCertainty.AllyOwnedDynamic, _targetId, AidBlueShockwave, dangerWeight: 4f, actionId: AidBlueShockwave));
                }

                // Anticipate the second tank's hit2 cone as a future hazard so dodging MT never steers into ST.
                if (otherTankId != 0UL && otherTankId != selfId && world.TryFindActor(otherTankId, out var hit2FutureTarget) && !hit2FutureTarget.IsDead)
                {
                    var facing2 = MechanicsMath.FacingBetween(boss.PosXZ, hit2FutureTarget.PosXZ);
                    var hit2End = _endSec + 4.1f;
                    var hit2Start = MathF.Max(world.NowSec, hit2End - 0.5f);
                    sink.SubmitFutureHazard(HazardSpec.Cone(
                        boss.PosXZ, facing2, 100f, ConeHalfAngleRad, hit2Start, hit2End,
                        HazardCertainty.AllyOwnedDynamic, otherTankId, AidBlueShockwave ^ 2u, dangerWeight: 4f, actionId: AidBlueShockwave));
                }
                return;
            }

            // Hit 2: if tank swap already happened, emit only the swapped tank's cone.
            if (_firstHitTargetId == 0UL || _targetId != _firstHitTargetId)
            {
                if (_targetId != selfId && world.TryFindActor(_targetId, out var hit2Target) && !hit2Target.IsDead)
                {
                    var facing = MechanicsMath.FacingBetween(boss.PosXZ, hit2Target.PosXZ);
                    sink.SubmitHazard(HazardSpec.Cone(
                        boss.PosXZ, facing, 100f, ConeHalfAngleRad, startSec, _endSec,
                        HazardCertainty.AllyOwnedDynamic, _targetId, AidBlueShockwave, dangerWeight: 4f, actionId: AidBlueShockwave));
                }
                return;
            }

            // Hit 2 before late Provoke: immediately emit ST's expected cone so non-tanks start clearing early,
            // while keeping MT's cone active until aggro swaps so players do not dodge from ST into MT.
            if (otherTankId != 0UL && otherTankId != selfId && world.TryFindActor(otherTankId, out var stTarget) && !stTarget.IsDead)
            {
                var stFacing = MechanicsMath.FacingBetween(boss.PosXZ, stTarget.PosXZ);
                sink.SubmitHazard(HazardSpec.Cone(
                    boss.PosXZ, stFacing, 100f, ConeHalfAngleRad, startSec, _endSec,
                    HazardCertainty.AllyOwnedDynamic, otherTankId, AidBlueShockwave ^ 2u, dangerWeight: 4f, actionId: AidBlueShockwave));
            }
            if (_firstHitTargetId != selfId && world.TryFindActor(_firstHitTargetId, out var mtTarget) && !mtTarget.IsDead)
            {
                var mtFacing = MechanicsMath.FacingBetween(boss.PosXZ, mtTarget.PosXZ);
                sink.SubmitHazard(HazardSpec.Cone(
                    boss.PosXZ, mtFacing, 100f, ConeHalfAngleRad, startSec, _endSec,
                    HazardCertainty.AllyOwnedDynamic, _firstHitTargetId, AidBlueShockwave, dangerWeight: 4f, actionId: AidBlueShockwave));
            }
        }

        private static ulong FindOtherLivingTank(in EncounterWorldView world, ulong excludeId)
        {
            for (var i = 0; i < world.Party.Length; i++)
            {
                ref readonly var p = ref world.Party[i];
                if (p.IsDead || p.EntityId == 0UL || p.EntityId == excludeId || p.Role != JobRole.Tank)
                    continue;
                if (IsOnPrisonIsland(p.PositionYalms))
                    continue;
                return p.EntityId;
            }
            return 0UL;
        }
    }

    /// <summary>
    /// Tracks FearOfDeathAOE1/2, ChokingGraspBait1/2, ChokingGraspMM, and ChokingGraspAOE1/2/3.
    /// Zero-alloc fixed arrays for IcyHands1 actors and active casts.
    /// </summary>
    private sealed class FearOfDeathAndGraspComponent : EncounterComponent
    {
        private const int MaxHands = 16;
        private const int MaxAoes = 24;
        private const byte ModeFoDBait = 1;
        private const byte ModeEndsEmbraceBait = 2;
        private const byte ModeMementoFixed = 3;
        private const byte ModeDone = 4;
        private const ushort TimelineHandActivate = 4562;
        private const ushort TimelineHandDeactivate = 4574;

        private struct HandEntry
        {
            public ulong EntityId;
            public Vector2 PosXZ;
            public float FacingRad;
            public float SpawnSec;
            public float BaitEndSec;
            public ulong LastBaitTargetId;
            public byte Mode;
            public bool Risky;
        }

        private struct AoeEntry
        {
            public ulong CasterId;
            public uint ActionId;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float EndSec;
            public float Radius;
            public bool IsRect;
        }

        private readonly HandEntry[] _hands = new HandEntry[MaxHands];
        private int _handCount;

        private readonly AoeEntry[] _aoes = new AoeEntry[MaxAoes];
        private int _aoeCount;

        private float _lastMementoMoriSec = -1000f;
        private float _lastMassMacabreSec = -1000f;
        private float _lastEndsEmbraceSec = -1000f;

        public FearOfDeathAndGraspComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_hands, 0, _handCount);
            _handCount = 0;
            Array.Clear(_aoes, 0, _aoeCount);
            _aoeCount = 0;
            _lastMementoMoriSec = -1000f;
            _lastMassMacabreSec = -1000f;
            _lastEndsEmbraceSec = -1000f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidFearOfDeathAoe1);
            sink.RegisterOwnedActionId(AidFearOfDeathAoe2);
            sink.RegisterOwnedActionId(AidChokingGraspBait);
            sink.RegisterOwnedActionId(AidChokingGraspAoe1);
            sink.RegisterOwnedActionId(AidChokingGraspAoe2);
            sink.RegisterOwnedActionId(AidChokingGraspAoe3);
        }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId != OidIcyHands1 || _handCount >= MaxHands)
                return;
            if (FindHandIndex(actor.EntityId) >= 0)
                return;

            var inMemento = (nowSec - _lastMementoMoriSec) >= 0f && (nowSec - _lastMementoMoriSec) < 8f;
            var inEndsEmbrace = (nowSec - _lastEndsEmbraceSec) >= -1f && (nowSec - _lastEndsEmbraceSec) < 6f;

            if (inMemento)
            {
                var risky = (nowSec - _lastMassMacabreSec) > 15f;
                _hands[_handCount++] = new HandEntry
                {
                    EntityId = actor.EntityId,
                    PosXZ = actor.PosXZ,
                    FacingRad = actor.FacingRad,
                    SpawnSec = nowSec,
                    BaitEndSec = nowSec + 11.1f,
                    Mode = ModeMementoFixed,
                    Risky = risky
                };
            }
            else if (inEndsEmbrace)
            {
                _hands[_handCount++] = new HandEntry
                {
                    EntityId = actor.EntityId,
                    PosXZ = actor.PosXZ,
                    FacingRad = actor.FacingRad,
                    SpawnSec = nowSec,
                    BaitEndSec = nowSec + 3.2f,
                    Mode = ModeEndsEmbraceBait,
                    Risky = true
                };
            }
            else
            {
                _hands[_handCount++] = new HandEntry
                {
                    EntityId = actor.EntityId,
                    PosXZ = actor.PosXZ,
                    FacingRad = actor.FacingRad,
                    SpawnSec = nowSec,
                    BaitEndSec = nowSec + 10.5f,
                    Mode = ModeFoDBait,
                    Risky = true
                };
                if (_aoeCount < MaxAoes)
                {
                    _aoes[_aoeCount++] = new AoeEntry
                    {
                        CasterId = actor.EntityId,
                        ActionId = AidFearOfDeathAoe1,
                        OriginXZ = actor.PosXZ,
                        EndSec = nowSec + 7.8f,
                        Radius = 3f,
                        IsRect = false
                    };
                }
            }
        }

        public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId != OidIcyHands1)
                return;
            var idx = FindHandIndex(actor.EntityId);
            if (idx >= 0)
                RemoveHandAt(idx);
        }

        public override void OnActorPlayActionTimeline(in EncounterActor actor, ushort timelineId, float nowSec)
        {
            if (actor.DataId != OidIcyHands1)
                return;

            var idx = FindHandIndex(actor.EntityId);
            if (timelineId == TimelineHandDeactivate)
            {
                if (idx >= 0)
                    _hands[idx].Mode = ModeDone;
                return;
            }

            if (timelineId != TimelineHandActivate)
                return;

            if (idx >= 0)
            {
                if (_hands[idx].Mode == ModeFoDBait)
                    _hands[idx].BaitEndSec = nowSec + 2.2f;
                else if (_hands[idx].Mode == ModeEndsEmbraceBait)
                    _hands[idx].BaitEndSec = nowSec + 2.1f;
                return;
            }

            // Hands dropped by TheEndsEmbrace (44598) activate via PAT 4562 ~2.1s before casting 44567.
            if ((nowSec - _lastEndsEmbraceSec) >= -1f && (nowSec - _lastEndsEmbraceSec) < 8f && _handCount < MaxHands)
            {
                _hands[_handCount++] = new HandEntry
                {
                    EntityId = actor.EntityId,
                    PosXZ = actor.PosXZ,
                    FacingRad = actor.FacingRad,
                    SpawnSec = nowSec,
                    BaitEndSec = nowSec + 2.1f,
                    Mode = ModeEndsEmbraceBait,
                    Risky = true
                };
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidMementoMori1:
                case AidMementoMori2:
                    _lastMementoMoriSec = nowSec;
                    break;
                case AidMassMacabre:
                    _lastMassMacabreSec = nowSec;
                    break;
                case AidTheEndsEmbraceVisual:
                    _lastEndsEmbraceSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f;
                    break;
                case AidFearOfDeathAoe1:
                case AidFearOfDeathAoe2:
                    AddOrReplaceAoe(caster.EntityId, cast.ActionId, cast.HasLocation ? cast.LocationXZ : caster.PosXZ, 0f, cast.EndSec > nowSec ? cast.EndSec : nowSec + 3f, 3f, false);
                    break;
                case AidChokingGraspAoe1:
                    // Once real 44567 starts casting, retire the hand's predicted bait/fixed entry so it is not duplicated or re-spawned.
                    for (var i = 0; i < _handCount; i++)
                    {
                        if (_hands[i].EntityId == caster.EntityId)
                            _hands[i].Mode = ModeDone;
                        else if (_hands[i].Mode == ModeEndsEmbraceBait)
                            _hands[i].Mode = ModeDone;
                        else if (_hands[i].Mode == ModeMementoFixed)
                            _hands[i].Risky = true;
                    }
                    AddOrReplaceAoe(caster.EntityId, cast.ActionId, cast.HasLocation ? cast.LocationXZ : caster.PosXZ, cast.RotationRad, cast.EndSec > nowSec ? cast.EndSec : nowSec + 3f, 3f, true);
                    break;
                case AidChokingGraspAoe2:
                case AidChokingGraspAoe3:
                    AddOrReplaceAoe(caster.EntityId, cast.ActionId, cast.HasLocation ? cast.LocationXZ : caster.PosXZ, cast.RotationRad, cast.EndSec > nowSec ? cast.EndSec : nowSec + 3f, 3f, true);
                    break;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidFearOfDeathAoe1 or AidFearOfDeathAoe2 or AidChokingGraspAoe1 or AidChokingGraspAoe2 or AidChokingGraspAoe3)
            {
                for (var i = _aoeCount - 1; i >= 0; i--)
                {
                    if (_aoes[i].CasterId == caster.EntityId && _aoes[i].ActionId == cast.ActionId)
                        RemoveAoeAt(i);
                }
                if (cast.ActionId == AidFearOfDeathAoe1 && !HasActiveFearOfDeathCircle())
                {
                    // 44552 bait resolves ~2.8s after 44551 circles finish; resync predicted hand timers.
                    for (var i = 0; i < _handCount; i++)
                    {
                        if (_hands[i].Mode == ModeFoDBait && _hands[i].BaitEndSec > nowSec + 2.85f)
                            _hands[i].BaitEndSec = nowSec + 2.85f;
                    }
                }
                else if (cast.ActionId == AidChokingGraspAoe1)
                {
                    var idx = FindHandIndex(caster.EntityId);
                    if (idx >= 0)
                        _hands[idx].Mode = ModeDone;
                }
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidTheEndsEmbrace)
            {
                _lastEndsEmbraceSec = nowSec;
            }
            else if (cast.ActionId == AidChokingGraspBait)
            {
                // Keep hand in ModeDone until despawn so lingering AnimState/timeline updates never re-create ghost 44552 rects.
                var idx = FindHandIndex(caster.EntityId);
                if (idx >= 0)
                    _hands[idx].Mode = ModeDone;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _handCount - 1; i >= 0; i--)
            {
                if (_hands[i].Mode == ModeDone)
                {
                    if (world.NowSec > _hands[i].SpawnSec + 20f)
                        RemoveHandAt(i);
                }
                else if (world.NowSec > _hands[i].BaitEndSec + 0.5f)
                {
                    _hands[i].Mode = ModeDone;
                }
            }
            for (var i = _aoeCount - 1; i >= 0; i--)
            {
                if (world.NowSec > _aoes[i].EndSec + 0.25f)
                    RemoveAoeAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _aoeCount; i++)
            {
                ref readonly var a = ref _aoes[i];
                var startSec = MathF.Max(world.NowSec, a.EndSec - 0.5f);
                var id = a.ActionId ^ unchecked((uint)a.CasterId);
                if (a.IsRect)
                {
                    sink.SubmitHazard(HazardSpec.Rect(a.OriginXZ, a.FacingRad, 24f, a.Radius, startSec, a.EndSec, id: id, actionId: a.ActionId));
                }
                else
                {
                    sink.SubmitHazard(HazardSpec.Circle(a.OriginXZ, a.Radius, startSec, a.EndSec, id: id, actionId: a.ActionId));
                }
            }

            var hasActiveFodCircle = HasActiveFearOfDeathCircle();
            for (var i = 0; i < _handCount; i++)
            {
                ref var h = ref _hands[i];
                if (h.Mode == ModeDone)
                    continue;
                if (h.Mode == ModeMementoFixed)
                {
                    if (!h.Risky)
                        continue;
                    var startSec = MathF.Max(world.NowSec, h.BaitEndSec - 0.5f);
                    sink.SubmitHazard(HazardSpec.Rect(
                        h.PosXZ, h.FacingRad, 24f, 3f, startSec, h.BaitEndSec, id: AidChokingGraspAoe1 ^ unchecked((uint)h.EntityId), actionId: AidChokingGraspAoe1));
                }
                else if (h.Mode is ModeFoDBait or ModeEndsEmbraceBait)
                {
                    // Do not emit premature 44552 sweeping bait rects while 44551 spawn circles are still resolving.
                    if (h.Mode == ModeFoDBait && (hasActiveFodCircle || world.NowSec < h.BaitEndSec - 2.6f))
                        continue;

                    var closestSlot = -1;
                    var closestScore = float.MaxValue;
                    Vector2 closestPos = default;
                    for (var j = 0; j < world.Party.Length; j++)
                    {
                        ref readonly var p = ref world.Party[j];
                        if (p.IsDead || IsOnPrisonIsland(p.PositionYalms))
                            continue;
                        var dist = Vector2.Distance(p.PosXZ, h.PosXZ);
                        // 0.75y hysteresis toward current bait owner prevents frame-to-frame Self/Ally ownership flip-flop.
                        var score = p.EntityId == h.LastBaitTargetId ? MathF.Max(0f, dist - 0.75f) : dist;
                        if (score < closestScore)
                        {
                            closestScore = score;
                            closestSlot = j;
                            closestPos = p.PosXZ;
                        }
                    }
                    if (closestSlot < 0)
                        continue;
                    var baitTargetId = world.Party[closestSlot].EntityId;
                    h.LastBaitTargetId = baitTargetId;
                    var facing = MechanicsMath.FacingBetween(h.PosXZ, closestPos);
                    var startSec = MathF.Max(world.NowSec, h.BaitEndSec - 0.5f);
                    // Bait tracks the nearest living party member; mark dynamic/owned so solver does not oscillate chasing its own shadow.
                    var certainty = baitTargetId == world.Player.EntityId
                        ? HazardCertainty.SelfOwnedDynamic
                        : HazardCertainty.AllyOwnedDynamic;
                    sink.SubmitHazard(HazardSpec.Rect(
                        h.PosXZ, facing, 24f, 3f, startSec, h.BaitEndSec,
                        certainty: certainty, ownerEntityId: baitTargetId, id: AidChokingGraspBait ^ unchecked((uint)h.EntityId), actionId: AidChokingGraspBait));
                }
            }
        }

        private int FindHandIndex(ulong entityId)
        {
            for (var i = 0; i < _handCount; i++)
            {
                if (_hands[i].EntityId == entityId)
                    return i;
            }
            return -1;
        }

        private bool HasActiveFearOfDeathCircle()
        {
            for (var i = 0; i < _aoeCount; i++)
            {
                if (_aoes[i].ActionId is AidFearOfDeathAoe1 or AidFearOfDeathAoe2)
                    return true;
            }
            return false;
        }

        private void AddOrReplaceAoe(ulong casterId, uint actionId, Vector2 origin, float facing, float endSec, float radius, bool isRect)
        {
            for (var i = 0; i < _aoeCount; i++)
            {
                if (_aoes[i].CasterId == casterId && _aoes[i].ActionId == actionId)
                {
                    _aoes[i].OriginXZ = origin;
                    _aoes[i].FacingRad = facing;
                    _aoes[i].EndSec = endSec;
                    return;
                }
            }
            if (_aoeCount < MaxAoes)
            {
                _aoes[_aoeCount++] = new AoeEntry
                {
                    CasterId = casterId,
                    ActionId = actionId,
                    OriginXZ = origin,
                    FacingRad = facing,
                    EndSec = endSec,
                    Radius = radius,
                    IsRect = isRect
                };
            }
        }

        private void RemoveHandAt(int index)
        {
            var rem = _handCount - index - 1;
            if (rem > 0) Array.Copy(_hands, index + 1, _hands, index, rem);
            _hands[--_handCount] = default;
        }

        private void RemoveAoeAt(int index)
        {
            var rem = _aoeCount - index - 1;
            if (rem > 0) Array.Copy(_aoes, index + 1, _aoes, index, rem);
            _aoes[--_aoeCount] = default;
        }
    }

    /// <summary>
    /// Tracks ColdGrip (44612) and ExistentialDread (44555) cleave sequence with left/right safe offset.
    /// </summary>
    private sealed class ColdGripExistentialDreadComponent : EncounterComponent
    {
        private struct CleaveEntry
        {
            public Vector2 OriginXZ;
            public float FacingRad;
            public float HalfWidth;
            public float EndSec;
            public uint ActionId;
        }

        private readonly CleaveEntry[] _entries = new CleaveEntry[3];
        private int _count;
        private float _offset;

        public ColdGripExistentialDreadComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_entries, 0, _count);
            _count = 0;
            _offset = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidColdGripVisual1);
            sink.RegisterOwnedActionId(AidColdGripVisual2);
            sink.RegisterOwnedActionId(AidColdGrip);
            sink.RegisterOwnedActionId(AidExistentialDread);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6f;
            switch (cast.ActionId)
            {
                case AidColdGrip:
                    if (_count < 3)
                    {
                        _entries[_count++] = new CleaveEntry
                        {
                            OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                            FacingRad = cast.RotationRad,
                            HalfWidth = 6f,
                            EndSec = endSec,
                            ActionId = AidColdGrip
                        };
                    }
                    if (_offset != 0f)
                        TryAddLast(cast.RotationRad, endSec + 1.6f);
                    SortEntriesByEndSec();
                    break;
                case AidColdGripVisual1:
                    _offset = 6f;
                    TryAddLast(cast.RotationRad, endSec + 1.85f);
                    SortEntriesByEndSec();
                    break;
                case AidColdGripVisual2:
                    _offset = -6f;
                    TryAddLast(cast.RotationRad, endSec + 1.85f);
                    SortEntriesByEndSec();
                    break;
                case AidExistentialDread:
                    var dreadIdx = -1;
                    for (var i = 0; i < _count; i++)
                    {
                        if (_entries[i].ActionId == AidExistentialDread)
                        {
                            dreadIdx = i;
                            break;
                        }
                    }
                    if (dreadIdx >= 0)
                    {
                        _entries[dreadIdx].OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                        _entries[dreadIdx].FacingRad = cast.RotationRad;
                        // 700ms cast resolves on server ~0.3s after cast.EndSec; keep alive until OnCastFinished removes it.
                        _entries[dreadIdx].EndSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 1f) + 0.35f;
                    }
                    else if (_count < 3)
                    {
                        _entries[_count++] = new CleaveEntry
                        {
                            OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                            FacingRad = cast.RotationRad,
                            HalfWidth = 12f,
                            EndSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 1f) + 0.35f,
                            ActionId = AidExistentialDread
                        };
                    }
                    SortEntriesByEndSec();
                    break;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidColdGrip or AidExistentialDread)
            {
                var remIdx = -1;
                for (var i = 0; i < _count; i++)
                {
                    if (_entries[i].ActionId == cast.ActionId)
                    {
                        remIdx = i;
                        break;
                    }
                }
                if (remIdx < 0)
                    return;

                var rem = _count - remIdx - 1;
                if (rem > 0) Array.Copy(_entries, remIdx + 1, _entries, remIdx, rem);
                _entries[--_count] = default;

                var hasColdGrip = false;
                for (var i = 0; i < _count; i++)
                {
                    if (_entries[i].ActionId == AidColdGrip)
                    {
                        hasColdGrip = true;
                        break;
                    }
                }
                if (!hasColdGrip && _count > 0 && _entries[0].ActionId == AidExistentialDread && _offset != 0f)
                    _entries[0].OriginXZ = new Vector2(100f + _offset, 85f);
                if (_count == 0)
                    _offset = 0f;
            }
        }

        private void SortEntriesByEndSec()
        {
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

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _entries[i].EndSec + 1.0f)
                {
                    var rem = _count - i - 1;
                    if (rem > 0) Array.Copy(_entries, i + 1, _entries, i, rem);
                    _entries[--_count] = default;
                }
            }
            if (_count == 0)
                _offset = 0f;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var hasColdGrip = false;
            var coldGripEnd = 0f;
            for (var i = 0; i < _count; i++)
            {
                ref readonly var e = ref _entries[i];
                var isCurrent = i == 0 || e.EndSec <= _entries[0].EndSec + 0.25f;
                if (e.ActionId == AidColdGrip)
                {
                    hasColdGrip = true;
                    coldGripEnd = e.EndSec;
                }
                var startSec = isCurrent
                    ? (e.ActionId == AidExistentialDread ? world.NowSec : MathF.Max(world.NowSec, e.EndSec - 3.5f))
                    : MathF.Max(world.NowSec, _entries[0].EndSec);
                var spec = HazardSpec.Rect(
                    e.OriginXZ, e.FacingRad, 100f, e.HalfWidth, startSec, e.EndSec,
                    id: e.ActionId ^ (uint)(i + 1), dangerWeight: 3f, actionId: e.ActionId);
                if (isCurrent)
                    sink.SubmitHazard(in spec);
                else
                    sink.SubmitFutureHazard(in spec);
            }

            // While dodging ColdGrip in the center strip [94, 106], softly pre-position near the safe edge
            // for ExistentialDread while holding the player's current Z to avoid north/south wandering.
            if (hasColdGrip && _offset != 0f)
            {
                var preX = _offset > 0f ? 95.2f : 104.8f;
                var preZ = Math.Clamp(world.Player.PosXZ.Y, 88f, 102f);
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = new Vector2(preX, preZ),
                    RadiusYalms = 1.2f,
                    TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                    Weight = 2.0f,
                    StartSec = world.NowSec,
                    EndSec = coldGripEnd,
                    IsMandatory = false
                });
            }
        }

        private void TryAddLast(float facingRad, float endSec)
        {
            if (_count == 0 || _count >= _entries.Length)
                return;
            for (var i = 0; i < _count; i++)
            {
                if (_entries[i].ActionId == AidExistentialDread)
                    return;
            }
            _entries[_count++] = new CleaveEntry
            {
                OriginXZ = new Vector2(100f + _offset, 85f),
                FacingRad = facingRad,
                HalfWidth = 12f,
                EndSec = endSec,
                ActionId = AidExistentialDread
            };
        }
    }

    /// <summary>
    /// Tracks overlapping CircleOfLives (44600) donuts in a multi-slot queue sorted by resolution time.
    /// </summary>
    private sealed class CircleOfLivesComponent : EncounterComponent
    {
        private const int MaxEntries = 8;

        private struct Entry
        {
            public ulong CasterId;
            public Vector2 OriginXZ;
            public float StartSec;
            public float EndSec;
            public uint Id;
        }

        private readonly Entry[] _entries = new Entry[MaxEntries];
        private int _count;
        private uint _seq = 1u;
        private readonly Ex73EncounterScript _script;

        public CircleOfLivesComponent(Ex73EncounterScript module) : base(module)
        {
            _script = module;
        }

        public override void Reset()
        {
            Array.Clear(_entries, 0, _count);
            _count = 0;
            _seq = 1u;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidCircleOfLives);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidCircleOfLives)
                return;

            var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var end = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6.7f;

            for (var i = 0; i < _count; i++)
            {
                if (_entries[i].CasterId == caster.EntityId)
                {
                    _entries[i].OriginXZ = origin;
                    _entries[i].StartSec = nowSec;
                    _entries[i].EndSec = end;
                    return;
                }
            }

            if (_count < MaxEntries)
            {
                _entries[_count++] = new Entry
                {
                    CasterId = caster.EntityId,
                    OriginXZ = origin,
                    StartSec = nowSec,
                    EndSec = end,
                    Id = AidCircleOfLives ^ ((_seq++) << 16)
                };
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidCircleOfLives)
                RemoveMatching(caster.EntityId, cast.HasLocation ? cast.LocationXZ : caster.PosXZ);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidCircleOfLives)
                RemoveMatching(caster.EntityId, cast.HasLocation ? cast.LocationXZ : caster.PosXZ);
        }

        private void RemoveMatching(ulong casterId, Vector2 pos)
        {
            for (var i = 0; i < _count; i++)
            {
                if (_entries[i].CasterId == casterId)
                {
                    RemoveAt(i);
                    return;
                }
            }

            var bestIdx = -1;
            var bestDistSq = 16f;
            for (var i = 0; i < _count; i++)
            {
                var dSq = Vector2.DistanceSquared(_entries[i].OriginXZ, pos);
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    bestIdx = i;
                }
            }
            if (bestIdx >= 0)
                RemoveAt(bestIdx);
        }

        private void RemoveAt(int idx)
        {
            var rem = _count - idx - 1;
            if (rem > 0)
                Array.Copy(_entries, idx + 1, _entries, idx, rem);
            _entries[--_count] = default;
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _entries[i].EndSec + 0.1f)
                    RemoveAt(i);
            }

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

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0)
                return;

            var earliestEnd = _entries[0].EndSec;
            for (var i = 0; i < _count; i++)
            {
                ref readonly var e = ref _entries[i];
                var isCurrent = e.EndSec <= earliestEnd + 0.5f;
                // Instant-snapshot donut: delayed StartSec prevents false time-overlap with earlier Invitation hand grabs.
                var startSec = MathF.Max(world.NowSec, e.EndSec - 0.5f);
                var spec = HazardSpec.Donut(
                    e.OriginXZ, 3f, 50f, startSec, e.EndSec,
                    id: e.Id, dangerWeight: isCurrent ? 3.5f : 2.0f, actionId: AidCircleOfLives);
                if (isCurrent)
                    sink.SubmitHazard(in spec);
                else
                    sink.SubmitFutureHazard(in spec);
            }

            ref readonly var nextSafe = ref _entries[0];
            if (_script._invitationComponent is { } inv
                && inv.TryFindBlockingLine(nextSafe.OriginXZ, 3f, nextSafe.EndSec, world.NowSec,
                    out var invOrigin, out var invFacing, out var invEndSec)
                && (invEndSec - world.NowSec) > 0.15f)
            {
                var fwd = MechanicsMath.DirectionFromFacing(invFacing);
                var perp = new Vector2(-fwd.Y, fwd.X);
                var playerSide = Vector2.Dot(world.Player.PosXZ - invOrigin, perp);
                var sideSign = playerSide >= 0f ? 1f : -1f;
                var projCenter = invOrigin + (fwd * Vector2.Dot(nextSafe.OriginXZ - invOrigin, fwd));
                var stagingXZ = projCenter + (perp * (sideSign * 5.85f));
                stagingXZ = new Vector2(
                    Math.Clamp(stagingXZ.X, ArenaCenterXZ.X - 17f, ArenaCenterXZ.X + 17f),
                    Math.Clamp(stagingXZ.Y, ArenaCenterXZ.Y - 14f, ArenaCenterXZ.Y + 14f));
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = stagingXZ,
                    RadiusYalms = 1.2f,
                    TargetPartyMask = PartyBitMask.All8,
                    Weight = 4.5f,
                    StartSec = world.NowSec,
                    EndSec = invEndSec,
                    IsMandatory = true
                });
            }
        }
    }

    /// <summary>
    /// Tracks SmiteOfGloom (44602, 10f spread) triggered after MementoMori splits the arena (outside MassMacabre).
    /// </summary>
    private sealed class SmiteOfGloomComponent : EncounterComponent
    {
        private bool _active;
        private bool _mementoPending;
        private float _startSec;
        private float _endSec;
        private float _lastMassMacabreSec = -1000f;

        public SmiteOfGloomComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _active = false;
            _mementoPending = false;
            _lastMassMacabreSec = -1000f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedHeadmarkerId(IconSmiteOfGloom);
            sink.RegisterOwnedActionId(AidSmiteOfGloomVisual);
            sink.RegisterOwnedActionId(AidSmiteOfGloom);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId == IconSmiteOfGloom && !_active)
            {
                _active = true;
                _mementoPending = false;
                _startSec = nowSec;
                _endSec = nowSec + 3.95f;
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidMassMacabre)
            {
                _lastMassMacabreSec = nowSec;
            }
            else if (cast.ActionId is AidMementoMori1 or AidMementoMori2)
            {
                // Defer SmiteOfGloom spread until after MementoMori splits the arena so premature 10y ally circles
                // on the Light side do not push non-tanks into the Dark/Tank side before the split.
                _mementoPending = (nowSec - _lastMassMacabreSec) > 15f;
            }
            else if (cast.ActionId == AidSmiteOfGloomVisual)
            {
                _active = true;
                _mementoPending = false;
                _startSec = nowSec;
                _endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f);
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidMementoMori1 or AidMementoMori2 && _mementoPending)
            {
                _mementoPending = false;
                _active = true;
                _startSec = nowSec;
                _endSec = nowSec + 7.15f;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidSmiteOfGloom)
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

            var startSec = MathF.Max(world.NowSec, _endSec - 0.5f);
            var selfId = world.Player.EntityId;
            var isSplitArena = Module.CurrentBounds.Shape == ArenaShape.CustomDiff;
            var selfOnWest = world.Player.PosXZ.X < ArenaCenterXZ.X;

            if (selfId != 0UL && !world.Player.IsDead && !IsOnPrisonIsland(world.Player.PositionYalms))
            {
                sink.SubmitHazard(HazardSpec.Circle(
                    world.Player.PosXZ, 10f, startSec, _endSec,
                    HazardCertainty.SelfOwnedDynamic, selfId, AidSmiteOfGloom ^ 0xFFu, dangerWeight: 2f, actionId: AidSmiteOfGloom));
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.PersonalDamage,
                    TargetEntityId = selfId,
                    TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.Empty,
                    ActionOrStatusId = AidSmiteOfGloom,
                    TriggerAtSec = MathF.Max(world.NowSec, _endSec),
                    Severity = 3,
                    HintCode = "spread_self"
                });
            }

            for (var i = 0; i < world.Party.Length; i++)
            {
                ref readonly var p = ref world.Party[i];
                if (p.IsDead || p.EntityId == selfId || IsOnPrisonIsland(p.PositionYalms))
                    continue;
                // Opposite half of the 12y chasm is strictly beyond the 10y spread radius.
                if (isSplitArena && (p.PosXZ.X < ArenaCenterXZ.X) != selfOnWest)
                    continue;
                sink.SubmitHazard(HazardSpec.Circle(
                    p.PosXZ, 10f, startSec, _endSec,
                    HazardCertainty.AllyOwnedDynamic, p.EntityId, AidSmiteOfGloom ^ (uint)i, dangerWeight: 2f, actionId: AidSmiteOfGloom));
            }
        }
    }

    /// <summary>
    /// Tracks Aetherblight / SoulReaping / RelentlessReaping / CropRotation (icons 604-607).
    /// Zero-alloc fixed queue with model-state rotation for RelentlessReaping.
    /// </summary>
    private sealed class AetherblightComponent : EncounterComponent
    {
        private const int MaxAoes = 8;
        private const byte KindNone = 0;
        private const byte KindOut = 1;    // Circle r=20
        private const byte KindIn = 2;     // Donut 16-60
        private const byte KindMiddle = 3; // Double rect at (88,85) & (112,85), 100x6
        private const byte KindSides = 4;  // Single rect 100x6

        private struct BlightAoe
        {
            public byte Kind;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float EndSec;
            public bool PendingCast;
        }

        private readonly byte[] _orderKinds = new byte[4];
        private int _orderCount;

        private readonly BlightAoe[] _aoes = new BlightAoe[MaxAoes];
        private int _aoeCount;

        private bool _relentlessReaping;
        private bool _rotated;
        private bool _rectSidesRemoved;

        public AetherblightComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_orderKinds, 0, _orderKinds.Length);
            _orderCount = 0;
            Array.Clear(_aoes, 0, _aoeCount);
            _aoeCount = 0;
            _relentlessReaping = false;
            _rotated = false;
            _rectSidesRemoved = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedHeadmarkerId(IconAetherblightCircle);
            sink.RegisterOwnedHeadmarkerId(IconAetherblightDonut);
            sink.RegisterOwnedHeadmarkerId(IconAetherblightRectDouble);
            sink.RegisterOwnedHeadmarkerId(IconAetherblightRectSingle);
            sink.RegisterOwnedTetherId(TetherReaping1);
            sink.RegisterOwnedTetherId(TetherReaping2);
            sink.RegisterOwnedTetherId(TetherReaping3);
            sink.RegisterOwnedTetherId(TetherReaping4);
            sink.RegisterOwnedActionId(AidSoulReaping);
            sink.RegisterOwnedActionId(AidRelentlessReaping);
            sink.RegisterOwnedActionId(AidCropRotation);
            sink.RegisterOwnedActionId(AidAetherblightVisualRect1);
            sink.RegisterOwnedActionId(AidAetherblightRect1);
            sink.RegisterOwnedActionId(AidAetherblightVisualRect2);
            sink.RegisterOwnedActionId(AidAetherblightRect2);
            sink.RegisterOwnedActionId(AidAetherblightVisualCircle);
            sink.RegisterOwnedActionId(AidAetherblightCircle);
            sink.RegisterOwnedActionId(AidAetherblightVisualDonut);
            sink.RegisterOwnedActionId(AidAetherblightDonut);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidRelentlessReaping)
            {
                _relentlessReaping = true;
                _rotated = false;
                _orderCount = 0;
                return;
            }
            if (cast.ActionId == AidSoulReaping)
            {
                _relentlessReaping = false;
                _rotated = false;
                _rectSidesRemoved = false;
                return;
            }

            var kind = cast.ActionId switch
            {
                AidAetherblightVisualRect1 or AidAetherblightRect1 => KindMiddle,
                AidAetherblightVisualRect2 or AidAetherblightRect2 => KindSides,
                AidAetherblightVisualCircle or AidAetherblightCircle => KindOut,
                AidAetherblightVisualDonut or AidAetherblightDonut => KindIn,
                _ => KindNone
            };
            if (kind == KindNone)
                return;

            var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            // Short 700ms Aetherblight casts land ~0.26-0.31s after cast.EndSec; keep alive until OnCastFinished removes it.
            var endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 2.5f) + 0.35f;

            // Fallback when ActorModelStateChanged is unavailable (e.g., combat-log-v1 or FFLogs):
            // Wave 1's kind uniquely identifies the cyclic rotation of the 4 distinct RelentlessReaping icons.
            if (_relentlessReaping && !_rotated && _orderCount == 4)
            {
                var rotIndex = -1;
                for (var i = 0; i < 4; i++)
                {
                    if (_orderKinds[i] == kind)
                    {
                        rotIndex = i;
                        break;
                    }
                }
                if (rotIndex >= 0)
                {
                    Span<byte> rotated = stackalloc byte[4];
                    for (var i = 0; i < 4; i++)
                        rotated[i] = _orderKinds[(i + rotIndex) & 3];
                    for (var i = 0; i < 4; i++)
                        _orderKinds[i] = rotated[i];

                    var bossOrigin = kind == KindMiddle ? new Vector2(100f, 78f) : origin;
                    _aoeCount = 0;
                    for (var i = 1; i < 4; i++)
                    {
                        var k = _orderKinds[i];
                        var waveEnd = endSec + (i * 2.8f);
                        if (k == KindMiddle)
                        {
                            AddAoe(KindMiddle, new Vector2(88f, 85f), 0f, waveEnd);
                            AddAoe(KindMiddle, new Vector2(112f, 85f), 0f, waveEnd);
                        }
                        else
                        {
                            AddAoe(k, bossOrigin, 0f, waveEnd);
                        }
                    }
                    _rotated = true;
                    _rectSidesRemoved = false;
                }
            }

            // Pick nearest PendingCast entry (prevents alternating steal-match on double rects),
            // otherwise match closest active wave within 3s.
            var bestPendingIdx = -1;
            var bestPendingDistSq = float.MaxValue;
            var bestIdx = -1;
            var bestDistSq = float.MaxValue;
            for (var i = 0; i < _aoeCount; i++)
            {
                if (_aoes[i].Kind != kind)
                    continue;
                if (_aoes[i].PendingCast)
                {
                    var pdSq = Vector2.DistanceSquared(_aoes[i].OriginXZ, origin);
                    if (pdSq < bestPendingDistSq)
                    {
                        bestPendingDistSq = pdSq;
                        bestPendingIdx = i;
                    }
                    continue;
                }
                if (MathF.Abs(_aoes[i].EndSec - endSec) <= 3.0f)
                {
                    var dSq = Vector2.DistanceSquared(_aoes[i].OriginXZ, origin);
                    if (dSq < bestDistSq)
                    {
                        bestDistSq = dSq;
                        bestIdx = i;
                    }
                }
            }
            if (bestPendingIdx >= 0)
                bestIdx = bestPendingIdx;

            if (bestIdx >= 0)
            {
                _aoes[bestIdx].OriginXZ = origin;
                _aoes[bestIdx].FacingRad = cast.RotationRad;
                _aoes[bestIdx].EndSec = endSec;
                _aoes[bestIdx].PendingCast = false;
            }
            else
            {
                AddAoe(kind, origin, cast.RotationRad, endSec, pendingCast: false);
            }
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            var kind = iconId switch
            {
                IconAetherblightCircle => KindOut,
                IconAetherblightDonut => KindIn,
                IconAetherblightRectSingle => KindSides,
                IconAetherblightRectDouble => KindMiddle,
                _ => KindNone
            };
            if (kind == KindNone)
                return;

            if (_orderCount < 4)
                _orderKinds[_orderCount++] = kind;

            if (!_relentlessReaping)
            {
                // Single SoulReaping delay can reach 17.5s-42.9s; hold as PendingCast until real cast starts
                // to avoid premature expiration at 13.4s or falsely blocking safe zones 40s early.
                var pendingEndSec = nowSec + 60f;
                if (kind == KindMiddle)
                {
                    AddAoe(KindMiddle, new Vector2(88f, 85f), actor.FacingRad, pendingEndSec, pendingCast: true);
                    AddAoe(KindMiddle, new Vector2(112f, 85f), actor.FacingRad, pendingEndSec, pendingCast: true);
                }
                else
                {
                    AddAoe(kind, actor.PosXZ, actor.FacingRad, pendingEndSec, pendingCast: true);
                }
            }
        }

        public override void OnActorModelStateChanged(in EncounterActor actor, ushort oldState, ushort newState, float nowSec)
        {
            if (_rotated || !_relentlessReaping || _orderCount != 4)
                return;

            var rotIndex = newState switch
            {
                21 => 0,
                147 => 1,
                65 => 2,
                22 => 3,
                _ => -1
            };
            if (rotIndex < 0)
                return;

            // Rotate 4-element queue in place without allocations.
            Span<byte> rotated = stackalloc byte[4];
            for (var i = 0; i < 4; i++)
                rotated[i] = _orderKinds[(i + rotIndex) & 3];
            for (var i = 0; i < 4; i++)
                _orderKinds[i] = rotated[i];

            _aoeCount = 0;
            for (var i = 0; i < 4; i++)
            {
                var k = _orderKinds[i];
                var endSec = nowSec + 12.2f + (i * 2.8f);
                if (k == KindMiddle)
                {
                    AddAoe(KindMiddle, new Vector2(88f, 85f), actor.FacingRad, endSec);
                    AddAoe(KindMiddle, new Vector2(112f, 85f), actor.FacingRad, endSec);
                }
                else
                {
                    AddAoe(k, actor.PosXZ, actor.FacingRad, endSec);
                }
            }
            _rotated = true;
            _rectSidesRemoved = false;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var kind = cast.ActionId switch
            {
                AidAetherblightRect1 => KindMiddle,
                AidAetherblightRect2 => KindSides,
                AidAetherblightCircle => KindOut,
                AidAetherblightDonut => KindIn,
                _ => KindNone
            };
            if (kind == KindNone)
                return;

            var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var removeIdx = -1;
            var bestDistSq = float.MaxValue;
            for (var i = 0; i < _aoeCount; i++)
            {
                if (_aoes[i].Kind != kind || _aoes[i].PendingCast)
                    continue;
                var dSq = Vector2.DistanceSquared(_aoes[i].OriginXZ, origin);
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    removeIdx = i;
                }
            }
            if (removeIdx < 0 && _aoeCount > 0)
            {
                for (var i = 0; i < _aoeCount; i++)
                {
                    if (_aoes[i].Kind == kind)
                    {
                        removeIdx = i;
                        break;
                    }
                }
            }
            if (removeIdx >= 0)
            {
                var removedEnd = _aoes[removeIdx].EndSec;
                RemoveAoeAt(removeIdx);
                // Dequeue _orderKinds only after both rects of the same wave finish, preventing double Rect1 from popping the next wave.
                if (kind == KindMiddle)
                {
                    for (var i = 0; i < _aoeCount; i++)
                    {
                        if (_aoes[i].Kind == KindMiddle && !_aoes[i].PendingCast && MathF.Abs(_aoes[i].EndSec - removedEnd) < 0.25f)
                            return;
                    }
                }
            }

            if (_orderCount > 0)
            {
                for (var i = 0; i < _orderCount - 1; i++)
                    _orderKinds[i] = _orderKinds[i + 1];
                _orderKinds[--_orderCount] = KindNone;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _aoeCount - 1; i >= 0; i--)
            {
                var expiry = _aoes[i].PendingCast ? _aoes[i].EndSec : _aoes[i].EndSec + 1.0f;
                if (world.NowSec > expiry)
                    RemoveAoeAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_aoeCount == 0)
                return;

            var firstEnd = float.MaxValue;
            for (var i = 0; i < _aoeCount; i++)
            {
                if (_aoes[i].PendingCast)
                    continue;
                if (_aoes[i].EndSec < firstEnd)
                    firstEnd = _aoes[i].EndSec;
            }
            if (firstEnd == float.MaxValue)
                return;

            var secondWaveEnd = float.MaxValue;
            var emittedFuture = 0;
            var firstWaveHasDonut = false;
            Vector2 firstWaveDonutOrigin = default;
            var secondWaveHasCircle = false;

            var anchorSlots = default(SlotCandidateBuffer8);
            var anchorCount = 0;
            GoalHintSpec singleAnchorGoal = default;
            for (var i = 0; i < _aoeCount; i++)
            {
                ref readonly var a = ref _aoes[i];
                if (a.PendingCast)
                    continue;
                var isFirstWave = MathF.Abs(a.EndSec - firstEnd) < 0.25f;
                var startSec = isFirstWave
                    ? MathF.Max(world.NowSec, a.EndSec - 3.5f)
                    : MathF.Max(world.NowSec, firstEnd);
                var hazardId = AidAetherblightCircle ^ (uint)(i + 1) ^ ((uint)a.Kind << 16);
                var spec = BuildSpec(in a, startSec, a.EndSec, hazardId);
                if (isFirstWave)
                {
                    if (a.Kind == KindIn)
                    {
                        firstWaveHasDonut = true;
                        firstWaveDonutOrigin = a.OriginXZ;
                    }
                    sink.SubmitHazard(in spec);
                }
                else
                {
                    if (secondWaveEnd == float.MaxValue)
                        secondWaveEnd = a.EndSec;
                    if (emittedFuture < 2)
                    {
                        sink.SubmitFutureHazard(in spec);
                        emittedFuture++;
                    }
                    if (a.Kind == KindOut && MathF.Abs(a.EndSec - secondWaveEnd) < 0.25f)
                        secondWaveHasCircle = true;
                    // If upcoming wave is Donut ("In"), encourage staying within 21y of donut center.
                    if (a.Kind == KindIn && MathF.Abs(a.EndSec - secondWaveEnd) < 0.25f)
                    {
                        singleAnchorGoal = new GoalHintSpec
                        {
                            Kind = GoalHintKind.PointAnchor,
                            TargetXZ = a.OriginXZ,
                            RadiusYalms = 21f,
                            TargetPartyMask = PartyBitMask.All8,
                            Weight = 1.5f,
                            StartSec = world.NowSec,
                            EndSec = firstEnd,
                            IsMandatory = false
                        };
                        if (anchorCount < 8)
                        {
                            anchorSlots[anchorCount] = new SlotCandidateSpec
                            {
                                SlotIndex = (byte)anchorCount,
                                AnchorXZ = a.OriginXZ,
                                CoreRadiusYalms = 21f,
                                AllowedPositions = PartyPositionMask.All,
                                IsVitalSlot = false,
                                MinSoakers = 4,
                                MaxSoakers = 8
                            };
                            anchorCount++;
                        }
                    }
                }
            }
            // When current wave is Donut (In, r<=16) and next wave is Circle (Out, r>=20), softly stage near r=14.8y
            // so escaping the 20y circle requires only ~5.5y (<1s) instead of ~10y (>1.6s).
            if (anchorCount == 0 && firstWaveHasDonut && secondWaveHasCircle)
            {
                var rel = world.Player.PosXZ - firstWaveDonutOrigin;
                var dir = rel.LengthSquared() > 0.25f ? Vector2.Normalize(rel) : new Vector2(0f, 1f);
                var stagePt = firstWaveDonutOrigin + (dir * 14.8f);
                stagePt.X = Math.Clamp(stagePt.X, 83.5f, 116.5f);
                stagePt.Y = Math.Clamp(stagePt.Y, 86.5f, 113.5f);
                singleAnchorGoal = new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = stagePt,
                    RadiusYalms = 1.5f,
                    TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                    Weight = 1.5f,
                    StartSec = world.NowSec,
                    EndSec = firstEnd,
                    IsMandatory = false
                };
                anchorCount = 1;
            }
            if (anchorCount == 1)
                sink.SubmitGoal(in singleAnchorGoal);
            else if (anchorCount >= 2)
            {
                sink.SubmitSlotAssignment(new SlotAssignmentSpec
                {
                    RuleId = AidAetherblightCircle,
                    StageIndex = 0,
                    Mode = SlotAssignmentMode.RoleBalancedPairStack,
                    SlotCount = (byte)anchorCount,
                    Slots = anchorSlots,
                    ResolveAtSec = firstEnd,
                    AllowedPartyMask = PartyBitMask.All8
                });
            }
        }

        private static HazardSpec BuildSpec(in BlightAoe a, float startSec, float endSec, uint id) => a.Kind switch
        {
            KindOut => HazardSpec.Circle(a.OriginXZ, 20f, startSec, endSec, id: id, dangerWeight: 3f, actionId: AidAetherblightCircle),
            KindIn => HazardSpec.Donut(a.OriginXZ, 16f, 60f, startSec, endSec, id: id, dangerWeight: 3f, actionId: AidAetherblightDonut),
            KindSides => HazardSpec.Rect(a.OriginXZ, a.FacingRad, 100f, 6f, startSec, endSec, id: id, dangerWeight: 3f, actionId: AidAetherblightRect2),
            _ => HazardSpec.Rect(a.OriginXZ, a.FacingRad, 100f, 6f, startSec, endSec, id: id, dangerWeight: 3f, actionId: AidAetherblightRect1)
        };

        private void AddAoe(byte kind, Vector2 origin, float facing, float endSec, bool pendingCast = false)
        {
            if (_aoeCount < MaxAoes)
            {
                _aoes[_aoeCount++] = new BlightAoe
                {
                    Kind = kind,
                    OriginXZ = origin,
                    FacingRad = facing,
                    EndSec = endSec,
                    PendingCast = pendingCast
                };
            }
        }

        private void RemoveAoeAt(int index)
        {
            var rem = _aoeCount - index - 1;
            if (rem > 0) Array.Copy(_aoes, index + 1, _aoes, index, rem);
            _aoes[--_aoeCount] = default;
        }
    }

    /// <summary>
    /// Tracks ShockwaveLP (TwofoldBlight / TheSecondSeason) and ShockwavePS (FourfoldBlight / TheFourthSeason) cones.
    /// </summary>
    private sealed class ShockwaveComponent : EncounterComponent
    {
        private bool _active;
        private bool _isLightParty;
        private ulong _sourceId;
        private float _startSec;
        private float _endSec;

        public ShockwaveComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _active = false;
            _sourceId = 0UL;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidTwofoldBlight);
            sink.RegisterOwnedActionId(AidFourfoldBlight);
            sink.RegisterOwnedActionId(AidTheSecondSeason);
            sink.RegisterOwnedActionId(AidTheFourthSeason);
            sink.RegisterOwnedActionId(AidShockwaveLp);
            sink.RegisterOwnedActionId(AidShockwavePs);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidTwofoldBlight:
                    Activate(caster.EntityId, true, nowSec, (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f) + 1.75f);
                    break;
                case AidTheSecondSeason:
                    Activate(caster.EntityId, true, nowSec, (cast.EndSec > nowSec ? cast.EndSec : nowSec + 8f) + 10.25f);
                    break;
                case AidFourfoldBlight:
                    Activate(caster.EntityId, false, nowSec, (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f) + 1.75f);
                    break;
                case AidTheFourthSeason:
                    Activate(caster.EntityId, false, nowSec, (cast.EndSec > nowSec ? cast.EndSec : nowSec + 8f) + 10.25f);
                    break;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidShockwaveLp or AidShockwavePs)
                _active = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && world.NowSec > _endSec + 1.0f)
                _active = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active || world.NowSec < _endSec - 4.0f)
                return;

            var source = world.HasPrimaryBoss ? world.PrimaryBoss : default;
            if (_sourceId != 0UL && world.TryFindActor(_sourceId, out var s))
                source = s;
            if (!source.IsValid)
                return;

            var halfAngle = (_isLightParty ? 15f : 10f) * DegToRad;
            var actionId = _isLightParty ? AidShockwaveLp : AidShockwavePs;
            var groupingMode = _isLightParty ? PartyGroupingMode.LightParty : PartyGroupingMode.PartnerPairs;
            var pairOpt = Module.ActiveStrategy.GetOption("shockwave.pairs", "support_melee");
            var pairPreset = string.Equals(pairOpt, "clock_adjacent", StringComparison.OrdinalIgnoreCase)
                ? PartnerPairPreset.ClockAdjacent
                : PartnerPairPreset.SupportMelee;
            var selfId = world.Player.EntityId;
            var selfPartyPos = world.Player.PartyPosition;
            var selfPosBit = selfPartyPos != PartyPosition.None ? selfPartyPos.ToMask() : PartyPositionMask.None;

            Span<ulong> baitIds = stackalloc ulong[8];
            Span<Vector2> baitPos = stackalloc Vector2[8];
            Span<PartyPosition> baitPartyPos = stackalloc PartyPosition[8];
            var baitCount = 0;
            var selfBaitIdx = -1;

            // TwofoldBlight / TheSecondSeason (44559) targets both Healers (fallback Tanks only if no living healer);
            // FourfoldBlight / TheFourthSeason (44560) targets either all 4 Supports or all 4 DPS (one per pair).
            var hasLivingHealer = false;
            if (_isLightParty)
            {
                for (var i = 0; i < world.Party.Length; i++)
                {
                    ref readonly var p = ref world.Party[i];
                    if (!p.IsDead && !IsOnPrisonIsland(p.PositionYalms) && p.Role == JobRole.Healer)
                    {
                        hasLivingHealer = true;
                        break;
                    }
                }
            }

            for (var i = 0; i < world.Party.Length && baitCount < 8; i++)
            {
                ref readonly var p = ref world.Party[i];
                if (p.IsDead || IsOnPrisonIsland(p.PositionYalms))
                    continue;
                var isBaitTarget = _isLightParty
                    ? (hasLivingHealer ? p.Role == JobRole.Healer : p.Role == JobRole.Tank)
                    : (p.Role == JobRole.Tank || p.Role == JobRole.Healer);
                if (!isBaitTarget)
                    continue;
                if (p.EntityId == selfId)
                    selfBaitIdx = baitCount;
                baitIds[baitCount] = p.EntityId;
                baitPos[baitCount] = p.PosXZ;
                baitPartyPos[baitCount] = p.PartyPosition;
                baitCount++;
            }

            if (baitCount == 0)
                return;

            var myBaitIdx = selfBaitIdx;
            if (myBaitIdx < 0 && selfPosBit != PartyPositionMask.None)
            {
                for (var b = 0; b < baitCount; b++)
                {
                    if (PartyGroupHelper.TryResolveCarrierGroupMask(
                            groupingMode, baitPartyPos[..baitCount], b, out var groupMask, pairPreset)
                        && (groupMask & selfPosBit) != PartyPositionMask.None)
                    {
                        myBaitIdx = b;
                        break;
                    }
                }

                // If another carrier's PartyPosition is unresolved (None), match our assigned partner/LP carrier directly
                // rather than falling back to nearest-distance partner selection.
                if (myBaitIdx < 0)
                {
                    for (var b = 0; b < baitCount; b++)
                    {
                        var directMask = _isLightParty
                            ? PartyGroupHelper.ResolveLightPartyMask(baitPartyPos[b])
                            : PartyGroupHelper.ResolvePartnerPairMask(baitPartyPos[b], pairPreset);
                        if ((directMask & selfPosBit) != PartyPositionMask.None)
                        {
                            myBaitIdx = b;
                            break;
                        }
                    }
                }
            }

            if (myBaitIdx < 0)
            {
                var nearestDistSq = float.MaxValue;
                for (var b = 0; b < baitCount; b++)
                {
                    var dSq = Vector2.DistanceSquared(baitPos[b], world.Player.PosXZ);
                    if (dSq < nearestDistSq)
                    {
                        nearestDistSq = dSq;
                        myBaitIdx = b;
                    }
                }
            }

            // Emit delayed-snapshot DeterministicStatic cone hazards for opposite/other group baiters.
            var coneStartSec = MathF.Max(world.NowSec, _endSec - 0.5f);
            for (var b = 0; b < baitCount; b++)
            {
                if (b == myBaitIdx)
                    continue;
                var facing = MechanicsMath.FacingBetween(source.PosXZ, baitPos[b]);
                sink.SubmitHazard(HazardSpec.Cone(
                    source.PosXZ, facing, 100f, halfAngle, coneStartSec, _endSec,
                    HazardCertainty.DeterministicStatic, baitIds[b], actionId ^ (uint)(b + 1), dangerWeight: 2.0f, actionId: actionId));
            }

            // Emit explicit stack goal into our assigned group's baiter cone (when self is not the baiter).
            if (myBaitIdx >= 0)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.PersonalDamage,
                    TargetEntityId = baitIds[myBaitIdx],
                    TargetPartyMask = PartyBitMask.All8,
                    ActionOrStatusId = actionId,
                    TriggerAtSec = MathF.Max(world.NowSec, _endSec),
                    Severity = 3,
                    HintCode = "stack_soak"
                });

                if (selfBaitIdx < 0)
                {
                    var distFromSource = Vector2.Distance(source.PosXZ, baitPos[myBaitIdx]);
                    var stackRadius = Math.Clamp(distFromSource * MathF.Sin(halfAngle) * 0.7f, 1.5f, 3.0f);
                    var goalStartSec = MathF.Max(world.NowSec, _endSec - 3.5f);
                    // Only enforce mandatory stack once Wave 3 of RelentlessReaping has finished (T-2.6s).
                    var isMandatory = world.NowSec >= _endSec - 2.6f;
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.StackOnAlly,
                        TargetXZ = baitPos[myBaitIdx],
                        RadiusYalms = stackRadius,
                        TargetEntityId = baitIds[myBaitIdx],
                        TargetPartyMask = PartyBitMask.All8,
                        Weight = isMandatory ? 5f : 2f,
                        StartSec = goalStartSec,
                        EndSec = _endSec,
                        IsMandatory = isMandatory
                    });
                }
            }
        }

        private void Activate(ulong sourceId, bool isLightParty, float startSec, float endSec)
        {
            _active = true;
            _sourceId = sourceId;
            _isLightParty = isLightParty;
            _startSec = startSec;
            _endSec = endSec;
        }
    }

    /// <summary>
    /// Tracks GrandCrossRect (tether predictions + casts), Shock towers (Icon 611 forbidden),
    /// GrandCrossBait, GrandCrossSpread, and GrandCrossProximity.
    /// </summary>
    private sealed class GrandCrossComponent : EncounterComponent
    {
        private const int MaxRects = 4;
        private const int MaxTowers = 8;
        private const int MaxCircles = 12;
        private const int MaxProx = 4;
        private const float GrandCrossSpreadSlotRadiusYalms = 7.2f;
        private const float GrandCrossProxSafeAnchorRadiusYalms = 6.5f;

        private struct RectEntry
        {
            public Vector2 OriginXZ;
            public float FacingRad;
            public float FwdLen;
            public float BackLen;
            public float HalfWidth;
            public float EndSec;
            public bool IsExact;
        }

        private struct TowerEntry
        {
            public ulong CasterId;
            public Vector2 PosXZ;
            public float EndSec;
        }

        private struct CircleEntry
        {
            public ulong EntityId;
            public uint ActionId;
            public Vector2 PosXZ;
            public float EndSec;
            public bool IsSpread;
        }

        private struct ProxEntry
        {
            public ulong CasterId;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float EndSec;
        }

        private readonly RectEntry[] _rects = new RectEntry[MaxRects];
        private int _rectCount;

        private readonly TowerEntry[] _towers = new TowerEntry[MaxTowers];
        private int _towerCount;
        private PartyBitMask _towerForbidden;
        private readonly ulong[] _towerForbiddenIds = new ulong[8];
        private int _towerForbiddenCount;
        private float _lastTowerForbiddenSec;

        private readonly CircleEntry[] _circles = new CircleEntry[MaxCircles];
        private int _circleCount;
        private int _baitWaveIndex;
        private float _baitWave1StartSec;
        private float _lastBaitCastStartSec;

        private readonly ProxEntry[] _proxs = new ProxEntry[MaxProx];
        private int _proxCount;

        public GrandCrossComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_rects, 0, _rectCount);
            _rectCount = 0;
            Array.Clear(_towers, 0, _towerCount);
            _towerCount = 0;
            _towerForbidden = PartyBitMask.Empty;
            _towerForbiddenCount = 0;
            _lastTowerForbiddenSec = 0f;
            Array.Clear(_circles, 0, _circleCount);
            _circleCount = 0;
            _baitWaveIndex = 0;
            _baitWave1StartSec = 0f;
            _lastBaitCastStartSec = 0f;
            Array.Clear(_proxs, 0, _proxCount);
            _proxCount = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidGrandCrossRect);
            sink.RegisterOwnedActionId(AidGrandCrossBait);
            sink.RegisterOwnedActionId(AidGrandCrossSpread);
            sink.RegisterOwnedActionId(AidGrandCrossProximity);
            sink.RegisterOwnedActionId(AidShock);
            sink.RegisterOwnedActionId(AidElectrify);
            sink.RegisterOwnedHeadmarkerId(IconGrandCross);
            sink.RegisterOwnedTetherId(TetherGrandCross1);
            sink.RegisterOwnedTetherId(TetherGrandCross2);
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            float offsetDeg;
            float delaySec;
            if (source.DataId == OidAzureAether1)
            {
                // Observed cast rotations average +44.3 deg (+41.6..+46.1) with snapshot at +7.32s (+7.12s cast start + 0.20s cast).
                offsetDeg = 44.3f;
                delaySec = 7.35f;
            }
            else if (source.DataId == OidAzureAether2)
            {
                // Observed cast rotations average -150.5 deg (-149.1..-152.4) with snapshot at +5.32s (+5.12s cast start + 0.20s cast).
                offsetDeg = -150.5f;
                delaySec = 5.35f;
            }
            else
            {
                return;
            }

            if (_rectCount < MaxRects)
            {
                var facing = MechanicsMath.FacingBetween(source.PosXZ, ArenaCenterXZ) + (offsetDeg * DegToRad);
                _rects[_rectCount++] = new RectEntry
                {
                    OriginXZ = ArenaCenterXZ,
                    FacingRad = facing,
                    FwdLen = 50f,
                    BackLen = 50f,
                    // Wider predicted half-width covers +-2.5 deg orbit tick jitter across the r=9y circle until exact cast arrives.
                    HalfWidth = 2.85f,
                    EndSec = nowSec + delaySec,
                    IsExact = false
                };
                SortRects();
            }
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId != IconGrandCross)
                return;
            _lastTowerForbiddenSec = nowSec;
            var resolvedId = EncounterWorldView.ResolveIconTargetEntityId(in actor, targetEntityId);
            if (resolvedId != 0UL)
            {
                var exists = false;
                for (var i = 0; i < _towerForbiddenCount; i++)
                {
                    if (_towerForbiddenIds[i] == resolvedId)
                    {
                        exists = true;
                        break;
                    }
                }
                if (!exists && _towerForbiddenCount < _towerForbiddenIds.Length)
                    _towerForbiddenIds[_towerForbiddenCount++] = resolvedId;
            }
            if (resolvedId == actor.EntityId && (uint)actor.PartySlot < 8u)
                _towerForbidden = _towerForbidden.With(actor.PartySlot);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f;
            switch (cast.ActionId)
            {
                case AidGrandCrossRect:
                {
                    var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    var matchIdx = -1;
                    var bestAngleDiff = 0.35f; // ~20 deg mod PI (diameter line can fire from either end)
                    for (var i = 0; i < _rectCount; i++)
                    {
                        if (_rects[i].IsExact)
                            continue;
                        var diff = LineAngleDiffRad(_rects[i].FacingRad, cast.RotationRad);
                        if (diff < bestAngleDiff)
                        {
                            bestAngleDiff = diff;
                            matchIdx = i;
                        }
                    }
                    // Short 199ms GrandCrossRect casts land ~0.25s after cast.EndSec; pad EndSec until OnCastFinished clears it.
                    var rectEndSec = MathF.Max(endSec + 0.35f, nowSec + 0.55f);
                    var exactEntry = new RectEntry
                    {
                        OriginXZ = origin,
                        FacingRad = cast.RotationRad,
                        FwdLen = 100f,
                        BackLen = 0f,
                        HalfWidth = 2f,
                        EndSec = rectEndSec,
                        IsExact = true
                    };
                    if (matchIdx >= 0)
                        _rects[matchIdx] = exactEntry;
                    else if (_rectCount < MaxRects)
                        _rects[_rectCount++] = exactEntry;
                    SortRects();
                    break;
                }
                case AidShock:
                    if (_towerCount < MaxTowers)
                    {
                        _towers[_towerCount++] = new TowerEntry
                        {
                            CasterId = caster.EntityId,
                            PosXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                            EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f
                        };
                    }
                    break;
                case AidGrandCrossBait:
                    if (_baitWaveIndex == 0 || (nowSec - _lastBaitCastStartSec) > 5.0f)
                    {
                        _baitWaveIndex = 1;
                        _baitWave1StartSec = nowSec;
                        _lastBaitCastStartSec = nowSec;
                    }
                    else if (_baitWaveIndex == 1 && (nowSec - _baitWave1StartSec) >= 0.8f)
                    {
                        _baitWaveIndex = 2;
                        _lastBaitCastStartSec = nowSec;
                    }
                    else
                    {
                        _lastBaitCastStartSec = nowSec;
                    }
                    if (_circleCount < MaxCircles)
                    {
                        _circles[_circleCount++] = new CircleEntry
                        {
                            EntityId = caster.EntityId,
                            ActionId = AidGrandCrossBait,
                            PosXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                            EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 3f,
                            IsSpread = false
                        };
                    }
                    break;
                case AidGrandCrossSpread:
                    if (_circleCount < MaxCircles)
                    {
                        _circles[_circleCount++] = new CircleEntry
                        {
                            EntityId = cast.TargetEntityId != 0UL ? cast.TargetEntityId : caster.CastTargetId,
                            ActionId = AidGrandCrossSpread,
                            PosXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                            EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f,
                            IsSpread = true
                        };
                    }
                    break;
                case AidGrandCrossProximity:
                {
                    var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    var proxEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
                    var updated = false;
                    for (var i = 0; i < _proxCount; i++)
                    {
                        if (caster.EntityId != 0UL && _proxs[i].CasterId == caster.EntityId)
                        {
                            _proxs[i].OriginXZ = origin;
                            _proxs[i].FacingRad = cast.RotationRad;
                            _proxs[i].EndSec = proxEnd;
                            updated = true;
                            break;
                        }
                    }
                    if (!updated && _proxCount < MaxProx)
                    {
                        _proxs[_proxCount++] = new ProxEntry
                        {
                            CasterId = caster.EntityId,
                            OriginXZ = origin,
                            FacingRad = cast.RotationRad,
                            EndSec = proxEnd
                        };
                    }
                    break;
                }
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidGrandCrossProximity)
                RemoveProx(caster.EntityId, cast.HasLocation ? cast.LocationXZ : caster.PosXZ);
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidGrandCrossRect:
                    if (_rectCount > 0)
                    {
                        var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                        var remIdx = 0;
                        var bestScore = float.MaxValue;
                        for (var i = 0; i < _rectCount; i++)
                        {
                            var angleErr = LineAngleDiffRad(_rects[i].FacingRad, cast.RotationRad);
                            var distErr = Vector2.Distance(_rects[i].OriginXZ, origin) * 0.05f;
                            var exactBonus = _rects[i].IsExact ? 0f : 1.0f;
                            var score = angleErr + distErr + exactBonus;
                            if (score < bestScore)
                            {
                                bestScore = score;
                                remIdx = i;
                            }
                        }
                        RemoveRectAt(remIdx);
                    }
                    break;
                case AidShock:
                {
                    var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    var removed = false;
                    for (var i = _towerCount - 1; i >= 0; i--)
                    {
                        if (_towers[i].CasterId == caster.EntityId || Vector2.DistanceSquared(_towers[i].PosXZ, pos) <= 6.25f)
                        {
                            RemoveTowerAt(i);
                            removed = true;
                            break;
                        }
                    }
                    if (!removed && _towerCount > 0)
                        RemoveTowerAt(0);
                    if (_towerCount == 0)
                    {
                        _towerForbidden = PartyBitMask.Empty;
                        _towerForbiddenCount = 0;
                    }
                    break;
                }
                case AidGrandCrossProximity:
                    RemoveProx(caster.EntityId, cast.HasLocation ? cast.LocationXZ : caster.PosXZ);
                    break;
                case AidGrandCrossBait:
                case AidGrandCrossSpread:
                    for (var i = _circleCount - 1; i >= 0; i--)
                    {
                        if (_circles[i].ActionId == cast.ActionId && (_circles[i].EntityId == caster.EntityId || cast.ActionId == AidGrandCrossSpread))
                        {
                            RemoveCircleAt(i);
                            if (cast.ActionId == AidGrandCrossBait)
                                break;
                        }
                    }
                    break;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _rectCount - 1; i >= 0; i--)
            {
                if (world.NowSec > _rects[i].EndSec + 1.0f)
                    RemoveRectAt(i);
            }
            for (var i = _towerCount - 1; i >= 0; i--)
            {
                if (world.NowSec > _towers[i].EndSec + 1.0f)
                    RemoveTowerAt(i);
            }
            // Only clear stale HM 611 markers after a timeout so wave 2 markers arriving before casts are not wiped.
            if (_towerCount == 0 && _towerForbiddenCount > 0 && _circleCount == 0
                && (world.NowSec - _lastTowerForbiddenSec) > 6.5f)
            {
                _towerForbidden = PartyBitMask.Empty;
                _towerForbiddenCount = 0;
            }
            for (var i = _circleCount - 1; i >= 0; i--)
            {
                if (world.NowSec > _circles[i].EndSec + 0.5f)
                    RemoveCircleAt(i);
            }
            if (_circleCount == 0 && _baitWaveIndex > 0 && (world.NowSec - _lastBaitCastStartSec) > 5.0f)
                _baitWaveIndex = 0;
            for (var i = _proxCount - 1; i >= 0; i--)
            {
                if (world.NowSec > _proxs[i].EndSec + 0.5f)
                    RemoveProxAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var earliestBaitEnd = float.MaxValue;
            for (var i = 0; i < _circleCount; i++)
            {
                if (!_circles[i].IsSpread && _circles[i].EndSec < earliestBaitEnd)
                    earliestBaitEnd = _circles[i].EndSec;
            }
            var playerNearCenter = Vector2.DistanceSquared(world.Player.PosXZ, ArenaCenterXZ) <= 4.5f * 4.5f;
            var waitingWave2Bait = playerNearCenter
                && _baitWaveIndex == 1
                && earliestBaitEnd < float.MaxValue
                && world.NowSec < (_baitWave1StartSec + 2.08f)
                && (earliestBaitEnd - world.NowSec) > 0.90f;

            if (_rectCount > 0)
            {
                var firstEnd = float.MaxValue;
                for (var i = 0; i < _rectCount; i++)
                {
                    if (_rects[i].EndSec < firstEnd)
                        firstEnd = _rects[i].EndSec;
                }
                for (var i = 0; i < _rectCount; i++)
                {
                    ref readonly var r = ref _rects[i];
                    // Submit all lasers firing within 4.5s as active hazards so dodging yellow puddles (44571)
                    // never steps directly into the firing line of an upcoming cross laser.
                    var holdPredictedForWave2 = waitingWave2Bait && !r.IsExact && (r.EndSec - world.NowSec) > 2.5f;
                    var isCurrent = !holdPredictedForWave2
                        && (r.IsExact || MathF.Abs(r.EndSec - firstEnd) <= 0.35f || (r.EndSec - world.NowSec) <= 4.5f);
                    var rectEnd = MathF.Max(world.NowSec + 0.15f, r.EndSec);
                    var startSec = r.IsExact ? world.NowSec : MathF.Max(world.NowSec, rectEnd - 2.5f);
                    var spec = HazardSpec.Rect(
                        r.OriginXZ, r.FacingRad, r.FwdLen, r.HalfWidth, startSec, rectEnd,
                        backLengthYalms: r.BackLen, id: AidGrandCrossRect ^ (uint)(i + 1), dangerWeight: 3.5f, actionId: AidGrandCrossRect);
                    if (isCurrent)
                        sink.SubmitHazard(in spec);
                    else
                        sink.SubmitFutureHazard(in spec);
                }
            }

            if (_towerCount > 0)
            {
                var towerForbidden = _towerForbidden;
                for (var i = 0; i < _towerForbiddenCount; i++)
                {
                    if (world.TryFindPartySlot(_towerForbiddenIds[i], out var slot) && (uint)slot < 8u)
                        towerForbidden = towerForbidden.With(slot);
                }
                var selfSlot = world.PlayerSlot;
                var selfForbidden = selfSlot >= 0 && towerForbidden.Has(selfSlot);
                // Dual-source fallback: active GrandCrossSpread (44572) targets are also forbidden from Shock towers.
                for (var i = 0; i < _circleCount; i++)
                {
                    ref readonly var c = ref _circles[i];
                    if (!c.IsSpread || c.EntityId == 0UL)
                        continue;
                    if (c.EntityId == world.Player.EntityId)
                        selfForbidden = true;
                    if (world.TryFindPartySlot(c.EntityId, out var slot) && (uint)slot < 8u)
                        towerForbidden = towerForbidden.With(slot);
                }

                var strategy = Module.ActiveStrategy;
                var gcOpt = strategy.GetOption("grand_cross.towers", "clock_cw");
                var useLpSplit = string.Equals(gcOpt, "cn_lp_split", StringComparison.OrdinalIgnoreCase);
                var sortCcw = string.Equals(gcOpt, "game8_ccw", StringComparison.OrdinalIgnoreCase) || !strategy.PreferClockwise;

                Span<int> orderedIdx = stackalloc int[MaxTowers];
                Span<float> orderedAng = stackalloc float[MaxTowers];
                var activeTowerCount = Math.Min(_towerCount, MaxTowers);
                for (var i = 0; i < activeTowerCount; i++)
                {
                    orderedIdx[i] = i;
                    var cwAng = ClockwiseAngleFromNorth(_towers[i].PosXZ, ArenaCenterXZ);
                    orderedAng[i] = sortCcw ? (MechanicsMath.TwoPi - cwAng) % MechanicsMath.TwoPi : cwAng;
                }
                for (var i = 1; i < activeTowerCount; i++)
                {
                    var keyIdx = orderedIdx[i];
                    var keyAng = orderedAng[i];
                    var j = i - 1;
                    while (j >= 0 && orderedAng[j] > keyAng)
                    {
                        orderedIdx[j + 1] = orderedIdx[j];
                        orderedAng[j + 1] = orderedAng[j];
                        j--;
                    }
                    orderedIdx[j + 1] = keyIdx;
                    orderedAng[j + 1] = keyAng;
                }

                var towerEligibleMask = ResolveEligiblePositionMask(in world, towerForbidden, wantForbidden: false);
                var spreadEligibleMask = ResolveEligiblePositionMask(in world, towerForbidden, wantForbidden: true);
                var usedTowerPref = PartyPositionMask.None;
                var slots = default(SlotCandidateBuffer8);
                byte slotCount = 0;
                var earliest = float.MaxValue;
                for (var k = 0; k < activeTowerCount; k++)
                {
                    ref readonly var t = ref _towers[orderedIdx[k]];
                    if (t.EndSec < earliest)
                        earliest = t.EndSec;
                    if (selfForbidden)
                    {
                        // Delayed snapshot: Shock towers only explode at t.EndSec (~4.7s); avoid immediate panic on spawn.
                        var towerHazardStart = MathF.Max(world.NowSec, t.EndSec - 0.5f);
                        sink.SubmitHazard(HazardSpec.Circle(
                            t.PosXZ, 3f, towerHazardStart, t.EndSec, id: AidShock ^ (uint)(k + 1), dangerWeight: 4f, actionId: AidShock));
                    }
                    if (slotCount < 8)
                    {
                        var rel = t.PosXZ - ArenaCenterXZ;
                        var allowedPos = PartyPositionMask.All;
                        if (useLpSplit)
                        {
                            var isWestOrNorth = rel.X < -0.5f || (MathF.Abs(rel.X) <= 0.5f && rel.Y < 0f);
                            allowedPos = isWestOrNorth ? Group1Mask : Group2Mask;
                        }
                        var slotDir = rel.LengthSquared() > 1e-4f ? Vector2.Normalize(rel) : new Vector2(0f, -1f);
                        var prefPos = PickClockPreferredPosition(slotDir, towerEligibleMask & allowedPos, sortCcw, ref usedTowerPref);
                        slots[slotCount] = new SlotCandidateSpec
                        {
                            SlotIndex = slotCount,
                            AnchorXZ = t.PosXZ,
                            CoreRadiusYalms = 3f,
                            MinSoakers = 1,
                            MaxSoakers = 1,
                            PreferredPosition = prefPos,
                            AllowedPositions = allowedPos,
                            ForbiddenPartyMask = towerForbidden,
                            IsVitalSlot = true
                        };
                        slotCount++;
                    }
                }
                if (slotCount > 0)
                {
                    sink.SubmitSlotAssignment(new SlotAssignmentSpec
                    {
                        RuleId = AidShock,
                        StageIndex = 0,
                        Mode = SlotAssignmentMode.PriorityQueue,
                        SlotCount = slotCount,
                        Slots = slots,
                        ResolveAtSec = earliest,
                        AllowedPartyMask = PartyBitMask.All8 & ~towerForbidden,
                        IsSingleSoakerTowerSet = true
                    });
                }

                // Emit 4-way spread slots for HM 611 players opposite the 4 Shock towers.
                if (selfForbidden && !world.Player.IsDead)
                {
                    var minClearCardinal = float.MaxValue;
                    var minClearIntercardinal = float.MaxValue;
                    for (var i = 0; i < activeTowerCount; i++)
                    {
                        var tAng = ClockwiseAngleFromNorth(_towers[i].PosXZ, ArenaCenterXZ);
                        for (var q = 0; q < 4; q++)
                        {
                            var cardAng = q * (MathF.PI * 0.5f);
                            var interAng = cardAng + (MathF.PI * 0.25f);
                            var dc = MinimalAngularDistance(tAng, cardAng);
                            var di = MinimalAngularDistance(tAng, interAng);
                            if (dc < minClearCardinal)
                                minClearCardinal = dc;
                            if (di < minClearIntercardinal)
                                minClearIntercardinal = di;
                        }
                    }

                    var useIntercardinal = minClearIntercardinal >= minClearCardinal;
                    var baseCwAngle = useIntercardinal ? (MathF.PI * 0.25f) : 0f;
                    var spreadSlots = default(SlotCandidateBuffer8);
                    var spreadForbidden = PartyBitMask.All8 & ~towerForbidden;
                    var usedSpreadPref = PartyPositionMask.None;
                    for (var q = 0; q < 4; q++)
                    {
                        var step = sortCcw ? ((4 - q) & 3) : q;
                        var cwAngle = baseCwAngle + (step * (MathF.PI * 0.5f));
                        var dir = new Vector2(MathF.Sin(cwAngle), -MathF.Cos(cwAngle));
                        var anchor = ArenaCenterXZ + (dir * GrandCrossSpreadSlotRadiusYalms);
                        var allowedPos = PartyPositionMask.All;
                        if (useLpSplit)
                        {
                            var isWestOrNorth = dir.X < -0.1f || (MathF.Abs(dir.X) <= 0.1f && dir.Y < 0f);
                            allowedPos = isWestOrNorth ? Group1Mask : Group2Mask;
                        }
                        var prefPos = PickClockPreferredPosition(dir, spreadEligibleMask & allowedPos, sortCcw, ref usedSpreadPref);
                        spreadSlots[q] = new SlotCandidateSpec
                        {
                            SlotIndex = (byte)q,
                            AnchorXZ = anchor,
                            CoreRadiusYalms = 1.5f,
                            MinSoakers = 1,
                            MaxSoakers = 1,
                            PreferredPosition = prefPos,
                            AllowedPositions = allowedPos,
                            ForbiddenPartyMask = spreadForbidden,
                            IsVitalSlot = true
                        };
                    }

                    sink.SubmitSlotAssignment(new SlotAssignmentSpec
                    {
                        RuleId = AidGrandCrossSpread,
                        StageIndex = 1,
                        Mode = SlotAssignmentMode.PriorityQueue,
                        SlotCount = 4,
                        Slots = spreadSlots,
                        ResolveAtSec = earliest,
                        AllowedPartyMask = towerForbidden,
                        IsSingleSoakerTowerSet = true
                    });
                }
            }

            var selfId = world.Player.EntityId;
            for (var i = 0; i < _circleCount; i++)
            {
                ref readonly var c = ref _circles[i];
                var startSec = MathF.Max(world.NowSec, c.EndSec - 0.5f);
                if (c.IsSpread)
                {
                    if (c.EntityId == selfId)
                    {
                        if (!world.Player.IsDead)
                        {
                            sink.SubmitHazard(HazardSpec.Circle(
                                world.Player.PosXZ, 3f, startSec, c.EndSec,
                                HazardCertainty.SelfOwnedDynamic, selfId, AidGrandCrossSpread ^ (uint)i, dangerWeight: 2f, actionId: AidGrandCrossSpread));
                            sink.SubmitCombatHint(new CombatHintSpec
                            {
                                Kind = CombatHintKind.PersonalDamage,
                                TargetEntityId = selfId,
                                TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.Empty,
                                ActionOrStatusId = AidGrandCrossSpread,
                                TriggerAtSec = MathF.Max(world.NowSec, c.EndSec),
                                Severity = 3,
                                HintCode = "spread_self"
                            });
                        }
                        continue;
                    }
                    if (!world.TryFindActor(c.EntityId, out var tgt) || tgt.IsDead)
                        continue;
                    sink.SubmitHazard(HazardSpec.Circle(
                        tgt.PosXZ, 3f, startSec, c.EndSec,
                        HazardCertainty.AllyOwnedDynamic, c.EntityId, AidGrandCrossSpread ^ (uint)i, dangerWeight: 2f, actionId: AidGrandCrossSpread));
                }
                else
                {
                    var baitSpec = HazardSpec.Circle(
                        c.PosXZ, 3f, startSec, c.EndSec, id: AidGrandCrossBait ^ (uint)i, dangerWeight: 2f, actionId: AidGrandCrossBait);
                    if (waitingWave2Bait)
                        sink.SubmitFutureHazard(in baitSpec);
                    else
                        sink.SubmitHazard(in baitSpec);
                }
            }

            if (_proxCount > 0)
            {
                var orbDirSum = Vector2.Zero;
                var earliestProxEnd = float.MaxValue;
                for (var i = 0; i < _proxCount; i++)
                {
                    if (_proxs[i].EndSec < earliestProxEnd)
                        earliestProxEnd = _proxs[i].EndSec;
                }
                var holdProxForWave2 = waitingWave2Bait && (earliestProxEnd - world.NowSec) > 2.3f;
                for (var i = 0; i < _proxCount; i++)
                {
                    ref readonly var p = ref _proxs[i];

                    var toCenter = ArenaCenterXZ - p.OriginXZ;
                    var distToCenter = toCenter.Length();
                    var inwardDir = distToCenter > 0.1f
                        ? toCenter / distToCenter
                        : MechanicsMath.DirectionFromFacing(p.FacingRad);
                    var facing = MechanicsMath.FacingFromDirection(inwardDir);
                    var halfCircleLength = MathF.Max(6f, distToCenter + 1.5f);
                    var startSec = MathF.Max(world.NowSec, p.EndSec - 2.0f);

                    var proxSpec = HazardSpec.Rect(
                        p.OriginXZ, facing, halfCircleLength, 30f, startSec, p.EndSec,
                        id: AidGrandCrossProximity ^ (uint)(i + 1), dangerWeight: 3.5f, actionId: AidGrandCrossProximity);
                    if (holdProxForWave2)
                        sink.SubmitFutureHazard(in proxSpec);
                    else
                        sink.SubmitHazard(in proxSpec);

                    orbDirSum -= inwardDir;
                }

                if (!holdProxForWave2 && _towerCount == 0 && orbDirSum.LengthSquared() > 1e-4f)
                {
                    var safeDir = -Vector2.Normalize(orbDirSum);
                    var safeCorner = ArenaCenterXZ + (safeDir * GrandCrossProxSafeAnchorRadiusYalms);
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = safeCorner,
                        RadiusYalms = 2.0f,
                        TargetPartyMask = PartyBitMask.All8,
                        Weight = 4f,
                        StartSec = MathF.Max(world.NowSec, earliestProxEnd - 3.5f),
                        EndSec = earliestProxEnd,
                        IsMandatory = true
                    });
                }
            }
        }

        private static float LineAngleDiffRad(float a, float b)
        {
            var d = MathF.Abs(MechanicsMath.WrapAngleRad(a - b));
            return MathF.Min(d, MathF.PI - d);
        }

        private static PartyPositionMask ResolveEligiblePositionMask(in EncounterWorldView world, PartyBitMask forbiddenMask, bool wantForbidden)
        {
            var mask = PartyPositionMask.None;
            for (var i = 0; i < world.Party.Length; i++)
            {
                ref readonly var m = ref world.Party[i];
                var slot = m.PartySlot >= 0 ? m.PartySlot : i;
                if ((uint)slot >= 8u || m.IsDead || m.PartyPosition == PartyPosition.None)
                    continue;
                if (forbiddenMask.Has(slot) == wantForbidden)
                    mask |= m.PartyPosition.ToMask();
            }
            return mask != PartyPositionMask.None ? mask : PartyPositionMask.All;
        }

        private static PartyPosition PickClockPreferredPosition(
            Vector2 slotDir,
            PartyPositionMask candidateMask,
            bool preferCcwTieBreak,
            ref PartyPositionMask usedMask)
        {
            var pool = candidateMask & ~usedMask;
            if (pool == PartyPositionMask.None)
                pool = candidateMask;
            if (pool == PartyPositionMask.None)
                return PartyPosition.None;

            var slotCw = ClockwiseAngleFromNorth(ArenaCenterXZ + slotDir, ArenaCenterXZ);
            var bestPos = PartyPosition.None;
            var bestScore = float.MaxValue;
            for (var p = (int)PartyPosition.MT; p <= (int)PartyPosition.D4; p++)
            {
                var pos = (PartyPosition)p;
                if ((pool & pos.ToMask()) == PartyPositionMask.None)
                    continue;
                var dir = PartyGroupHelper.GetStandardClockDirectionXZ(pos);
                var posCw = ClockwiseAngleFromNorth(ArenaCenterXZ + dir, ArenaCenterXZ);
                var cwDelta = (slotCw - posCw + MechanicsMath.TwoPi) % MechanicsMath.TwoPi;
                var ccwDelta = (posCw - slotCw + MechanicsMath.TwoPi) % MechanicsMath.TwoPi;
                var minDist = MathF.Min(cwDelta, ccwDelta);
                var dirBias = preferCcwTieBreak ? (ccwDelta * 0.01f) : (cwDelta * 0.01f);
                var score = minDist + dirBias;
                if (score < bestScore)
                {
                    bestScore = score;
                    bestPos = pos;
                }
            }
            if (bestPos != PartyPosition.None)
                usedMask |= bestPos.ToMask();
            return bestPos;
        }

        private static float ClockwiseAngleFromNorth(Vector2 posXZ, Vector2 centerXZ)
        {
            var facing = MechanicsMath.FacingFromDirection(posXZ - centerXZ);
            var cw = MathF.PI - facing;
            cw %= MechanicsMath.TwoPi;
            if (cw < 0f)
                cw += MechanicsMath.TwoPi;
            return cw;
        }

        private static float MinimalAngularDistance(float a, float b)
        {
            var d = MathF.Abs(a - b) % MechanicsMath.TwoPi;
            return d > MathF.PI ? MechanicsMath.TwoPi - d : d;
        }

        private void RemoveProx(ulong casterId, Vector2 pos)
        {
            if (_proxCount == 0)
                return;
            if (casterId != 0UL)
            {
                for (var i = _proxCount - 1; i >= 0; i--)
                {
                    if (_proxs[i].CasterId == casterId)
                    {
                        RemoveProxAt(i);
                        return;
                    }
                }
            }
            var bestIdx = 0;
            var bestDistSq = float.MaxValue;
            for (var i = 0; i < _proxCount; i++)
            {
                var dSq = Vector2.DistanceSquared(_proxs[i].OriginXZ, pos);
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    bestIdx = i;
                }
            }
            RemoveProxAt(bestIdx);
        }

        private void RemoveProxAt(int index)
        {
            var rem = _proxCount - index - 1;
            if (rem > 0) Array.Copy(_proxs, index + 1, _proxs, index, rem);
            _proxs[--_proxCount] = default;
        }

        private void SortRects()
        {
            for (var i = 1; i < _rectCount; i++)
            {
                var key = _rects[i];
                var j = i - 1;
                while (j >= 0 && _rects[j].EndSec > key.EndSec)
                {
                    _rects[j + 1] = _rects[j];
                    j--;
                }
                _rects[j + 1] = key;
            }
        }

        private void RemoveRectAt(int index)
        {
            var rem = _rectCount - index - 1;
            if (rem > 0) Array.Copy(_rects, index + 1, _rects, index, rem);
            _rects[--_rectCount] = default;
        }

        private void RemoveTowerAt(int index)
        {
            var rem = _towerCount - index - 1;
            if (rem > 0) Array.Copy(_towers, index + 1, _towers, index, rem);
            _towers[--_towerCount] = default;
        }

        private void RemoveCircleAt(int index)
        {
            var rem = _circleCount - index - 1;
            if (rem > 0) Array.Copy(_circles, index + 1, _circles, index, rem);
            _circles[--_circleCount] = default;
        }
    }

    /// <summary>
    /// Tracks Invitation line AOEs triggered by LoomingSpecter1 tethers and casts (44591 / 44818).
    /// </summary>
    private sealed class InvitationComponent : EncounterComponent
    {
        private const int MaxLines = 6;

        private struct LineEntry
        {
            public Vector2 OriginXZ;
            public float FacingRad;
            public float EndSec;
        }

        private readonly LineEntry[] _lines = new LineEntry[MaxLines];
        private int _count;

        public InvitationComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_lines, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedTetherId(TetherInvitation);
            sink.RegisterOwnedActionId(AidSpecterOfDeath);
            sink.RegisterOwnedActionId(AidInvitationVisual);
            sink.RegisterOwnedActionId(AidInvitation);
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (source.DataId != OidLoomingSpecter1 || _count >= MaxLines)
                return;
            _lines[_count++] = new LineEntry
            {
                OriginXZ = source.PosXZ,
                FacingRad = source.FacingRad,
                EndSec = nowSec + 12.6f
            };
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidInvitation)
                return;
            var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            // 44818 finishes ~0.34s after cast.EndSec while 44591 grabs ~0.45s before cast.EndSec; keep alive until OnCastFinished.
            var endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 4.7f) + 0.35f;
            for (var i = 0; i < _count; i++)
            {
                if (Vector2.DistanceSquared(_lines[i].OriginXZ, pos) < 4f)
                {
                    _lines[i].FacingRad = cast.RotationRad;
                    _lines[i].EndSec = endSec;
                    return;
                }
            }
            if (_count < MaxLines)
            {
                _lines[_count++] = new LineEntry
                {
                    OriginXZ = pos,
                    FacingRad = cast.RotationRad,
                    EndSec = endSec
                };
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidInvitation || _count == 0)
                return;
            var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var remIdx = 0;
            var bestDistSq = float.MaxValue;
            for (var i = 0; i < _count; i++)
            {
                var dSq = Vector2.DistanceSquared(_lines[i].OriginXZ, pos);
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    remIdx = i;
                }
            }
            var rem = _count - remIdx - 1;
            if (rem > 0) Array.Copy(_lines, remIdx + 1, _lines, remIdx, rem);
            _lines[--_count] = default;
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _lines[i].EndSec + 1.0f)
                {
                    var rem = _count - i - 1;
                    if (rem > 0) Array.Copy(_lines, i + 1, _lines, i, rem);
                    _lines[--_count] = default;
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0)
                return;
            var firstEnd = float.MaxValue;
            for (var i = 0; i < _count; i++)
            {
                if (_lines[i].EndSec < firstEnd)
                    firstEnd = _lines[i].EndSec;
            }
            for (var i = 0; i < _count; i++)
            {
                ref readonly var l = ref _lines[i];
                // 44591 grabs players ~0.8s before 44818 finishes; protect the full sweep window and prioritize above donuts.
                var startSec = MathF.Max(world.NowSec, l.EndSec - 1.5f);
                var spec = HazardSpec.Rect(
                    l.OriginXZ, l.FacingRad, 36f, 5f, startSec, l.EndSec,
                    id: AidInvitation ^ (uint)(i + 1), dangerWeight: 5.0f, actionId: AidInvitation);
                if (MathF.Abs(l.EndSec - firstEnd) <= 0.35f)
                    sink.SubmitHazard(in spec);
                else
                    sink.SubmitFutureHazard(in spec);
            }
        }

        internal bool TryFindBlockingLine(
            Vector2 safeCenterXZ,
            float safeRadiusYalms,
            float donutEndSec,
            float nowSec,
            out Vector2 lineOriginXZ,
            out float lineFacingRad,
            out float lineEndSec)
        {
            var maxPerp = 5.0f + safeRadiusYalms - 0.5f;
            var bestEnd = float.MaxValue;
            var found = false;
            lineOriginXZ = default;
            lineFacingRad = 0f;
            lineEndSec = 0f;

            for (var i = 0; i < _count; i++)
            {
                ref readonly var l = ref _lines[i];
                if (l.EndSec <= nowSec + 0.1f || l.EndSec >= donutEndSec)
                    continue;
                var fwd = MechanicsMath.DirectionFromFacing(l.FacingRad);
                var rel = safeCenterXZ - l.OriginXZ;
                var along = Vector2.Dot(rel, fwd);
                if (along < -1f || along > 37f)
                    continue;
                var perpDist = MathF.Abs((rel.X * -fwd.Y) + (rel.Y * fwd.X));
                if (perpDist >= maxPerp)
                    continue;
                if (l.EndSec < bestEnd)
                {
                    bestEnd = l.EndSec;
                    lineOriginXZ = l.OriginXZ;
                    lineFacingRad = l.FacingRad;
                    lineEndSec = l.EndSec;
                    found = true;
                }
            }

            return found;
        }
    }

    /// <summary>
    /// Tracks MassMacabre initial and MapEffect towers (44595 / 44819) with MagicVulnerabilityUp (2941) exclusions.
    /// </summary>
    private sealed class MassMacabreComponent : EncounterComponent
    {
        private const int MaxTowers = 12;

        private struct TowerEntry
        {
            public ulong Key;
            public Vector2 PosXZ;
            public int MinSoakers;
            public float EndSec;
        }

        private readonly TowerEntry[] _towers = new TowerEntry[MaxTowers];
        private int _count;
        private int _numAdded;
        private bool _centerPhaseEnded;
        private ushort _resolvedTowerBits;
        private float _waveExpireSec;
        private PartyBitMask _forbidden;
        private readonly ulong[] _forbiddenIds = new ulong[8];
        private int _forbiddenIdCount;

        public MassMacabreComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_towers, 0, _count);
            _count = 0;
            _numAdded = 0;
            _centerPhaseEnded = false;
            _resolvedTowerBits = 0;
            _waveExpireSec = 0f;
            _forbidden = PartyBitMask.Empty;
            _forbiddenIdCount = 0;
        }

        internal bool ShouldHoldCenterForFirstTowers(in EncounterWorldView world)
        {
            if (_centerPhaseEnded || !HasCenterTowerInList())
                return false;

            var selfSlot = world.PlayerSlot;
            if (selfSlot >= 0 && _forbidden.Has(selfSlot))
                return false;
            var selfId = world.Player.EntityId;
            for (var i = 0; i < _forbiddenIdCount; i++)
            {
                if (_forbiddenIds[i] == selfId)
                    return false;
            }
            return true;
        }

        private bool HasCenterTowerInList()
        {
            for (var i = 0; i < _count; i++)
            {
                if (_towers[i].Key is 0x1Cul or 0x21ul)
                    return true;
            }
            return false;
        }

        private void EndCenterPhaseAndClear()
        {
            _centerPhaseEnded = true;
            _resolvedTowerBits |= 1 << (0x1C - 0x1A);
            _resolvedTowerBits |= 1 << (0x21 - 0x1A);
            for (var i = _count - 1; i >= 0; i--)
            {
                if (_towers[i].Key is 0x1Cul or 0x21ul)
                    RemoveAt(i);
            }
        }

        private void MarkTowerResolved(ulong key)
        {
            if (key is >= 0x1Aul and <= 0x23ul)
                _resolvedTowerBits |= (ushort)(1 << (int)(key - 0x1Aul));
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidMassMacabre);
            sink.RegisterOwnedActionId(AidMacabreMark);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidMassMacabre)
            {
                Array.Clear(_towers, 0, _count);
                _count = 0;
                _numAdded = 0;
                _centerPhaseEnded = false;
                _resolvedTowerBits = 0;
                _waveExpireSec = 0f;
                AddTowerIfMissing(0x1Cul, new Vector2(100f, 94f), 4, nowSec + 8.5f);
                AddTowerIfMissing(0x21ul, new Vector2(100f, 106f), 4, nowSec + 8.5f);
            }
            else if (cast.ActionId is AidMementoMori1 or AidMementoMori2 && !_centerPhaseEnded)
            {
                var castEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
                var anchorEnd = castEnd - 2.3f;
                for (var i = 0; i < _count; i++)
                {
                    if (_towers[i].Key is 0x1Cul or 0x21ul && _towers[i].EndSec > anchorEnd)
                        _towers[i].EndSec = anchorEnd;
                }
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidMementoMori1 or AidMementoMori2)
                EndCenterPhaseAndClear();
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            if (mapEffect.Index == 0x18 && mapEffect.State == 0x00020001u)
            {
                EndCenterPhaseAndClear();
                return;
            }

            if (mapEffect.State == 0x00020001u)
            {
                Vector2 pos = default;
                int minSoakers = 0;
                switch (mapEffect.Index)
                {
                    case 0x1A: pos = new Vector2(91f, 88f); minSoakers = 3; break;
                    case 0x1B: pos = new Vector2(109f, 88f); minSoakers = 3; break;
                    case 0x1C: pos = new Vector2(100f, 94f); minSoakers = 4; break;
                    case 0x1D: pos = new Vector2(85f, 97f); minSoakers = 2; break;
                    case 0x1E: pos = new Vector2(115f, 97f); minSoakers = 2; break;
                    case 0x1F: pos = new Vector2(85f, 103f); minSoakers = 2; break;
                    case 0x20: pos = new Vector2(115f, 103f); minSoakers = 2; break;
                    case 0x21: pos = new Vector2(100f, 106f); minSoakers = 4; break;
                    case 0x22: pos = new Vector2(91f, 112f); minSoakers = 3; break;
                    case 0x23: pos = new Vector2(109f, 112f); minSoakers = 3; break;
                }
                if (minSoakers > 0)
                {
                    ulong key = mapEffect.Index;
                    if (key is 0x1Cul or 0x21ul && _centerPhaseEnded)
                        return;
                    if ((_resolvedTowerBits & (1 << (mapEffect.Index - 0x1A))) != 0)
                        return;
                    if (_waveExpireSec <= 0f)
                        _waveExpireSec = mapEffect.ObservedAtSec + 23f;
                    _numAdded++;
                    AddTowerIfMissing(key, pos, minSoakers, _waveExpireSec);
                }
            }
            else if (mapEffect.State is 0x00080004u or 0x08000400u)
            {
                ulong key = mapEffect.Index;
                MarkTowerResolved(key);
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_towers[i].Key == key)
                    {
                        RemoveAt(i);
                        return;
                    }
                }
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidMacabreMark)
                return;

            var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            for (var i = _count - 1; i >= 0; i--)
            {
                if (Vector2.DistanceSquared(_towers[i].PosXZ, pos) <= 1f)
                {
                    MarkTowerResolved(_towers[i].Key);
                    RemoveAt(i);
                    return;
                }
            }
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId != SidMagicVulnerabilityUp)
                return;
            if (actor.PartySlot >= 0)
                _forbidden = _forbidden.With(actor.PartySlot);
            if (actor.EntityId != 0UL)
            {
                for (var i = 0; i < _forbiddenIdCount; i++)
                {
                    if (_forbiddenIds[i] == actor.EntityId)
                        return;
                }
                if (_forbiddenIdCount < _forbiddenIds.Length)
                    _forbiddenIds[_forbiddenIdCount++] = actor.EntityId;
            }
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId != SidMagicVulnerabilityUp)
                return;
            if (actor.PartySlot >= 0)
                _forbidden = _forbidden.Without(actor.PartySlot);
            if (actor.EntityId != 0UL)
            {
                for (var i = _forbiddenIdCount - 1; i >= 0; i--)
                {
                    if (_forbiddenIds[i] == actor.EntityId)
                    {
                        var rem = _forbiddenIdCount - i - 1;
                        if (rem > 0) Array.Copy(_forbiddenIds, i + 1, _forbiddenIds, i, rem);
                        _forbiddenIds[--_forbiddenIdCount] = 0UL;
                        break;
                    }
                }
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _towers[i].EndSec + 1.5f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0)
                return;

            var forbidden = _forbidden;
            for (var i = 0; i < _forbiddenIdCount; i++)
            {
                if (world.TryFindPartySlot(_forbiddenIds[i], out var s) && (uint)s < 8u)
                    forbidden = forbidden.With(s);
            }
            var selfSlot = world.PlayerSlot;
            var selfForbidden = selfSlot >= 0 && forbidden.Has(selfSlot);
            var isSplitArena = Module.CurrentBounds.Shape == ArenaShape.CustomDiff;
            var playerOnWest = world.Player.PosXZ.X < ArenaCenterXZ.X;

            // Stage 1: soak the two center 4-man towers (0x1C north, 0x21 south) before MementoMori splits the arena;
            // mixing all 10 towers into an 8-slot buffer dropped 2 towers and caused cross-arena ping-pong.
            var hasCenterTower = !_centerPhaseEnded && !isSplitArena && HasCenterTowerInList();

            // Stage 2 (unsplit arena): prefer towers on our LP side if any remain to prevent unnecessary cross-arena swings.
            var selfPosBit = world.Player.PartyPosition != PartyPosition.None
                ? world.Player.PartyPosition.ToMask()
                : PartyPositionMask.None;
            var hasSelfLpSide = !isSplitArena && !hasCenterTower && selfPosBit != PartyPositionMask.None;
            var selfLpWest = (Group1Mask & selfPosBit) != PartyPositionMask.None;
            var filterByLpSide = false;
            if (hasSelfLpSide)
            {
                for (var i = 0; i < _count; i++)
                {
                    var isWest = _towers[i].PosXZ.X < ArenaCenterXZ.X;
                    if (isWest == selfLpWest)
                    {
                        filterByLpSide = true;
                        break;
                    }
                }
            }

            Span<int> orderedIdx = stackalloc int[MaxTowers];
            var activeCount = Math.Min(_count, MaxTowers);
            for (var i = 0; i < activeCount; i++)
                orderedIdx[i] = i;
            for (var i = 1; i < activeCount; i++)
            {
                var keyIdx = orderedIdx[i];
                var keyVal = _towers[keyIdx].Key;
                var j = i - 1;
                while (j >= 0 && _towers[orderedIdx[j]].Key > keyVal)
                {
                    orderedIdx[j + 1] = orderedIdx[j];
                    j--;
                }
                orderedIdx[j + 1] = keyIdx;
            }

            var slots = default(SlotCandidateBuffer8);
            byte slotCount = 0;
            var earliest = float.MaxValue;

            var allowedMask = PartyBitMask.All8 & ~forbidden;
            if (isSplitArena)
            {
                var sideMask = PartyBitMask.Empty;
                for (var i = 0; i < world.Party.Length; i++)
                {
                    ref readonly var m = ref world.Party[i];
                    var slot = m.PartySlot >= 0 ? m.PartySlot : i;
                    if ((uint)slot >= 8u || m.IsDead || IsOnPrisonIsland(m.PositionYalms))
                        continue;
                    var memberOnWest = m.PosXZ.X < ArenaCenterXZ.X;
                    if (memberOnWest == playerOnWest)
                        sideMask = sideMask.With(slot);
                }
                if (!sideMask.IsEmpty)
                    allowedMask &= sideMask;
            }

            var strategy = Module.ActiveStrategy;
            var mmPriority = strategy.GetOption("mass_macabre.priority", "h1_mt_first");
            var useLpSplit = string.Equals(mmPriority, "lp_split", StringComparison.OrdinalIgnoreCase);
            var tankFirst = string.Equals(mmPriority, "tank_first", StringComparison.OrdinalIgnoreCase);
            var roleOrder = strategy.RolePriorityOrder;

            var allSingleSoakers = true;
            for (var k = 0; k < activeCount; k++)
            {
                ref readonly var t = ref _towers[orderedIdx[k]];
                if (t.EndSec < earliest)
                    earliest = t.EndSec;
                if (selfForbidden)
                {
                    sink.SubmitHazard(HazardSpec.Circle(
                        t.PosXZ, 3f, world.NowSec, t.EndSec, id: AidMacabreMark ^ (uint)(k + 1), dangerWeight: 4f, actionId: AidMacabreMark));
                }
                if (hasCenterTower && t.Key is not (0x1Cul or 0x21ul))
                    continue;
                if ((_centerPhaseEnded || isSplitArena) && t.Key is 0x1Cul or 0x21ul)
                    continue;
                if (isSplitArena && (playerOnWest ? t.PosXZ.X >= ArenaCenterXZ.X : t.PosXZ.X < ArenaCenterXZ.X))
                    continue;
                if (filterByLpSide && ((t.PosXZ.X < ArenaCenterXZ.X) != selfLpWest))
                    continue;
                if (slotCount < 8)
                {
                    var minS = (byte)Math.Clamp(t.MinSoakers, 1, 8);
                    if (minS > 1)
                        allSingleSoakers = false;

                    var allowedPos = PartyPositionMask.All;
                    if (useLpSplit && !isSplitArena)
                    {
                        if (t.PosXZ.X < ArenaCenterXZ.X - 0.5f)
                            allowedPos = Group1Mask;
                        else if (t.PosXZ.X > ArenaCenterXZ.X + 0.5f)
                            allowedPos = Group2Mask;
                        else
                            allowedPos = t.PosXZ.Y < ArenaCenterXZ.Y ? Group1Mask : Group2Mask;
                    }

                    var prefPos = PartyPosition.None;
                    if (tankFirst && t.MinSoakers >= 4)
                        prefPos = t.PosXZ.Y < ArenaCenterXZ.Y ? PartyPosition.MT : PartyPosition.ST;
                    else if (slotCount < roleOrder.Length)
                        prefPos = roleOrder[slotCount];

                    slots[slotCount] = new SlotCandidateSpec
                    {
                        SlotIndex = slotCount,
                        AnchorXZ = t.PosXZ,
                        CoreRadiusYalms = 3f,
                        PreferredPosition = prefPos,
                        AllowedPositions = allowedPos,
                        ForbiddenPartyMask = forbidden,
                        IsVitalSlot = true,
                        MinSoakers = minS,
                        MaxSoakers = minS
                    };
                    slotCount++;
                }
            }

            if (slotCount > 0)
            {
                sink.SubmitSlotAssignment(new SlotAssignmentSpec
                {
                    RuleId = AidMassMacabre,
                    StageIndex = 0,
                    Mode = SlotAssignmentMode.PriorityQueue,
                    SlotCount = slotCount,
                    Slots = slots,
                    ResolveAtSec = earliest,
                    AllowedPartyMask = allowedMask,
                    IsSingleSoakerTowerSet = allSingleSoakers
                });
            }
        }

        private void AddTowerIfMissing(ulong key, Vector2 pos, int minSoakers, float endSec)
        {
            for (var i = 0; i < _count; i++)
            {
                if (_towers[i].Key == key)
                    return;
            }
            if (_count < MaxTowers)
            {
                _towers[_count++] = new TowerEntry
                {
                    Key = key,
                    PosXZ = pos,
                    MinSoakers = minSoakers,
                    EndSec = endSec
                };
            }
        }

        private void RemoveAt(int index)
        {
            var rem = _count - index - 1;
            if (rem > 0) Array.Copy(_towers, index + 1, _towers, index, rem);
            _towers[--_count] = default;
        }
    }

    /// <summary>
    /// Tracks Prison rooms, Doom status (4683), MapEffect teleporters (indices 0..7),
    /// PrisonAdds priority, and LimitBreakAdds tank priority on BeckoningHands.
    /// </summary>
    private sealed class PrisonsAndAddsComponent : EncounterComponent
    {
        private static readonly Vector2[] PrisonPositions =
        [
            new(100f, -100f),
            new(300f, -100f),
            new(300f, 100f),
            new(300f, 300f),
            new(100f, 300f),
            new(-100f, 300f),
            new(-100f, 100f),
            new(-100f, -100f)
        ];

        private PartyBitMask _doomed;
        private int _numDooms;
        private byte _activeTeleportersMask;

        public PrisonsAndAddsComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _doomed = PartyBitMask.Empty;
            _numDooms = 0;
            _activeTeleportersMask = 0;
            Module.ClearArenaModifier(ModIdPrisonIsland);
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedHeadmarkerId(IconMutedStruggle);
            sink.RegisterOwnedHeadmarkerId(IconPrisonTank);
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            if (mapEffect.Index <= 7)
            {
                var bit = (byte)(1 << mapEffect.Index);
                if (mapEffect.State == 0x00020001u)
                    _activeTeleportersMask |= bit;
                else if (mapEffect.State == 0x00080004u)
                    _activeTeleportersMask &= (byte)~bit;
            }
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidDoom)
            {
                if (actor.PartySlot >= 0)
                    _doomed = _doomed.With(actor.PartySlot);
                _numDooms++;
            }
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidDoom && actor.PartySlot >= 0)
                _doomed = _doomed.Without(actor.PartySlot);
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_numDooms > 0 && !_doomed.IsEmpty)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.HealCheck,
                    TargetPartyMask = _doomed,
                    ActionOrStatusId = SidDoom,
                    TriggerAtSec = world.NowSec + 5f,
                    Severity = 5,
                    HintCode = "prison_doom"
                });
            }

            if (IsOnPrisonIsland(world.Player.PositionYalms))
            {
                var playerPos = world.Player.PosXZ;
                var reqY = world.Player.PositionYalms.Y < PrisonPlayerYBelowThreshold
                    ? PrisonPlayerYBelowThreshold
                    : float.NaN;
                for (var i = 0; i < 8; i++)
                {
                    var pos = PrisonPositions[i];
                    if (!InSquare(playerPos, pos, 50f))
                        continue;

                    var island0Bounds = ArenaBoundsSpec.Circle(pos, 9.5f);
                    var island1Bounds = ArenaBoundsSpec.Circle(pos + new Vector2(-5f, -21f), 4.5f);
                    var island2Bounds = ArenaBoundsSpec.Circle(pos + new Vector2(14f, -14f), 4.5f);
                    var island3Bounds = ArenaBoundsSpec.Circle(pos + new Vector2(20f, 0f), 3.25f);

                    // Bounded prison island bounds are maintained by Ex73ArenaRuleTransformer (modifier 30, prio 50).
                    var activeBounds = island0Bounds;
                    var bestDist = MathF.Max(0f, Vector2.Distance(playerPos, island0Bounds.CenterXZ) - island0Bounds.HalfWidthOrRadius);
                    var d1 = MathF.Max(0f, Vector2.Distance(playerPos, island1Bounds.CenterXZ) - island1Bounds.HalfWidthOrRadius);
                    if (d1 < bestDist) { bestDist = d1; activeBounds = island1Bounds; }
                    var d2 = MathF.Max(0f, Vector2.Distance(playerPos, island2Bounds.CenterXZ) - island2Bounds.HalfWidthOrRadius);
                    if (d2 < bestDist) { bestDist = d2; activeBounds = island2Bounds; }
                    var d3 = MathF.Max(0f, Vector2.Distance(playerPos, island3Bounds.CenterXZ) - island3Bounds.HalfWidthOrRadius);
                    if (d3 < bestDist) { activeBounds = island3Bounds; }
                    Module.SetArenaModifier(ModIdPrisonIsland, ModPrioPrisonIsland, ArenaModifierOp.ReplaceOuter, in activeBounds, reqY);

                    sink.SubmitPlatformIsland(new PlatformIslandSpec
                    {
                        IslandId = 0,
                        Bounds = island0Bounds,
                        ElevationY = world.Player.PositionYalms.Y,
                        IsWalkableNow = true
                    });
                    sink.SubmitPlatformIsland(new PlatformIslandSpec
                    {
                        IslandId = 1,
                        Bounds = island1Bounds,
                        ElevationY = world.Player.PositionYalms.Y,
                        IsWalkableNow = true
                    });
                    sink.SubmitPlatformIsland(new PlatformIslandSpec
                    {
                        IslandId = 2,
                        Bounds = island2Bounds,
                        ElevationY = world.Player.PositionYalms.Y,
                        IsWalkableNow = true
                    });
                    sink.SubmitPlatformIsland(new PlatformIslandSpec
                    {
                        IslandId = 3,
                        Bounds = island3Bounds,
                        ElevationY = world.Player.PositionYalms.Y,
                        IsWalkableNow = true
                    });

                    if ((_activeTeleportersMask & (1 << i)) != 0)
                    {
                        var idBase = 9000u + (uint)(i * 10);
                        sink.SubmitAffordance(new AffordanceSpec
                        {
                            Id = idBase,
                            TriggerKind = AffordanceTriggerKind.WalkInZone,
                            LaunchMode = AffordanceLaunchMode.FixedLanding,
                            FromIslandId = 0,
                            ToIslandId = 1,
                            TriggerXZ = pos + new Vector2(0f, -7.4f),
                            TriggerRadiusYalms = 2f,
                            LandingXZ = pos + new Vector2(-6f, -18f),
                            IsPortal = true
                        });
                        sink.SubmitAffordance(new AffordanceSpec
                        {
                            Id = idBase + 1u,
                            TriggerKind = AffordanceTriggerKind.WalkInZone,
                            LaunchMode = AffordanceLaunchMode.FixedLanding,
                            FromIslandId = 1,
                            ToIslandId = 2,
                            TriggerXZ = pos + new Vector2(-2.5f, -20f),
                            TriggerRadiusYalms = 2f,
                            LandingXZ = pos + new Vector2(10f, -15f),
                            IsPortal = true
                        });
                        sink.SubmitAffordance(new AffordanceSpec
                        {
                            Id = idBase + 2u,
                            TriggerKind = AffordanceTriggerKind.WalkInZone,
                            LaunchMode = AffordanceLaunchMode.FixedLanding,
                            FromIslandId = 2,
                            ToIslandId = 3,
                            TriggerXZ = pos + new Vector2(15f, -11.5f),
                            TriggerRadiusYalms = 2f,
                            LandingXZ = pos + new Vector2(19f, -2f),
                            IsPortal = true
                        });
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.PointAnchor,
                            TargetXZ = pos + new Vector2(20f, 0f),
                            RadiusYalms = 1f,
                            TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                            Weight = 9f,
                            StartSec = world.NowSec,
                            EndSec = world.NowSec + 10f,
                            IsMandatory = true,
                            RequiredIslandId = 3
                        });
                    }
                    break;
                }
            }
            else
            {
                Module.ClearArenaModifier(ModIdPrisonIsland);
            }

            var isTank = world.Player.Role == JobRole.Tank;
            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var actor = ref world.Actors[i];
                if (actor.IsDead || !actor.IsTargetable || !actor.IsHostile)
                    continue;
                switch (actor.DataId)
                {
                    case OidBeckoningHands:
                        sink.SubmitPriorityTarget(new PriorityTargetSpec
                        {
                            EntityId = actor.EntityId,
                            DataId = actor.DataId,
                            Kind = PriorityTargetKind.FocusAdd,
                            Priority = isTank ? 20 : 10,
                            ReasonCode = "beckoning_hands"
                        });
                        break;
                    case OidIcyHands2:
                        sink.SubmitPriorityTarget(new PriorityTargetSpec
                        {
                            EntityId = actor.EntityId,
                            DataId = actor.DataId,
                            Kind = PriorityTargetKind.FocusAdd,
                            Priority = 10,
                            ReasonCode = "focus_add"
                        });
                        break;
                    case OidIcyHands3:
                    case OidIcyHands5:
                    case OidIcyHands6:
                        sink.SubmitPriorityTarget(new PriorityTargetSpec
                        {
                            EntityId = actor.EntityId,
                            DataId = actor.DataId,
                            Kind = PriorityTargetKind.FocusAdd,
                            Priority = 10,
                            ReasonCode = "prison_add"
                        });
                        break;
                }
            }
        }
    }
}

/// <summary>
/// Stateless ECS rule transformer for Ex73 prison island arena modifiers (SSEC006 compliant: zero fields).
/// </summary>
public sealed class Ex73ArenaRuleTransformer : IDutyRuleTransformer
{
    public void Transform(ReadOnlySpan<MechEvent> events, MechWorld world, DutyEcsBlueprint blueprint)
    {
        if (!Ex73EncounterScript.IsOnPrisonIslandForArena(world.PlayerPos))
        {
            var existingIdx = world.ArenaModifiers.FindByModifierId(Ex73EncounterScript.ModIdPrisonIsland);
            if (existingIdx >= 0)
                world.MarkDestroyBySlot(world.ArenaModifiers.DenseToSlot[existingIdx]);
            return;
        }

        var playerPos = new Vector2(world.PlayerPos.X, world.PlayerPos.Z);
        var reqY = world.PlayerPos.Y < Ex73EncounterScript.PrisonPlayerYBelowThreshold
            ? Ex73EncounterScript.PrisonPlayerYBelowThreshold
            : float.NaN;
        for (var i = 0; i < 8; i++)
        {
            var pos = GetPrisonPosition(i);
            if (!Ex73EncounterScript.InSquare(playerPos, pos, 50f))
                continue;

            var island0Bounds = ArenaBoundsSpec.Circle(pos, 9.5f);
            var island1Bounds = ArenaBoundsSpec.Circle(pos + new Vector2(-5f, -21f), 4.5f);
            var island2Bounds = ArenaBoundsSpec.Circle(pos + new Vector2(14f, -14f), 4.5f);
            var island3Bounds = ArenaBoundsSpec.Circle(pos + new Vector2(20f, 0f), 3.25f);

            var activeBounds = island0Bounds;
            var bestDist = MathF.Max(0f, Vector2.Distance(playerPos, island0Bounds.CenterXZ) - island0Bounds.HalfWidthOrRadius);
            var d1 = MathF.Max(0f, Vector2.Distance(playerPos, island1Bounds.CenterXZ) - island1Bounds.HalfWidthOrRadius);
            if (d1 < bestDist) { bestDist = d1; activeBounds = island1Bounds; }
            var d2 = MathF.Max(0f, Vector2.Distance(playerPos, island2Bounds.CenterXZ) - island2Bounds.HalfWidthOrRadius);
            if (d2 < bestDist) { bestDist = d2; activeBounds = island2Bounds; }
            var d3 = MathF.Max(0f, Vector2.Distance(playerPos, island3Bounds.CenterXZ) - island3Bounds.HalfWidthOrRadius);
            if (d3 < bestDist) { activeBounds = island3Bounds; }

            TriggerRuleSystem.UpsertArenaModifier(
                world,
                Ex73EncounterScript.ModIdPrisonIsland,
                Ex73EncounterScript.ModPrioPrisonIsland,
                ArenaModifierOp.ReplaceOuter,
                in activeBounds,
                reqY);
            return;
        }
    }

    private static Vector2 GetPrisonPosition(int index) => index switch
    {
        0 => new Vector2(100f, -100f),
        1 => new Vector2(300f, -100f),
        2 => new Vector2(300f, 100f),
        3 => new Vector2(300f, 300f),
        4 => new Vector2(100f, 300f),
        5 => new Vector2(-100f, 300f),
        6 => new Vector2(-100f, 100f),
        _ => new Vector2(-100f, -100f)
    };
}
