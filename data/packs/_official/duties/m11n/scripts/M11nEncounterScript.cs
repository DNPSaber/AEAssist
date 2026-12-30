using System;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.M11n;

/// <summary>
/// Encounter script for M11N The Tyrant (CFC 1072, Territory 1324).
/// Authored from BossModReborn Dawntrail/Raid/M11NTheTyrant and verified against live combat log
/// 20261226_123359_T1324_BLM_0002.jsonl with DirectorUpdate 0x8000000D arena splits/destruction,
/// comet LoS shelter for Double/Hidden Tyrannhilation, knockback towers with inward stand offsets,
/// all four Arcadion Avalanche pairs (46063-46070), and full action/headmarker/tether ownership.
/// </summary>
public sealed class M11nEncounterScript : EcsEncounterModule
{
    public const string Key = "m11n";
    public const uint MapTerritoryId = 1324u;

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

    // Object IDs (M11NTheTyrantEnums.OID)
    private const uint OidComet = 0x4AE9u;
    private const uint OidMaelstrom = 0x4AEBu;

    // Action IDs (M11NTheTyrantEnums.AID + verified live Fight 1 IDs)
    private const uint AidJumpVisual = 46004u;
    private const uint AidAutoAttack = 46005u;
    private const uint AidCrownOfArcadia = 46006u;

    private const uint AidDrawSteel0 = 46007u;
    private const uint AidDrawSteel1 = 46008u;
    private const uint AidDrawSteel2 = 46009u;
    private const uint AidSmashdownAxeVisual = 46010u;
    private const uint AidSmashdownAxeAoe = 46011u;
    private const uint AidSmashdownScytheVisual = 46012u;
    private const uint AidSmashdownScytheAoe = 46013u;
    private const uint AidSmashdownSwordVisual = 46014u;
    private const uint AidSmashdownSwordAoe = 46015u;

    private const uint AidRawSteelTrophy = 46037u;
    private const uint AidRawSteel = 46016u;
    private const uint AidRawSteelSharedHit = 46017u;
    private const uint AidImpact = 46018u;

    private const uint AidVoidStardust = 46024u;
    private const uint AidComet = 46025u;
    private const uint AidCometite = 46026u;
    private const uint AidCometPulse = 46027u;

    private const uint AidTrophyWeapons = 46028u;
    private const uint AidAssaultEvolvedCast = 46029u;
    private const uint AidAssaultEvolvedAxe = 46030u;
    private const uint AidAssaultEvolvedScythe = 46031u;
    private const uint AidAssaultEvolvedSword = 46032u;
    private const uint AidAssaultEvolvedAxeVisual = 46400u;
    private const uint AidAssaultEvolvedScytheVisual = 46401u;
    private const uint AidAssaultEvolvedSwordVisual = 46402u;

    private const uint AidDanceOfDominationTrophy = 47034u;
    private const uint AidDanceOfDomination = 46033u;
    private const uint AidDanceOfDomination1 = 46034u;
    private const uint AidDanceOfDomination2 = 46036u;
    private const uint AidDanceOfDomination3 = 47081u;
    private const uint AidExplosion1 = 46035u;
    private const uint AidExplosion2 = 47033u;

    private const uint AidCharybdistopia = 46039u;
    private const uint AidMaelstromSpawn = 46040u;
    private const uint AidUltimateTrophyWeapons = 47083u;
    private const uint AidAssaultApex = 47084u;
    private const uint AidPowerfulGust = 46041u;

    private const uint AidImmortalReign = 46042u;
    private const uint AidOneAndOnly = 46043u;
    private const uint AidOneAndOnly1 = 46044u;

    private const uint AidMeteorain = 46045u;
    private const uint AidCosmicKissTower = 46046u;
    private const uint AidForegoneFatality = 46048u;
    private const uint AidMassiveMeteor = 46051u;

    private const uint AidDoubleTyrannhilationVisual = 46052u;
    private const uint AidDoubleTyrannhilation = 46053u;
    private const uint AidHiddenTyrannhilation = 46215u;
    private const uint AidShockwave = 46054u;
    private const uint AidCometDestroyed = 46055u;
    private const uint AidTyrannhilationEnd = 46082u;

    private const uint AidFlatliner = 46056u;
    private const uint AidFlatlinerKnockup = 47759u;

    private const uint AidMajesticMeteorVisual = 46057u;
    private const uint AidMajesticMeteor = 46058u;
    private const uint AidMajesticMeteorain = 46059u;
    private const uint AidMammothMeteor = 46060u;

    private const uint AidExplosionTower = 46061u;
    private const uint AidUnmitigatedExplosion = 46062u;

    private const uint AidArcadionAvalanchePick1 = 46063u;
    private const uint AidArcadionAvalancheSmash1 = 46064u;
    private const uint AidArcadionAvalanchePick2 = 46065u;
    private const uint AidArcadionAvalancheSmash2 = 46066u;
    private const uint AidArcadionAvalanchePick3 = 46067u;
    private const uint AidArcadionAvalancheSmash3 = 46068u;
    private const uint AidArcadionAvalanchePick4 = 46069u;
    private const uint AidArcadionAvalancheSmash4 = 46070u;

    private const uint AidFireAndFuryVisual = 46071u;
    private const uint AidFireAndFuryCone2 = 46072u;
    private const uint AidFireAndFuryCone1 = 46073u;

    private const uint AidGreatWallOfFire = 46074u;
    private const uint AidGreatWallOfFire1 = 46075u;
    private const uint AidGreatWallOfFire2 = 46076u;
    private const uint AidGreatWallExplosion = 46077u;

    private const uint AidHeartbreakKickPre = 46078u;
    private const uint AidHeartbreakKick = 46079u;
    private const uint AidHeartbreakKickHit = 46080u;
    private const uint AidHeartbreakKickEnd = 46081u;

    // Headmarker Icon IDs (M11NTheTyrantEnums.IconID)
    private const uint IconRawSteelSpread = 311u;
    private const uint IconMassiveMeteorStack = 318u;
    private const uint IconWallOfFireTankbuster = 598u;
    private const uint IconRawSteelSharedTankbuster = 600u;
    private const uint IconVoidStardustSpread = 630u;

    // Tether IDs (M11NTheTyrantEnums.TetherID)
    private const uint TetherArrowVisual = 57u;
    private const uint TetherWeaponOrder = 249u;
    private const uint TetherTankIntercept = 356u;

    // Shared static action ID tables
    private static readonly uint[] ExplosionLineIds = [AidExplosion1, AidExplosion2, AidMajesticMeteorain];
    private static readonly uint[] GreatWallAftershockIds = [AidGreatWallOfFire1, AidGreatWallOfFire2, AidGreatWallExplosion];
    private static readonly uint[] FireAndFuryConeIds = [AidFireAndFuryCone1, AidFireAndFuryCone2];
    private static readonly uint[] PowerfulGustConeIds = [AidPowerfulGust];

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public M11nEncounterScript()
        : base(InitialArena)
    {
        RegisterComponents();
    }

    public override void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(InitialArena);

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
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidOneAndOnly, severity: 4, hintCode: "one_and_only");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidOneAndOnly1, severity: 4, hintCode: "one_and_only_hit");
        b.CombatHint(CombatHintKind.TankBuster, actionId: AidRawSteel, severity: 4, hintCode: "raw_steel_shared_tb");
        b.CombatHint(CombatHintKind.TankBuster, actionId: AidGreatWallOfFire, severity: 4, hintCode: "great_wall_of_fire");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // 1. Dynamic arena bounds via DirectorUpdate 0x8000000D (0x01/0x02/0x08/0x10)
        var arena = ActivatePersistentComponent(new ArenaChangesComponent(this));

        // 2. Ownership of visual / transition / raidwide / tether IDs
        ActivatePersistentComponent(new VisualOwnershipComponent(this));

        // 3. Crown of Arcadia split-edge trim rects when arena is wider than 40x40
        ActivatePersistentComponent(new CrownOfArcadiaEdgeComponent(this, arena));

        // 4. Smashdown & Assault Evolved weapon AoEs (Axe r=8, Scythe donut 5-60, Sword cross 40x5; Lumina ta=false, range=0 -> SourceActor)
        ActivatePersistentComponent(new SimpleAoeComponent(this, AidSmashdownAxeAoe, HazardShape.Circle, 8f, originSource: AoeOriginSource.SourceActor, defaultDurationSec: 3f, dangerWeight: 2.5f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, AidSmashdownScytheAoe, HazardShape.Donut, 60f, 5f, originSource: AoeOriginSource.CastLocation, defaultDurationSec: 3f, dangerWeight: 2.5f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, AidSmashdownSwordAoe, HazardShape.Cross, 40f, 5f, originSource: AoeOriginSource.CastLocation, defaultDurationSec: 3f, dangerWeight: 2.5f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, AidAssaultEvolvedAxe, HazardShape.Circle, 8f, originSource: AoeOriginSource.SourceActor, defaultDurationSec: 2f, dangerWeight: 3f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, AidAssaultEvolvedScythe, HazardShape.Donut, 60f, 5f, originSource: AoeOriginSource.CastLocation, defaultDurationSec: 2f, dangerWeight: 3f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, AidAssaultEvolvedSword, HazardShape.Cross, 40f, 5f, originSource: AoeOriginSource.CastLocation, defaultDurationSec: 2f, dangerWeight: 3f));

        // 5. Void Stardust spreads (46025/46027 + HM 630) & Cometite puddles (46026)
        ActivatePersistentComponent(new VoidStardustComponent(this));
        ActivatePersistentComponent(new SimpleAoeComponent(this, AidCometite, HazardShape.Circle, 4f, originSource: AoeOriginSource.CastLocation, defaultDurationSec: 2.5f, dangerWeight: 2.5f));

        // 6. Raw Steel shared tankbuster (HM 600 / 46017) + Impact spreads (HM 311 / 46018)
        ActivatePersistentComponent(new SharedTankbusterComponent(this, 6f, actionId: AidRawSteelSharedHit, iconId: IconRawSteelSharedTankbuster, defaultDurationSec: 5.7f));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, AidImpact, 6f, suppressHeadmarkerId: IconRawSteelSpread, defaultDurationSec: 6.5f));

        // 7. Dance of Domination lines (46035/47033) & Majestic Meteorain lines (46059)
        ActivatePersistentComponent(new MultiRectAoeComponent(this, ExplosionLineIds, 60f, 5f, 0f, 8, 6f));

        // 8. Maelstrom voidzones (OID 0x4AEB) & Powerful Gust cones (46041, 45 deg = 22.5 half-angle)
        ActivatePersistentComponent(new VoidzoneComponent(this, 5f, entityDataId: OidMaelstrom, despawnEventState: 7));
        ActivatePersistentComponent(new MultiConeAoeComponent(this, PowerfulGustConeIds, 60f, 22.5f * DegToRad, 8, 6f));

        // 9. Comet towers (46046), Comet intercept tethers (356 / 46048), Massive Meteor stack (46051 / HM 318)
        ActivatePersistentComponent(new TowerComponent(this, AidCosmicKissTower, defaultRadiusYalms: 4f, defaultMinSoakers: 1, defaultMaxSoakers: 8));
        ActivatePersistentComponent(new CometTetherComponent(this));
        ActivatePersistentComponent(new MassiveMeteorStackComponent(this));

        // 10. Double Tyrannhilation & Hidden Tyrannhilation comet LoS shelter (46053/46215/46054/46055)
        ActivatePersistentComponent(new DoubleTyrannhilationComponent(this));

        // 11. Flatliner center split strip (46056) & 15y radial knockback (47759)
        ActivatePersistentComponent(new SimpleAoeComponent(this, AidFlatliner, HazardShape.Rect, 30f, 5f, 30f, originSource: AoeOriginSource.SourceActor, defaultDurationSec: 6f, dangerWeight: 3f));
        ActivatePersistentComponent(new KnockbackComponent(this, AidFlatlinerKnockup, 15f, isRadial: true, ignoreImmunity: false));

        // 12. Split-arena Majestic Meteor puddles (46058), Mammoth Meteor proximity (46060), Fire and Fury cones (46072/46073)
        ActivatePersistentComponent(new SimpleAoeComponent(this, AidMajesticMeteor, HazardShape.Circle, 6f, originSource: AoeOriginSource.CastLocation, defaultDurationSec: 4f, dangerWeight: 2.5f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, AidMammothMeteor, HazardShape.Circle, 22f, originSource: AoeOriginSource.CastLocation, defaultDurationSec: 6.5f, dangerWeight: 4f));
        ActivatePersistentComponent(new MultiConeAoeComponent(this, FireAndFuryConeIds, 60f, 45f * DegToRad, 4, 6f));

        // 13. Arcadion Avalanche (all 4 pairs 46063-46070) & Explosion Knockback Towers (46061, 25y KB + inward stand offset)
        var avalanche = ActivatePersistentComponent(new ArcadionAvalancheComponent(this));
        ActivatePersistentComponent(new ExplosionTowersComponent(this, avalanche, arena));

        // 14. Great Wall of Fire line tankbuster (46074 / HM 598) & aftershock lines (46075-46077)
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 60f, 3f, actionId: AidGreatWallOfFire, iconId: IconWallOfFireTankbuster, isTankBuster: true, defaultDurationSec: 5f));
        ActivatePersistentComponent(new MultiRectAoeComponent(this, GreatWallAftershockIds, 60f, 3f, 0f, 4, 3f));

        // 15. Heartbreak Kick multi-hit soak tower (46079/46080/46081)
        ActivatePersistentComponent(new HeartbreakKickComponent(this));
    }

    private sealed class ArenaChangesComponent : EncounterComponent
    {
        public uint CurrentMode { get; private set; } = 0x01u;

        public ArenaChangesComponent(EncounterModule module) : base(module) { }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            CurrentMode = 0x01u;
            ClearAllModifiers();
        }

        public override void OnDirectorUpdate(in DirectorUpdateEvent directorUpdate)
        {
            if (directorUpdate.UpdateId != DirectorArenaUpdateId || directorUpdate.Param1 > 0x10u)
                return;

            switch (directorUpdate.Param1)
            {
                case 0x01u:
                    CurrentMode = 0x01u;
                    ClearAllModifiers();
                    break;
                case 0x02u:
                    CurrentMode = 0x02u;
                    ClearAllModifiers(ModIdSplitArena);
                    Module.SetArenaModifier(ModIdSplitArena, ModPrioSplitArena, ArenaModifierOp.ReplaceOuter, in SplitArena);
                    break;
                case 0x08u:
                    CurrentMode = 0x08u;
                    ClearAllModifiers(ModIdEastOnlyArena);
                    Module.SetArenaModifier(ModIdEastOnlyArena, ModPrioEastOnlyArena, ArenaModifierOp.ReplaceOuter, in EastOnlyArena);
                    break;
                case 0x10u:
                    CurrentMode = 0x10u;
                    ClearAllModifiers(ModIdWestOnlyArena);
                    Module.SetArenaModifier(ModIdWestOnlyArena, ModPrioWestOnlyArena, ArenaModifierOp.ReplaceOuter, in WestOnlyArena);
                    break;
            }
        }

        private void ClearAllModifiers(ushort keepModifierId = 0)
        {
            if (keepModifierId != ModIdSplitArena) Module.ClearArenaModifier(ModIdSplitArena);
            if (keepModifierId != ModIdEastOnlyArena) Module.ClearArenaModifier(ModIdEastOnlyArena);
            if (keepModifierId != ModIdWestOnlyArena) Module.ClearArenaModifier(ModIdWestOnlyArena);
        }
    }

    private sealed class VisualOwnershipComponent : EncounterComponent
    {
        public VisualOwnershipComponent(EncounterModule module) : base(module) { }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidJumpVisual);
            sink.RegisterOwnedActionId(AidAutoAttack);
            sink.RegisterOwnedActionId(AidCrownOfArcadia);
            sink.RegisterOwnedActionId(AidDrawSteel0);
            sink.RegisterOwnedActionId(AidDrawSteel1);
            sink.RegisterOwnedActionId(AidDrawSteel2);
            sink.RegisterOwnedActionId(AidSmashdownAxeVisual);
            sink.RegisterOwnedActionId(AidSmashdownScytheVisual);
            sink.RegisterOwnedActionId(AidSmashdownSwordVisual);
            sink.RegisterOwnedActionId(AidRawSteelTrophy);
            sink.RegisterOwnedActionId(AidRawSteel);
            sink.RegisterOwnedActionId(AidTrophyWeapons);
            sink.RegisterOwnedActionId(AidAssaultEvolvedCast);
            sink.RegisterOwnedActionId(AidAssaultEvolvedAxeVisual);
            sink.RegisterOwnedActionId(AidAssaultEvolvedScytheVisual);
            sink.RegisterOwnedActionId(AidAssaultEvolvedSwordVisual);
            sink.RegisterOwnedActionId(AidDanceOfDominationTrophy);
            sink.RegisterOwnedActionId(AidDanceOfDomination);
            sink.RegisterOwnedActionId(AidDanceOfDomination1);
            sink.RegisterOwnedActionId(AidDanceOfDomination2);
            sink.RegisterOwnedActionId(AidDanceOfDomination3);
            sink.RegisterOwnedActionId(AidCharybdistopia);
            sink.RegisterOwnedActionId(AidMaelstromSpawn);
            sink.RegisterOwnedActionId(AidUltimateTrophyWeapons);
            sink.RegisterOwnedActionId(AidAssaultApex);
            sink.RegisterOwnedActionId(AidImmortalReign);
            sink.RegisterOwnedActionId(AidOneAndOnly);
            sink.RegisterOwnedActionId(AidOneAndOnly1);
            sink.RegisterOwnedActionId(AidMeteorain);
            sink.RegisterOwnedActionId(AidMajesticMeteorVisual);
            sink.RegisterOwnedActionId(AidUnmitigatedExplosion);
            sink.RegisterOwnedActionId(AidFireAndFuryVisual);
            sink.RegisterOwnedTetherId(TetherArrowVisual);
            sink.RegisterOwnedTetherId(TetherWeaponOrder);
        }
    }

    private sealed class CrownOfArcadiaEdgeComponent : EncounterComponent
    {
        private static readonly Vector2 WestTrimOrigin = new(74f, 100f);
        private static readonly Vector2 EastTrimOrigin = new(126f, 100f);

        private readonly ArenaChangesComponent _arena;
        private bool _active;
        private float _endSec;

        public CrownOfArcadiaEdgeComponent(EncounterModule module, ArenaChangesComponent arena) : base(module)
        {
            _arena = arena;
        }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            _active = false;
            _endSec = 0f;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidCrownOfArcadia)
                return;
            if (_arena.CurrentMode != 0x01u)
            {
                _active = true;
                _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidCrownOfArcadia)
                _active = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && (world.NowSec > _endSec + 0.5f || _arena.CurrentMode == 0x01u))
                _active = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active || _arena.CurrentMode == 0x01u)
                return;

            var snapStart = MathF.Max(world.NowSec, _endSec - 0.35f);
            sink.SubmitHazard(HazardSpec.Rect(WestTrimOrigin, 0f, 20f, 6f, snapStart, _endSec, backLengthYalms: 20f, id: AidCrownOfArcadia ^ 1u, dangerWeight: 3f, actionId: AidCrownOfArcadia));
            sink.SubmitHazard(HazardSpec.Rect(EastTrimOrigin, 0f, 20f, 6f, snapStart, _endSec, backLengthYalms: 20f, id: AidCrownOfArcadia ^ 2u, dangerWeight: 3f, actionId: AidCrownOfArcadia));
        }
    }

    private sealed class VoidStardustComponent : EncounterComponent
    {
        private struct Entry
        {
            public ulong TargetId;
            public float EndSec;
            public int RemainingPulses;
        }

        private readonly Entry[] _entries = new Entry[8];
        private int _count;

        public VoidStardustComponent(EncounterModule module) : base(module) { }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            Array.Clear(_entries, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidVoidStardust);
            sink.RegisterOwnedActionId(AidComet);
            sink.RegisterOwnedActionId(AidCometPulse);
            sink.RegisterOwnedHeadmarkerId(IconVoidStardustSpread);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId != IconVoidStardustSpread)
                return;
            var tgt = targetEntityId != 0UL ? targetEntityId : actor.EntityId;
            if (tgt != 0UL)
                Upsert(tgt, nowSec + 5.0f, 3);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidComet)
                return;
            var tgt = cast.TargetEntityId != 0UL ? cast.TargetEntityId : caster.CastTargetId;
            var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5.0f;
            if (tgt != 0UL)
                Upsert(tgt, endSec, 3);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is not (AidComet or AidCometPulse))
                return;

            var tgt = cast.TargetEntityId;
            for (var i = _count - 1; i >= 0; i--)
            {
                if (tgt != 0UL && _entries[i].TargetId != tgt)
                    continue;
                _entries[i].RemainingPulses--;
                _entries[i].EndSec = nowSec + 2.2f;
                if (_entries[i].RemainingPulses <= 0)
                    RemoveAt(i);
                if (tgt != 0UL)
                    return;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _entries[i].EndSec + 0.5f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var selfId = world.Player.EntityId;
            for (var i = 0; i < _count; i++)
            {
                ref readonly var e = ref _entries[i];
                if (e.TargetId == selfId || !world.TryFindActor(e.TargetId, out var t) || t.IsDead)
                    continue;
                var endSec = MathF.Max(world.NowSec + 0.1f, e.EndSec);
                var snapStart = MathF.Max(world.NowSec, endSec - 0.35f);
                sink.SubmitHazard(HazardSpec.Circle(
                    t.PosXZ,
                    4f,
                    snapStart,
                    endSec,
                    HazardCertainty.AllyOwnedDynamic,
                    e.TargetId,
                    AidComet ^ (uint)i,
                    dangerWeight: 2.5f,
                    actionId: e.RemainingPulses < 3 ? AidCometPulse : AidComet));
            }
        }

        private void Upsert(ulong targetId, float endSec, int pulses)
        {
            for (var i = 0; i < _count; i++)
            {
                if (_entries[i].TargetId == targetId)
                {
                    _entries[i].EndSec = endSec;
                    if (_entries[i].RemainingPulses < pulses)
                        _entries[i].RemainingPulses = pulses;
                    return;
                }
            }
            if (_count < _entries.Length)
                _entries[_count++] = new Entry { TargetId = targetId, EndSec = endSec, RemainingPulses = pulses };
        }

        private void RemoveAt(int index)
        {
            var rem = _count - index - 1;
            if (rem > 0)
                Array.Copy(_entries, index + 1, _entries, index, rem);
            _entries[--_count] = default;
        }
    }

    private sealed class MassiveMeteorStackComponent : EncounterComponent
    {
        private bool _active;
        private ulong _targetId;
        private Vector2 _fallbackPosXZ;
        private float _startSec;
        private float _endSec;

        public MassiveMeteorStackComponent(EncounterModule module) : base(module) { }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            _active = false;
            _targetId = 0UL;
            _fallbackPosXZ = ArenaCenter;
            _startSec = 0f;
            _endSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidMassiveMeteor);
            sink.RegisterOwnedHeadmarkerId(IconMassiveMeteorStack);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId != IconMassiveMeteorStack)
                return;
            var tgt = targetEntityId != 0UL ? targetEntityId : actor.EntityId;
            _active = true;
            _targetId = tgt;
            _fallbackPosXZ = actor.PosXZ;
            _startSec = nowSec;
            _endSec = nowSec + 6.0f;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidMassiveMeteor)
                return;
            _active = true;
            if (cast.TargetEntityId != 0UL)
                _targetId = cast.TargetEntityId;
            _fallbackPosXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            _startSec = nowSec;
            _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6.0f;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidMassiveMeteor)
                _active = false;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidMassiveMeteor)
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

            var pos = _fallbackPosXZ;
            var targetAlive = true;
            if (_targetId != 0UL && world.TryFindActor(_targetId, out var tgt))
            {
                pos = tgt.PosXZ;
                targetAlive = !tgt.IsDead;
            }

            if (!targetAlive || _targetId == world.Player.EntityId)
                return;

            sink.SubmitGoal(new GoalHintSpec
            {
                Kind = GoalHintKind.StackOnAlly,
                TargetXZ = pos,
                RadiusYalms = 5.0f,
                TargetEntityId = _targetId,
                TargetPartyMask = PartyBitMask.All8,
                Weight = 5f,
                StartSec = _startSec,
                EndSec = _endSec,
                IsMandatory = false
            });
        }
    }

    private sealed class CometTetherComponent : EncounterComponent
    {
        private readonly TetherComponent _inner;

        public CometTetherComponent(EncounterModule module) : base(module)
        {
            _inner = new TetherComponent(module, TetherTankIntercept, TetherMechanicKind.InterceptTether, 10f, 8f, tanksOnlyIntercept: true);
        }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset() => _inner.Reset();

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidForegoneFatality);
            sink.RegisterOwnedTetherId(TetherTankIntercept);
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec) => _inner.OnTethered(in source, in tether, nowSec);
        public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec) => _inner.OnUntethered(in source, in tether, nowSec);
        public override void Update(in EncounterWorldView world) => _inner.Update(in world);

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_inner.TetherCount > 0)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.TankBuster,
                    ActionOrStatusId = AidForegoneFatality,
                    TriggerAtSec = world.NowSec + 3f,
                    Severity = 4,
                    HintCode = "comet_tether_tb"
                });
            }
            _inner.Emit(in world, sink);
        }
    }

    private sealed class DoubleTyrannhilationComponent : EncounterComponent
    {
        private const float InvalidPosEpsilonSq = 0.01f;

        private readonly ulong[] _consumedIds = new ulong[12];
        private int _consumedCount;
        private bool _losActive;
        private ulong _casterId;
        private Vector2 _originXZ;
        private float _endSec;

        public DoubleTyrannhilationComponent(EncounterModule module) : base(module) { }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            _consumedCount = 0;
            _losActive = false;
            _casterId = 0UL;
            _originXZ = ArenaCenter;
            _endSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidDoubleTyrannhilationVisual);
            sink.RegisterOwnedActionId(AidDoubleTyrannhilation);
            sink.RegisterOwnedActionId(AidHiddenTyrannhilation);
            sink.RegisterOwnedActionId(AidShockwave);
            sink.RegisterOwnedActionId(AidCometDestroyed);
            sink.RegisterOwnedActionId(AidTyrannhilationEnd);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidDoubleTyrannhilation)
            {
                _consumedCount = 0;
                _losActive = true;
                _casterId = caster.EntityId;
                _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 8.7f;
            }
            else if (cast.ActionId == AidHiddenTyrannhilation)
            {
                _losActive = true;
                _casterId = caster.EntityId;
                _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4.5f;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidCometDestroyed:
                    MarkConsumed(caster.EntityId);
                    if (cast.TargetEntityId != 0UL)
                        MarkConsumed(cast.TargetEntityId);
                    break;
                case AidShockwave:
                    if (_losActive)
                        _endSec = nowSec + 3.8f;
                    break;
                case AidTyrannhilationEnd:
                    _losActive = false;
                    break;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_losActive && world.NowSec > _endSec + 2.0f)
                _losActive = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_losActive)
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

            if (blockerCount == 0)
                return;

            var endSec = MathF.Max(world.NowSec + 0.1f, _endSec);
            var spec = new LineOfSightShelterSpec
            {
                Id = AidDoubleTyrannhilation,
                Mode = LineOfSightMode.Radial,
                OriginXZ = _originXZ,
                MaxRangeYalms = 60f,
                StartSec = MathF.Max(world.NowSec, endSec - 0.5f),
                EndSec = endSec,
                SafeInsideHitbox = false,
                BlockersImpassable = false,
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

            if (aid is AidArcadionAvalanchePick1 or AidArcadionAvalanchePick2 or AidArcadionAvalancheSmash1 or AidArcadionAvalancheSmash2)
            {
                SafePlatformWest = false;
                HasSafePlatform = true;
            }
            else if (aid is AidArcadionAvalanchePick3 or AidArcadionAvalanchePick4 or AidArcadionAvalancheSmash3 or AidArcadionAvalancheSmash4)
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
                    EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 17.5f,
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
                var remaining = c.EndSec - world.NowSec;
                var startSec = MathF.Max(world.NowSec, c.EndSec - 0.35f);
                var spec = HazardSpec.Rect(
                    c.OriginXZ,
                    c.FacingRad,
                    40f,
                    20f,
                    startSec,
                    c.EndSec,
                    0f,
                    ownerEntityId: c.CasterId,
                    id: c.ActionId ^ (uint)i,
                    dangerWeight: 5f,
                    actionId: c.ActionId);

                // Delay Pick promotion until Wave-2 knockback towers resolve; delay Smash until <= 5s left.
                var promoteNow = c.IsSmash ? remaining <= 5f : remaining <= 8f;
                if (promoteNow)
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

    private sealed class ExplosionTowersComponent : EncounterComponent
    {
        private const float TowerRadius = 4f;
        private const float KnockbackDistance = 25f;
        private const float SafeOffsetYalms = 1.5f;

        private struct TowerEntry
        {
            public ulong CasterId;
            public Vector2 PosXZ;
            public float EndSec;
        }

        private readonly ArcadionAvalancheComponent _avalanche;
        private readonly ArenaChangesComponent _arena;
        private readonly TowerEntry[] _towers = new TowerEntry[8];
        private int _count;

        public ExplosionTowersComponent(
            EncounterModule module,
            ArcadionAvalancheComponent avalanche,
            ArenaChangesComponent arena)
            : base(module)
        {
            _avalanche = avalanche;
            _arena = arena;
        }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            Array.Clear(_towers, 0, _count);
            _count = 0;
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

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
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
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0)
                return;

            var slots = default(SlotCandidateBuffer8);
            var earliest = float.MaxValue;
            var selfPos = world.Player.PosXZ;
            var selfWest = selfPos.X < 100f;
            var bestTowerIdx = -1;
            var bestTowerDistSq = float.MaxValue;

            for (var i = 0; i < _count; i++)
            {
                ref readonly var t = ref _towers[i];
                if (t.EndSec < earliest)
                    earliest = t.EndSec;

                slots[i] = new SlotCandidateSpec
                {
                    SlotIndex = (byte)i,
                    AnchorXZ = t.PosXZ,
                    CoreRadiusYalms = TowerRadius,
                    AllowedPositions = PartyPositionMask.All,
                    IsVitalSlot = true
                };

                var distSq = Vector2.DistanceSquared(selfPos, t.PosXZ);
                if (distSq <= (TowerRadius + 0.5f) * (TowerRadius + 0.5f))
                {
                    sink.SubmitKinematicsOverride(new KinematicsSpec
                    {
                        Kind = KinematicsKind.Knockback,
                        OriginXZ = t.PosXZ,
                        DistanceYalms = KnockbackDistance,
                        StartSec = world.NowSec,
                        EndSec = t.EndSec,
                        IsRadial = true,
                        ImmuneCanNegate = true,
                        TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8
                    });
                }

                // Prefer nearest tower on the player's current platform when arena is split.
                if (_arena.CurrentMode == 0x02u && (t.PosXZ.X < 100f) != selfWest)
                    continue;
                if (distSq < bestTowerDistSq)
                {
                    bestTowerDistSq = distSq;
                    bestTowerIdx = i;
                }
            }

            sink.SubmitSlotAssignment(new SlotAssignmentSpec
            {
                RuleId = AidExplosionTower,
                StageIndex = 0,
                Mode = SlotAssignmentMode.PriorityQueue,
                SlotCount = (byte)_count,
                Slots = slots,
                ResolveAtSec = earliest,
                AllowedPartyMask = PartyBitMask.All8
            });

            if (bestTowerIdx >= 0)
            {
                var towerPos = _towers[bestTowerIdx].PosXZ;
                var towerEnd = _towers[bestTowerIdx].EndSec;
                var towerWest = towerPos.X < 100f;
                var towerNorth = towerPos.Y < 100f;
                var stand = towerPos;

                // Stand on the inward edge of the tower so the 25y radial launch lands cleanly on a platform:
                // across the gap onto the surviving platform during Arcadion Avalanche, or north/south along
                // the same platform otherwise (never outward over the west/east edge).
                if (_avalanche.HasSafePlatform && towerWest != _avalanche.SafePlatformWest)
                    stand.X += towerWest ? SafeOffsetYalms : -SafeOffsetYalms;
                else
                    stand.Y += towerNorth ? SafeOffsetYalms : -SafeOffsetYalms;

                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.SoakDisk,
                    TargetXZ = stand,
                    RadiusYalms = 1.5f,
                    TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                    Weight = 6f,
                    StartSec = world.NowSec,
                    EndSec = towerEnd,
                    DeadbandYalms = 0.6f,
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

    private sealed class HeartbreakKickComponent : EncounterComponent
    {
        private bool _active;
        private Vector2 _posXZ;
        private float _endSec;

        public HeartbreakKickComponent(EncounterModule module) : base(module) { }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            _active = false;
            _posXZ = ArenaCenter;
            _endSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidHeartbreakKickPre);
            sink.RegisterOwnedActionId(AidHeartbreakKick);
            sink.RegisterOwnedActionId(AidHeartbreakKickHit);
            sink.RegisterOwnedActionId(AidHeartbreakKickEnd);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidHeartbreakKick)
                return;
            _active = true;
            _posXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            _endSec = cast.EndSec > nowSec ? cast.EndSec + 1.0f : nowSec + 7.0f;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidHeartbreakKickEnd)
                _active = false;
            else if (cast.ActionId == AidHeartbreakKickHit && _active)
                _endSec = nowSec + 2.5f;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && world.NowSec > _endSec + 1.5f)
                _active = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;

            sink.SubmitGoal(new GoalHintSpec
            {
                Kind = GoalHintKind.SoakDisk,
                TargetXZ = _posXZ,
                RadiusYalms = 4f,
                TargetPartyMask = PartyBitMask.All8,
                Weight = 6f,
                StartSec = world.NowSec,
                EndSec = _endSec,
                IsMandatory = false
            });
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
                var spec = HazardSpec.Rect(
                    c.OriginXZ,
                    c.FacingRad,
                    _lengthFront,
                    _halfWidth,
                    c.StartSec,
                    c.EndSec,
                    _lengthBack,
                    ownerEntityId: c.CasterId,
                    id: c.HazardId,
                    dangerWeight: i < _maxDanger ? 2.5f : 1f,
                    actionId: c.ActionId);
                if (i < _maxDanger)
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
        private readonly int _maxDanger;
        private readonly float _defaultDurationSec;
        private readonly CastEntry[] _casts = new CastEntry[16];
        private int _count;
        private uint _seq = 1u;

        public MultiConeAoeComponent(
            EncounterModule module,
            uint[] actionIds,
            float radius,
            float halfAngleRad,
            int maxDanger,
            float defaultDurationSec)
            : base(module)
        {
            _actionIds = actionIds;
            _radius = radius;
            _halfAngleRad = halfAngleRad;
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
                var spec = HazardSpec.Cone(
                    c.OriginXZ,
                    c.FacingRad,
                    _radius,
                    _halfAngleRad,
                    c.StartSec,
                    c.EndSec,
                    ownerEntityId: c.CasterId,
                    id: c.HazardId,
                    dangerWeight: i < _maxDanger ? 2.5f : 1f,
                    actionId: c.ActionId);
                if (i < _maxDanger)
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
}
