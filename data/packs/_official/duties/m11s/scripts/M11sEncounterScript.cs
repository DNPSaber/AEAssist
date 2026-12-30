using System;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.M11s;

/// <summary>
/// Encounter script for M11S The Tyrant (CFC 1073, Territory 1325).
/// Translated faithfully from BossModReborn Dawntrail/Savage/M11STheTyrant
/// with zero-allocation hot paths and persistent component pooling.
/// </summary>
public sealed class M11sEncounterScript : EcsEncounterModule
{
    public const string Key = "m11s";
    public const uint MapTerritoryId = 1325u;

    private const ushort TagArenaInitial = 10;
    private const ushort TagArenaSplit = 11;
    private const ushort TagArenaEast = 12;
    private const ushort TagArenaWest = 13;

    internal const ushort ModIdSplitArena = 10;
    internal const short ModPrioSplitArena = 20;
    internal const ushort ModIdEastOnlyArena = 20;
    internal const short ModPrioEastOnlyArena = 30;
    internal const ushort ModIdWestOnlyArena = 30;
    internal const short ModPrioWestOnlyArena = 40;

    public static readonly Vector2 ArenaCenter = new(100f, 100f);
    public static readonly Vector2 WestArenaCenter = new(85f, 100f);
    public static readonly Vector2 EastArenaCenter = new(115f, 100f);

    public static readonly ArenaBoundsSpec InitialArena = ArenaBoundsSpec.Rect(ArenaCenter, 20f, 20f);
    public static readonly ArenaBoundsSpec SplitArena = ArenaBoundsSpec.CustomDiff(ArenaCenter, 25f, 20f, ArenaCenter, 5f, 20f);
    public static readonly ArenaBoundsSpec WestOnlyArena = ArenaBoundsSpec.Rect(WestArenaCenter, 10f, 20f);
    public static readonly ArenaBoundsSpec EastOnlyArena = ArenaBoundsSpec.Rect(EastArenaCenter, 10f, 20f);

    private const float DegToRad = MathF.PI / 180f;
    private const uint DirectorArenaUpdateId = 0x8000000Du;

    // Object IDs (M11STheTyrantEnums.OID)
    private const uint OidComet = 0x4AEDu;
    private const uint OidMaelstrom = 0x4AEFu;
    private const uint OidAtomicImpactVoidZones = 0x1EBF24u;

    // Action IDs (M11STheTyrantEnums.AID)
    private const uint AidCrownOfArcadia = 46086u;

    private const uint AidRawSteelTrophyScythe = 46115u;
    private const uint AidRawSteelTankCones = 46095u;
    private const uint AidRawSteelHeavyHitter = 46096u;
    private const uint AidRawSteelTrophyAxe = 46114u;
    private const uint AidRawSteelTankStack = 46091u;
    private const uint AidRawSteelImpact = 46092u;

    private const uint AidTrophyWeapons = 46102u;
    private const uint AidAssaultEvolved = 46103u;
    private const uint AidAssaultEvolvedScytheDash = 46404u;
    private const uint AidAssaultEvolvedSweepingVictory = 46108u;
    private const uint AidAssaultEvolvedScytheDonut = 46105u;
    private const uint AidAssaultEvolvedAxeDash = 46403u;
    private const uint AidAssaultEvolvedHeavyWeight = 46107u;
    private const uint AidAssaultEvolvedAxeAoe = 46104u;
    private const uint AidAssaultEvolvedSwordDash = 46405u;
    private const uint AidAssaultEvolvedSharpTaste = 46109u;
    private const uint AidAssaultEvolvedSwordCross = 46106u;

    private const uint AidCometite = 46099u;
    private const uint AidComet = 46100u;
    private const uint AidCrushingComet = 46101u;

    private const uint AidDanceOfDominationTrophy = 47035u;
    private const uint AidDanceOfDomination1 = 46111u;
    private const uint AidEyeOfTheHurricane = 46116u;
    private const uint AidExplosion1 = 46112u;
    private const uint AidExplosion2 = 47036u;

    private const uint AidCharybdistopia = 46117u;
    private const uint AidUltimateTrophyWeapons = 47085u;
    private const uint AidAssaultApex = 47086u;
    private const uint AidPowerfulGust = 46119u;
    private const uint AidImmortalReign = 46120u;

    private const uint AidOneAndOnly = 46121u;
    private const uint AidOneAndOnly1 = 46122u;

    private const uint AidGreatWallOfFire = 46123u;
    private const uint AidGreatWallOfFire1 = 46124u;
    private const uint AidGreatWallOfFire2 = 46125u;
    private const uint AidGreatWallOfFireExplosion = 46126u;

    private const uint AidOrbitalOmenLines = 46131u;
    private const uint AidFireAndFuryFront = 46129u;
    private const uint AidFireAndFuryBack = 46128u;

    private const uint AidFearsomeFireball = 46137u;
    private const uint AidFearsomeFireball1 = 46138u;
    private const uint AidCosmicKiss = 46133u;
    private const uint AidForegoneFatality = 46134u;
    private const uint AidCometExplosion = 46136u;

    private const uint AidTripleTyrannhilation2 = 46140u;
    private const uint AidShockwave = 46141u;
    private const uint AidCometDestroyed = 46142u;
    private const uint AidTripleTyrannhilationEnd = 46176u;

    private const uint AidFlatliner = 46143u;
    private const uint AidFlatliner1 = 47760u;

    private const uint AidMajesticMeteor = 46144u;
    private const uint AidExplosionTower = 46148u;
    private const uint AidMajesticMeteorBaits = 46145u;
    private const uint AidFireBreath = 46150u;
    private const uint AidFireBreath1 = 46151u;
    private const uint AidMajesticMeteorain = 46146u;
    private const uint AidMajesticMeteowrathFirst = 46147u;

    private const uint AidMassiveMeteor = 46152u;
    private const uint AidMassiveMeteorHit = 46153u;

    private const uint AidArcadionAvalanchePick1 = 46154u;
    private const uint AidArcadionAvalancheSmash1 = 46155u;
    private const uint AidArcadionAvalanchePick2 = 46156u;
    private const uint AidArcadionAvalancheSmash2 = 46157u;
    private const uint AidArcadionAvalanchePick3 = 46158u;
    private const uint AidArcadionAvalancheSmash3 = 46159u;
    private const uint AidArcadionAvalanchePick4 = 46160u;
    private const uint AidArcadionAvalancheSmash4 = 46161u;

    private const uint AidEclipticStampede = 46162u;
    private const uint AidMammothMeteor = 46163u;
    private const uint AidAtomicImpact = 46164u;
    private const uint AidMajesticMeteorStorm = 46165u;
    private const uint AidCosmicKissTower = 46166u;
    private const uint AidWeightyImpactTower = 46167u;
    private const uint AidMajesticMeteowrathSecond = 46169u;

    private const uint AidFourWayFireballStart = 46170u;
    private const uint AidFourWayFireballEnd = 46171u;
    private const uint AidTwoWayFireballStart = 47037u;
    private const uint AidTwoWayFireballEnd = 47038u;

    private const uint AidHeartbreakKickTower = 46173u;
    private const uint AidHeartbreakKickDamage = 46174u;
    private const uint AidHeartBreakKickEnd = 46175u;
    private const uint AidEnrageCast = 46178u;

    // Headmarker Icon IDs (M11STheTyrantEnums.IconID)
    private const uint IconCrushingComet = 161u;
    private const uint IconComet = 139u;
    private const uint IconCosmicKiss = 244u;
    private const uint IconFearsomeFireball = 525u;
    private const uint IconMassiveMeteor = 305u;
    private const uint IconAtomicImpact = 30u;

    // Tether IDs (M11STheTyrantEnums.TetherID)
    private const uint TetherComet = 356u;
    private const uint TetherShort = 57u;
    private const uint TetherLong = 249u;

    // ActionTimeline IDs (AssaultWeaponTimeline)
    private const ushort TimelineSword = 0x11D1;
    private const ushort TimelineAxe = 0x11D2;
    private const ushort TimelineScythe = 0x11D3;

    // MapEffect Portal State (MeteorainPortals)
    private const uint MapEffectPortalSpawn = 0x00200010u;

    // Shared static rule tables
    private static readonly uint[] ExplosionActionIds = [AidExplosion1, AidExplosion2];
    private static readonly uint[] OrbitalOmenActionIds = [AidOrbitalOmenLines];
    private static readonly uint[] FireAndFuryActionIds = [AidFireAndFuryFront, AidFireAndFuryBack];
    private static readonly uint[] GreatWallExplosionActionIds = [AidGreatWallOfFireExplosion];
    private static readonly uint[] CometObstacleIds = [OidComet];

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public M11sEncounterScript()
        : base(InitialArena)
    {
        RegisterComponents();
    }

    public override void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(InitialArena);

        b.SimpleAoe(AidCometite, HazardShape.Circle, 6f, origin: AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3f);
        b.SimpleAoe(AidMajesticMeteorStorm, HazardShape.Circle, 6f, origin: AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3f);
        b.SimpleAoe(AidMajesticMeteorBaits, HazardShape.Circle, 6f, origin: AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3f);
        b.SimpleAoe(AidMammothMeteor, HazardShape.Circle, 18f, origin: AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 6f, dangerWeight: 4f);
        b.SimpleAoe(AidCometExplosion, HazardShape.Circle, 8f, origin: AoeOriginSource.SourceActor, isCharge: false, defaultDurationSec: 3f, dangerWeight: 3f);
        b.SimpleAoe(AidFlatliner1, HazardShape.Rect, 30f, 5f, 30f, origin: AoeOriginSource.SourceActor, isCharge: false, defaultDurationSec: 6f, dangerWeight: 3f);

        b.DirectorUpdate(DirectorArenaUpdateId, 0x01u, TagArenaInitial);
        b.DirectorUpdate(DirectorArenaUpdateId, 0x02u, TagArenaSplit);
        b.DirectorUpdate(DirectorArenaUpdateId, 0x08u, TagArenaEast);
        b.DirectorUpdate(DirectorArenaUpdateId, 0x10u, TagArenaWest);

        b.On(MechEventKind.DirectorUpdate, TagArenaInitial)
            .ClearArenaModifier(ModIdSplitArena);
        b.On(MechEventKind.DirectorUpdate, TagArenaInitial)
            .ClearArenaModifier(ModIdEastOnlyArena);
        b.On(MechEventKind.DirectorUpdate, TagArenaInitial)
            .ClearArenaModifier(ModIdWestOnlyArena);

        b.On(MechEventKind.DirectorUpdate, TagArenaSplit)
            .ClearArenaModifier(ModIdEastOnlyArena);
        b.On(MechEventKind.DirectorUpdate, TagArenaSplit)
            .ClearArenaModifier(ModIdWestOnlyArena);
        b.On(MechEventKind.DirectorUpdate, TagArenaSplit)
            .SetArenaModifier(ModIdSplitArena, ModPrioSplitArena, ArenaModifierOp.ReplaceOuter, SplitArena);

        b.On(MechEventKind.DirectorUpdate, TagArenaEast)
            .ClearArenaModifier(ModIdSplitArena);
        b.On(MechEventKind.DirectorUpdate, TagArenaEast)
            .ClearArenaModifier(ModIdWestOnlyArena);
        b.On(MechEventKind.DirectorUpdate, TagArenaEast)
            .SetArenaModifier(ModIdEastOnlyArena, ModPrioEastOnlyArena, ArenaModifierOp.ReplaceOuter, EastOnlyArena);

        b.On(MechEventKind.DirectorUpdate, TagArenaWest)
            .ClearArenaModifier(ModIdSplitArena);
        b.On(MechEventKind.DirectorUpdate, TagArenaWest)
            .ClearArenaModifier(ModIdEastOnlyArena);
        b.On(MechEventKind.DirectorUpdate, TagArenaWest)
            .SetArenaModifier(ModIdWestOnlyArena, ModPrioWestOnlyArena, ArenaModifierOp.ReplaceOuter, WestOnlyArena);

        b.CombatHint(CombatHintKind.Raidwide, actionId: AidCrownOfArcadia, severity: 3, hintCode: "crown_of_arcadia");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidDanceOfDominationTrophy, severity: 4, hintCode: "dance_of_domination");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidDanceOfDomination1, severity: 3, hintCode: "dance_of_domination_hit");
        b.CombatHint(CombatHintKind.HealCheck, actionId: AidCharybdistopia, severity: 5, hintCode: "charybdistopia_1hp");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidUltimateTrophyWeapons, severity: 2, hintCode: "ultimate_trophy_weapons");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidOneAndOnly, severity: 4, hintCode: "one_and_only");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidOneAndOnly1, severity: 4, hintCode: "one_and_only_hit");
        b.CombatHint(CombatHintKind.TankBuster, actionId: AidGreatWallOfFire, severity: 4, hintCode: "great_wall_of_fire");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidEnrageCast, severity: 5, hintCode: "enrage");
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

    internal void ClearAllArenaModifiersSynced(ushort keepModifierId = 0)
    {
        if (keepModifierId != ModIdSplitArena) ClearArenaModifierSynced(ModIdSplitArena);
        if (keepModifierId != ModIdEastOnlyArena) ClearArenaModifierSynced(ModIdEastOnlyArena);
        if (keepModifierId != ModIdWestOnlyArena) ClearArenaModifierSynced(ModIdWestOnlyArena);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // 1. Dynamic arena bounds (Arena.cs)
        var arena = ActivatePersistentComponent(new ArenaChangesComponent(this));

        // 2. Raw Steel Trophy Axe & Scythe (RawSteel.cs)
        ActivatePersistentComponent(new RawSteelTrophyComponent(this));

        // 3. Assault Evolved & Assault Apex weapon timeline, predictor, mechanics & safe spots (AssaultEvolved.cs)
        ActivatePersistentComponent(new AssaultEvolvedWeaponsComponent(this));

        // 4. Maelstrom voidzones, baited cones & safe bait spots (SharedAOEs.cs)
        ActivatePersistentComponent(new MaelstromComponent(this));

        // 5. Multi-target icon stacks/spreads & Atomic Impact bait path (SharedAOEs.cs, Meteorain.cs)
        var iconStackSpread = ActivatePersistentComponent(new IconStackSpreadComponent(this));

        // 6. Atomic Impact voidzones (SharedAOEs.cs)
        ActivatePersistentComponent(new VoidzoneComponent(this, 5f, OidAtomicImpactVoidZones, despawnEventState: 7));

        // 7-8. Multi-rect AoEs: Dance of Domination Explosions & Orbital Omen (SharedAOEs.cs)
        ActivatePersistentComponent(new MultiRectAoeComponent(this, ExplosionActionIds, 60f, 5f, 0f, 12, 5.5f));
        ActivatePersistentComponent(new MultiRectAoeComponent(this, OrbitalOmenActionIds, 60f, 5f, 0f, 2, 6f));

        // 9. Fire and Fury front/back cones (SharedAOEs.cs)
        ActivatePersistentComponent(new MultiConeAoeComponent(this, FireAndFuryActionIds, 60f, 45f * DegToRad, 5f));

        // 10. Great Wall of Fire dual-tank line bait + aftershock lines (SharedAOEs.cs)
        ActivatePersistentComponent(new GreatWallOfFireComponent(this));
        ActivatePersistentComponent(new MultiRectAoeComponent(this, GreatWallExplosionActionIds, 60f, 3f, 0f, 4, 3f));

        // 11. Flatliner radial knockback (SharedAOEs.cs)
        ActivatePersistentComponent(new KnockbackComponent(this, AidFlatliner1, 15f, isRadial: true, ignoreImmunity: false));

        // 19. Arcadion Avalanche Pick & Smash halves (SharedAOEs.cs)
        var avalanche = ActivatePersistentComponent(new ArcadionAvalancheComponent(this));

        // 20. Fearsome Fireball line stack with comet obstacle protection (SharedAOEs.cs)
        ActivatePersistentComponent(new LineStackComponent(this, IconFearsomeFireball, AidFearsomeFireball1, 60f, 3f, 5f, protectObstacleDataIds: CometObstacleIds));

        // 21. Comet tankbuster tethers (Meteorain.cs)
        ActivatePersistentComponent(new CometTetherComponent(this));

        // 22. Meteorain comets & Triple Tyrannhilation LoS shelter (Meteorain.cs)
        ActivatePersistentComponent(new TripleTyrannhilationComponent(this));

        // 23. Stretch tethers 57 (short) & 249 (long) (Meteorain.cs)
        var tethers = ActivatePersistentComponent(new StretchTethersComponent(this, arena));

        // 24. Split-arena Fire Breath icon 244 bait (Meteorain.cs)
        var fireBreath = ActivatePersistentComponent(new PhaseGatedFireBreathComponent(this));

        // 25. Meteorain portals & safe spot hints (Meteorain.cs)
        var portals = ActivatePersistentComponent(new MeteorainPortalsComponent(this, tethers, fireBreath));

        // 26. Explosion towers + 20y knockback + safe edge hints (Meteorain.cs)
        ActivatePersistentComponent(new ExplosionTowersComponent(this, avalanche, portals, tethers, fireBreath, arena));

        // 27. Final phase towers: Cosmic Kiss (tank), Weighty Impact (non-tank), Heartbreak Kick (8-man) (Meteorain.cs)
        ActivatePersistentComponent(new FinalTowersComponent(this, iconStackSpread));

        // 28. Two-way & Four-way fireball line stacks (Meteorain.cs)
        ActivatePersistentComponent(new FireballLinesComponent(this, tethers));
    }

    private sealed class ArenaChangesComponent : EncounterComponent
    {
        private readonly M11sEncounterScript _script;

        public uint CurrentMode { get; private set; } = 0x01u;

        public ArenaChangesComponent(M11sEncounterScript module) : base(module)
        {
            _script = module;
        }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidFlatliner);
        }

        public override void Reset()
        {
            CurrentMode = 0x01u;
            _script.ClearAllArenaModifiersSynced();
        }

        public override void OnDirectorUpdate(in DirectorUpdateEvent directorUpdate)
        {
            if (directorUpdate.UpdateId != DirectorArenaUpdateId || directorUpdate.Param1 > 0x10u)
                return;

            switch (directorUpdate.Param1)
            {
                case 0x01u:
                    CurrentMode = 0x01u;
                    _script.ClearAllArenaModifiersSynced();
                    break;
                case 0x02u:
                    CurrentMode = 0x02u;
                    _script.ClearAllArenaModifiersSynced(ModIdSplitArena);
                    _script.SetArenaModifierSynced(ModIdSplitArena, ModPrioSplitArena, ArenaModifierOp.ReplaceOuter, in SplitArena);
                    break;
                case 0x08u:
                    CurrentMode = 0x08u;
                    _script.ClearAllArenaModifiersSynced(ModIdEastOnlyArena);
                    _script.SetArenaModifierSynced(ModIdEastOnlyArena, ModPrioEastOnlyArena, ArenaModifierOp.ReplaceOuter, in EastOnlyArena);
                    break;
                case 0x10u:
                    CurrentMode = 0x10u;
                    _script.ClearAllArenaModifiersSynced(ModIdWestOnlyArena);
                    _script.SetArenaModifierSynced(ModIdWestOnlyArena, ModPrioWestOnlyArena, ArenaModifierOp.ReplaceOuter, in WestOnlyArena);
                    break;
            }
        }
    }

    private sealed class RawSteelTrophyComponent : EncounterComponent
    {
        private enum TrophyMode : byte { None = 0, Axe = 1, Scythe = 2 }

        private TrophyMode _mode;
        private ulong _casterId;
        private Vector2 _casterPos;
        private float _startSec;
        private float _endSec;
        private float _impactEndSec;
        private ulong _tankStackTarget;
        private ulong _healerStackTarget;
        private readonly ulong[] _spreadTargets = new ulong[8];
        private int _spreadCount;
        private readonly ulong[] _tankConeTargets = new ulong[2];
        private int _tankConeCount;

        public RawSteelTrophyComponent(EncounterModule module) : base(module) { }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        private bool _tankStackDone;
        private int _impactHits;
        private int _tankConeHits;
        private bool _heavyHitterDone;

        public override void Reset()
        {
            _mode = TrophyMode.None;
            _casterId = 0UL;
            _impactEndSec = 0f;
            _tankStackTarget = 0UL;
            _healerStackTarget = 0UL;
            _spreadCount = 0;
            _tankConeCount = 0;
            _tankStackDone = false;
            _impactHits = 0;
            _tankConeHits = 0;
            _heavyHitterDone = false;
            Array.Clear(_spreadTargets, 0, _spreadTargets.Length);
            Array.Clear(_tankConeTargets, 0, _tankConeTargets.Length);
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidRawSteelTrophyAxe);
            sink.RegisterOwnedActionId(AidRawSteelTankStack);
            sink.RegisterOwnedActionId(AidRawSteelImpact);
            sink.RegisterOwnedActionId(AidRawSteelTrophyScythe);
            sink.RegisterOwnedActionId(AidRawSteelTankCones);
            sink.RegisterOwnedActionId(AidRawSteelHeavyHitter);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidRawSteelTrophyAxe)
            {
                Reset();
                _mode = TrophyMode.Axe;
                _casterId = caster.EntityId;
                _casterPos = caster.PosXZ;
                _startSec = nowSec;
                var castEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + 1.7f;
                _endSec = castEnd + 6.6f;
                _impactEndSec = castEnd + 7.7f;
            }
            else if (cast.ActionId == AidRawSteelTrophyScythe)
            {
                Reset();
                _mode = TrophyMode.Scythe;
                _casterId = caster.EntityId;
                _casterPos = caster.PosXZ;
                _startSec = nowSec;
                _endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 1.7f) + 7.8f;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (_mode == TrophyMode.Axe)
            {
                if (cast.ActionId == AidRawSteelTankStack)
                {
                    _tankStackDone = true;
                    if (_impactHits >= 6)
                        Reset();
                }
                else if (cast.ActionId == AidRawSteelImpact)
                {
                    _impactHits++;
                    if (_tankStackDone && _impactHits >= 6)
                        Reset();
                    else
                        _impactEndSec = MathF.Min(_impactEndSec, nowSec + 0.35f);
                }
            }
            else if (_mode == TrophyMode.Scythe)
            {
                if (cast.ActionId == AidRawSteelTankCones)
                {
                    _tankConeHits++;
                    if (_tankConeHits >= 2 && _heavyHitterDone)
                        Reset();
                }
                else if (cast.ActionId == AidRawSteelHeavyHitter)
                {
                    _heavyHitterDone = true;
                    if (_tankConeHits >= 2)
                        Reset();
                }
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_mode == TrophyMode.None)
                return;

            var maxEnd = _mode == TrophyMode.Axe ? _impactEndSec : _endSec;
            if (world.NowSec > maxEnd + 1.5f)
            {
                Reset();
                return;
            }

            if (_casterId != 0UL && world.TryFindActor(_casterId, out var c))
                _casterPos = c.PosXZ;

            if (_mode == TrophyMode.Axe)
            {
                _tankStackTarget = 0UL;
                _spreadCount = 0;
                for (var i = 0; i < world.Party.Length; i++)
                {
                    ref readonly var p = ref world.Party[i];
                    if (p.IsDead)
                        continue;
                    if (p.Role == JobRole.Tank)
                    {
                        if (_tankStackTarget == 0UL || p.PartyPosition == PartyPosition.MT)
                            _tankStackTarget = p.EntityId;
                    }
                    else if (_spreadCount < _spreadTargets.Length)
                    {
                        _spreadTargets[_spreadCount++] = p.EntityId;
                    }
                }
            }
            else if (_mode == TrophyMode.Scythe)
            {
                _tankConeCount = 0;
                _healerStackTarget = 0UL;
                for (var i = 0; i < world.Party.Length; i++)
                {
                    ref readonly var p = ref world.Party[i];
                    if (p.IsDead)
                        continue;
                    if (p.Role == JobRole.Tank)
                    {
                        if (_tankConeCount < _tankConeTargets.Length)
                            _tankConeTargets[_tankConeCount++] = p.EntityId;
                    }
                    else if (p.Role == JobRole.Healer && (_healerStackTarget == 0UL || p.PartyPosition == PartyPosition.H1))
                    {
                        _healerStackTarget = p.EntityId;
                    }
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_mode == TrophyMode.None)
                return;

            var selfId = world.Player.EntityId;
            var snapStart = MathF.Max(world.NowSec, _endSec - 0.35f);
            if (_mode == TrophyMode.Axe)
            {
                if (!_tankStackDone && _tankStackTarget != 0UL && world.TryFindActor(_tankStackTarget, out var tankTarget) && !tankTarget.IsDead)
                {
                    sink.SubmitCombatHint(new CombatHintSpec
                    {
                        Kind = CombatHintKind.TankBuster,
                        SourceEntityId = _casterId,
                        TargetEntityId = _tankStackTarget,
                        ActionOrStatusId = AidRawSteelTankStack,
                        TriggerAtSec = _endSec,
                        Severity = 5,
                        HintCode = "raw_steel_tank_stack"
                    });

                    if (world.Player.Role == JobRole.Tank)
                    {
                        if (selfId != _tankStackTarget)
                        {
                            sink.SubmitGoal(new GoalHintSpec
                            {
                                Kind = GoalHintKind.StackOnAlly,
                                TargetXZ = tankTarget.PosXZ,
                                RadiusYalms = 5f,
                                TargetEntityId = _tankStackTarget,
                                TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                                Weight = 6f,
                                StartSec = _startSec,
                                EndSec = _endSec,
                                IsMandatory = true
                            });
                        }
                    }
                    else
                    {
                        sink.SubmitHazard(HazardSpec.Circle(tankTarget.PosXZ, 6f, snapStart, _endSec, HazardCertainty.AllyOwnedDynamic, _tankStackTarget, AidRawSteelTankStack, dangerWeight: 4f, actionId: AidRawSteelTankStack));
                    }
                }

                if (_impactHits < 6)
                {
                    var impactSnapStart = MathF.Max(world.NowSec, _impactEndSec - 0.35f);
                    for (var i = 0; i < _spreadCount; i++)
                    {
                        var tid = _spreadTargets[i];
                        if (tid == selfId || !world.TryFindActor(tid, out var st) || st.IsDead)
                            continue;
                        sink.SubmitHazard(HazardSpec.Circle(st.PosXZ, 6f, impactSnapStart, _impactEndSec, HazardCertainty.AllyOwnedDynamic, tid, AidRawSteelImpact ^ (uint)i, dangerWeight: 2.5f, actionId: AidRawSteelImpact));
                    }

                    if (world.Player.Role != JobRole.Tank && world.Player.PartyPosition != PartyPosition.None)
                    {
                        var dir = PartyGroupHelper.GetStandardClockDirectionXZ(world.Player.PartyPosition);
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.PointAnchor,
                            TargetXZ = _casterPos + (dir * 10f),
                            RadiusYalms = 2f,
                            TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                            Weight = 2.5f,
                            StartSec = _startSec,
                            EndSec = _impactEndSec,
                            IsMandatory = false
                        });
                    }
                }
            }
            else if (_mode == TrophyMode.Scythe)
            {
                if (_tankConeHits < 2)
                {
                    for (var i = 0; i < _tankConeCount; i++)
                    {
                        var tid = _tankConeTargets[i];
                        if (!world.TryFindActor(tid, out var tt) || tt.IsDead)
                            continue;

                        sink.SubmitCombatHint(new CombatHintSpec
                        {
                            Kind = CombatHintKind.TankBuster,
                            SourceEntityId = _casterId,
                            TargetEntityId = tid,
                            ActionOrStatusId = AidRawSteelTankCones,
                            TriggerAtSec = _endSec,
                            Severity = 5,
                            HintCode = "raw_steel_tank_cone"
                        });

                        if (tid != selfId)
                        {
                            var facing = MechanicsMath.FacingBetween(_casterPos, tt.PosXZ);
                            sink.SubmitHazard(HazardSpec.Cone(_casterPos, facing, 60f, 45f * DegToRad, snapStart, _endSec, HazardCertainty.AllyOwnedDynamic, tid, AidRawSteelTankCones ^ (uint)i, dangerWeight: 4f, actionId: AidRawSteelTankCones));
                        }
                    }
                }

                if (!_heavyHitterDone && _healerStackTarget != 0UL && world.TryFindActor(_healerStackTarget, out var ht) && !ht.IsDead)
                {
                    if (world.Player.Role == JobRole.Tank)
                    {
                        var facing = MechanicsMath.FacingBetween(_casterPos, ht.PosXZ);
                        sink.SubmitHazard(HazardSpec.Cone(_casterPos, facing, 60f, 15f * DegToRad, snapStart, _endSec, HazardCertainty.AllyOwnedDynamic, _healerStackTarget, AidRawSteelHeavyHitter, dangerWeight: 3f, actionId: AidRawSteelHeavyHitter));
                    }
                    else if (selfId != _healerStackTarget)
                    {
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.StackOnAlly,
                            TargetXZ = ht.PosXZ,
                            RadiusYalms = 4f,
                            TargetEntityId = _healerStackTarget,
                            TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                            Weight = 5f,
                            StartSec = _startSec,
                            EndSec = _endSec,
                            IsMandatory = true
                        });
                    }
                    else
                    {
                        var tankMask = PartyBitMask.Empty;
                        for (var p = 0; p < world.Party.Length; p++)
                        {
                            var slot = world.Party[p].PartySlot >= 0 ? world.Party[p].PartySlot : p;
                            if ((uint)slot < 8u && world.Party[p].Role == JobRole.Tank)
                                tankMask = tankMask.With(slot);
                        }
                        if (StackGatherHelper.TryResolveSelfGatherTarget(
                                in world, 4f, tankMask, default, out var gatherCenter, out var gatherRadius))
                        {
                            sink.SubmitGoal(new GoalHintSpec
                            {
                                Kind = GoalHintKind.StackOnAlly,
                                TargetXZ = gatherCenter,
                                RadiusYalms = gatherRadius,
                                TargetEntityId = 0UL,
                                TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                                Weight = 4.5f,
                                StartSec = _startSec,
                                EndSec = _endSec,
                                IsMandatory = false
                            });
                        }
                    }
                }
            }
        }
    }

    private sealed class AssaultEvolvedWeaponsComponent : EncounterComponent
    {
        private enum WeaponType : byte { None = 0, Sword = 1, Axe = 2, Scythe = 3 }
        private enum SequenceMode : byte { None = 0, Rotation = 1, Timeline = 2 }

        private struct WeaponEntry
        {
            public ulong EntityId;
            public WeaponType Type;
            public Vector2 PosXZ;
            public float FacingRad;
        }

        private const float RotationTolerance = 0.05f;
        private const float SwordSpotDist = 8f;
        private const float ScytheSpotDist = 3.5f;
        private const float AxeSpotDist = 9f;

        private readonly WeaponEntry[] _discovered = new WeaponEntry[8];
        private int _discoveredCount;
        private readonly WeaponEntry[] _sequence = new WeaponEntry[8];
        private int _sequenceCount;
        private SequenceMode _mode;
        private bool _executing;
        private int _currentIndex = -1;
        private float _currentActivationSec;

        private bool _swordActive;
        private Vector2 _swordOrigin;
        private float _swordEndSec;
        private int _swordResolveHits;

        private bool _axeActive;
        private Vector2 _axeOrigin;
        private ulong _axeTargetId;
        private float _axeEndSec;

        private bool _scytheActive;
        private Vector2 _scytheOrigin;
        private float _scytheEndSec;
        private int _scytheResolveHits;

        private bool _fallbackActive;
        private ulong _fallbackCasterId;
        private WeaponEntry _fallbackEntry;
        private float _fallbackEndSec;

        public AssaultEvolvedWeaponsComponent(EncounterModule module) : base(module) { }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            Array.Clear(_discovered, 0, _discovered.Length);
            Array.Clear(_sequence, 0, _sequence.Length);
            _discoveredCount = 0;
            _sequenceCount = 0;
            _mode = SequenceMode.None;
            _executing = false;
            _currentIndex = -1;
            _currentActivationSec = 0f;
            _swordActive = false;
            _swordResolveHits = 0;
            _axeActive = false;
            _axeTargetId = 0UL;
            _scytheActive = false;
            _scytheResolveHits = 0;
            _fallbackActive = false;
            _fallbackCasterId = 0UL;
            _fallbackEntry = default;
            _fallbackEndSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidTrophyWeapons);
            sink.RegisterOwnedActionId(AidUltimateTrophyWeapons);
            sink.RegisterOwnedActionId(AidAssaultEvolved);
            sink.RegisterOwnedActionId(AidAssaultApex);
            sink.RegisterOwnedActionId(AidAssaultEvolvedSwordDash);
            sink.RegisterOwnedActionId(AidAssaultEvolvedSharpTaste);
            sink.RegisterOwnedActionId(AidAssaultEvolvedSwordCross);
            sink.RegisterOwnedActionId(AidAssaultEvolvedAxeDash);
            sink.RegisterOwnedActionId(AidAssaultEvolvedHeavyWeight);
            sink.RegisterOwnedActionId(AidAssaultEvolvedAxeAoe);
            sink.RegisterOwnedActionId(AidAssaultEvolvedScytheDash);
            sink.RegisterOwnedActionId(AidAssaultEvolvedSweepingVictory);
            sink.RegisterOwnedActionId(AidAssaultEvolvedScytheDonut);
        }

        public override void OnActorPlayActionTimeline(in EncounterActor actor, ushort timelineId, float nowSec)
        {
            var type = timelineId switch
            {
                TimelineSword => WeaponType.Sword,
                TimelineAxe => WeaponType.Axe,
                TimelineScythe => WeaponType.Scythe,
                _ => WeaponType.None
            };
            if (type == WeaponType.None)
                return;

            var entry = new WeaponEntry
            {
                EntityId = actor.EntityId,
                Type = type,
                PosXZ = actor.PosXZ,
                FacingRad = actor.FacingRad
            };

            if (_discoveredCount < _discovered.Length)
                _discovered[_discoveredCount++] = entry;

            if (_mode == SequenceMode.Timeline && _sequenceCount < _sequence.Length)
                _sequence[_sequenceCount++] = entry;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidTrophyWeapons:
                    Reset();
                    _mode = SequenceMode.Rotation;
                    break;
                case AidUltimateTrophyWeapons:
                    Reset();
                    _mode = SequenceMode.Timeline;
                    break;
                case AidAssaultEvolved:
                    BuildRotationOrder(cast.RotationRad);
                    _executing = true;
                    _currentIndex = -1;
                    break;
                case AidAssaultApex:
                    _executing = true;
                    _currentIndex = -1;
                    break;
                case AidAssaultEvolvedSwordCross:
                case AidAssaultEvolvedAxeAoe:
                case AidAssaultEvolvedScytheDonut:
                {
                    var liveType = cast.ActionId switch
                    {
                        AidAssaultEvolvedSwordCross => WeaponType.Sword,
                        AidAssaultEvolvedAxeAoe => WeaponType.Axe,
                        AidAssaultEvolvedScytheDonut => WeaponType.Scythe,
                        _ => WeaponType.None
                    };
                    var livePos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    var liveEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + 2f;

                    if (_executing && _sequenceCount > 0 && (_currentIndex + 1) < _sequenceCount)
                    {
                        _currentIndex++;
                        if (liveType != WeaponType.None)
                        {
                            _sequence[_currentIndex] = new WeaponEntry
                            {
                                EntityId = caster.EntityId,
                                Type = liveType,
                                PosXZ = livePos,
                                FacingRad = cast.RotationRad
                            };
                        }
                        _currentActivationSec = liveEnd;
                    }
                    else if (liveType != WeaponType.None)
                    {
                        _fallbackActive = true;
                        _fallbackCasterId = caster.EntityId;
                        _fallbackEntry = new WeaponEntry
                        {
                            EntityId = caster.EntityId,
                            Type = liveType,
                            PosXZ = livePos,
                            FacingRad = cast.RotationRad
                        };
                        _fallbackEndSec = liveEnd;
                    }
                    break;
                }
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (_fallbackActive && caster.EntityId == _fallbackCasterId
                && cast.ActionId is AidAssaultEvolvedSwordCross or AidAssaultEvolvedAxeAoe or AidAssaultEvolvedScytheDonut)
            {
                _fallbackActive = false;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidAssaultEvolvedSwordDash:
                    _swordActive = true;
                    _swordOrigin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    _swordEndSec = nowSec + 2.0f;
                    _swordResolveHits = 0;
                    break;
                case AidAssaultEvolvedSharpTaste:
                    _swordResolveHits++;
                    if (_swordResolveHits >= 2)
                    {
                        _swordActive = false;
                        _swordResolveHits = 0;
                    }
                    else
                    {
                        _swordEndSec = MathF.Min(_swordEndSec, nowSec + 0.35f);
                    }
                    break;
                case AidAssaultEvolvedAxeDash:
                    _axeActive = true;
                    _axeOrigin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    _axeTargetId = 0UL;
                    _axeEndSec = nowSec + 2.0f;
                    break;
                case AidAssaultEvolvedHeavyWeight:
                    _axeActive = false;
                    _axeTargetId = 0UL;
                    break;
                case AidAssaultEvolvedScytheDash:
                    _scytheActive = true;
                    _scytheOrigin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    _scytheEndSec = nowSec + 2.0f;
                    _scytheResolveHits = 0;
                    break;
                case AidAssaultEvolvedSweepingVictory:
                    _scytheResolveHits++;
                    if (_scytheResolveHits >= 8)
                    {
                        _scytheActive = false;
                        _scytheResolveHits = 0;
                    }
                    else
                    {
                        _scytheEndSec = MathF.Min(_scytheEndSec, nowSec + 0.35f);
                    }
                    break;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = 0; i < _sequenceCount; i++)
            {
                var id = _sequence[i].EntityId;
                if (id != 0UL && world.TryFindActor(id, out var live))
                {
                    _sequence[i].PosXZ = live.PosXZ;
                    _sequence[i].FacingRad = live.FacingRad;
                }
            }

            if (_swordActive && world.NowSec > _swordEndSec + 0.8f)
            {
                _swordActive = false;
                _swordResolveHits = 0;
            }
            if (_scytheActive && world.NowSec > _scytheEndSec + 0.8f)
            {
                _scytheActive = false;
                _scytheResolveHits = 0;
            }

            if (_axeActive)
            {
                if (world.NowSec > _axeEndSec + 0.8f)
                {
                    _axeActive = false;
                    _axeTargetId = 0UL;
                }
                else if (_axeTargetId == 0UL)
                {
                    for (var i = 0; i < world.Party.Length; i++)
                    {
                        ref readonly var p = ref world.Party[i];
                        if (!p.IsDead && (p.Role == JobRole.Healer || _axeTargetId == 0UL))
                        {
                            _axeTargetId = p.EntityId;
                            if (p.PartyPosition == PartyPosition.H1)
                                break;
                        }
                    }
                }
            }

            if (_executing && _currentIndex >= _sequenceCount && _sequenceCount > 0)
            {
                _executing = false;
                _currentIndex = -1;
            }

            if (_fallbackActive && world.NowSec > _fallbackEndSec + 0.15f)
                _fallbackActive = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var selfId = world.Player.EntityId;

            if (_executing && _sequenceCount > 0)
            {
                if (_currentIndex >= 0 && _currentIndex < _sequenceCount && world.NowSec <= _currentActivationSec + 0.1f)
                {
                    var snapStart = MathF.Max(world.NowSec, _currentActivationSec - 0.35f);
                    EmitWeaponHazard(in _sequence[_currentIndex], snapStart, _currentActivationSec, AidAssaultEvolved ^ 0x100u, isFuture: false, sink);
                }

                var nextIdx = _currentIndex + 1;
                if (nextIdx >= 0 && nextIdx < _sequenceCount)
                {
                    var previewStart = _currentIndex >= 0 ? _currentActivationSec : world.NowSec + 1f;
                    EmitWeaponHazard(in _sequence[nextIdx], previewStart, previewStart + 2f, AidAssaultEvolved ^ 0x200u, isFuture: true, sink);
                }

                var spotIdx = _currentIndex >= 0 && _currentIndex < _sequenceCount && world.NowSec < _currentActivationSec
                    ? _currentIndex
                    : nextIdx;
                if (spotIdx >= 0 && spotIdx < _sequenceCount && world.Player.PartyPosition != PartyPosition.None)
                {
                    var spot = ComputeSafeSpot(in _sequence[spotIdx], world.Player.PartyPosition);
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = spot,
                        RadiusYalms = 1.5f,
                        TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                        Weight = 2.5f,
                        StartSec = world.NowSec,
                        EndSec = _currentIndex >= 0 ? _currentActivationSec : world.NowSec + 4f,
                        DeadbandYalms = 1f,
                        IsMandatory = false
                    });
                }
            }
            if (_fallbackActive)
            {
                var snapStart = MathF.Max(world.NowSec, _fallbackEndSec - 0.35f);
                EmitWeaponHazard(in _fallbackEntry, snapStart, _fallbackEndSec, AidAssaultEvolved ^ 0x300u, isFuture: false, sink);
            }

            if (_swordActive)
            {
                EmitSwordHealerLineStacks(in world, sink, selfId);
            }

            if (_axeActive)
            {
                EmitAxePartyStack(in world, sink, selfId);
            }

            if (_scytheActive)
            {
                var coneHalf = 10f * DegToRad;
                var scytheStart = MathF.Max(world.NowSec, _scytheEndSec - 0.35f);
                for (var i = 0; i < world.Party.Length; i++)
                {
                    ref readonly var p = ref world.Party[i];
                    if (p.IsDead || p.EntityId == selfId)
                        continue;
                    var facing = MechanicsMath.FacingBetween(_scytheOrigin, p.PosXZ);
                    sink.SubmitHazard(HazardSpec.Cone(_scytheOrigin, facing, 60f, coneHalf, scytheStart, _scytheEndSec, certainty: HazardCertainty.AllyOwnedDynamic, ownerEntityId: p.EntityId, id: AidAssaultEvolvedSweepingVictory ^ (uint)i, dangerWeight: 2.5f, actionId: AidAssaultEvolvedSweepingVictory));
                }
            }
        }

        private void BuildRotationOrder(float bossRot)
        {
            _sequenceCount = 0;
            if (_discoveredCount == 0)
                return;

            var firstIndex = 0;
            var bestDiff = float.MaxValue;
            for (var i = 0; i < _discoveredCount; i++)
            {
                var diff = MathF.Abs(MechanicsMath.NormalizeSignedAngle(_discovered[i].FacingRad - bossRot));
                if (diff < bestDiff)
                {
                    bestDiff = diff;
                    firstIndex = i;
                }
            }

            if (bestDiff > RotationTolerance)
                firstIndex = 0;

            var first = _discovered[firstIndex];
            _sequence[_sequenceCount++] = first;

            var secondIndex = -1;
            var bestCw = float.MaxValue;
            for (var i = 0; i < _discoveredCount; i++)
            {
                if (i == firstIndex)
                    continue;
                var cw = ClockwiseDelta(first.FacingRad, _discovered[i].FacingRad);
                if (cw > 0f && cw < bestCw)
                {
                    bestCw = cw;
                    secondIndex = i;
                }
            }

            if (secondIndex >= 0)
                _sequence[_sequenceCount++] = _discovered[secondIndex];

            for (var i = 0; i < _discoveredCount && _sequenceCount < _sequence.Length; i++)
            {
                if (i != firstIndex && i != secondIndex)
                    _sequence[_sequenceCount++] = _discovered[i];
            }
        }

        private static float ClockwiseDelta(float fromRad, float toRad)
        {
            var diff = (fromRad - toRad) % MechanicsMath.TwoPi;
            if (diff < 0f)
                diff += MechanicsMath.TwoPi;
            return diff;
        }

        private static void EmitWeaponHazard(in WeaponEntry entry, float startSec, float endSec, uint id, bool isFuture, IMechanicSink sink)
        {
            var spec = entry.Type switch
            {
                WeaponType.Sword => HazardSpec.Cross(entry.PosXZ, entry.FacingRad, 40f, 5f, startSec, endSec, id: id ^ 1u, dangerWeight: isFuture ? 1f : 3f, actionId: AidAssaultEvolvedSwordCross),
                WeaponType.Axe => HazardSpec.Circle(entry.PosXZ, 8f, startSec, endSec, id: id ^ 2u, dangerWeight: isFuture ? 1f : 3f, actionId: AidAssaultEvolvedAxeAoe),
                WeaponType.Scythe => HazardSpec.Donut(entry.PosXZ, 5f, 60f, startSec, endSec, id: id ^ 3u, dangerWeight: isFuture ? 1f : 3f, actionId: AidAssaultEvolvedScytheDonut),
                _ => default
            };

            if (entry.Type == WeaponType.None)
                return;

            if (isFuture)
                sink.SubmitFutureHazard(in spec);
            else
                sink.SubmitHazard(in spec);
        }

        private void EmitSwordHealerLineStacks(in EncounterWorldView world, IMechanicSink sink, ulong selfId)
        {
            Span<ulong> carrierIds = stackalloc ulong[2];
            Span<Vector2> carrierPos = stackalloc Vector2[2];
            Span<PartyPosition> carrierPositions = stackalloc PartyPosition[2];
            var carrierMask = PartyBitMask.Empty;
            var count = 0;
            var selfCarrierIdx = -1;

            for (var i = 0; i < world.Party.Length && count < 2; i++)
            {
                ref readonly var p = ref world.Party[i];
                if (p.IsDead || p.Role != JobRole.Healer)
                    continue;
                var slot = p.PartySlot >= 0 ? p.PartySlot : i;
                if ((uint)slot < 8u)
                    carrierMask = carrierMask.With(slot);
                if (p.EntityId == selfId)
                    selfCarrierIdx = count;
                carrierIds[count] = p.EntityId;
                carrierPos[count] = p.PosXZ;
                carrierPositions[count] = p.PartyPosition;
                count++;
            }

            if (count == 0)
                return;

            var selfSlot = world.PlayerSlot;
            var hwOpt = Module.ActiveStrategy.GetOption("p1.heavy_weight", "std_cw");
            var mode = string.Equals(hwOpt, "jp_clock", StringComparison.OrdinalIgnoreCase)
                ? PartyGroupingMode.Auto
                : PartyGroupingMode.LightParty;
            var swordSnapStart = MathF.Max(world.NowSec, _swordEndSec - 0.35f);

            if (selfCarrierIdx >= 0)
            {
                for (var i = 0; i < count; i++)
                {
                    if (i == selfCarrierIdx)
                        continue;
                    var otherFacing = MechanicsMath.FacingBetween(_swordOrigin, carrierPos[i]);
                    sink.SubmitHazard(HazardSpec.Rect(
                        _swordOrigin, otherFacing, 60f, 3f, swordSnapStart, _swordEndSec,
                        certainty: HazardCertainty.AllyOwnedDynamic, ownerEntityId: carrierIds[i],
                        id: AidAssaultEvolvedSharpTaste ^ unchecked((uint)carrierIds[i]),
                        dangerWeight: 2.5f, actionId: AidAssaultEvolvedSharpTaste));
                }
                return;
            }

            if (count == 1)
            {
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.StackOnAlly,
                    TargetXZ = carrierPos[0],
                    RadiusYalms = 2.5f,
                    TargetEntityId = carrierIds[0],
                    TargetPartyMask = PartyBitMask.All8 & ~carrierMask,
                    Weight = 4.5f,
                    StartSec = world.NowSec,
                    EndSec = _swordEndSec,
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
                var hasGroup = PartyGroupHelper.TryResolveCarrierGroupMask(mode, carrierPositions[..count], i, out var gm);
                var allowedPos = hasGroup ? gm : PartyPositionMask.All;
                slots[i] = new SlotCandidateSpec
                {
                    SlotIndex = (byte)i,
                    AnchorXZ = carrierPos[i],
                    CoreRadiusYalms = 2.5f,
                    AllowedPositions = allowedPos,
                    ForbiddenPartyMask = carrierMask,
                    IsVitalSlot = true,
                    MinSoakers = 3,
                    MaxSoakers = 3
                };

                if (hasGroup && selfPosBit != PartyPositionMask.None && (allowedPos & selfPosBit) == PartyPositionMask.None)
                {
                    var otherFacing = MechanicsMath.FacingBetween(_swordOrigin, carrierPos[i]);
                    sink.SubmitHazard(HazardSpec.Rect(
                        _swordOrigin, otherFacing, 60f, 3f, swordSnapStart, _swordEndSec,
                        certainty: HazardCertainty.AllyOwnedDynamic, ownerEntityId: carrierIds[i],
                        id: AidAssaultEvolvedSharpTaste ^ unchecked((uint)carrierIds[i]),
                        dangerWeight: 2.5f, actionId: AidAssaultEvolvedSharpTaste));
                }
            }

            sink.SubmitSlotAssignment(new SlotAssignmentSpec
            {
                RuleId = AidAssaultEvolvedSharpTaste,
                StageIndex = 0,
                Mode = SlotAssignmentMode.RoleBalancedPairStack,
                SlotCount = (byte)count,
                Slots = slots,
                ResolveAtSec = _swordEndSec,
                AllowedPartyMask = PartyBitMask.All8 & ~carrierMask
            });
        }

        private void EmitAxePartyStack(in EncounterWorldView world, IMechanicSink sink, ulong selfId)
        {
            if (_axeTargetId == 0UL || !world.TryFindActor(_axeTargetId, out var target) || target.IsDead)
                return;

            var selfSlot = world.PlayerSlot;
            if (_axeTargetId == selfId)
            {
                Span<ulong> carrierSpan = stackalloc ulong[1];
                carrierSpan[0] = selfId;
                if (StackGatherHelper.TryResolveSelfGatherTarget(
                        in world, 5.5f, PartyBitMask.Empty, carrierSpan,
                        out var gatherCenter, out var gatherRadius))
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.StackOnAlly,
                        TargetXZ = gatherCenter,
                        RadiusYalms = gatherRadius,
                        TargetEntityId = 0UL,
                        TargetPartyMask = selfSlot >= 0 ? PartyBitMask.FromSlot(selfSlot) : PartyBitMask.All8,
                        Weight = 4.5f,
                        StartSec = world.NowSec,
                        EndSec = _axeEndSec,
                        IsMandatory = true
                    });
                }
                return;
            }

            sink.SubmitGoal(new GoalHintSpec
            {
                Kind = GoalHintKind.StackOnAlly,
                TargetXZ = target.PosXZ,
                RadiusYalms = 5f,
                TargetEntityId = _axeTargetId,
                TargetPartyMask = PartyBitMask.All8,
                Weight = 4.5f,
                StartSec = world.NowSec,
                EndSec = _axeEndSec,
                IsMandatory = true
            });
        }

        private Vector2 ComputeSafeSpot(in WeaponEntry entry, PartyPosition pos)
        {
            if (entry.Type == WeaponType.Sword)
            {
                var hwOpt = Module.ActiveStrategy.GetOption("p1.heavy_weight", "std_cw");
                var flipSides = string.Equals(hwOpt, "jp_clock", StringComparison.OrdinalIgnoreCase)
                    || (!string.Equals(hwOpt, "cn_moogle_hemi", StringComparison.OrdinalIgnoreCase) && !Module.ActiveStrategy.PreferClockwise);
                var isG1 = pos is PartyPosition.MT or PartyPosition.H1 or PartyPosition.D1 or PartyPosition.D3;
                var offset = (isG1 ^ flipSides)
                    ? 135f * DegToRad
                    : -135f * DegToRad;
                return entry.PosXZ + (MechanicsMath.DirectionFromFacing(entry.FacingRad + offset) * SwordSpotDist);
            }

            if (entry.Type == WeaponType.Axe)
            {
                var dir = MechanicsMath.NormalizeOrDefault(ArenaCenter - entry.PosXZ, new Vector2(0f, -1f));
                return entry.PosXZ + (dir * AxeSpotDist);
            }

            if (entry.Type == WeaponType.Scythe)
            {
                var offsetDeg = pos switch
                {
                    PartyPosition.MT => 0f,
                    PartyPosition.ST => 180f,
                    PartyPosition.H2 => -90f,
                    PartyPosition.H1 => 90f,
                    PartyPosition.D4 => -45f,
                    PartyPosition.D3 => 45f,
                    PartyPosition.D2 => -135f,
                    PartyPosition.D1 => 135f,
                    _ => 0f
                };
                return entry.PosXZ + (MechanicsMath.DirectionFromFacing(entry.FacingRad + (offsetDeg * DegToRad)) * ScytheSpotDist);
            }

            return ArenaCenter;
        }
    }

    private sealed class MaelstromComponent : EncounterComponent
    {
        private const float VoidzoneRadius = 4f;
        private const float BaitSpotDist = 6.5f;
        private static readonly float GustHalfAngleRad = 45f * DegToRad;

        private readonly Vector2[] _maelstroms = new Vector2[4];
        private readonly ulong[] _maelstromIds = new ulong[4];
        private int _maelstromCount;
        private bool _gustArmed;
        private float _gustEndSec;
        private bool _resolved;
        private int _gustCasts;

        private readonly int[] _closestIdx = new int[8];
        private readonly float[] _closestDistSq = new float[8];

        public MaelstromComponent(EncounterModule module) : base(module) { }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            _maelstromCount = 0;
            _gustArmed = false;
            _gustEndSec = 0f;
            _resolved = false;
            _gustCasts = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidPowerfulGust);
            sink.RegisterOwnedActionId(AidImmortalReign);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidUltimateTrophyWeapons or AidAssaultApex)
            {
                _gustArmed = false;
                _resolved = false;
                _gustCasts = 0;
            }
            else if (cast.ActionId == AidImmortalReign)
            {
                _gustArmed = true;
                _resolved = false;
                _gustCasts = 0;
                _gustEndSec = nowSec + 2.0f;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidPowerfulGust)
            {
                _gustCasts++;
                if (_gustCasts >= 8)
                {
                    _resolved = true;
                    _gustArmed = false;
                }
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            _maelstromCount = 0;
            for (var i = 0; i < world.Actors.Length && _maelstromCount < _maelstroms.Length; i++)
            {
                ref readonly var a = ref world.Actors[i];
                if (a.DataId != OidMaelstrom || a.IsDead)
                    continue;
                _maelstroms[_maelstromCount] = a.PosXZ;
                _maelstromIds[_maelstromCount] = a.EntityId;
                _maelstromCount++;
            }

            if (_gustArmed && world.NowSec > _gustEndSec + 1.5f)
                _gustArmed = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_maelstromCount == 0)
                return;

            var now = world.NowSec;
            var selfId = world.Player.EntityId;
            var selfPos = world.Player.PartyPosition;

            for (var i = 0; i < _maelstromCount; i++)
            {
                sink.SubmitHazard(HazardSpec.Circle(
                    _maelstroms[i], VoidzoneRadius, now, now + 1f,
                    HazardCertainty.DeterministicStatic, _maelstromIds[i], OidMaelstrom ^ (uint)i, dangerWeight: 3f, actionId: AidCharybdistopia));
            }

            if (!_gustArmed || _resolved || _maelstromCount < 4)
                return;

            var gustEnd = MathF.Max(_gustEndSec, now + 0.35f);
            var gustStart = MathF.Max(now, gustEnd - 0.35f);

            for (var m = 0; m < _maelstromCount; m++)
            {
                var origin = _maelstroms[m];
                var n = 0;
                for (var p = 0; p < world.Party.Length && n < 8; p++)
                {
                    if (world.Party[p].IsDead)
                        continue;
                    _closestIdx[n] = p;
                    _closestDistSq[n] = Vector2.DistanceSquared(world.Party[p].PosXZ, origin);
                    n++;
                }

                // Partial selection sort for 2 closest alive party members (zero alloc)
                var take = n < 2 ? n : 2;
                for (var k = 0; k < take; k++)
                {
                    var best = k;
                    for (var j = k + 1; j < n; j++)
                    {
                        if (_closestDistSq[j] < _closestDistSq[best])
                            best = j;
                    }
                    if (best != k)
                    {
                        (_closestIdx[k], _closestIdx[best]) = (_closestIdx[best], _closestIdx[k]);
                        (_closestDistSq[k], _closestDistSq[best]) = (_closestDistSq[best], _closestDistSq[k]);
                    }

                    var target = world.Party[_closestIdx[k]];
                    if (target.EntityId == selfId)
                        continue;

                    var facing = MechanicsMath.FacingBetween(origin, target.PosXZ);
                    sink.SubmitHazard(HazardSpec.Cone(
                        origin, facing, 60f, GustHalfAngleRad, gustStart, gustEnd,
                        HazardCertainty.AllyOwnedDynamic, target.EntityId, AidPowerfulGust ^ (uint)((m * 4) + k), dangerWeight: 2.5f, actionId: AidPowerfulGust));
                }

                // Role-based safe bait spot matching MaelstromBaitSafeSpots
                if (selfPos != PartyPosition.None)
                {
                    var spot = GetBaitSpot(origin, selfPos, out var matched);
                    if (matched)
                    {
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.PointAnchor,
                            TargetXZ = spot,
                            RadiusYalms = 1f,
                            TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                            Weight = 3f,
                            StartSec = now,
                            EndSec = gustEnd,
                            DeadbandYalms = 0.75f,
                            IsMandatory = false
                        });
                    }
                }
            }
        }

        private static Vector2 GetBaitSpot(Vector2 origin, PartyPosition pos, out bool matched)
        {
            var dx = origin.X - ArenaCenter.X;
            var dy = origin.Y - ArenaCenter.Y;
            matched = true;
            float angleDeg;

            if (MathF.Abs(dx) > MathF.Abs(dy) && dx < 0f)
            {
                if (pos == PartyPosition.H1) angleDeg = -135f;
                else if (pos == PartyPosition.D1) angleDeg = -45f;
                else { matched = false; return default; }
            }
            else if (MathF.Abs(dx) > MathF.Abs(dy) && dx > 0f)
            {
                if (pos == PartyPosition.D4) angleDeg = 135f;
                else if (pos == PartyPosition.H2) angleDeg = 45f;
                else { matched = false; return default; }
            }
            else if (dy < 0f)
            {
                if (pos == PartyPosition.D3) angleDeg = -135f;
                else if (pos == PartyPosition.MT) angleDeg = 135f;
                else { matched = false; return default; }
            }
            else
            {
                if (pos == PartyPosition.D2) angleDeg = 45f;
                else if (pos == PartyPosition.ST) angleDeg = -45f;
                else { matched = false; return default; }
            }

            return origin + (MechanicsMath.DirectionFromFacing(angleDeg * DegToRad) * BaitSpotDist);
        }
    }

    private sealed class IconStackSpreadComponent : EncounterComponent
    {
        private struct Entry
        {
            public ulong TargetId;
            public float StartSec;
            public float EndSec;
            public int RemainingHits;
        }

        private static readonly Vector2[] NorthPathWest =
        [
            new(93f, 81f), new(97f, 81f), new(103f, 81f), new(107f, 81f), new(102f, 88f), new(98f, 88f)
        ];

        private static readonly Vector2[] NorthPathEast =
        [
            new(111f, 81f), new(107f, 81f), new(101f, 81f), new(97f, 81f), new(102f, 88f), new(106f, 88f)
        ];

        private static readonly Vector2[] SouthPathWest =
        [
            new(93f, 119f), new(97f, 119f), new(103f, 119f), new(107f, 119f), new(102f, 112f), new(98f, 112f)
        ];

        private static readonly Vector2[] SouthPathEast =
        [
            new(111f, 119f), new(107f, 119f), new(101f, 119f), new(97f, 119f), new(102f, 112f), new(106f, 112f)
        ];

        private readonly Entry[] _cometSpreads = new Entry[8];
        private int _cometSpreadCount;

        private readonly Entry[] _cosmicKissSpreads = new Entry[8];
        private int _cosmicKissSpreadCount;

        private readonly Entry[] _crushingStacks = new Entry[4];
        private int _crushingStackCount;

        private readonly Entry[] _eyeStacks = new Entry[4];
        private int _eyeStackCount;

        private readonly Entry[] _massiveStacks = new Entry[2];
        private int _massiveStackCount;

        private readonly Entry[] _atomicSpreads = new Entry[2];
        private readonly int[] _atomicBaitCounts = new int[2];
        private int _atomicSpreadCount;

        private bool _isSplitArenaPhase;
        private bool _danceOfDominationActive;
        private int _mammothCount;
        private bool _mammothNwFound;
        private bool _atomicQuadLocked;
        private bool _atomicNorthIsWest = true;

        public IconStackSpreadComponent(EncounterModule module) : base(module) { }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public PartyBitMask GetAtomicImpactMask(in EncounterWorldView world)
        {
            var mask = PartyBitMask.Empty;
            for (var i = 0; i < _atomicSpreadCount; i++)
            {
                if (world.TryFindPartySlot(_atomicSpreads[i].TargetId, out var slot) && (uint)slot < 8u)
                    mask = mask.With(slot);
            }
            return mask;
        }

        public override void Reset()
        {
            _cometSpreadCount = 0;
            _cosmicKissSpreadCount = 0;
            _crushingStackCount = 0;
            _eyeStackCount = 0;
            _massiveStackCount = 0;
            _atomicSpreadCount = 0;
            _atomicBaitCounts[0] = 0;
            _atomicBaitCounts[1] = 0;
            _isSplitArenaPhase = false;
            _danceOfDominationActive = false;
            _mammothCount = 0;
            _mammothNwFound = false;
            _atomicQuadLocked = false;
            _atomicNorthIsWest = true;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedHeadmarkerId(IconComet);
            sink.RegisterOwnedHeadmarkerId(IconCrushingComet);
            sink.RegisterOwnedHeadmarkerId(IconCosmicKiss);
            sink.RegisterOwnedHeadmarkerId(IconMassiveMeteor);
            sink.RegisterOwnedHeadmarkerId(IconAtomicImpact);
            sink.RegisterOwnedActionId(AidComet);
            sink.RegisterOwnedActionId(AidCrushingComet);
            sink.RegisterOwnedActionId(AidEyeOfTheHurricane);
            sink.RegisterOwnedActionId(AidCosmicKiss);
            sink.RegisterOwnedActionId(AidMassiveMeteor);
            sink.RegisterOwnedActionId(AidMassiveMeteorHit);
            sink.RegisterOwnedActionId(AidAtomicImpact);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            var tgt = targetEntityId != 0UL ? targetEntityId : actor.EntityId;
            if (tgt == 0UL)
                return;

            switch (iconId)
            {
                case IconComet:
                    UpsertEntry(_cometSpreads, ref _cometSpreadCount, tgt, nowSec, nowSec + 5f, 1);
                    break;
                case IconCrushingComet:
                    if (_danceOfDominationActive)
                        UpsertEntry(_eyeStacks, ref _eyeStackCount, tgt, nowSec, nowSec + 5f, 1);
                    else
                        UpsertEntry(_crushingStacks, ref _crushingStackCount, tgt, nowSec, nowSec + 5f, 1);
                    break;
                case IconCosmicKiss:
                    if (!_isSplitArenaPhase)
                        UpsertEntry(_cosmicKissSpreads, ref _cosmicKissSpreadCount, tgt, nowSec, nowSec + 8.3f, 1);
                    break;
                case IconMassiveMeteor:
                    UpsertEntry(_massiveStacks, ref _massiveStackCount, tgt, nowSec, nowSec + 8f, 5);
                    break;
                case IconAtomicImpact:
                    if (_atomicSpreadCount < _atomicSpreads.Length)
                    {
                        var found = false;
                        for (var i = 0; i < _atomicSpreadCount; i++)
                        {
                            if (_atomicSpreads[i].TargetId == tgt)
                            {
                                found = true;
                                break;
                            }
                        }
                        if (!found)
                        {
                            var idx = _atomicSpreadCount++;
                            _atomicSpreads[idx] = new Entry { TargetId = tgt, StartSec = nowSec, EndSec = nowSec + 12f, RemainingHits = 6 };
                            _atomicBaitCounts[idx] = 0;
                        }
                    }
                    break;
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidDanceOfDominationTrophy)
            {
                _danceOfDominationActive = true;
            }
            else if (cast.ActionId is AidCharybdistopia or AidOneAndOnly)
            {
                _danceOfDominationActive = false;
            }
            else if (cast.ActionId == AidMajesticMeteor)
            {
                _isSplitArenaPhase = true;
                _cosmicKissSpreadCount = 0;
            }
            else if (cast.ActionId == AidEclipticStampede)
            {
                _isSplitArenaPhase = false;
                _mammothCount = 0;
                _mammothNwFound = false;
                _atomicQuadLocked = false;
                _atomicSpreadCount = 0;
                _atomicBaitCounts[0] = 0;
                _atomicBaitCounts[1] = 0;
            }
            else if (cast.ActionId == AidMammothMeteor && !_atomicQuadLocked)
            {
                var loc = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                if (loc.Y < 100f && loc.X < 100f)
                    _mammothNwFound = true;
                _mammothCount++;
                if (_mammothCount >= 2)
                {
                    _atomicNorthIsWest = !_mammothNwFound;
                    _atomicQuadLocked = true;
                }
            }
            else if (cast.ActionId == AidCrushingComet)
            {
                var tgt = cast.TargetEntityId != 0UL ? cast.TargetEntityId : caster.CastTargetId;
                if (tgt != 0UL)
                    UpsertEntry(_crushingStacks, ref _crushingStackCount, tgt, nowSec, cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f, 1);
            }
            else if (cast.ActionId == AidEyeOfTheHurricane)
            {
                var tgt = cast.TargetEntityId != 0UL ? cast.TargetEntityId : caster.CastTargetId;
                if (tgt != 0UL)
                {
                    RemoveByTarget(_crushingStacks, ref _crushingStackCount, tgt);
                    UpsertEntry(_eyeStacks, ref _eyeStackCount, tgt, nowSec, cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f, 1);
                }
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidComet:
                    _cometSpreadCount = 0;
                    break;
                case AidCosmicKiss:
                    if (cast.TargetEntityId != 0UL)
                        RemoveByTarget(_cosmicKissSpreads, ref _cosmicKissSpreadCount, cast.TargetEntityId);
                    else
                        _cosmicKissSpreadCount = 0;
                    break;
                case AidCrushingComet:
                    RemoveByTarget(_crushingStacks, ref _crushingStackCount, cast.TargetEntityId);
                    break;
                case AidEyeOfTheHurricane:
                    RemoveByTarget(_crushingStacks, ref _crushingStackCount, cast.TargetEntityId);
                    RemoveByTarget(_eyeStacks, ref _eyeStackCount, cast.TargetEntityId);
                    break;
                case AidMassiveMeteorHit:
                    DecrementHit(_massiveStacks, ref _massiveStackCount, cast.TargetEntityId, nowSec + 1.5f);
                    break;
                case AidAtomicImpact:
                    for (var i = 0; i < _atomicSpreadCount; i++)
                    {
                        if (_atomicSpreads[i].TargetId != cast.TargetEntityId)
                            continue;
                        _atomicBaitCounts[i]++;
                        _atomicSpreads[i].RemainingHits--;
                        _atomicSpreads[i].EndSec = nowSec + 3.8f;
                        if (_atomicSpreads[i].RemainingHits <= 0)
                            RemoveAtomicAt(i);
                        break;
                    }
                    break;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            PruneExpired(_cometSpreads, ref _cometSpreadCount, world.NowSec);
            PruneExpired(_cosmicKissSpreads, ref _cosmicKissSpreadCount, world.NowSec);
            PruneExpired(_crushingStacks, ref _crushingStackCount, world.NowSec);
            PruneExpired(_eyeStacks, ref _eyeStackCount, world.NowSec);
            PruneExpired(_massiveStacks, ref _massiveStackCount, world.NowSec);
            for (var i = _atomicSpreadCount - 1; i >= 0; i--)
            {
                if (world.NowSec > _atomicSpreads[i].EndSec + 0.5f)
                    RemoveAtomicAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var selfId = world.Player.EntityId;
            EmitSpreads(in world, _cometSpreads, _cometSpreadCount, 6f, IconComet, AidComet, selfId, sink);
            EmitSpreads(in world, _cosmicKissSpreads, _cosmicKissSpreadCount, 4f, IconCosmicKiss, AidCosmicKiss, selfId, sink);
            EmitSpreads(in world, _atomicSpreads, _atomicSpreadCount, 5f, IconAtomicImpact, AidAtomicImpact, selfId, sink);

            // Prevent Icon 244 (Cosmic Kiss) carrier from dropping a comet overlapping live OidComet actors.
            for (var i = 0; i < _cosmicKissSpreadCount; i++)
            {
                if (_cosmicKissSpreads[i].TargetId != selfId)
                    continue;
                var endSec = _cosmicKissSpreads[i].EndSec;
                var snapStart = MathF.Max(world.NowSec, endSec - 0.35f);
                for (var a = 0; a < world.Actors.Length; a++)
                {
                    ref readonly var comet = ref world.Actors[a];
                    if (comet.DataId != OidComet || comet.IsDead)
                        continue;
                    if (Vector2.DistanceSquared(comet.PosXZ, ArenaCenter) < 0.01f)
                        continue;
                    sink.SubmitHazard(HazardSpec.Circle(
                        comet.PosXZ, 5f, snapStart, endSec,
                        HazardCertainty.DeterministicStatic, comet.EntityId,
                        OidComet ^ unchecked((uint)comet.EntityId), dangerWeight: 4f, actionId: AidCosmicKiss));
                }
                break;
            }

            EmitStacks(in world, _crushingStacks, _crushingStackCount, 6f, AidCrushingComet, selfId, sink, filterSamePlatform: false);
            EmitStacks(in world, _eyeStacks, _eyeStackCount, 6f, AidEyeOfTheHurricane, selfId, sink, filterSamePlatform: false);
            EmitStacks(in world, _massiveStacks, _massiveStackCount, 6f, AidMassiveMeteor, selfId, sink, filterSamePlatform: _isSplitArenaPhase);

            // Atomic Impact bait path waypoints (SharedAOEs.AtomicImpactBaitPath)
            for (var i = 0; i < _atomicSpreadCount; i++)
            {
                if (_atomicSpreads[i].TargetId != selfId)
                    continue;
                var idx = _atomicBaitCounts[i];
                Vector2 target;
                if (idx >= 6)
                {
                    target = ArenaCenter;
                }
                else
                {
                    var north = world.Player.PosXZ.Y < 100f;
                    target = north
                        ? (_atomicNorthIsWest ? NorthPathWest[idx] : NorthPathEast[idx])
                        : (_atomicNorthIsWest ? SouthPathWest[idx] : SouthPathEast[idx]);
                }

                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = target,
                    RadiusYalms = 1f,
                    TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                    Weight = 5f,
                    StartSec = world.NowSec,
                    EndSec = _atomicSpreads[i].EndSec,
                    DeadbandYalms = 0.6f,
                    IsMandatory = true
                });
                break;
            }
        }

        private static void EmitSpreads(in EncounterWorldView world, Entry[] entries, int count, float radius, uint idBase, uint actionId, ulong selfId, IMechanicSink sink)
        {
            for (var i = 0; i < count; i++)
            {
                ref readonly var e = ref entries[i];
                if (e.TargetId == selfId || !world.TryFindActor(e.TargetId, out var t) || t.IsDead)
                    continue;
                var snapStart = MathF.Max(world.NowSec, e.EndSec - 0.35f);
                sink.SubmitHazard(HazardSpec.Circle(t.PosXZ, radius, snapStart, e.EndSec, HazardCertainty.AllyOwnedDynamic, e.TargetId, idBase ^ (uint)i, dangerWeight: 2.5f, actionId: actionId));
            }
        }

        private static void EmitStacks(in EncounterWorldView world, Entry[] entries, int count, float radius, uint actionId, ulong selfId, IMechanicSink sink, bool filterSamePlatform)
        {
            Span<int> validIdx = stackalloc int[8];
            Span<Vector2> targetPos = stackalloc Vector2[8];
            Span<ulong> targetIds = stackalloc ulong[8];
            Span<PartyPosition> carrierPositions = stackalloc PartyPosition[8];
            var validCount = 0;
            var selfValidIdx = -1;
            var selfWest = world.Player.PosXZ.X < ArenaCenter.X;

            for (var i = 0; i < count && validCount < 8; i++)
            {
                ref readonly var e = ref entries[i];
                if (!world.TryFindActor(e.TargetId, out var t) || t.IsDead)
                    continue;
                if (filterSamePlatform && (t.PosXZ.X < ArenaCenter.X) != selfWest)
                    continue;
                if (e.TargetId == selfId)
                    selfValidIdx = validCount;
                validIdx[validCount] = i;
                targetPos[validCount] = t.PosXZ;
                targetIds[validCount] = e.TargetId;
                carrierPositions[validCount] = t.PartyPosition;
                validCount++;
            }

            if (validCount == 0)
                return;

            var selfSlot = world.PlayerSlot;
            var platformMask = PartyBitMask.All8;
            if (filterSamePlatform)
            {
                platformMask = PartyBitMask.Empty;
                for (var p = 0; p < world.Party.Length; p++)
                {
                    ref readonly var m = ref world.Party[p];
                    var slot = m.PartySlot >= 0 ? m.PartySlot : p;
                    if ((uint)slot < 8u && !m.IsDead && (m.PosXZ.X < ArenaCenter.X) == selfWest)
                        platformMask = platformMask.With(slot);
                }
                if (platformMask.IsEmpty && selfSlot >= 0)
                    platformMask = PartyBitMask.FromSlot(selfSlot);
            }

            if (selfValidIdx >= 0)
            {
                Span<Vector2> otherCenters = stackalloc Vector2[8];
                var otherCount = 0;
                for (var v = 0; v < validCount; v++)
                {
                    if (v == selfValidIdx)
                        continue;
                    ref readonly var other = ref entries[validIdx[v]];
                    otherCenters[otherCount++] = targetPos[v];
                    var hazStart = MathF.Max(world.NowSec, other.EndSec - 0.35f);
                    sink.SubmitHazard(HazardSpec.Circle(
                        targetPos[v],
                        radius,
                        hazStart,
                        other.EndSec,
                        HazardCertainty.DeterministicStatic,
                        other.TargetId,
                        actionId ^ unchecked((uint)other.TargetId),
                        dangerWeight: 2.5f,
                        actionId: actionId));
                }

                ref readonly var selfEntry = ref entries[validIdx[selfValidIdx]];
                var selfAllowedGroup = PartyGroupHelper.TryResolveCarrierGroupMask(
                    PartyGroupingMode.Auto, carrierPositions[..validCount], selfValidIdx, out var selfGm)
                    ? selfGm
                    : PartyPositionMask.All;
                if (StackGatherHelper.TryResolveSelfGatherTarget(
                        in world,
                        radius,
                        PartyBitMask.Empty,
                        targetIds[..validCount],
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
                        TargetPartyMask = selfSlot >= 0 ? PartyBitMask.FromSlot(selfSlot) : PartyBitMask.All8,
                        Weight = 4f,
                        StartSec = selfEntry.StartSec,
                        EndSec = selfEntry.EndSec,
                        IsMandatory = true
                    });
                }
                return;
            }

            var goalRadius = MathF.Max(1f, radius * 0.8f);
            if (validCount == 1)
            {
                ref readonly var s = ref entries[validIdx[0]];
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.StackOnAlly,
                    TargetXZ = targetPos[0],
                    RadiusYalms = goalRadius,
                    TargetEntityId = s.TargetId,
                    TargetPartyMask = platformMask,
                    Weight = 4f,
                    StartSec = s.StartSec,
                    EndSec = s.EndSec,
                    IsMandatory = true
                });
                return;
            }

            var stackSlots = default(SlotCandidateBuffer8);
            var slotAllowed = platformMask;
            var earliestEndSec = float.PositiveInfinity;
            var selfPosBit = world.Player.PartyPosition != PartyPosition.None
                ? world.Player.PartyPosition.ToMask()
                : PartyPositionMask.None;
            var myCarrierIdx = -1;
            var hasGrouping = false;

            for (var v = 0; v < validCount; v++)
            {
                ref readonly var s = ref entries[validIdx[v]];
                if (s.EndSec < earliestEndSec)
                    earliestEndSec = s.EndSec;
                if (world.TryFindPartySlot(s.TargetId, out var cSlot) && cSlot != selfSlot)
                    slotAllowed = slotAllowed.Without(cSlot);

                var resolved = PartyGroupHelper.TryResolveCarrierGroupMask(
                    PartyGroupingMode.Auto, carrierPositions[..validCount], v, out var groupMask);
                if (resolved)
                {
                    hasGrouping = true;
                    if (selfPosBit != PartyPositionMask.None && (groupMask & selfPosBit) != PartyPositionMask.None)
                        myCarrierIdx = v;
                }

                stackSlots[v] = new SlotCandidateSpec
                {
                    SlotIndex = (byte)v,
                    AnchorXZ = targetPos[v],
                    CoreRadiusYalms = goalRadius,
                    AllowedPositions = resolved ? groupMask : PartyPositionMask.All,
                    IsVitalSlot = true
                };
            }

            if (hasGrouping && myCarrierIdx >= 0)
            {
                for (var v = 0; v < validCount; v++)
                {
                    if (v == myCarrierIdx)
                        continue;
                    ref readonly var opp = ref entries[validIdx[v]];
                    var oppStart = MathF.Max(world.NowSec, opp.EndSec - 0.35f);
                    sink.SubmitHazard(HazardSpec.Circle(
                        targetPos[v],
                        radius,
                        oppStart,
                        opp.EndSec,
                        HazardCertainty.DeterministicStatic,
                        opp.TargetId,
                        actionId ^ unchecked((uint)opp.TargetId),
                        dangerWeight: 2.5f,
                        actionId: actionId));
                }
            }

            sink.SubmitSlotAssignment(new SlotAssignmentSpec
            {
                RuleId = actionId,
                StageIndex = 0,
                Mode = SlotAssignmentMode.RoleBalancedPairStack,
                SlotCount = (byte)validCount,
                Slots = stackSlots,
                ResolveAtSec = earliestEndSec,
                AllowedPartyMask = slotAllowed
            });
        }

        private static void UpsertEntry(Entry[] entries, ref int count, ulong targetId, float startSec, float endSec, int hits)
        {
            for (var i = 0; i < count; i++)
            {
                if (entries[i].TargetId == targetId)
                {
                    entries[i].StartSec = startSec;
                    entries[i].EndSec = endSec;
                    entries[i].RemainingHits = hits;
                    return;
                }
            }
            if (count < entries.Length)
                entries[count++] = new Entry { TargetId = targetId, StartSec = startSec, EndSec = endSec, RemainingHits = hits };
        }

        private static void RemoveByTarget(Entry[] entries, ref int count, ulong targetId)
        {
            if (targetId == 0UL)
                return;
            for (var i = count - 1; i >= 0; i--)
            {
                if (entries[i].TargetId == targetId)
                    RemoveAt(entries, ref count, i);
            }
        }

        private static void DecrementHit(Entry[] entries, ref int count, ulong targetId, float nextEndSec)
        {
            for (var i = count - 1; i >= 0; i--)
            {
                if (targetId != 0UL && entries[i].TargetId != targetId)
                    continue;
                entries[i].RemainingHits--;
                entries[i].EndSec = nextEndSec;
                if (entries[i].RemainingHits <= 0)
                    RemoveAt(entries, ref count, i);
                if (targetId != 0UL)
                    return;
            }
        }

        private static void PruneExpired(Entry[] entries, ref int count, float nowSec)
        {
            for (var i = count - 1; i >= 0; i--)
            {
                if (nowSec > entries[i].EndSec + 0.5f)
                    RemoveAt(entries, ref count, i);
            }
        }

        private static void RemoveAt(Entry[] entries, ref int count, int index)
        {
            var rem = count - index - 1;
            if (rem > 0)
                Array.Copy(entries, index + 1, entries, index, rem);
            entries[--count] = default;
        }

        private void RemoveAtomicAt(int index)
        {
            var rem = _atomicSpreadCount - index - 1;
            if (rem > 0)
            {
                Array.Copy(_atomicSpreads, index + 1, _atomicSpreads, index, rem);
                Array.Copy(_atomicBaitCounts, index + 1, _atomicBaitCounts, index, rem);
            }
            _atomicSpreads[--_atomicSpreadCount] = default;
            _atomicBaitCounts[_atomicSpreadCount] = 0;
        }
    }

    private sealed class MultiRectAoeComponent : EncounterComponent
    {
        private struct CastEntry
        {
            public ulong CasterId;
            public uint ActionId;
            public uint HazardId;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float StartSec;
            public float EndSec;
        }

        private readonly uint[] _actionIds;
        private readonly float _lengthFront;
        private readonly float _halfWidth;
        private readonly float _lengthBack;
        private readonly int _maxDanger;
        private readonly float _defaultDurationSec;
        private readonly CastEntry[] _casts = new CastEntry[24];
        private int _count;
        private uint _seq = 1u;

        public MultiRectAoeComponent(
            EncounterModule module,
            uint[] actionIds,
            float lengthFront,
            float halfWidth,
            float lengthBack,
            int maxDanger,
            float defaultDurationSec)
            : base(module)
        {
            _actionIds = actionIds;
            _lengthFront = lengthFront;
            _halfWidth = halfWidth;
            _lengthBack = lengthBack;
            _maxDanger = maxDanger;
            _defaultDurationSec = defaultDurationSec;
        }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            Array.Clear(_casts, 0, _count);
            _count = 0;
            _seq = 1u;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            for (var i = 0; i < _actionIds.Length; i++)
                sink.RegisterOwnedActionId(_actionIds[i]);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (!Matches(cast.ActionId) || _count >= _casts.Length)
                return;
            var end = cast.EndSec > nowSec ? cast.EndSec : nowSec + _defaultDurationSec;
            var entry = new CastEntry
            {
                CasterId = caster.EntityId,
                ActionId = cast.ActionId,
                HazardId = cast.ActionId ^ (_seq++ * 2654435761u),
                OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                FacingRad = cast.RotationRad,
                StartSec = MathF.Max(nowSec, end - 0.35f),
                EndSec = end
            };
            // Insertion sort by EndSec ascending so earliest wave is always active.
            var pos = _count++;
            while (pos > 0 && _casts[pos - 1].EndSec > entry.EndSec)
            {
                _casts[pos] = _casts[pos - 1];
                pos--;
            }
            _casts[pos] = entry;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (!Matches(cast.ActionId))
                return;
            for (var i = _count - 1; i >= 0; i--)
            {
                if (_casts[i].CasterId == caster.EntityId)
                    RemoveAt(i);
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _casts[i].EndSec + 0.15f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0)
                return;
            var earliestEnd = _casts[0].EndSec;
            for (var i = 0; i < _count; i++)
            {
                ref readonly var c = ref _casts[i];
                var isActive = i < _maxDanger || (c.EndSec - earliestEnd) <= 1.0f;
                var spec = HazardSpec.Rect(c.OriginXZ, c.FacingRad, _lengthFront, _halfWidth, c.StartSec, c.EndSec, _lengthBack, ownerEntityId: c.CasterId, id: c.HazardId, dangerWeight: isActive ? 2.5f : 1f, actionId: c.ActionId);
                if (isActive)
                    sink.SubmitHazard(in spec);
                else
                    sink.SubmitFutureHazard(in spec);
            }
        }

        private bool Matches(uint aid)
        {
            for (var i = 0; i < _actionIds.Length; i++)
            {
                if (_actionIds[i] == aid)
                    return true;
            }
            return false;
        }

        private void RemoveAt(int index)
        {
            var rem = _count - index - 1;
            if (rem > 0)
                Array.Copy(_casts, index + 1, _casts, index, rem);
            _casts[--_count] = default;
        }
    }

    private sealed class MultiConeAoeComponent : EncounterComponent
    {
        private struct CastEntry
        {
            public ulong CasterId;
            public uint ActionId;
            public uint HazardId;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float StartSec;
            public float EndSec;
        }

        private readonly uint[] _actionIds;
        private readonly float _radius;
        private readonly float _halfAngleRad;
        private readonly float _defaultDurationSec;
        private readonly CastEntry[] _casts = new CastEntry[8];
        private int _count;
        private uint _seq = 1u;

        public MultiConeAoeComponent(EncounterModule module, uint[] actionIds, float radius, float halfAngleRad, float defaultDurationSec) : base(module)
        {
            _actionIds = actionIds;
            _radius = radius;
            _halfAngleRad = halfAngleRad;
            _defaultDurationSec = defaultDurationSec;
        }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            Array.Clear(_casts, 0, _count);
            _count = 0;
            _seq = 1u;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            for (var i = 0; i < _actionIds.Length; i++)
                sink.RegisterOwnedActionId(_actionIds[i]);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (!Matches(cast.ActionId) || _count >= _casts.Length)
                return;
            var end = cast.EndSec > nowSec ? cast.EndSec : nowSec + _defaultDurationSec;
            _casts[_count++] = new CastEntry
            {
                CasterId = caster.EntityId,
                ActionId = cast.ActionId,
                HazardId = cast.ActionId ^ (_seq++ * 2654435761u),
                OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                FacingRad = cast.RotationRad,
                StartSec = MathF.Max(nowSec, end - 0.35f),
                EndSec = end
            };
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (!Matches(cast.ActionId))
                return;
            for (var i = _count - 1; i >= 0; i--)
            {
                if (_casts[i].CasterId == caster.EntityId)
                    RemoveAt(i);
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _casts[i].EndSec + 0.15f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _count; i++)
            {
                ref readonly var c = ref _casts[i];
                sink.SubmitHazard(HazardSpec.Cone(c.OriginXZ, c.FacingRad, _radius, _halfAngleRad, c.StartSec, c.EndSec, ownerEntityId: c.CasterId, id: c.HazardId, dangerWeight: 2.5f, actionId: c.ActionId));
            }
        }

        private bool Matches(uint aid)
        {
            for (var i = 0; i < _actionIds.Length; i++)
            {
                if (_actionIds[i] == aid)
                    return true;
            }
            return false;
        }

        private void RemoveAt(int index)
        {
            var rem = _count - index - 1;
            if (rem > 0)
                Array.Copy(_casts, index + 1, _casts, index, rem);
            _casts[--_count] = default;
        }
    }

    private sealed class GreatWallOfFireComponent : EncounterComponent
    {
        private bool _active;
        private ulong _casterId;
        private Vector2 _originXZ;
        private float _endSec;
        private int _resolvedHits;
        private ulong _resolvedTarget1;

        public GreatWallOfFireComponent(EncounterModule module) : base(module) { }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            _active = false;
            _casterId = 0UL;
            _originXZ = ArenaCenter;
            _endSec = 0f;
            _resolvedHits = 0;
            _resolvedTarget1 = 0UL;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidGreatWallOfFire);
            sink.RegisterOwnedActionId(AidGreatWallOfFire1);
            sink.RegisterOwnedActionId(AidGreatWallOfFire2);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidGreatWallOfFire)
                return;
            _active = true;
            _casterId = caster.EntityId;
            _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var castEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
            _endSec = castEnd + 0.6f;
            _resolvedHits = 0;
            _resolvedTarget1 = 0UL;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (!_active || cast.ActionId != AidGreatWallOfFire1)
                return;
            _resolvedHits++;
            if (_resolvedTarget1 == 0UL && cast.TargetEntityId != 0UL)
                _resolvedTarget1 = cast.TargetEntityId;
            if (_resolvedHits >= 2)
                Reset();
            else
                _endSec = MathF.Min(_endSec, nowSec + 0.35f);
        }

        public override void Update(in EncounterWorldView world)
        {
            if (!_active)
                return;
            if (_casterId != 0UL && world.TryFindActor(_casterId, out var c))
                _originXZ = c.PosXZ;
            if (world.NowSec > _endSec + 1.0f)
                Reset();
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;

            var selfId = world.Player.EntityId;
            var end = MathF.Max(_endSec, world.NowSec + 0.3f);
            var snapStart = MathF.Max(world.NowSec, end - 0.35f);

            for (var i = 0; i < world.Party.Length; i++)
            {
                ref readonly var p = ref world.Party[i];
                if (p.EntityId == 0UL || p.IsDead || p.Role != JobRole.Tank)
                    continue;
                if (p.EntityId == _resolvedTarget1)
                    continue;

                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.TankBuster,
                    SourceEntityId = _casterId,
                    TargetEntityId = p.EntityId,
                    ActionOrStatusId = AidGreatWallOfFire,
                    TriggerAtSec = end,
                    Severity = 4,
                    HintCode = "great_wall_of_fire"
                });

                if (p.EntityId == selfId)
                    continue;

                var facing = MechanicsMath.FacingBetween(_originXZ, p.PosXZ);
                sink.SubmitHazard(HazardSpec.Rect(
                    _originXZ, facing, 60f, 3f, snapStart, end,
                    certainty: HazardCertainty.AllyOwnedDynamic, ownerEntityId: p.EntityId,
                    id: AidGreatWallOfFire1 ^ unchecked((uint)p.EntityId),
                    dangerWeight: 4f, actionId: AidGreatWallOfFire1));
            }
        }
    }

    private sealed class ArcadionAvalancheComponent : EncounterComponent
    {
        private struct CastEntry
        {
            public ulong CasterId;
            public uint ActionId;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float EndSec;
            public bool IsSmash;
        }

        private readonly CastEntry[] _casts = new CastEntry[8];
        private int _count;

        public bool HasSafePlatform { get; private set; }
        public bool SafePlatformWest { get; private set; }

        public ArcadionAvalancheComponent(EncounterModule module) : base(module) { }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            Array.Clear(_casts, 0, _count);
            _count = 0;
            HasSafePlatform = false;
            SafePlatformWest = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidArcadionAvalanchePick1);
            sink.RegisterOwnedActionId(AidArcadionAvalancheSmash1);
            sink.RegisterOwnedActionId(AidArcadionAvalanchePick2);
            sink.RegisterOwnedActionId(AidArcadionAvalancheSmash2);
            sink.RegisterOwnedActionId(AidArcadionAvalanchePick3);
            sink.RegisterOwnedActionId(AidArcadionAvalancheSmash3);
            sink.RegisterOwnedActionId(AidArcadionAvalanchePick4);
            sink.RegisterOwnedActionId(AidArcadionAvalancheSmash4);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var aid = cast.ActionId;
            var isPick = aid is AidArcadionAvalanchePick1 or AidArcadionAvalanchePick2 or AidArcadionAvalanchePick3 or AidArcadionAvalanchePick4;
            var isSmash = aid is AidArcadionAvalancheSmash1 or AidArcadionAvalancheSmash2 or AidArcadionAvalancheSmash3 or AidArcadionAvalancheSmash4;
            if (!isPick && !isSmash)
                return;

            if (aid is AidArcadionAvalanchePick1 or AidArcadionAvalanchePick2)
            {
                SafePlatformWest = false;
                HasSafePlatform = true;
            }
            else if (aid is AidArcadionAvalanchePick3 or AidArcadionAvalanchePick4)
            {
                SafePlatformWest = true;
                HasSafePlatform = true;
            }

            if (_count < _casts.Length)
            {
                _casts[_count++] = new CastEntry
                {
                    CasterId = caster.EntityId,
                    ActionId = aid,
                    OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                    FacingRad = cast.RotationRad,
                    EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 15.5f,
                    IsSmash = isSmash
                };
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (_casts[i].CasterId == caster.EntityId && _casts[i].ActionId == cast.ActionId)
                    RemoveAt(i);
            }
            if (_count == 0)
                HasSafePlatform = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _casts[i].EndSec + 0.5f)
                    RemoveAt(i);
            }
            if (_count == 0)
                HasSafePlatform = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _count; i++)
            {
                ref readonly var c = ref _casts[i];
                if (!c.IsSmash)
                    continue;
                var startSec = MathF.Max(world.NowSec, c.EndSec - 0.35f);
                var spec = HazardSpec.Rect(c.OriginXZ, c.FacingRad, 40f, 20f, startSec, c.EndSec, 0f, ownerEntityId: c.CasterId, id: c.ActionId ^ (uint)i, dangerWeight: 5f, actionId: c.ActionId);
                if (c.EndSec - world.NowSec <= 5f)
                    sink.SubmitHazard(in spec);
                else
                    sink.SubmitFutureHazard(in spec);
            }
        }

        private void RemoveAt(int index)
        {
            var rem = _count - index - 1;
            if (rem > 0)
                Array.Copy(_casts, index + 1, _casts, index, rem);
            _casts[--_count] = default;
        }
    }

    private sealed class CometTetherComponent : EncounterComponent
    {
        private readonly TetherComponent _inner;

        public CometTetherComponent(EncounterModule module) : base(module)
        {
            _inner = new TetherComponent(module, TetherComet, TetherMechanicKind.InterceptTether, 10f, 8f, tanksOnlyIntercept: true);
        }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset() => _inner.Reset();

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            _inner.RegisterOwnedIds(sink);
            sink.RegisterOwnedActionId(AidForegoneFatality);
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec) => _inner.OnTethered(in source, in tether, nowSec);
        public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec) => _inner.OnUntethered(in source, in tether, nowSec);
        public override void Update(in EncounterWorldView world) => _inner.Update(in world);

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_inner.TetherCount > 0)
            {
                var cometOpt = Module.ActiveStrategy.GetOption("p2.comet", "std_comet");
                var hintCode = string.Equals(cometOpt, "jp_outer_comet", StringComparison.OrdinalIgnoreCase)
                    ? "comet_tether_tb_outer"
                    : string.Equals(cometOpt, "cn_moogle_comet", StringComparison.OrdinalIgnoreCase)
                        ? "comet_tether_tb_cn"
                        : "comet_tether_tb";
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.TankBuster,
                    ActionOrStatusId = AidForegoneFatality,
                    TriggerAtSec = world.NowSec + 3f,
                    Severity = 4,
                    HintCode = hintCode
                });
            }
            _inner.Emit(in world, sink);
        }
    }

    private sealed class TripleTyrannhilationComponent : EncounterComponent
    {
        private const float InvalidPosEpsilonSq = 0.01f;

        private readonly ulong[] _consumedIds = new ulong[8];
        private int _consumedCount;
        private bool _cometsVisible = true;
        private bool _losActive;
        private ulong _casterId;
        private Vector2 _originXZ;
        private float _endSec;

        public TripleTyrannhilationComponent(EncounterModule module) : base(module) { }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            _consumedCount = 0;
            _cometsVisible = true;
            _losActive = false;
            _casterId = 0UL;
            _originXZ = ArenaCenter;
            _endSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidFearsomeFireball);
            sink.RegisterOwnedActionId(AidTripleTyrannhilation2);
            sink.RegisterOwnedActionId(AidShockwave);
            sink.RegisterOwnedActionId(AidCometExplosion);
            sink.RegisterOwnedActionId(AidCometDestroyed);
            sink.RegisterOwnedActionId(AidTripleTyrannhilationEnd);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidTripleTyrannhilation2)
            {
                _consumedCount = 0;
                _losActive = true;
                _cometsVisible = true;
                _casterId = caster.EntityId;
                _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _endSec = cast.EndSec > nowSec ? cast.EndSec + 1.2f : nowSec + 9.2f;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidCometExplosion:
                case AidCometDestroyed:
                    MarkConsumed(caster.EntityId);
                    if (cast.TargetEntityId != 0UL)
                        MarkConsumed(cast.TargetEntityId);
                    break;
                case AidShockwave:
                    if (_losActive)
                        _endSec = nowSec + 1.6f;
                    break;
                case AidTripleTyrannhilationEnd:
                    _losActive = false;
                    _cometsVisible = false;
                    break;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_losActive && world.NowSec > _endSec + 2f)
                _losActive = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_cometsVisible && !_losActive)
                return;

            var blockers = default(LineOfSightBlockerBuffer16);
            byte blockerCount = 0;

            for (var i = 0; i < world.Actors.Length && blockerCount < LineOfSightShelterSpec.MaxBlockers; i++)
            {
                ref readonly var a = ref world.Actors[i];
                if (a.DataId != OidComet || a.IsDead)
                    continue;
                if (Vector2.DistanceSquared(a.PosXZ, ArenaCenter) < InvalidPosEpsilonSq)
                    continue;
                if (IsConsumed(a.EntityId))
                    continue;

                var radius = a.HitboxRadius > 0.1f ? a.HitboxRadius : 2.16f;
                blockers[blockerCount++] = new LineOfSightBlocker(a.PosXZ, radius);

                sink.SubmitRadarMarker(new RadarMarkerSpec
                {
                    Id = OidComet ^ (uint)blockerCount,
                    Kind = RadarMarkerKind.CircleRing,
                    PosXZ = a.PosXZ,
                    RadiusYalms = radius,
                    Label = "COMET"
                });
            }

            if (!_losActive || blockerCount == 0)
                return;

            var endSec = MathF.Max(world.NowSec + 0.1f, _endSec);
            var spec = new LineOfSightShelterSpec
            {
                Id = AidTripleTyrannhilation2,
                Mode = LineOfSightMode.Radial,
                OriginXZ = _originXZ,
                MaxRangeYalms = 60f,
                StartSec = MathF.Max(world.NowSec, endSec - 0.5f),
                EndSec = endSec,
                SafeInsideHitbox = false,
                BlockersImpassable = true,
                DangerWeight = 6f,
                OwnerEntityId = _casterId,
                TargetPartyMask = PartyBitMask.All8,
                Blockers = blockers,
                BlockerCount = blockerCount
            };
            sink.SubmitLineOfSightShelter(in spec);
        }

        private void MarkConsumed(ulong id)
        {
            if (id == 0UL || _consumedCount >= _consumedIds.Length || IsConsumed(id))
                return;
            _consumedIds[_consumedCount++] = id;
        }

        private bool IsConsumed(ulong id)
        {
            for (var i = 0; i < _consumedCount; i++)
            {
                if (_consumedIds[i] == id)
                    return true;
            }
            return false;
        }
    }

    private sealed class StretchTethersComponent : EncounterComponent
    {
        private struct Entry
        {
            public ulong SourceId;
            public ulong TargetId;
            public uint TetherId;
            public float StartSec;
            public float EndSec;
        }

        private readonly ArenaChangesComponent _arena;
        private readonly Entry[] _entries = new Entry[8];
        private int _count;

        public bool HasActiveTethers => _count > 0;

        public StretchTethersComponent(EncounterModule module, ArenaChangesComponent arena) : base(module)
        {
            _arena = arena;
        }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            Array.Clear(_entries, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidMajesticMeteowrathFirst);
            sink.RegisterOwnedActionId(AidMajesticMeteowrathSecond);
            sink.RegisterOwnedTetherId(TetherShort);
            sink.RegisterOwnedTetherId(TetherLong);
        }

        public bool TryGetTetherSourceOn(ulong playerId, out ulong sourceId)
        {
            for (var i = 0; i < _count; i++)
            {
                if (_entries[i].TargetId == playerId)
                {
                    sourceId = _entries[i].SourceId;
                    return true;
                }
            }
            sourceId = 0UL;
            return false;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            float syncEnd = 0f;
            if (cast.ActionId == AidFireBreath)
                syncEnd = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 9f) + 1.2f;
            else if (cast.ActionId is AidTwoWayFireballStart or AidFourWayFireballStart)
                syncEnd = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 7f) + 1.0f;

            if (syncEnd > 0f)
            {
                for (var i = 0; i < _count; i++)
                    _entries[i].EndSec = syncEnd;
            }
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId is not (TetherShort or TetherLong))
                return;

            var defaultDur = _arena.CurrentMode == 0x02u ? 27.0f : 14.0f;
            for (var i = 0; i < _count; i++)
            {
                if (_entries[i].SourceId == source.EntityId && _entries[i].TargetId == tether.TargetEntityId)
                {
                    _entries[i].TetherId = tether.TetherId;
                    _entries[i].StartSec = nowSec;
                    _entries[i].EndSec = nowSec + defaultDur;
                    return;
                }
            }

            if (_count < _entries.Length)
            {
                _entries[_count++] = new Entry
                {
                    SourceId = source.EntityId,
                    TargetId = tether.TargetEntityId,
                    TetherId = tether.TetherId,
                    StartSec = nowSec,
                    EndSec = nowSec + defaultDur
                };
            }
        }

        public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (_entries[i].SourceId == source.EntityId
                    && (tether.TargetEntityId == 0UL || _entries[i].TargetId == tether.TargetEntityId)
                    && (tether.TetherId == 0u || _entries[i].TetherId == tether.TetherId))
                {
                    RemoveAt(i);
                }
            }
        }

        public bool IsPlayerTethered(ulong playerId) => TryGetTetherSourceOn(playerId, out _);

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidMajesticMeteowrathFirst or AidMajesticMeteowrathSecond)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_entries[i].SourceId == caster.EntityId
                        && (cast.TargetEntityId == 0UL || _entries[i].TargetId == cast.TargetEntityId))
                    {
                        RemoveAt(i);
                    }
                }
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _entries[i].StartSec + 32f || world.NowSec > _entries[i].EndSec + 2f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var selfId = world.Player.EntityId;
            var arena = world.Arena;
            var halfW = arena.HalfWidthOrRadius > 1f ? arena.HalfWidthOrRadius : 20f;
            var halfL = arena.HalfLength > 1f ? arena.HalfLength : halfW;
            var minX = arena.CenterXZ.X - halfW;
            var maxX = arena.CenterXZ.X + halfW;
            var minZ = arena.CenterXZ.Y - halfL;
            var maxZ = arena.CenterXZ.Y + halfL;

            for (var i = 0; i < _count; i++)
            {
                ref readonly var e = ref _entries[i];
                if (!world.TryFindActor(e.SourceId, out var src) || !world.TryFindActor(e.TargetId, out var dst))
                    continue;

                var endSec = MathF.Max(e.EndSec, world.NowSec + 0.35f);

                sink.SubmitRadarMarker(new RadarMarkerSpec
                {
                    Id = (uint)(9100 + i),
                    Kind = RadarMarkerKind.LineLink,
                    PosXZ = src.PosXZ,
                    SecondaryXZ = dst.PosXZ,
                    Label = e.TetherId == TetherShort ? "STRETCH" : "LONG"
                });

                if (e.TargetId == selfId)
                {
                    if (e.TetherId == TetherShort)
                    {
                        var dx = MathF.Max(MathF.Abs(src.PosXZ.X - minX), MathF.Abs(maxX - src.PosXZ.X));
                        var dz = MathF.Max(MathF.Abs(src.PosXZ.Y - minZ), MathF.Abs(maxZ - src.PosXZ.Y));
                        var maxReach = MathF.Sqrt((dx * dx) + (dz * dz));
                        var minDist = Math.Clamp(maxReach - 1.5f, 15f, 40f);
                        sink.SubmitCoupledBand(new CoupledBandSpec
                        {
                            RuleId = 9100u ^ e.TetherId,
                            Kind = CoupledBandKind.PairDistanceBand,
                            PartnerEntityId = e.SourceId,
                            AnchorXZ = src.PosXZ,
                            MinDistanceYalms = minDist,
                            StartSec = e.StartSec,
                            EndSec = endSec,
                            Weight = 7f
                        });
                    }
                    continue;
                }

                var facing = MechanicsMath.FacingBetween(src.PosXZ, dst.PosXZ);
                var tetherStart = MathF.Max(world.NowSec, endSec - 0.35f);
                sink.SubmitHazard(HazardSpec.Rect(
                    src.PosXZ, facing, 70f, 5f, tetherStart, endSec,
                    certainty: HazardCertainty.AllyOwnedDynamic, ownerEntityId: e.TargetId, id: 9200u ^ (uint)i, dangerWeight: 3f,
                    actionId: e.TetherId == TetherShort ? AidMajesticMeteowrathFirst : AidMajesticMeteowrathSecond));
            }
        }

        private void RemoveAt(int index)
        {
            var rem = _count - index - 1;
            if (rem > 0)
                Array.Copy(_entries, index + 1, _entries, index, rem);
            _entries[--_count] = default;
        }
    }

    private sealed class PhaseGatedFireBreathComponent : EncounterComponent
    {
        private readonly ulong[] _targets = new ulong[8];
        private readonly float[] _endSecs = new float[8];
        private int _count;
        private bool _splitArenaActive;

        public bool HasActiveIcons => _count > 0;

        public PhaseGatedFireBreathComponent(EncounterModule module) : base(module) { }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            _count = 0;
            _splitArenaActive = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedHeadmarkerId(IconCosmicKiss);
            sink.RegisterOwnedActionId(AidFireBreath1);
        }

        public bool HasFireIcon(ulong playerId)
        {
            for (var i = 0; i < _count; i++)
            {
                if (_targets[i] == playerId)
                    return true;
            }
            return false;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidMajesticMeteor)
                _splitArenaActive = true;
            else if (cast.ActionId == AidEclipticStampede)
            {
                _splitArenaActive = false;
                _count = 0;
            }
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (!_splitArenaActive || iconId != IconCosmicKiss)
                return;
            var tgt = targetEntityId != 0UL ? targetEntityId : actor.EntityId;
            if (tgt == 0UL || _count >= _targets.Length)
                return;
            for (var i = 0; i < _count; i++)
            {
                if (_targets[i] == tgt)
                {
                    _endSecs[i] = nowSec + 9f;
                    return;
                }
            }
            _targets[_count] = tgt;
            _endSecs[_count] = nowSec + 9f;
            _count++;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidFireBreath1)
                _count = 0;
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _endSecs[i] + 0.5f)
                {
                    var rem = _count - i - 1;
                    if (rem > 0)
                    {
                        Array.Copy(_targets, i + 1, _targets, i, rem);
                        Array.Copy(_endSecs, i + 1, _endSecs, i, rem);
                    }
                    _count--;
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0 || !world.HasPrimaryBoss)
                return;
            var bossPos = world.PrimaryBoss.PosXZ;
            var selfId = world.Player.EntityId;

            for (var i = 0; i < _count; i++)
            {
                var tid = _targets[i];
                if (tid == selfId || !world.TryFindActor(tid, out var target) || target.IsDead)
                    continue;
                var facing = MechanicsMath.FacingBetween(bossPos, target.PosXZ);
                var snapStart = MathF.Max(world.NowSec, _endSecs[i] - 0.35f);
                sink.SubmitHazard(HazardSpec.Rect(
                    bossPos, facing, 60f, 3f, snapStart, _endSecs[i],
                    certainty: HazardCertainty.AllyOwnedDynamic, ownerEntityId: tid, id: AidFireBreath1 ^ (uint)i, dangerWeight: 2.5f, actionId: AidFireBreath1));
            }
        }
    }

    private sealed class MeteorainPortalsComponent : EncounterComponent
    {
        private static readonly Vector2 Portal16 = new(79f, 75f);
        private static readonly Vector2 Portal17 = new(89f, 75f);
        private static readonly Vector2 Portal18 = new(111f, 75f);
        private static readonly Vector2 Portal19 = new(121f, 75f);

        private static readonly Vector2 FireLeftLeftSafe0 = new(83f, 88f);
        private static readonly Vector2 FireLeftLeftSafe1 = new(83f, 112f);
        private static readonly Vector2 FireLeftRightSafe0 = new(85f, 88f);
        private static readonly Vector2 FireLeftRightSafe1 = new(85f, 112f);
        private static readonly Vector2 FireRightLeftSafe0 = new(115f, 88f);
        private static readonly Vector2 FireRightLeftSafe1 = new(115f, 112f);
        private static readonly Vector2 FireRightRightSafe0 = new(117f, 88f);
        private static readonly Vector2 FireRightRightSafe1 = new(117f, 112f);

        private static readonly Vector2 TetherLeftLeftSafe0 = new(83f, 80.5f);
        private static readonly Vector2 TetherLeftLeftSafe1 = new(83f, 119.5f);
        private static readonly Vector2 TetherLeftRightSafe0 = new(85f, 80.5f);
        private static readonly Vector2 TetherLeftRightSafe1 = new(85f, 119.5f);
        private static readonly Vector2 TetherRightLeftSafe0 = new(115f, 80.5f);
        private static readonly Vector2 TetherRightLeftSafe1 = new(115f, 119.5f);
        private static readonly Vector2 TetherRightRightSafe0 = new(117f, 80.5f);
        private static readonly Vector2 TetherRightRightSafe1 = new(117f, 119.5f);

        private readonly StretchTethersComponent _tethers;
        private readonly PhaseGatedFireBreathComponent _fireBreath;
        private byte _portalMask;
        private bool _armed;
        private float _activationSec;

        public MeteorainPortalsComponent(EncounterModule module, StretchTethersComponent tethers, PhaseGatedFireBreathComponent fireBreath)
            : base(module)
        {
            _tethers = tethers;
            _fireBreath = fireBreath;
        }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            _portalMask = 0;
            _armed = false;
            _activationSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidFireBreath);
            sink.RegisterOwnedActionId(AidMajesticMeteorain);
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            if (mapEffect.State != MapEffectPortalSpawn)
                return;
            switch (mapEffect.Index)
            {
                case 0x16: _portalMask |= 1 << 0; break;
                case 0x17: _portalMask |= 1 << 1; break;
                case 0x18: _portalMask |= 1 << 2; break;
                case 0x19: _portalMask |= 1 << 3; break;
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidFireBreath)
            {
                _armed = true;
                _activationSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 9f) + 1.2f;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidMajesticMeteorain)
            {
                _armed = false;
                _portalMask = 0;
            }
        }

        public bool TryGetFinalSafeSpot(in EncounterWorldView world, out Vector2 spot)
        {
            if (_portalMask == 0)
            {
                spot = default;
                return false;
            }

            DeterminePlatformSafeSides(out var leftLeftSafe, out var rightLeftSafe);
            var selfId = world.Player.EntityId;
            if (_tethers.TryGetTetherSourceOn(selfId, out var srcId) && world.TryFindActor(srcId, out var src))
            {
                spot = ChooseTetherSpot(src.PosXZ, leftLeftSafe, rightLeftSafe);
                return true;
            }

            if (_fireBreath.HasFireIcon(selfId))
            {
                var onLeft = world.Player.PosXZ.X < 100f;
                var leftSafe = onLeft ? leftLeftSafe : rightLeftSafe;
                var wantSouth = world.Player.PartyPosition is PartyPosition.H1 or PartyPosition.H2 or PartyPosition.D1 or PartyPosition.D2;
                if (onLeft)
                    spot = leftSafe ? (wantSouth ? FireLeftLeftSafe1 : FireLeftLeftSafe0) : (wantSouth ? FireLeftRightSafe1 : FireLeftRightSafe0);
                else
                    spot = leftSafe ? (wantSouth ? FireRightLeftSafe1 : FireRightLeftSafe0) : (wantSouth ? FireRightRightSafe1 : FireRightRightSafe0);
                return true;
            }

            spot = default;
            return false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_armed && _portalMask != 0)
            {
                var startSec = MathF.Max(world.NowSec, _activationSec - 0.5f);
                if ((_portalMask & (1 << 0)) != 0)
                    sink.SubmitHazard(HazardSpec.Rect(Portal16, 0f, 60f, 5f, startSec, _activationSec, id: AidMajesticMeteorain ^ 0x16u, dangerWeight: 3f, actionId: AidMajesticMeteorain));
                if ((_portalMask & (1 << 1)) != 0)
                    sink.SubmitHazard(HazardSpec.Rect(Portal17, 0f, 60f, 5f, startSec, _activationSec, id: AidMajesticMeteorain ^ 0x17u, dangerWeight: 3f, actionId: AidMajesticMeteorain));
                if ((_portalMask & (1 << 2)) != 0)
                    sink.SubmitHazard(HazardSpec.Rect(Portal18, 0f, 60f, 5f, startSec, _activationSec, id: AidMajesticMeteorain ^ 0x18u, dangerWeight: 3f, actionId: AidMajesticMeteorain));
                if ((_portalMask & (1 << 3)) != 0)
                    sink.SubmitHazard(HazardSpec.Rect(Portal19, 0f, 60f, 5f, startSec, _activationSec, id: AidMajesticMeteorain ^ 0x19u, dangerWeight: 3f, actionId: AidMajesticMeteorain));
            }

            if (_portalMask != 0 && TryGetFinalSafeSpot(in world, out var safeSpot))
            {
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = safeSpot,
                    RadiusYalms = 1f,
                    TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                    Weight = 4f,
                    StartSec = world.NowSec,
                    EndSec = _armed ? _activationSec : world.NowSec + 6f,
                    DeadbandYalms = 0.75f,
                    IsMandatory = false
                });
            }
        }

        private void DeterminePlatformSafeSides(out bool leftPlatformLeftSafe, out bool rightPlatformLeftSafe)
        {
            leftPlatformLeftSafe = (_portalMask & (1 << 1)) != 0;
            rightPlatformLeftSafe = (_portalMask & (1 << 3)) != 0;
            if ((_portalMask & (1 << 0)) != 0) leftPlatformLeftSafe = false;
            if ((_portalMask & (1 << 2)) != 0) rightPlatformLeftSafe = false;
        }

        private static Vector2 ChooseTetherSpot(Vector2 srcPos, bool leftLeftSafe, bool rightLeftSafe)
        {
            var wantSouth = srcPos.Y < 100f;
            var wantWest = srcPos.X > 125f;
            if (wantWest)
            {
                if (leftLeftSafe) return wantSouth ? TetherLeftLeftSafe1 : TetherLeftLeftSafe0;
                return wantSouth ? TetherLeftRightSafe1 : TetherLeftRightSafe0;
            }
            if (rightLeftSafe) return wantSouth ? TetherRightLeftSafe1 : TetherRightLeftSafe0;
            return wantSouth ? TetherRightRightSafe1 : TetherRightRightSafe0;
        }
    }

    private sealed class ExplosionTowersComponent : EncounterComponent
    {
        private readonly ArcadionAvalancheComponent _avalanche;
        private readonly MeteorainPortalsComponent _portals;
        private readonly StretchTethersComponent _tethers;
        private readonly PhaseGatedFireBreathComponent _fireBreath;
        private readonly ArenaChangesComponent _arena;

        private struct TowerEntry
        {
            public ulong CasterId;
            public Vector2 PosXZ;
            public float EndSec;
        }

        private readonly TowerEntry[] _towers = new TowerEntry[8];
        private int _count;
        private readonly bool[] _wentNorth = new bool[8];
        private readonly bool[] _directionKnown = new bool[8];
        private bool _tethersWereActive;
        private bool _fireWereActive;
        private bool _towersWereActive;
        private int _towerSet;

        public ExplosionTowersComponent(
            EncounterModule module,
            ArcadionAvalancheComponent avalanche,
            MeteorainPortalsComponent portals,
            StretchTethersComponent tethers,
            PhaseGatedFireBreathComponent fireBreath,
            ArenaChangesComponent arena)
            : base(module)
        {
            _avalanche = avalanche;
            _portals = portals;
            _tethers = tethers;
            _fireBreath = fireBreath;
            _arena = arena;
        }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            Array.Clear(_towers, 0, _count);
            Array.Clear(_wentNorth, 0, _wentNorth.Length);
            Array.Clear(_directionKnown, 0, _directionKnown.Length);
            _count = 0;
            _tethersWereActive = false;
            _fireWereActive = false;
            _towersWereActive = false;
            _towerSet = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidExplosionTower);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidExplosionTower || _count >= _towers.Length)
                return;
            _towers[_count++] = new TowerEntry
            {
                CasterId = caster.EntityId,
                PosXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 10f
            };
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidExplosionTower)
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
                if (world.NowSec > _towers[i].EndSec + 0.15f)
                    RemoveAt(i);
            }

            var tethersActive = _tethers.HasActiveTethers;
            if (_tethersWereActive && !tethersActive)
                CaptureQuadrants(in world);
            _tethersWereActive = tethersActive;

            var fireActive = _fireBreath.HasActiveIcons;
            if (_fireWereActive && !fireActive)
                CaptureQuadrants(in world);
            _fireWereActive = fireActive;

            var towersActive = _count > 0;
            if (!_towersWereActive && towersActive)
                _towerSet++;
            _towersWereActive = towersActive;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0)
                return;

            var selfPos = world.Player.PosXZ;
            var isSplitArena = _arena.CurrentMode == 0x02u;
            var selfWest = selfPos.X < 100f;

            // Never assign players across the X=100 split-arena void chasm.
            var samePlatformMask = PartyBitMask.All8;
            if (isSplitArena)
            {
                samePlatformMask = PartyBitMask.Empty;
                for (var p = 0; p < world.Party.Length; p++)
                {
                    ref readonly var m = ref world.Party[p];
                    var slot = m.PartySlot >= 0 ? m.PartySlot : p;
                    if ((uint)slot >= 8u || m.IsDead)
                        continue;
                    if ((m.PosXZ.X < 100f) == selfWest)
                        samePlatformMask = samePlatformMask.With(slot);
                }
                if (samePlatformMask.IsEmpty && world.PlayerSlot >= 0)
                    samePlatformMask = PartyBitMask.FromSlot(world.PlayerSlot);
            }

            var flatOpt = Module.ActiveStrategy.GetOption("p3.flatliner", "std_split");
            var preferG2West = string.Equals(flatOpt, "jp_west_east", StringComparison.OrdinalIgnoreCase);
            _ = string.Equals(flatOpt, "cn_moogle_split", StringComparison.OrdinalIgnoreCase) || preferG2West;
            // All three strategies (default, game8, cn_moogle) put MT/ST/D3/D4 North and H1/H2/D1/D2 South.
            var northRoleMask = PartyPositionMask.MT | PartyPositionMask.ST | PartyPositionMask.D3 | PartyPositionMask.D4;
            var southRoleMask = PartyPositionMask.H1 | PartyPositionMask.H2 | PartyPositionMask.D1 | PartyPositionMask.D2;

            var slots = default(SlotCandidateBuffer8);
            byte slotCount = 0;
            var earliest = float.MaxValue;

            for (var i = 0; i < _count; i++)
            {
                ref readonly var t = ref _towers[i];
                if (isSplitArena && (t.PosXZ.X < 100f) != selfWest)
                    continue;

                if (t.EndSec < earliest)
                    earliest = t.EndSec;

                if (slotCount < 8)
                {
                    var allowedPos = PartyPositionMask.All;
                    if (_towerSet <= 1)
                        allowedPos = t.PosXZ.Y < 100f ? northRoleMask : southRoleMask;

                    slots[slotCount] = new SlotCandidateSpec
                    {
                        SlotIndex = slotCount,
                        AnchorXZ = t.PosXZ,
                        CoreRadiusYalms = 4f,
                        AllowedPositions = allowedPos,
                        ForbiddenPartyMask = PartyBitMask.All8 & ~samePlatformMask,
                        IsVitalSlot = true,
                        MinSoakers = 2,
                        MaxSoakers = 2
                    };
                    slotCount++;
                }

                // Emit 20y radial knockback when player is standing inside/at tower
                if (Vector2.DistanceSquared(selfPos, t.PosXZ) <= 4.5f * 4.5f)
                {
                    sink.SubmitKinematicsOverride(new KinematicsSpec
                    {
                        Kind = KinematicsKind.Knockback,
                        OriginXZ = t.PosXZ,
                        DistanceYalms = 20f,
                        StartSec = world.NowSec,
                        EndSec = t.EndSec,
                        IsRadial = true,
                        ImmuneCanNegate = true,
                        TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8
                    });
                }
            }

            if (slotCount > 0)
            {
                sink.SubmitSlotAssignment(new SlotAssignmentSpec
                {
                    RuleId = AidExplosionTower ^ (isSplitArena && !selfWest ? 0x10u : 0u),
                    StageIndex = 0,
                    Mode = SlotAssignmentMode.RoleBalancedPairStack,
                    SlotCount = slotCount,
                    Slots = slots,
                    ResolveAtSec = earliest,
                    AllowedPartyMask = samePlatformMask
                });
            }

            // Tower stand-offset safe edge hint (ExplosionTowerHints)
            if (world.Player.PartyPosition != PartyPosition.None && world.PlayerSlot >= 0 && world.PlayerSlot < 8)
            {
                var roleNorth = (northRoleMask & world.Player.PartyPosition.ToMask()) != PartyPositionMask.None;
                bool north;
                if (_towerSet <= 1)
                    north = roleNorth;
                else if (_directionKnown[world.PlayerSlot])
                    north = _wentNorth[world.PlayerSlot];
                else
                    return;

                var west = selfWest;
                var found = false;
                var towerPos = Vector2.Zero;
                var towerEnd = earliest;

                for (var i = 0; i < _count; i++)
                {
                    var p = _towers[i].PosXZ;
                    if (isSplitArena && (p.X < 100f) != west)
                        continue;
                    if ((p.Y < 100f) != north)
                        continue;
                    towerPos = p;
                    towerEnd = _towers[i].EndSec;
                    found = true;
                    break;
                }

                if (found)
                {
                    var stand = towerPos;
                    if (_towerSet == 3 && _avalanche.HasSafePlatform)
                    {
                        var towerWest = towerPos.X < 100f;
                        if (towerWest != _avalanche.SafePlatformWest)
                            stand.X += towerWest ? 2.2f : -2.2f;
                        else
                            stand.Y += north ? 2.2f : -2.2f;
                    }
                    else
                    {
                        var crossPlatform = _portals.TryGetFinalSafeSpot(in world, out var safe) && (safe.X < 100f) != west;
                        if (crossPlatform)
                            stand.X += west ? 2.2f : -2.2f;
                        else
                            stand.Y += north ? 2.2f : -2.2f;
                    }

                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.SoakDisk,
                        TargetXZ = stand,
                        RadiusYalms = 0.6f,
                        TargetPartyMask = PartyBitMask.FromSlot(world.PlayerSlot),
                        Weight = 6f,
                        StartSec = world.NowSec,
                        EndSec = towerEnd,
                        DeadbandYalms = 0.3f,
                        IsMandatory = true
                    });
                }
            }
        }

        private void CaptureQuadrants(in EncounterWorldView world)
        {
            for (var i = 0; i < world.Party.Length; i++)
            {
                ref readonly var m = ref world.Party[i];
                var slot = m.PartySlot >= 0 ? m.PartySlot : i;
                if ((uint)slot >= 8u)
                    continue;
                _wentNorth[slot] = m.PosXZ.Y < 100f;
                _directionKnown[slot] = true;
            }
        }

        private void RemoveAt(int index)
        {
            var rem = _count - index - 1;
            if (rem > 0)
                Array.Copy(_towers, index + 1, _towers, index, rem);
            _towers[--_count] = default;
        }
    }

    private sealed class FinalTowersComponent : EncounterComponent
    {
        private struct TowerEntry
        {
            public ulong SourceId;
            public Vector2 PosXZ;
            public float EndSec;
            public bool TanksOnly;
        }

        private readonly IconStackSpreadComponent _iconStackSpread;
        private readonly TowerEntry[] _towers = new TowerEntry[8];
        private int _count;
        private bool _heartbreakActive;
        private Vector2 _heartbreakPos;
        private float _heartbreakEndSec;

        public FinalTowersComponent(EncounterModule module, IconStackSpreadComponent iconStackSpread) : base(module)
        {
            _iconStackSpread = iconStackSpread;
        }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            Array.Clear(_towers, 0, _count);
            _count = 0;
            _heartbreakActive = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidCosmicKissTower);
            sink.RegisterOwnedActionId(AidWeightyImpactTower);
            sink.RegisterOwnedActionId(AidHeartbreakKickTower);
            sink.RegisterOwnedActionId(AidHeartbreakKickDamage);
            sink.RegisterOwnedActionId(AidHeartBreakKickEnd);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidCosmicKissTower || cast.ActionId == AidWeightyImpactTower)
            {
                if (_count < _towers.Length)
                {
                    _towers[_count++] = new TowerEntry
                    {
                        SourceId = caster.EntityId,
                        PosXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                        EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f,
                        TanksOnly = cast.ActionId == AidCosmicKissTower
                    };
                }
            }
            else if (cast.ActionId == AidHeartbreakKickTower)
            {
                _heartbreakActive = true;
                _heartbreakPos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _heartbreakEndSec = cast.EndSec > nowSec ? cast.EndSec + 2.5f : nowSec + 7.5f;
            }
            else if (cast.ActionId == AidEnrageCast)
            {
                _heartbreakActive = false;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidCosmicKissTower && cast.ActionId != AidWeightyImpactTower)
                return;
            for (var i = _count - 1; i >= 0; i--)
            {
                if (_towers[i].SourceId == caster.EntityId)
                    RemoveAt(i);
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidHeartBreakKickEnd)
                _heartbreakActive = false;
            else if (cast.ActionId == AidHeartbreakKickDamage && _heartbreakActive)
                _heartbreakEndSec = nowSec + 3f;
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _towers[i].EndSec + 0.15f)
                    RemoveAt(i);
            }
            if (_heartbreakActive && world.NowSec > _heartbreakEndSec + 2f)
                _heartbreakActive = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var isTank = world.Player.Role == JobRole.Tank;
            var atomicMask = _iconStackSpread.GetAtomicImpactMask(in world);
            var selfHasAtomic = world.PlayerSlot >= 0 && atomicMask.Has(world.PlayerSlot);
            var tankMask = PartyBitMask.Empty;
            var nonTankMask = PartyBitMask.Empty;
            for (var p = 0; p < world.Party.Length; p++)
            {
                ref readonly var m = ref world.Party[p];
                var slot = m.PartySlot >= 0 ? m.PartySlot : p;
                if ((uint)slot >= 8u)
                    continue;
                if (m.Role == JobRole.Tank)
                    tankMask = tankMask.With(slot);
                else if (!atomicMask.Has(slot))
                    nonTankMask = nonTankMask.With(slot);
            }

            var slots = default(SlotCandidateBuffer8);
            byte slotCount = 0;
            var earliest = float.MaxValue;

            for (var i = 0; i < _count; i++)
            {
                ref readonly var t = ref _towers[i];
                var forbidden = (t.TanksOnly != isTank) || (!t.TanksOnly && selfHasAtomic);
                if (forbidden)
                {
                    var id = (t.TanksOnly ? AidCosmicKissTower : AidWeightyImpactTower) ^ unchecked((uint)t.SourceId);
                    var snapStart = MathF.Max(world.NowSec, t.EndSec - 0.35f);
                    sink.SubmitHazard(HazardSpec.Circle(t.PosXZ, 4f, snapStart, t.EndSec, ownerEntityId: t.SourceId, id: id, dangerWeight: 5f, actionId: t.TanksOnly ? AidCosmicKissTower : AidWeightyImpactTower));
                }
                else if (slotCount < 8)
                {
                    if (t.EndSec < earliest)
                        earliest = t.EndSec;
                    var slotIdx = slotCount;
                    var minMax = t.TanksOnly ? (byte)1 : (byte)2;
                    slots[slotIdx] = new SlotCandidateSpec
                    {
                        SlotIndex = slotIdx,
                        AnchorXZ = t.PosXZ,
                        CoreRadiusYalms = 4f,
                        AllowedPositions = t.TanksOnly ? PartyPositionMask.Tanks : (PartyPositionMask.Healers | PartyPositionMask.Dps),
                        ForbiddenPartyMask = t.TanksOnly ? (nonTankMask | atomicMask) : (tankMask | atomicMask),
                        IsVitalSlot = true,
                        MinSoakers = minMax,
                        MaxSoakers = minMax
                    };
                    slotCount++;
                }
            }

            // Deterministic MT CW / ST CCW preference when 2 tank Cosmic Kiss towers spawn.
            if (isTank && slotCount == 2)
            {
                var ang0 = MechanicsMath.ClockwiseAngleAround(ArenaCenter, MechanicsMath.TrueNorthXZ, slots[0].AnchorXZ);
                var ang1 = MechanicsMath.ClockwiseAngleAround(ArenaCenter, MechanicsMath.TrueNorthXZ, slots[1].AnchorXZ);
                var preferCw = Module.ActiveStrategy.PreferClockwise;
                var slot0ForMt = preferCw ? ang0 <= ang1 : ang0 >= ang1;
                slots[0] = slots[0] with { PreferredPosition = slot0ForMt ? PartyPosition.MT : PartyPosition.ST };
                slots[1] = slots[1] with { PreferredPosition = slot0ForMt ? PartyPosition.ST : PartyPosition.MT };
            }

            if (slotCount == 1)
            {
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.SoakDisk,
                    TargetXZ = slots[0].AnchorXZ,
                    RadiusYalms = 4f,
                    TargetPartyMask = isTank ? tankMask : nonTankMask,
                    Weight = 7f,
                    StartSec = world.NowSec,
                    EndSec = earliest,
                    IsMandatory = true
                });
            }
            else if (slotCount > 1)
            {
                sink.SubmitSlotAssignment(new SlotAssignmentSpec
                {
                    RuleId = isTank ? AidCosmicKissTower : AidWeightyImpactTower,
                    StageIndex = 0,
                    Mode = isTank ? SlotAssignmentMode.PriorityQueue : SlotAssignmentMode.RoleBalancedPairStack,
                    SlotCount = slotCount,
                    Slots = slots,
                    ResolveAtSec = earliest,
                    AllowedPartyMask = isTank ? tankMask : nonTankMask,
                    IsSingleSoakerTowerSet = isTank
                });
            }

            if (_heartbreakActive)
            {
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.SoakDisk,
                    TargetXZ = _heartbreakPos,
                    RadiusYalms = 4f,
                    TargetPartyMask = PartyBitMask.All8,
                    Weight = 7f,
                    StartSec = world.NowSec,
                    EndSec = _heartbreakEndSec,
                    IsMandatory = true
                });
            }
        }

        private void RemoveAt(int index)
        {
            var rem = _count - index - 1;
            if (rem > 0)
                Array.Copy(_towers, index + 1, _towers, index, rem);
            _towers[--_count] = default;
        }
    }

    private sealed class FireballLinesComponent : EncounterComponent
    {
        private readonly StretchTethersComponent _tethers;
        private bool _active;
        private int _numTargets;
        private uint _activeActionId;
        private float _activationSec;
        private int _resolvedEnds;

        private readonly int[] _sortedIdx = new int[8];
        private readonly float[] _sortedDistSq = new float[8];

        public FireballLinesComponent(EncounterModule module, StretchTethersComponent tethers) : base(module)
        {
            _tethers = tethers;
        }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            _active = false;
            _numTargets = 0;
            _activeActionId = 0u;
            _activationSec = 0f;
            _resolvedEnds = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidTwoWayFireballStart);
            sink.RegisterOwnedActionId(AidTwoWayFireballEnd);
            sink.RegisterOwnedActionId(AidFourWayFireballStart);
            sink.RegisterOwnedActionId(AidFourWayFireballEnd);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidTwoWayFireballStart)
            {
                _active = true;
                _numTargets = 2;
                _activeActionId = AidTwoWayFireballStart;
                _activationSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 7f) + 1.0f;
                _resolvedEnds = 0;
            }
            else if (cast.ActionId == AidFourWayFireballStart)
            {
                _active = true;
                _numTargets = 4;
                _activeActionId = AidFourWayFireballStart;
                _activationSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 7f) + 1.0f;
                _resolvedEnds = 0;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (!_active)
                return;
            // Only resolve on End casts (never clear prematurely on Start cast events).
            if ((_activeActionId == AidTwoWayFireballStart && cast.ActionId == AidTwoWayFireballEnd)
                || (_activeActionId == AidFourWayFireballStart && cast.ActionId == AidFourWayFireballEnd))
            {
                _resolvedEnds++;
                if (_resolvedEnds >= _numTargets)
                    Reset();
                else
                    _activationSec = MathF.Min(_activationSec, nowSec + 0.35f);
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && world.NowSec > _activationSec + 1f)
                Reset();
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active || !world.HasPrimaryBoss)
                return;

            var origin = world.PrimaryBoss.PosXZ;
            var n = 0;
            for (var i = 0; i < world.Party.Length && n < 8; i++)
            {
                if (world.Party[i].IsDead)
                    continue;
                _sortedIdx[n] = i;
                var dSq = Vector2.DistanceSquared(world.Party[i].PosXZ, origin);
                // Untethered players are preferred front baiters during Ecliptic Stampede.
                if (_tethers.IsPlayerTethered(world.Party[i].EntityId))
                    dSq += 10000f;
                _sortedDistSq[n] = dSq;
                n++;
            }

            var take = n < _numTargets ? n : _numTargets;
            if (take <= 0)
                return;

            var selfId = world.Player.EntityId;
            var selfCarrierIdx = -1;
            var carrierMask = PartyBitMask.Empty;
            Span<PartyPosition> carrierPositions = stackalloc PartyPosition[4];
            Span<Vector2> carrierAnchors = stackalloc Vector2[4];
            Span<float> carrierFacings = stackalloc float[4];

            var arenaBounds = world.Arena.ToArenaBounds();
            for (var k = 0; k < take; k++)
            {
                var best = k;
                for (var j = k + 1; j < n; j++)
                {
                    if (_sortedDistSq[j] < _sortedDistSq[best])
                        best = j;
                }
                if (best != k)
                {
                    (_sortedIdx[k], _sortedIdx[best]) = (_sortedIdx[best], _sortedIdx[k]);
                    (_sortedDistSq[k], _sortedDistSq[best]) = (_sortedDistSq[best], _sortedDistSq[k]);
                }

                ref readonly var target = ref world.Party[_sortedIdx[k]];
                var slot = target.PartySlot >= 0 ? target.PartySlot : _sortedIdx[k];
                if ((uint)slot < 8u)
                    carrierMask = carrierMask.With(slot);
                if (target.EntityId == selfId)
                    selfCarrierIdx = k;

                carrierPositions[k] = target.PartyPosition;
                var facing = MechanicsMath.FacingBetween(origin, target.PosXZ);
                carrierFacings[k] = facing;
                var toTarget = target.PosXZ - origin;
                var dist = toTarget.Length();
                var unitDir = dist > 0.25f ? toTarget / dist : MechanicsMath.DirectionFromFacing(facing);
                // Place stack anchor 2.5y behind the front baiter along the boss->baiter line.
                var rawAnchor = origin + (unitDir * (dist + 2.5f));
                carrierAnchors[k] = arenaBounds.IsUnbounded
                    ? rawAnchor
                    : arenaBounds.ClampInside(rawAnchor, applyPlayerInset: true, extraMargin: 0.5f);
            }

            var groupingMode = _numTargets == 4 ? PartyGroupingMode.PartnerPairs : PartyGroupingMode.LightParty;
            var snapStart = MathF.Max(world.NowSec, _activationSec - 0.35f);

            if (selfCarrierIdx >= 0)
            {
                for (var k = 0; k < take; k++)
                {
                    if (k == selfCarrierIdx)
                        continue;
                    ref readonly var other = ref world.Party[_sortedIdx[k]];
                    sink.SubmitHazard(HazardSpec.Rect(
                        origin, carrierFacings[k], 60f, 3f, snapStart, _activationSec,
                        certainty: HazardCertainty.AllyOwnedDynamic, ownerEntityId: other.EntityId,
                        id: _activeActionId ^ unchecked((uint)other.EntityId),
                        dangerWeight: 2.5f, actionId: _activeActionId));
                }
                return;
            }

            var slots = default(SlotCandidateBuffer8);
            var perLineSoakers = _numTargets == 4 ? (byte)1 : (byte)3;
            var selfPosBit = world.Player.PartyPosition != PartyPosition.None
                ? world.Player.PartyPosition.ToMask()
                : PartyPositionMask.None;

            for (var k = 0; k < take; k++)
            {
                ref readonly var target = ref world.Party[_sortedIdx[k]];
                var hasGroup = PartyGroupHelper.TryResolveCarrierGroupMask(
                    groupingMode, carrierPositions[..take], k, out var gm);
                var allowedPos = hasGroup ? gm : PartyPositionMask.All;

                slots[k] = new SlotCandidateSpec
                {
                    SlotIndex = (byte)k,
                    AnchorXZ = carrierAnchors[k],
                    CoreRadiusYalms = 2.5f,
                    AllowedPositions = allowedPos,
                    ForbiddenPartyMask = carrierMask,
                    IsVitalSlot = true,
                    MinSoakers = perLineSoakers,
                    MaxSoakers = perLineSoakers
                };

                if (hasGroup && selfPosBit != PartyPositionMask.None && (allowedPos & selfPosBit) == PartyPositionMask.None)
                {
                    sink.SubmitHazard(HazardSpec.Rect(
                        origin, carrierFacings[k], 60f, 3f, snapStart, _activationSec,
                        certainty: HazardCertainty.AllyOwnedDynamic, ownerEntityId: target.EntityId,
                        id: _activeActionId ^ unchecked((uint)target.EntityId),
                        dangerWeight: 2.5f, actionId: _activeActionId));
                }
            }

            sink.SubmitSlotAssignment(new SlotAssignmentSpec
            {
                RuleId = _activeActionId,
                StageIndex = 0,
                Mode = SlotAssignmentMode.RoleBalancedPairStack,
                SlotCount = (byte)take,
                Slots = slots,
                ResolveAtSec = _activationSec,
                AllowedPartyMask = PartyBitMask.All8 & ~carrierMask
            });
        }
    }
}
