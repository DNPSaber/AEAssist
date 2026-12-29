using System;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Fru;

/// <summary>
/// Futures Rewritten (Ultimate) (FRU) P1-P5 self-contained encounter script.
/// Uses proper EncounterModule.OnInitializeComponents lifecycle so persistent
/// components and RegisterOwnedIds(IMechanicSink) execute on every reset and frame.
/// </summary>
public sealed class FruEncounterScript : EcsEncounterModule
{
    public const string Key = "fru";
    public const uint MapTerritoryId = 1238u;
    public static readonly Vector2 ArenaCenterXZ = new(100f, 100f);
    public const float ArenaRadiusYalms = 20f;
    private const float DegToRad = MathF.PI / 180f;

    // -------------------------------------------------------------------------
    // Object IDs (verified against BMR FRUEnums.cs)
    // -------------------------------------------------------------------------
    public const uint OidBossP1 = 0x459Bu;
    public const uint OidFatebreakersImage = 0x459Cu;
    public const uint OidHaloOfFlame = 0x459Du;
    public const uint OidHaloOfLevin = 0x459Eu;
    public const uint OidBossP2 = 0x459Fu;
    public const uint OidOraclesReflection = 0x45A0u;
    public const uint OidFrozenMirror = 0x45A1u;
    public const uint OidHolyLight = 0x45A2u;
    public const uint OidSinboundHolyVoidzone = 0x1EBC4Fu;
    public const uint OidCrystalOfLight = 0x45A3u;
    public const uint OidCrystalOfDarkness = 0x45A4u;
    public const uint OidIceVeil = 0x45A5u;
    public const uint OidHiemalRayVoidzone = 0x1EA1CBu;
    public const uint OidBossP3 = 0x45A7u;
    public const uint OidDelightsHourglass = 0x45A8u;
    public const uint OidApocalypseLight = 0x1EB0FFu;
    public const uint OidUsurperOfFrostP4 = 0x45A9u;
    public const uint OidOracleOfDarknessP4 = 0x45ABu;
    public const uint OidDrachenWanderer = 0x45ACu;
    public const uint OidSorrowsHourglass = 0x45ADu;
    public const uint OidFragmentOfFate = 0x45B1u;
    public const uint OidDragonPuddle = 0x1EBD41u;
    public const uint OidBossP5 = 0x45AFu;
    public const uint OidFulgentBladeLine = 0x1EBBF7u;

    // -------------------------------------------------------------------------
    // Legacy test contract constants (preserved for IntentCommitmentP1BTests)
    // -------------------------------------------------------------------------
    public const uint AidUtopianSkyStack = 0x9CD0u;
    public const uint AidUtopianSkySpread = 0x9CD1u;
    public const uint AidBlastingZone = 0x9CD4u;
    public const uint AidBlastingZoneAoe = 0x9CD5u;
    public const uint AidSinboundFire = 0x9CE0u;
    public const uint AidSinboundThunder = 0x9CE1u;
    public const uint AidFallOfFaithFire = 0x9CC9u;
    public const uint AidFallOfFaithLightning = 0x9CCAu;
    public const uint AidFallOfFaithSinblaze = 0x9CCBu;
    public const uint AidFallOfFaithSinsmite = 0x9CCCu;
    public const uint AidLightRampant = 0x9D14u;
    public const uint AidBrightHunger = 0x9D15u;
    public const uint IconLuminousHammer = 0x1A4u;

    // -------------------------------------------------------------------------
    // Verified P1 Action IDs (BMR FRUEnums.cs + live FFLogs)
    // -------------------------------------------------------------------------
    public const uint AidPowderMarkTrail = 40168u;
    public const uint AidBurnMark = 40169u;
    public const uint AidBurnishedGlory = 40170u;

    public const uint AidCyclonicBreakBossStack = 40144u;
    public const uint AidCyclonicBreakBossSpread = 40148u;
    public const uint AidCyclonicBreakImageStack = 40329u;
    public const uint AidCyclonicBreakImageSpread = 40330u;
    public const uint AidCyclonicBreakAoeFirst = 40145u;
    public const uint AidCyclonicBreakAoeRest = 40146u;
    public const uint AidCyclonicBreakSinsmoke = 40147u;
    public const uint AidCyclonicBreakSinsmite = 40149u;

    public const uint AidBmrUtopianSkyStack = 40154u;
    public const uint AidBmrUtopianSkySpread = 40155u;
    public const uint AidBmrBlastingZoneAoe = 40157u;
    public const uint AidBmrBlastingZone = 40158u;
    public const uint AidBmrSinboundFire = 40159u;
    public const uint AidBmrSinboundThunder = 40160u;

    public const uint AidTurnOfHeavensFire = 40150u;
    public const uint AidTurnOfHeavensLightning = 40151u;
    public const uint AidTurnOfHeavensBurntStrikeFire = 40161u;
    public const uint AidTurnOfHeavensBlastburn = 40162u;
    public const uint AidTurnOfHeavensBurntStrikeLightning = 40163u;
    public const uint AidTurnOfHeavensBurnout = 40164u;
    public const uint AidBrightfireSmall = 40152u;
    public const uint AidBrightfireLarge = 40153u;
    public const uint AidBoundOfFaith = 40165u;
    public const uint AidFloatingFetters = 40171u;
    public const uint AidBoundOfFaithSinsmoke = 40167u;

    public const uint AidBmrFallOfFaithFire = 40137u;
    public const uint AidBmrFallOfFaithSolemnChargeFire = 40138u;
    public const uint AidBmrFallOfFaithLightning = 40140u;
    public const uint AidBmrFallOfFaithSolemnChargeLightning = 40141u;
    public const uint AidBmrFallOfFaithSinsmite = 40142u;
    public const uint AidBmrFallOfFaithBowShock = 40143u;
    public const uint AidBmrFallOfFaithSinblaze = 40156u;

    public const uint AidExplosionBurntStrikeFire = 40129u;
    public const uint AidExplosionBlastburn = 40130u;
    public const uint AidExplosionBurntStrikeLightning = 40133u;
    public const uint AidExplosionBurnout = 40134u;
    public const uint AidExplosion11 = 40135u;
    public const uint AidExplosion12 = 40131u;
    public const uint AidExplosion21 = 40125u;
    public const uint AidExplosion22 = 40122u;
    public const uint AidExplosion31 = 40126u;
    public const uint AidExplosion32 = 40123u;
    public const uint AidExplosion41 = 40124u;
    public const uint AidExplosion42 = 40127u;
    public const uint AidEnrageP1 = 40128u;

    // -------------------------------------------------------------------------
    // Verified P2 & Intermission Action IDs
    // -------------------------------------------------------------------------
    public const uint AidQuadrupleSlapFirst = 40191u;
    public const uint AidQuadrupleSlapSecond = 40192u;
    public const uint AidDiamondDust = 40197u;
    public const uint AidAxeKick = 40202u;
    public const uint AidScytheKick = 40203u;
    public const uint AidHouseOfLight = 40206u;
    public const uint AidFrigidStone = 40199u;
    public const uint AidIcicleImpact = 40198u;
    public const uint AidFrigidNeedleCircle = 40200u;
    public const uint AidFrigidNeedleCross = 40201u;
    public const uint AidHeavenlyStrike = 40207u;
    public const uint AidSinboundHoly = 40208u;
    public const uint AidSinboundHolyAoe = 40209u;
    public const uint AidShiningArmor = 40185u;
    public const uint AidTwinStillnessFirst = 40193u;
    public const uint AidTwinStillnessSecond = 40196u;
    public const uint AidTwinSilenceFirst = 40194u;
    public const uint AidTwinSilenceSecond = 40195u;
    public const uint AidHallowedRay = 40210u;
    public const uint AidHallowedRayAoe = 40211u;
    public const uint AidMirrorMirror = 40179u;
    public const uint AidReflectedScytheKickBlue = 40204u;
    public const uint AidReflectedScytheKickRed = 40205u;
    public const uint AidBanishStack = 40220u;
    public const uint AidBanishStackAoe = 40222u;
    public const uint AidBanishSpread = 40221u;
    public const uint AidBanishSpreadAoe = 40223u;
    public const uint AidBmrLightRampant = 40212u;
    public const uint AidBmrBrightHunger = 40213u;
    public const uint AidPowerfulLight = 40217u;
    public const uint AidBmrLuminousHammer = 40218u;
    public const uint AidHolyLightBurst = 40219u;
    public const uint AidHouseOfLightBoss = 40189u;
    public const uint AidHouseOfLightBossAoe = 40188u;
    public const uint AidAbsoluteZero = 40224u;
    public const uint AidAbsoluteZeroAoe = 40333u;
    public const uint AidSwellingFrost = 40225u;
    public const uint AidEndlessIceAge = 40259u;
    public const uint AidSinboundBlizzard = 40258u;
    public const uint AidSinboundBlizzardAoe = 40262u;
    public const uint AidHiemalStormAoe = 40256u;
    public const uint AidHiemalRay = 40257u;
    public const uint AidIcecrusher = 40121u;

    // -------------------------------------------------------------------------
    // Verified P3 Action IDs
    // -------------------------------------------------------------------------
    public const uint AidJunction = 40226u;
    public const uint AidHellsJudgment = 40265u;
    public const uint AidShockwavePulsar = 40282u;
    public const uint AidBlackHalo = 40290u;
    public const uint AidUltimateRelativity = 40266u;
    public const uint AidUltimateRelativitySpeed = 40293u;
    public const uint AidUltimateRelativityDarkFire = 40276u;
    public const uint AidUltimateRelativityUnholyDarkness = 40277u;
    public const uint AidUltimateRelativityMeltdownFirst = 40235u;
    public const uint AidUltimateRelativityMeltdownRest = 40292u;
    public const uint AidUltimateRelativityDarkBlizzard = 40279u;
    public const uint AidUltimateRelativityShadoweye = 40278u;
    public const uint AidDarkEruption = 40274u;
    public const uint AidDarkWater = 40271u;
    public const uint AidShellCrusher = 40286u;
    public const uint AidShellCrusherAoe = 40287u;
    public const uint AidSpellInWaitingRefrain = 40269u;
    public const uint AidApocalypseDarkWater = 40270u;
    public const uint AidApocalypse = 40296u;
    public const uint AidApocalypseAoe = 40297u;
    public const uint AidSpiritTaker = 40288u;
    public const uint AidSpiritTakerAoe = 40289u;
    public const uint AidApocalypseDarkEruption = 40273u;
    public const uint AidDarkestDance = 40181u;
    public const uint AidDarkestDanceBait = 40182u;
    public const uint AidDarkestDanceKnockback = 40183u;
    public const uint AidMemorysEnd = 40300u;

    // -------------------------------------------------------------------------
    // Verified P4 Action IDs
    // -------------------------------------------------------------------------
    public const uint AidMaterialization = 40246u;
    public const uint AidEdgeOfOblivion = 40174u;
    public const uint AidAkhRhai = 40237u;
    public const uint AidAkhRhaiAoe = 40238u;
    public const uint AidDarklitDragonsongUsurper = 40239u;
    public const uint AidDarklitDragonsongOracle = 40301u;
    public const uint AidPathOfLight = 40187u;
    public const uint AidPathOfLightAoe = 40190u;
    public const uint AidHallowedWingsL = 40227u;
    public const uint AidHallowedWingsR = 40228u;
    public const uint AidSomberDance = 40283u;
    public const uint AidSomberDanceAoe1 = 40284u;
    public const uint AidSomberDanceAoe2 = 40285u;
    public const uint AidAkhMornUsurper = 40247u;
    public const uint AidAkhMornOracle = 40302u;
    public const uint AidAkhMornAoeUsurper = 40248u;
    public const uint AidAkhMornAoeOracle = 40303u;
    public const uint AidMornAfahUsurper = 40249u;
    public const uint AidMornAfahOracle = 40304u;
    public const uint AidMornAfahAoe = 40250u;
    public const uint AidCrystallizeTimeUsurper = 40240u;
    public const uint AidCrystallizeTimeOracle = 40298u;
    public const uint AidCrystallizeTimeMaelstrom = 40299u;
    public const uint AidCrystallizeTimeDarkAero = 40280u;
    public const uint AidTidalLight = 40251u;
    public const uint AidTidalLightAoeFirst = 40252u;
    public const uint AidTidalLightAoeRest = 40253u;
    public const uint AidQuietus = 40281u;
    public const uint AidLongingOfTheLost = 40241u;
    public const uint AidDrachenWandererDisappear = 40244u;
    public const uint AidCrystallizeTimeHallowedWings1 = 40229u;
    public const uint AidCrystallizeTimeHallowedWings2 = 40230u;
    public const uint AidCrystallizeTimeHallowedWingsAoe = 40332u;
    public const uint AidAbsoluteZeroP4 = 40245u;
    public const uint AidMemorysEndP4 = 40305u;

    // -------------------------------------------------------------------------
    // Verified P5 Action IDs
    // -------------------------------------------------------------------------
    public const uint AidFulgentBlade = 40306u;
    public const uint AidPathOfLightFirst = 40307u;
    public const uint AidPathOfLightRest = 40308u;
    public const uint AidPathOfDarknessFirst = 40118u;
    public const uint AidPathOfDarknessRest = 40309u;
    public const uint AidAkhMornPandora = 40310u;
    public const uint AidAkhMornPandoraAoe1 = 40311u;
    public const uint AidAkhMornPandoraAoe2 = 40312u;
    public const uint AidParadiseRegained = 40319u;
    public const uint AidWingsDarkAndLightDL = 40233u;
    public const uint AidWingsDarkAndLightLD = 40313u;
    public const uint AidWingsDarkAndLightExplosion = 40320u;
    public const uint AidWingsDarkAndLightCleaveLight = 40314u;
    public const uint AidWingsDarkAndLightCleaveDark = 40315u;
    public const uint AidWingsDarkAndLightTetherLight = 39879u;
    public const uint AidWingsDarkAndLightTetherDark = 39880u;
    public const uint AidPolarizingStrikes = 40316u;
    public const uint AidCruelPathOfLightBait = 40317u;
    public const uint AidCruelPathOfDarknessBait = 40318u;
    public const uint AidCruelPathOfLightAoe = 40119u;
    public const uint AidCruelPathOfDarknessAoe = 40120u;
    public const uint AidPolarizingPaths = 40234u;
    public const uint AidPandorasBox = 40326u;
    public const uint AidParadiseLostP5 = 40327u;
    public const uint AidParadiseLostP5Aoe = 40328u;

    // -------------------------------------------------------------------------
    // Verified Status IDs
    // -------------------------------------------------------------------------
    public const uint SidPowderMarkTrail = 4166u;
    public const uint SidThinIce = 911u;
    public const uint SidWeightOfLight = 4159u;
    public const uint SidLightsteeped = 2257u;
    public const uint SidInvincibility = 775u;
    public const uint SidUnholyDarkness = 2454u;
    public const uint SidDarkFire = 2455u;
    public const uint SidShadoweye = 2456u;
    public const uint SidDarkEruption = 2460u;
    public const uint SidDarkWater = 2461u;
    public const uint SidDarkBlizzard = 2462u;
    public const uint SidDarkAero = 2463u;
    public const uint SidSpellInWaitingReturn = 2464u;
    public const uint SidDelightsHourglassRotation = 2970u;
    public const uint SidReturn = 2452u;
    public const uint SidStun = 4163u;
    public const uint SidWyrmclaw = 3263u;
    public const uint SidWyrmfang = 3264u;
    public const uint SidLightResistanceDown = 4164u;
    public const uint SidDarkResistanceDown = 3323u;

    // -------------------------------------------------------------------------
    // Verified Icon & Tether IDs
    // -------------------------------------------------------------------------
    public const uint IconPowderMarkTrail = 218u;
    public const uint IconFrigidStone = 345u;
    public const uint IconHallowedRay = 525u;
    public const uint IconBmrLuminousHammer = 375u;
    public const uint IconBlackHalo = 259u;
    public const uint IconDelayedDarkWater = 62u;
    public const uint IconDarkWater = 184u;
    public const uint IconDarkEruption = 139u;

    public const uint TetherFire = 0xF9u;
    public const uint TetherLightning = 0x11Fu;
    public const uint TetherLightRampantChains = 0x6Eu;
    public const uint TetherLightRampantCurse = 0x6Fu;
    public const uint TetherHiemalRay = 84u;
    public const uint TetherUltimateRelativitySlow = 133u;
    public const uint TetherUltimateRelativityQuicken = 134u;
    public const uint TetherMornAfahHpCheck = 1u;
    public const uint TetherMornAfahHpFail = 2u;

    internal const ushort ModIdIceVeilHole = 10;
    internal const short ModPrioIceVeilHole = 20;
    private const ushort TagIceVeilHoleOn = 100;
    private const ushort TagIceVeilHoleOff = 101;

    internal static ArenaBoundsSpec BuildIceVeilArenaBounds()
    {
        Span<ArenaCutout> holes = stackalloc ArenaCutout[1];
        holes[0] = ArenaCutout.Circle(new Vector2(100.5f, 100f), 6f);
        return ArenaBoundsSpec.CustomMultiDiff(ArenaCenterXZ, ArenaRadiusYalms, 0f, holes);
    }

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public FruEncounterScript()
        : base(ArenaBoundsSpec.Circle(ArenaCenterXZ, ArenaRadiusYalms))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(ArenaBoundsSpec.Circle(ArenaCenterXZ, ArenaRadiusYalms));

        b.Oid(OidBossP1, 1, isBoss: true);

        b.MapEffect(0x18, 0x00020001u, TagIceVeilHoleOn);
        b.MapEffect(0x18, 0x00080004u, TagIceVeilHoleOff);
        b.On(MechEventKind.MapEffect, TagIceVeilHoleOn)
            .SetArenaModifier(ModIdIceVeilHole, ModPrioIceVeilHole, ArenaModifierOp.ReplaceOuter, BuildIceVeilArenaBounds());
        b.On(MechEventKind.MapEffect, TagIceVeilHoleOff)
            .ClearArenaModifier(ModIdIceVeilHole);

        b.CombatHint(CombatHintKind.Raidwide, actionId: AidBurnishedGlory, severity: 4, hintCode: "fru_burnished_glory");
        b.CombatHint(CombatHintKind.TankBuster, actionId: AidPowderMarkTrail, severity: 4, hintCode: "fru_powder_mark_tb");
        b.CombatHint(CombatHintKind.TankBuster, actionId: AidQuadrupleSlapFirst, severity: 5, hintCode: "fru_quad_slap_1");
        b.CombatHint(CombatHintKind.TankSwap, actionId: AidQuadrupleSlapFirst, severity: 5, hintCode: "fru_quad_slap_swap");
        b.CombatHint(CombatHintKind.TankBuster, actionId: AidQuadrupleSlapSecond, severity: 5, hintCode: "fru_quad_slap_2");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidDiamondDust, severity: 4, hintCode: "fru_diamond_dust");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidAbsoluteZero, severity: 5, hintCode: "fru_absolute_zero");
        b.CombatHint(CombatHintKind.HealCheck, actionId: AidHellsJudgment, severity: 5, hintCode: "fru_hells_judgment_1hp");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidShockwavePulsar, severity: 4, hintCode: "fru_shockwave_pulsar");
        b.CombatHint(CombatHintKind.TankBuster, actionId: AidBlackHalo, severity: 5, hintCode: "fru_black_halo_shared");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidMemorysEnd, severity: 5, hintCode: "fru_enrage_raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidMemorysEndP4, severity: 5, hintCode: "fru_enrage_raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidAbsoluteZeroP4, severity: 5, hintCode: "fru_enrage_raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidEnrageP1, severity: 5, hintCode: "fru_enrage_raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidEdgeOfOblivion, severity: 3, hintCode: "fru_edge_of_oblivion");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidDarklitDragonsongUsurper, severity: 4, hintCode: "fru_darklit_dragonsong");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidCrystallizeTimeOracle, severity: 5, hintCode: "fru_crystallize_time");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidFulgentBlade, severity: 4, hintCode: "fru_fulgent_blade");
        b.CombatHint(CombatHintKind.Mitigation, actionId: AidPandorasBox, severity: 5, hintCode: "fru_pandoras_box_tank_lb");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidPandorasBox, severity: 5, hintCode: "fru_pandoras_box_raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidParadiseLostP5, severity: 5, hintCode: "fru_paradise_lost_enrage");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidParadiseLostP5Aoe, severity: 5, hintCode: "fru_paradise_lost_enrage");

        b.Transformer(new FruArenaRuleTransformer());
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

    public override void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new FruArenaAndHintsComponent(this));
        ActivatePersistentComponent(new FruP1CyclonicBreakComponent(this));
        ActivatePersistentComponent(new FruP1UtopianSkyComponent(this));
        ActivatePersistentComponent(new FruP1TurnOfHeavensAndBoundComponent(this));
        ActivatePersistentComponent(new FruP1FallOfFaithComponent(this));
        ActivatePersistentComponent(new FruP1ExplosionComponent(this));
        ActivatePersistentComponent(new FruP2DiamondDustComponent(this));
        ActivatePersistentComponent(new FruP2HallowedRayAndMirrorComponent(this));
        ActivatePersistentComponent(new FruP2LightRampantComponent(this));
        ActivatePersistentComponent(new FruP2IntermissionComponent(this));
        ActivatePersistentComponent(new FruP3UltimateRelativityComponent(this));
        ActivatePersistentComponent(new FruP3ApocalypseComponent(this));
        ActivatePersistentComponent(new FruP4DarklitAndAkhComponent(this));
        ActivatePersistentComponent(new FruP4CrystallizeTimeComponent(this));
        ActivatePersistentComponent(new FruP5Component(this));
    }

    private static bool IsGroup2Position(PartyPosition pos, int slot) => pos switch
    {
        PartyPosition.ST or PartyPosition.H2 or PartyPosition.D2 or PartyPosition.D4 => true,
        PartyPosition.MT or PartyPosition.H1 or PartyPosition.D1 or PartyPosition.D3 => false,
        _ => slot >= 4
    };

    // =========================================================================
    // 1. Cross-phase Arena Cutouts, Raidwides, Tankbusters, Adds & Hints
    // =========================================================================
    private sealed class FruArenaAndHintsComponent : EncounterComponent
    {
        private struct HintEntry
        {
            public CombatHintKind Kind;
            public ulong SourceId;
            public ulong TargetId;
            public uint ActionId;
            public float TriggerAtSec;
            public byte Severity;
            public string HintCode;
        }

        private readonly HintEntry[] _hints = new HintEntry[12];
        private int _hintCount;

        // PowderMarkTrail spread tracking (10y circle on marked tank + closest player).
        private bool _powderActive;
        private ulong _powderTargetId;
        private float _powderEndSec;

        // BlackHalo shared tankbuster cone (60y, 45 deg half-angle).
        private bool _blackHaloActive;
        private ulong _blackHaloCasterId;
        private ulong _blackHaloTargetId;
        private float _blackHaloStartSec;
        private float _blackHaloEndSec;

        // MornAfah HP check alert and Intermission Gaia Icecrusher flag.
        private bool _hpCheckFail;
        private float _hpCheckUntilSec;
        private bool _gaiaHammer;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public FruArenaAndHintsComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_hints, 0, _hints.Length);
            _hintCount = 0;
            _powderActive = false;
            _powderTargetId = 0UL;
            _powderEndSec = 0f;
            _blackHaloActive = false;
            _blackHaloCasterId = 0UL;
            _blackHaloTargetId = 0UL;
            _blackHaloStartSec = 0f;
            _blackHaloEndSec = 0f;
            _hpCheckFail = false;
            _hpCheckUntilSec = 0f;
            _gaiaHammer = false;
            ((FruEncounterScript)Module).ClearArenaModifierSynced(ModIdIceVeilHole);
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidPowderMarkTrail);
            sink.RegisterOwnedActionId(AidBurnMark);
            sink.RegisterOwnedActionId(AidBurnishedGlory);
            sink.RegisterOwnedActionId(AidEnrageP1);
            sink.RegisterOwnedActionId(AidQuadrupleSlapFirst);
            sink.RegisterOwnedActionId(AidQuadrupleSlapSecond);
            sink.RegisterOwnedActionId(AidDiamondDust);
            sink.RegisterOwnedActionId(AidAbsoluteZero);
            sink.RegisterOwnedActionId(AidAbsoluteZeroAoe);
            sink.RegisterOwnedActionId(AidJunction);
            sink.RegisterOwnedActionId(AidHellsJudgment);
            sink.RegisterOwnedActionId(AidShockwavePulsar);
            sink.RegisterOwnedActionId(AidBlackHalo);
            sink.RegisterOwnedActionId(AidMemorysEnd);
            sink.RegisterOwnedActionId(AidEdgeOfOblivion);
            sink.RegisterOwnedActionId(AidDarklitDragonsongUsurper);
            sink.RegisterOwnedActionId(AidDarklitDragonsongOracle);
            sink.RegisterOwnedActionId(AidCrystallizeTimeUsurper);
            sink.RegisterOwnedActionId(AidCrystallizeTimeOracle);
            sink.RegisterOwnedActionId(AidQuietus);
            sink.RegisterOwnedActionId(AidAbsoluteZeroP4);
            sink.RegisterOwnedActionId(AidMemorysEndP4);
            sink.RegisterOwnedActionId(AidFulgentBlade);
            sink.RegisterOwnedActionId(AidPandorasBox);
            sink.RegisterOwnedActionId(AidParadiseLostP5);
            sink.RegisterOwnedActionId(AidParadiseLostP5Aoe);
            sink.RegisterOwnedActionId(AidIcecrusher);
            sink.RegisterOwnedHeadmarkerId(IconPowderMarkTrail);
            sink.RegisterOwnedHeadmarkerId(IconBlackHalo);
            sink.RegisterOwnedTetherId(TetherMornAfahHpFail);
            sink.RegisterOwnedTetherId(TetherMornAfahHpCheck);
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            // Intermission Ice Veil central collision hole (off-center at 100.5, 100, radius 6).
            if (mapEffect.Index == 0x18)
            {
                if (mapEffect.State == 0x00020001u)
                {
                    var iceVeilBounds = BuildIceVeilArenaBounds();
                    ((FruEncounterScript)Module).SetArenaModifierSynced(ModIdIceVeilHole, ModPrioIceVeilHole, ArenaModifierOp.ReplaceOuter, in iceVeilBounds);
                }
                else if (mapEffect.State == 0x00080004u)
                {
                    ((FruEncounterScript)Module).ClearArenaModifierSynced(ModIdIceVeilHole);
                }
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidBlackHalo)
            {
                var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
                _blackHaloActive = true;
                _blackHaloCasterId = caster.EntityId;
                _blackHaloTargetId = cast.TargetEntityId != 0UL ? cast.TargetEntityId : caster.TargetId;
                _blackHaloStartSec = nowSec;
                _blackHaloEndSec = endSec;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidBlackHalo)
                _blackHaloActive = false;

            for (var i = _hintCount - 1; i >= 0; i--)
            {
                if (_hints[i].SourceId == caster.EntityId && _hints[i].ActionId == cast.ActionId)
                    RemoveHint(i);
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidBurnMark)
                _powderActive = false;
            else if (cast.ActionId == AidIcecrusher)
                _gaiaHammer = true;
            else if (cast.ActionId == AidQuietus)
                AddHint(CombatHintKind.Raidwide, caster.EntityId, 0UL, cast.ActionId, nowSec + 0.5f, 4, "fru_quietus");
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidPowderMarkTrail)
            {
                _powderActive = true;
                _powderTargetId = actor.EntityId;
                _powderEndSec = nowSec + (status.RemainingSec > 0.2f ? status.RemainingSec : 15f);
            }
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidPowderMarkTrail && actor.EntityId == _powderTargetId)
                _powderActive = false;
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId == TetherMornAfahHpFail)
            {
                _hpCheckFail = true;
                _hpCheckUntilSec = nowSec + 4f;
            }
            else if (tether.TetherId == TetherMornAfahHpCheck)
            {
                _hpCheckFail = false;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            var nowSec = world.NowSec;
            for (var i = _hintCount - 1; i >= 0; i--)
            {
                if (nowSec > _hints[i].TriggerAtSec + 0.5f)
                    RemoveHint(i);
            }
            if (_powderActive && nowSec > _powderEndSec + 0.3f)
                _powderActive = false;
            if (_blackHaloActive && nowSec > _blackHaloEndSec + 0.3f)
                _blackHaloActive = false;
            if (_hpCheckFail && nowSec > _hpCheckUntilSec)
                _hpCheckFail = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var nowSec = world.NowSec;

            for (var i = 0; i < _hintCount; i++)
            {
                ref readonly var h = ref _hints[i];
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = h.Kind,
                    SourceEntityId = h.SourceId,
                    TargetEntityId = h.TargetId,
                    ActionOrStatusId = h.ActionId,
                    TriggerAtSec = h.TriggerAtSec,
                    Severity = h.Severity,
                    HintCode = h.HintCode
                });
            }

            // Priority targets for Intermission crystals & Ice Veil invincibility check.
            var iceVeilInvuln = false;
            for (var i = 0; i < world.Statuses.Length; i++)
            {
                if (world.Statuses[i].StatusId == SidInvincibility)
                {
                    if (world.TryFindActor(world.Statuses[i].TargetEntityId, out var stActor) && stActor.DataId == OidIceVeil)
                        iceVeilInvuln = true;
                }
            }

            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var a = ref world.Actors[i];
                if (a.IsDead) continue;
                if (a.DataId == OidCrystalOfLight && a.IsTargetable)
                {
                    sink.SubmitPriorityTarget(new PriorityTargetSpec
                    {
                        EntityId = a.EntityId,
                        DataId = a.DataId,
                        Kind = PriorityTargetKind.FocusAdd,
                        Priority = 10,
                        ReasonCode = "fru_crystal_of_light"
                    });
                }
                else if (a.DataId == OidCrystalOfDarkness && a.IsTargetable)
                {
                    sink.SubmitPriorityTarget(new PriorityTargetSpec
                    {
                        EntityId = a.EntityId,
                        DataId = a.DataId,
                        Kind = PriorityTargetKind.Forbidden,
                        Priority = 50,
                        ReasonCode = "fru_crystal_of_darkness_ignore"
                    });
                }
                else if (a.DataId == OidIceVeil && a.IsTargetable)
                {
                    var hpRatio = a.MaxHp > 0u ? (float)a.CurrentHp / a.MaxHp : 1f;
                    var waitHammer = !_gaiaHammer && hpRatio < 0.5f;
                    var forbidden = iceVeilInvuln || waitHammer;
                    sink.SubmitPriorityTarget(new PriorityTargetSpec
                    {
                        EntityId = a.EntityId,
                        DataId = a.DataId,
                        Kind = forbidden ? PriorityTargetKind.Forbidden : PriorityTargetKind.FocusAdd,
                        Priority = forbidden ? 100 : 5,
                        ReasonCode = iceVeilInvuln
                            ? "fru_ice_veil_invuln"
                            : (waitHammer ? "fru_ice_veil_wait_hammer" : "fru_ice_veil_focus")
                    });
                }
                else if (a.DataId == OidFragmentOfFate)
                {
                    sink.SubmitRadarMarker(new RadarMarkerSpec
                    {
                        Id = 0x45B100u,
                        Kind = RadarMarkerKind.CircleRing,
                        PosXZ = a.PosXZ,
                        RadiusYalms = a.HitboxRadius > 0.5f ? a.HitboxRadius : 3.5f,
                        Label = "FRAGMENT"
                    });
                }
            }

            // PowderMarkTrail active spread hazard (10y on marked tank + closest player).
            if (_powderActive && nowSec >= _powderEndSec - 2.5f && world.TryFindActor(_powderTargetId, out var pmTarget))
            {
                var selfId = world.Player.EntityId;
                var isTank = world.Player.Role == JobRole.Tank;
                ulong closestId = 0UL;
                var closestPos = Vector2.Zero;
                var bestDistSq = float.MaxValue;
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var a = ref world.Actors[i];
                    if (a.EntityId == _powderTargetId || a.IsDead || (uint)a.PartySlot >= 8u)
                        continue;
                    var dSq = Vector2.DistanceSquared(a.PosXZ, pmTarget.PosXZ);
                    if (dSq < bestDistSq)
                    {
                        bestDistSq = dSq;
                        closestId = a.EntityId;
                        closestPos = a.PosXZ;
                    }
                }

                if (selfId != _powderTargetId)
                {
                    sink.SubmitHazard(HazardSpec.Circle(pmTarget.PosXZ, 10f, nowSec, _powderEndSec,
                        HazardCertainty.AllyOwnedDynamic, _powderTargetId, AidBurnMark, dangerWeight: 4f, actionId: AidBurnMark));
                }
                if (closestId != 0UL && closestId != selfId && !isTank)
                {
                    sink.SubmitHazard(HazardSpec.Circle(closestPos, 10f, nowSec, _powderEndSec,
                        HazardCertainty.AllyOwnedDynamic, closestId, AidBurnMark + 1u, dangerWeight: 4f, actionId: AidBurnMark));
                }
            }

            // BlackHalo 60y +/-45 deg shared tankbuster cone.
            if (_blackHaloActive && world.TryFindActor(_blackHaloCasterId, out var bhCaster))
            {
                var facing = bhCaster.FacingRad;
                if (world.TryFindActor(_blackHaloTargetId, out var bhTarget))
                    facing = MechanicsMath.FacingBetween(bhCaster.PosXZ, bhTarget.PosXZ);

                if (world.Player.Role == JobRole.Tank)
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.StackOnAlly,
                        TargetXZ = bhCaster.PosXZ + (MechanicsMath.DirectionFromFacing(facing) * 6f),
                        RadiusYalms = 3f,
                        TargetEntityId = _blackHaloTargetId,
                        TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                        Weight = 6f,
                        StartSec = _blackHaloStartSec,
                        EndSec = _blackHaloEndSec,
                        IsMandatory = true
                    });
                }
                else
                {
                    sink.SubmitHazard(HazardSpec.Cone(bhCaster.PosXZ, facing, 60f, 45f * DegToRad,
                        _blackHaloStartSec, _blackHaloEndSec, ownerEntityId: _blackHaloCasterId, id: AidBlackHalo, dangerWeight: 4f, actionId: AidBlackHalo));
                }
            }

            if (_hpCheckFail)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Mitigation,
                    ActionOrStatusId = TetherMornAfahHpFail,
                    TriggerAtSec = _hpCheckUntilSec,
                    Severity = 5,
                    HintCode = "fru_morn_afah_hp_diff"
                });
            }
        }

        private void AddHint(CombatHintKind kind, ulong sourceId, ulong targetId, uint actionId, float triggerAtSec, byte severity, string code)
        {
            if (_hintCount >= _hints.Length) return;
            _hints[_hintCount++] = new HintEntry
            {
                Kind = kind,
                SourceId = sourceId,
                TargetId = targetId,
                ActionId = actionId,
                TriggerAtSec = triggerAtSec,
                Severity = severity,
                HintCode = code
            };
        }

        private void RemoveHint(int idx)
        {
            var rem = _hintCount - idx - 1;
            if (rem > 0) Array.Copy(_hints, idx + 1, _hints, idx, rem);
            _hints[--_hintCount] = default;
        }
    }

    // =========================================================================
    // 2. P1 Cyclonic Break (protean cones + fire pairs / lightning spreads)
    // =========================================================================
    private sealed class FruP1CyclonicBreakComponent : EncounterComponent
    {
        private struct ConeEntry
        {
            public Vector2 OriginXZ;
            public float FacingRad;
            public float HitAtSec;
        }

        private const int MaxCones = 16;
        private const float ConeRadius = 60f;
        private const float ConeHalfAngleRad = 11.5f * DegToRad;
        private const float StepAngleRad = -22.5f * DegToRad;

        private readonly ConeEntry[] _cones = new ConeEntry[MaxCones];
        private int _coneCount;
        private int _mechanicKind; // 0=none, 1=stack pairs, 2=spread
        private float _spreadStackResolveSec;
        private int _restWaveCount;
        private float _lastRestSec;
        private bool _firstFired;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public FruP1CyclonicBreakComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_cones, 0, _cones.Length);
            _coneCount = 0;
            _mechanicKind = 0;
            _spreadStackResolveSec = 0f;
            _restWaveCount = 0;
            _lastRestSec = -10f;
            _firstFired = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidCyclonicBreakBossStack);
            sink.RegisterOwnedActionId(AidCyclonicBreakBossSpread);
            sink.RegisterOwnedActionId(AidCyclonicBreakImageStack);
            sink.RegisterOwnedActionId(AidCyclonicBreakImageSpread);
            sink.RegisterOwnedActionId(AidCyclonicBreakAoeFirst);
            sink.RegisterOwnedActionId(AidCyclonicBreakAoeRest);
            sink.RegisterOwnedActionId(AidCyclonicBreakSinsmoke);
            sink.RegisterOwnedActionId(AidCyclonicBreakSinsmite);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidCyclonicBreakBossStack or AidCyclonicBreakImageStack)
            {
                _mechanicKind = 1;
                _spreadStackResolveSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 6.5f) + 2.7f;
                _coneCount = 0;
                _restWaveCount = 0;
                _firstFired = false;
            }
            else if (cast.ActionId is AidCyclonicBreakBossSpread or AidCyclonicBreakImageSpread)
            {
                _mechanicKind = 2;
                _spreadStackResolveSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 6.5f) + 2.7f;
                _coneCount = 0;
                _restWaveCount = 0;
                _firstFired = false;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidCyclonicBreakAoeFirst)
            {
                _firstFired = true;
                if (_coneCount < MaxCones)
                {
                    _cones[_coneCount++] = new ConeEntry
                    {
                        OriginXZ = caster.PosXZ,
                        FacingRad = cast.RotationRad,
                        HitAtSec = nowSec + 2.1f
                    };
                }
            }
            else if (cast.ActionId == AidCyclonicBreakAoeRest)
            {
                if (nowSec > _lastRestSec + 1.0f)
                {
                    _lastRestSec = nowSec;
                    _restWaveCount++;
                    for (var i = 0; i < _coneCount; i++)
                    {
                        _cones[i].FacingRad = MechanicsMath.NormalizeSignedAngle(_cones[i].FacingRad + StepAngleRad);
                        _cones[i].HitAtSec = nowSec + 2.1f;
                    }
                    if (_restWaveCount >= 3)
                    {
                        _coneCount = 0;
                        _firstFired = false;
                    }
                }
            }
            else if (cast.ActionId is AidCyclonicBreakSinsmoke or AidCyclonicBreakSinsmite)
            {
                _mechanicKind = 0;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_coneCount > 0 && world.NowSec > _cones[0].HitAtSec + 2.5f)
            {
                _coneCount = 0;
                _firstFired = false;
            }
            if (_mechanicKind != 0 && world.NowSec > _spreadStackResolveSec + 2.0f)
                _mechanicKind = 0;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var nowSec = world.NowSec;
            for (var i = 0; i < _coneCount; i++)
            {
                ref readonly var c = ref _cones[i];
                var startSec = MathF.Max(nowSec, c.HitAtSec - 0.35f);
                var hazard = HazardSpec.Cone(c.OriginXZ, c.FacingRad, ConeRadius, ConeHalfAngleRad,
                    startSec, c.HitAtSec, id: 0x9CD100u + (uint)i, dangerWeight: 3f, actionId: AidCyclonicBreakAoeFirst);
                sink.SubmitHazard(in hazard);

                if (_restWaveCount < 2)
                {
                    var nextFacing = MechanicsMath.NormalizeSignedAngle(c.FacingRad + StepAngleRad);
                    var nextHit = c.HitAtSec + 2.1f;
                    var future = HazardSpec.Cone(c.OriginXZ, nextFacing, ConeRadius, ConeHalfAngleRad,
                        MathF.Max(nowSec, nextHit - 0.35f), nextHit, id: 0x9CD200u + (uint)i, dangerWeight: 2f, actionId: AidCyclonicBreakAoeRest);
                    sink.SubmitFutureHazard(in future);
                }
            }

            if (_mechanicKind != 0)
            {
                var center = world.Arena.Shape != ArenaShape.Unbounded ? world.Arena.CenterXZ : ArenaCenterXZ;
                var clockIdx = world.Player.PartyPosition switch
                {
                    PartyPosition.MT => 0,
                    PartyPosition.D4 => 1,
                    PartyPosition.H2 => 2,
                    PartyPosition.D2 => 3,
                    PartyPosition.ST => 4,
                    PartyPosition.D1 => 5,
                    PartyPosition.H1 => 6,
                    PartyPosition.D3 => 7,
                    _ => world.PlayerSlot & 7
                };
                var clockAngle = MathF.PI - (clockIdx * (MathF.PI * 0.25f));
                if (!_firstFired)
                {
                    var dist = world.Player.PartyPosition is PartyPosition.MT or PartyPosition.ST or PartyPosition.D1 or PartyPosition.D2 ? 5.5f : 11.5f;
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = center + (MechanicsMath.DirectionFromFacing(clockAngle) * dist),
                        RadiusYalms = 1.5f,
                        TargetPartyMask = PartyBitMask.FromSlot(world.PlayerSlot),
                        Weight = 5f,
                        StartSec = nowSec,
                        EndSec = _spreadStackResolveSec,
                        IsMandatory = false
                    });
                }

                sink.SubmitDebuffWave(new DebuffWaveSpec
                {
                    WaveId = _mechanicKind == 1 ? AidCyclonicBreakSinsmoke : AidCyclonicBreakSinsmite,
                    StatusId = _mechanicKind == 1 ? AidCyclonicBreakBossStack : AidCyclonicBreakBossSpread,
                    AffectedPartyMask = PartyBitMask.All8,
                    TargetXZ = center,
                    RadiusYalms = 6f,
                    ResolveAtSec = _spreadStackResolveSec,
                    RequiresStack = _mechanicKind == 1,
                    RequiresSpread = _mechanicKind == 2
                });
            }
        }
    }

    // =========================================================================
    // 3. P1 Utopian Sky (PRESERVED test contract on 0x9CD0u + verified BMR IDs)
    // =========================================================================
    private sealed class FruP1UtopianSkyComponent : EncounterComponent
    {
        private struct CloneLine
        {
            public ulong CloneId;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float ResolveSec;
        }

        private readonly CloneLine[] _lines = new CloneLine[4];
        private int _lineCount;
        private byte _dangerousClockMask;
        private int _mechanicKind; // 1=Stack, 2=Spread
        private bool _triggeredByBmrId;
        private float _resolveSec;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public FruP1UtopianSkyComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_lines, 0, _lines.Length);
            _lineCount = 0;
            _dangerousClockMask = 0;
            _mechanicKind = 0;
            _triggeredByBmrId = false;
            _resolveSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidBmrUtopianSkyStack);
            sink.RegisterOwnedActionId(AidBmrUtopianSkySpread);
            sink.RegisterOwnedActionId(AidBmrBlastingZone);
            sink.RegisterOwnedActionId(AidBmrBlastingZoneAoe);
            sink.RegisterOwnedActionId(AidBmrSinboundFire);
            sink.RegisterOwnedActionId(AidBmrSinboundThunder);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidBmrUtopianSkyStack)
            {
                _mechanicKind = 1;
                _triggeredByBmrId = true;
                _resolveSec = nowSec + 14.5f;
            }
            else if (cast.ActionId == AidBmrUtopianSkySpread)
            {
                _mechanicKind = 2;
                _triggeredByBmrId = true;
                _resolveSec = nowSec + 14.5f;
            }
            else if (cast.ActionId == AidUtopianSkyStack)
            {
                // Preserved legacy test contract (IntentCommitmentP1BTests dispatches 0x9CD0u).
                _mechanicKind = 1;
                _resolveSec = nowSec + 14.5f;
            }
            else if (cast.ActionId == AidUtopianSkySpread)
            {
                _mechanicKind = 2;
                _resolveSec = nowSec + 14.5f;
            }
            else if (cast.ActionId is AidBmrBlastingZone or AidBlastingZone)
            {
                AddCloneLine(caster.EntityId, caster.PosXZ, cast.RotationRad, cast.EndSec > nowSec ? cast.EndSec : nowSec + 10f);
            }
        }

        public override void OnActorModelStateChanged(in EncounterActor actor, ushort oldState, ushort newState, float nowSec)
        {
            if (actor.DataId == OidFatebreakersImage && newState == 4)
                AddCloneLine(actor.EntityId, actor.PosXZ, actor.FacingRad, nowSec + 9.1f);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidBmrBlastingZoneAoe or AidBlastingZoneAoe)
            {
                _lineCount = 0;
            }
            else if (cast.ActionId is AidBmrSinboundFire or AidBmrSinboundThunder or AidSinboundFire or AidSinboundThunder)
            {
                _mechanicKind = 0;
                _triggeredByBmrId = false;
            }
            else if (cast.ActionId == AidCyclonicBreakAoeFirst && !_triggeredByBmrId && _lineCount == 0)
            {
                // In live fights, 0x9CD0u is CyclonicBreakBossStack; clear legacy prior once CyclonicBreak fires.
                _mechanicKind = 0;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _lineCount - 1; i >= 0; i--)
            {
                if (world.NowSec > _lines[i].ResolveSec + 0.2f)
                {
                    var rem = _lineCount - i - 1;
                    if (rem > 0) Array.Copy(_lines, i + 1, _lines, i, rem);
                    _lines[--_lineCount] = default;
                }
            }
            if (_mechanicKind != 0 && _lineCount == 0 && world.NowSec > _resolveSec + 2.0f)
            {
                _mechanicKind = 0;
                _triggeredByBmrId = false;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var nowSec = world.NowSec;
            var center = world.Arena.Shape != ArenaShape.Unbounded ? world.Arena.CenterXZ : ArenaCenterXZ;

            for (var i = 0; i < _lineCount; i++)
            {
                ref readonly var l = ref _lines[i];
                sink.SubmitCloneProjection(new CloneProjectionSpec
                {
                    CloneEntityId = l.CloneId,
                    SourceEntityId = l.CloneId,
                    OriginXZ = l.OriginXZ,
                    FacingRad = l.FacingRad,
                    Shape = HazardShape.Rect,
                    Param1 = 50f,
                    Param2 = 8f,
                    ResolveAtSec = l.ResolveSec
                });
                sink.SubmitHazard(HazardSpec.Rect(l.OriginXZ, l.FacingRad, 50f, 8f, nowSec, l.ResolveSec, id: 0x9CDD00u + (uint)i, dangerWeight: 4f, actionId: AidBmrBlastingZoneAoe));
            }

            if (_lineCount >= 3)
            {
                var folded = (byte)((_dangerousClockMask | (_dangerousClockMask >> 4)) & 0x0F);
                var safeAxis = 0;
                for (var k = 0; k < 4; k++)
                {
                    if ((folded & (1 << k)) == 0) { safeAxis = k; break; }
                }

                var isGroup2 = IsGroup2Position(world.Player.PartyPosition, world.PlayerSlot);
                var angle = (safeAxis * (MathF.PI * 0.25f)) + (isGroup2 ? MathF.PI : 0f);
                var dist = _mechanicKind == 1 ? 13f : 17.5f;
                var safeSpot = center + (MechanicsMath.DirectionFromFacing(angle) * dist);
                var resolveInSec = _resolveSec > nowSec ? _resolveSec - nowSec : 5f;
                sink.SubmitBranchSafeRegion(new BranchSafeRegion
                {
                    BranchId = (byte)safeAxis,
                    IsValid = true,
                    SlidecastAllowanceSteps = 2,
                    SafeCenterXZ = safeSpot,
                    SafeRadiusYalms = 1.5f,
                    Probability = 1f,
                    ResolveInSec = resolveInSec
                });
                sink.SetBranchState(activeBranchMask: (byte)(1 << safeAxis), hasResolvedBranch: false, resolvedBranchId: 0);
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = safeSpot,
                    RadiusYalms = 1.5f,
                    TargetPartyMask = PartyBitMask.FromSlot(world.PlayerSlot),
                    Weight = 10f,
                    StartSec = nowSec,
                    EndSec = _resolveSec > nowSec ? _resolveSec : nowSec + 5f,
                    IsMandatory = true
                });
            }

            if (_mechanicKind != 0)
            {
                if (_lineCount < 3)
                {
                    var isGroup2 = IsGroup2Position(world.Player.PartyPosition, world.PlayerSlot);
                    var dist = _mechanicKind == 1 ? 13f : 17.5f;
                    var resolveInSec = _resolveSec > nowSec ? _resolveSec - nowSec : 6f;
                    for (var axis = 0; axis < 4; axis++)
                    {
                        var angle = (axis * (MathF.PI * 0.25f)) + (isGroup2 ? MathF.PI : 0f);
                        var spot = center + (MechanicsMath.DirectionFromFacing(angle) * dist);
                        sink.SubmitBranchSafeRegion(new BranchSafeRegion
                        {
                            BranchId = (byte)axis,
                            IsValid = true,
                            SlidecastAllowanceSteps = 2,
                            SafeCenterXZ = spot,
                            SafeRadiusYalms = 2.0f,
                            Probability = 0.25f,
                            ResolveInSec = resolveInSec
                        });
                    }
                    sink.SetBranchState(activeBranchMask: 0b0000_1111, hasResolvedBranch: false, resolvedBranchId: 0);
                }

                sink.SubmitDebuffWave(new DebuffWaveSpec
                {
                    WaveId = _mechanicKind == 1 ? AidBmrSinboundFire : AidBmrSinboundThunder,
                    StatusId = _mechanicKind == 1 ? AidBmrUtopianSkyStack : AidBmrUtopianSkySpread,
                    AffectedPartyMask = PartyBitMask.All8,
                    TargetXZ = center,
                    RadiusYalms = _mechanicKind == 1 ? 6f : 5f,
                    ResolveAtSec = _resolveSec > nowSec ? _resolveSec : nowSec + 6f,
                    RequiresStack = _mechanicKind == 1,
                    RequiresSpread = _mechanicKind == 2
                });
            }
        }

        private void AddCloneLine(ulong cloneId, Vector2 posXZ, float facingRad, float resolveSec)
        {
            if (_lineCount >= _lines.Length) return;
            _lines[_lineCount++] = new CloneLine { CloneId = cloneId, OriginXZ = posXZ, FacingRad = facingRad, ResolveSec = resolveSec };
            var off = posXZ - ArenaCenterXZ;
            var ang = MathF.Atan2(off.X, off.Y);
            var idx = ((int)MathF.Round(ang / (MathF.PI * 0.25f)) + 8) & 7;
            _dangerousClockMask |= (byte)(1 << idx);
        }
    }

    // =========================================================================
    // 4. P1 Turn of the Heavens, Burnt Strike, Blastburn, Brightfire & Bound of Faith
    // =========================================================================
    private sealed class FruP1TurnOfHeavensAndBoundComponent : EncounterComponent
    {
        private struct RectCast
        {
            public ulong CasterId;
            public uint ActionId;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float HalfWidth;
            public float StartSec;
            public float EndSec;
        }

        private struct CircleCast
        {
            public ulong CasterId;
            public uint ActionId;
            public Vector2 OriginXZ;
            public float Radius;
            public float StartSec;
            public float EndSec;
        }

        private readonly RectCast[] _rects = new RectCast[8];
        private int _rectCount;
        private readonly CircleCast[] _circles = new CircleCast[16];
        private int _circleCount;

        // Blastburn SplitLeftRight knockback (shared between Turn of Heavens and Explosions).
        private bool _blastburnActive;
        private Vector2 _blastburnOriginXZ;
        private float _blastburnFacingRad;
        private float _blastburnStartSec;
        private float _blastburnEndSec;

        // Bound of Faith tethers.
        private bool _boundActive;
        private uint _safeHaloOid;
        private readonly ulong[] _boundTargets = new ulong[2];
        private int _boundCount;
        private float _boundResolveSec;
        private bool _fettersApplied;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public FruP1TurnOfHeavensAndBoundComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_rects, 0, _rects.Length);
            _rectCount = 0;
            Array.Clear(_circles, 0, _circles.Length);
            _circleCount = 0;
            _blastburnActive = false;
            _boundActive = false;
            _safeHaloOid = 0u;
            Array.Clear(_boundTargets, 0, _boundTargets.Length);
            _boundCount = 0;
            _boundResolveSec = 0f;
            _fettersApplied = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidTurnOfHeavensFire);
            sink.RegisterOwnedActionId(AidTurnOfHeavensLightning);
            sink.RegisterOwnedActionId(AidTurnOfHeavensBurntStrikeFire);
            sink.RegisterOwnedActionId(AidTurnOfHeavensBlastburn);
            sink.RegisterOwnedActionId(AidTurnOfHeavensBurntStrikeLightning);
            sink.RegisterOwnedActionId(AidTurnOfHeavensBurnout);
            sink.RegisterOwnedActionId(AidBrightfireSmall);
            sink.RegisterOwnedActionId(AidBrightfireLarge);
            sink.RegisterOwnedActionId(AidBoundOfFaith);
            sink.RegisterOwnedActionId(AidFloatingFetters);
            sink.RegisterOwnedActionId(AidBoundOfFaithSinsmoke);
            sink.RegisterOwnedActionId(AidExplosionBurntStrikeFire);
            sink.RegisterOwnedActionId(AidExplosionBlastburn);
            sink.RegisterOwnedActionId(AidExplosionBurntStrikeLightning);
            sink.RegisterOwnedActionId(AidExplosionBurnout);
            sink.RegisterOwnedTetherId(TetherFire);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 8f;
            switch (cast.ActionId)
            {
                case AidTurnOfHeavensFire:
                    _safeHaloOid = OidHaloOfLevin;
                    break;
                case AidTurnOfHeavensLightning:
                    _safeHaloOid = OidHaloOfFlame;
                    break;
                case AidBoundOfFaith:
                    _boundActive = true;
                    _boundCount = 0;
                    _fettersApplied = false;
                    _boundResolveSec = endSec + 0.6f;
                    break;
                case AidTurnOfHeavensBurntStrikeFire:
                case AidTurnOfHeavensBurntStrikeLightning:
                case AidExplosionBurntStrikeFire:
                case AidExplosionBurntStrikeLightning:
                    AddRect(caster.EntityId, cast.ActionId, caster.PosXZ, cast.RotationRad, 5f, nowSec, endSec);
                    break;
                case AidTurnOfHeavensBurnout:
                case AidExplosionBurnout:
                    AddRect(caster.EntityId, cast.ActionId, caster.PosXZ, cast.RotationRad, 10f, nowSec, endSec);
                    break;
                case AidTurnOfHeavensBlastburn:
                case AidExplosionBlastburn:
                    _blastburnActive = true;
                    _blastburnOriginXZ = caster.PosXZ;
                    _blastburnFacingRad = cast.RotationRad;
                    _blastburnStartSec = nowSec;
                    _blastburnEndSec = endSec;
                    break;
                case AidBrightfireSmall:
                    AddCircle(caster.EntityId, cast.ActionId, caster.PosXZ, 5f, nowSec, endSec);
                    break;
                case AidBrightfireLarge:
                    AddCircle(caster.EntityId, cast.ActionId, caster.PosXZ, 10f, nowSec, endSec);
                    break;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidTurnOfHeavensBlastburn or AidExplosionBlastburn)
                _blastburnActive = false;

            for (var i = _rectCount - 1; i >= 0; i--)
            {
                if (_rects[i].CasterId == caster.EntityId && _rects[i].ActionId == cast.ActionId)
                    RemoveRect(i);
            }
            for (var i = _circleCount - 1; i >= 0; i--)
            {
                if (_circles[i].CasterId == caster.EntityId && _circles[i].ActionId == cast.ActionId)
                    RemoveCircle(i);
            }
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (_boundActive && tether.TetherId == TetherFire && _boundCount < 2)
            {
                _boundTargets[_boundCount++] = tether.TargetEntityId;
                _boundResolveSec = nowSec + 10.6f;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidFloatingFetters)
                _fettersApplied = true;
            else if (cast.ActionId == AidBoundOfFaithSinsmoke)
            {
                _boundActive = false;
                _boundCount = 0;
                _fettersApplied = false;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            var nowSec = world.NowSec;
            for (var i = _rectCount - 1; i >= 0; i--)
            {
                if (nowSec > _rects[i].EndSec + 0.2f) RemoveRect(i);
            }
            for (var i = _circleCount - 1; i >= 0; i--)
            {
                if (nowSec > _circles[i].EndSec + 0.2f) RemoveCircle(i);
            }
            if (_blastburnActive && nowSec > _blastburnEndSec + 0.2f)
                _blastburnActive = false;
            if (_boundActive && nowSec > _boundResolveSec + 2.0f)
                _boundActive = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var nowSec = world.NowSec;
            var center = world.Arena.Shape != ArenaShape.Unbounded ? world.Arena.CenterXZ : ArenaCenterXZ;

            for (var i = 0; i < _rectCount; i++)
            {
                ref readonly var r = ref _rects[i];
                sink.SubmitHazard(HazardSpec.Rect(r.OriginXZ, r.FacingRad, 80f, r.HalfWidth,
                    r.StartSec, r.EndSec, backLengthYalms: 40f, ownerEntityId: r.CasterId, id: r.ActionId + (uint)i, dangerWeight: 4f, actionId: r.ActionId));
            }

            for (var i = 0; i < _circleCount; i++)
            {
                ref readonly var c = ref _circles[i];
                sink.SubmitHazard(HazardSpec.Circle(c.OriginXZ, c.Radius,
                    c.StartSec, c.EndSec, ownerEntityId: c.CasterId, id: c.ActionId + (uint)i, dangerWeight: 3f, actionId: c.ActionId));
            }

            if (_blastburnActive)
            {
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Knockback,
                    OriginXZ = _blastburnOriginXZ,
                    DirectionRad = _blastburnFacingRad,
                    DistanceYalms = 15f,
                    StartSec = _blastburnStartSec,
                    EndSec = _blastburnEndSec,
                    IsRadial = false,
                    IsSplitLeftRight = true,
                    ImmuneCanNegate = false,
                    TargetPartyMask = PartyBitMask.All8
                });
            }

            if (_boundActive && _boundCount > 0)
            {
                var safeSideX = 0f;
                if (_safeHaloOid != 0u)
                {
                    var sumX = 0f;
                    var count = 0;
                    for (var i = 0; i < world.Actors.Length; i++)
                    {
                        if (world.Actors[i].DataId == _safeHaloOid)
                        {
                            sumX += world.Actors[i].PosXZ.X - center.X;
                            count++;
                        }
                    }
                    if (count > 0) safeSideX = sumX >= 0f ? 1f : -1f;
                }

                for (var i = 0; i < _boundCount; i++)
                {
                    if (world.TryFindActor(_boundTargets[i], out var tActor))
                    {
                        sink.SubmitRadarMarker(new RadarMarkerSpec
                        {
                            Id = 0x9CE500u + (uint)i,
                            Kind = RadarMarkerKind.CircleRing,
                            PosXZ = tActor.PosXZ,
                            RadiusYalms = 6f,
                            Label = "BOF-STACK",
                            ExpiresAtSec = _boundResolveSec
                        });
                        if (_fettersApplied && i == (IsGroup2Position(world.Player.PartyPosition, world.PlayerSlot) ? 1 : 0))
                        {
                            sink.SubmitGoal(new GoalHintSpec
                            {
                                Kind = GoalHintKind.StackOnAlly,
                                TargetXZ = tActor.PosXZ,
                                RadiusYalms = 4.5f,
                                TargetEntityId = tActor.EntityId,
                                TargetPartyMask = PartyBitMask.FromSlot(world.PlayerSlot),
                                Weight = 8f,
                                StartSec = nowSec,
                                EndSec = _boundResolveSec,
                                IsMandatory = true
                            });
                        }
                    }
                }

                if (!_fettersApplied && safeSideX != 0f)
                {
                    var isG2 = IsGroup2Position(world.Player.PartyPosition, world.PlayerSlot);
                    var anchor = center + new Vector2(safeSideX * 14f, isG2 ? 5.4f : -5.4f);
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = anchor,
                        RadiusYalms = 2f,
                        TargetPartyMask = PartyBitMask.FromSlot(world.PlayerSlot),
                        Weight = 5f,
                        StartSec = nowSec,
                        EndSec = _boundResolveSec,
                        IsMandatory = false
                    });
                }
            }
        }

        private void AddRect(ulong casterId, uint actionId, Vector2 origin, float facing, float halfWidth, float startSec, float endSec)
        {
            if (_rectCount >= _rects.Length) return;
            _rects[_rectCount++] = new RectCast
            {
                CasterId = casterId,
                ActionId = actionId,
                OriginXZ = origin,
                FacingRad = facing,
                HalfWidth = halfWidth,
                StartSec = startSec,
                EndSec = endSec
            };
        }

        private void AddCircle(ulong casterId, uint actionId, Vector2 origin, float radius, float startSec, float endSec)
        {
            if (_circleCount >= _circles.Length) return;
            _circles[_circleCount++] = new CircleCast
            {
                CasterId = casterId,
                ActionId = actionId,
                OriginXZ = origin,
                Radius = radius,
                StartSec = startSec,
                EndSec = endSec
            };
        }

        private void RemoveRect(int idx)
        {
            var rem = _rectCount - idx - 1;
            if (rem > 0) Array.Copy(_rects, idx + 1, _rects, idx, rem);
            _rects[--_rectCount] = default;
        }

        private void RemoveCircle(int idx)
        {
            var rem = _circleCount - idx - 1;
            if (rem > 0) Array.Copy(_circles, idx + 1, _circles, idx, rem);
            _circles[--_circleCount] = default;
        }
    }

    // =========================================================================
    // 5. P1 Fall of Faith (PRESERVED tether/branch logic + RegisterOwnedIds)
    // =========================================================================
    private sealed class FruP1FallOfFaithComponent : EncounterComponent
    {
        private readonly ulong[] _tetherTargets = new ulong[4];
        private readonly bool[] _isFire = new bool[4];
        private int _tetherCount;
        private int _numResolved;
        private float _nextResolveSec;
        private bool _fofActive;
        private bool _suppressForBoundOfFaith;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public FruP1FallOfFaithComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_tetherTargets, 0, _tetherTargets.Length);
            Array.Clear(_isFire, 0, _isFire.Length);
            _tetherCount = 0;
            _numResolved = 0;
            _nextResolveSec = 0f;
            _fofActive = false;
            _suppressForBoundOfFaith = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidBmrFallOfFaithFire);
            sink.RegisterOwnedActionId(AidBmrFallOfFaithSolemnChargeFire);
            sink.RegisterOwnedActionId(AidBmrFallOfFaithLightning);
            sink.RegisterOwnedActionId(AidBmrFallOfFaithSolemnChargeLightning);
            sink.RegisterOwnedActionId(AidBmrFallOfFaithSinsmite);
            sink.RegisterOwnedActionId(AidBmrFallOfFaithBowShock);
            sink.RegisterOwnedActionId(AidBmrFallOfFaithSinblaze);
            sink.RegisterOwnedTetherId(TetherFire);
            sink.RegisterOwnedTetherId(TetherLightning);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidBoundOfFaith)
            {
                _suppressForBoundOfFaith = true;
            }
            else if (cast.ActionId is AidBmrFallOfFaithFire or AidBmrFallOfFaithLightning)
            {
                _suppressForBoundOfFaith = false;
                _fofActive = true;
                _tetherCount = 0;
                _numResolved = 0;
                _nextResolveSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 9f) + 4.1f;
            }
            else if (cast.ActionId == AidBurnishedGlory && _fofActive)
            {
                _fofActive = false;
                _tetherCount = 0;
                _numResolved = 0;
            }
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (_suppressForBoundOfFaith || tether.TetherId is not (TetherFire or TetherLightning) || _tetherCount >= 4)
                return;

            var isFire = tether.TetherId == TetherFire;
            _tetherTargets[_tetherCount] = tether.TargetEntityId;
            _isFire[_tetherCount] = isFire;
            _tetherCount++;
            if (_nextResolveSec <= nowSec)
                _nextResolveSec = nowSec + 4.1f;

            RunState.PushSequenceByte(0, isFire ? (byte)1 : (byte)2);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidBoundOfFaithSinsmoke)
            {
                _suppressForBoundOfFaith = false;
            }
            else if (cast.ActionId is AidBmrFallOfFaithSinblaze or AidBmrFallOfFaithSinsmite or AidFallOfFaithSinblaze or AidFallOfFaithSinsmite)
            {
                _numResolved++;
                _nextResolveSec = nowSec + 2.6f;
                if (_numResolved >= 4)
                    _fofActive = false;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_tetherCount == 0 || _numResolved >= _tetherCount)
                return;

            var nowSec = world.NowSec;
            var center = world.Arena.Shape != ArenaShape.Unbounded ? world.Arena.CenterXZ : ArenaCenterXZ;
            var round = _numResolved;
            var isFire = _isFire[round];
            var sideSign = (round & 1) != 0 ? 1f : -1f;
            var resolveSec = _nextResolveSec > nowSec ? _nextResolveSec : nowSec + 3f;
            var resolveInSec = resolveSec - nowSec;

            var targetId = _tetherTargets[round];
            var tetherSpot = center + new Vector2(sideSign * 5.5f, 0f);
            var targetMask = PartyBitMask.All8;
            var hasLiveTether = false;
            if (world.TryFindActor(targetId, out var tetherActor))
            {
                hasLiveTether = true;
                tetherSpot = tetherActor.PosXZ;
                if (world.TryFindPartySlot(targetId, out var tSlot))
                    targetMask = PartyBitMask.FromSlot(tSlot);

                sink.SubmitRadarMarker(new RadarMarkerSpec
                {
                    Id = 0x9CC950u + (uint)round,
                    Kind = RadarMarkerKind.CircleRing,
                    PosXZ = tetherSpot,
                    RadiusYalms = isFire ? 4.0f : 6.0f,
                    Label = isFire ? "FOF-FIRE" : "FOF-LTN",
                    ExpiresAtSec = resolveSec
                });

                // Emit baited cone prediction toward closest baiters (1 for fire 90 deg, 3 for lightning 120 deg).
                var selfId = world.Player.EntityId;
                var baitCount = isFire ? 1 : 3;
                var halfAngle = isFire ? 45f * DegToRad : 60f * DegToRad;
                var usedMask = 0u;
                for (var b = 0; b < baitCount; b++)
                {
                    var bestIdx = -1;
                    var bestDistSq = float.MaxValue;
                    for (var i = 0; i < world.Actors.Length; i++)
                    {
                        ref readonly var a = ref world.Actors[i];
                        if ((uint)a.PartySlot >= 8u || a.IsDead || a.EntityId == targetId)
                            continue;
                        if ((usedMask & (1u << a.PartySlot)) != 0u)
                            continue;
                        var dSq = Vector2.DistanceSquared(a.PosXZ, tetherSpot);
                        if (dSq < bestDistSq)
                        {
                            bestDistSq = dSq;
                            bestIdx = i;
                        }
                    }
                    if (bestIdx < 0) break;
                    ref readonly var baiter = ref world.Actors[bestIdx];
                    usedMask |= 1u << baiter.PartySlot;
                    if (baiter.EntityId != selfId)
                    {
                        var facing = MechanicsMath.FacingBetween(tetherSpot, baiter.PosXZ);
                        sink.SubmitHazard(HazardSpec.Cone(tetherSpot, facing, 60f, halfAngle,
                            nowSec, resolveSec, HazardCertainty.AllyOwnedDynamic, baiter.EntityId,
                            0x9CC980u + (uint)b, dangerWeight: 3f, actionId: AidBmrFallOfFaithSinsmite));
                    }
                }
            }

            if (!hasLiveTether || _tetherCount < 2)
            {
                sink.SubmitBranchSafeRegion(new BranchSafeRegion
                {
                    BranchId = 0,
                    IsValid = true,
                    SlidecastAllowanceSteps = 2,
                    SafeCenterXZ = center + new Vector2(-5.5f, 0f),
                    SafeRadiusYalms = 2.0f,
                    Probability = 0.5f,
                    ResolveInSec = resolveInSec
                });
                sink.SubmitBranchSafeRegion(new BranchSafeRegion
                {
                    BranchId = 1,
                    IsValid = true,
                    SlidecastAllowanceSteps = 2,
                    SafeCenterXZ = center + new Vector2(5.5f, 0f),
                    SafeRadiusYalms = 2.0f,
                    Probability = 0.5f,
                    ResolveInSec = resolveInSec
                });
                sink.SetBranchState(activeBranchMask: 0b0000_0011, hasResolvedBranch: false, resolvedBranchId: 0);
            }
            else
            {
                var sideBranch = sideSign < 0f ? (byte)0 : (byte)1;
                sink.SubmitBranchSafeRegion(new BranchSafeRegion
                {
                    BranchId = sideBranch,
                    IsValid = true,
                    SlidecastAllowanceSteps = 2,
                    SafeCenterXZ = tetherSpot,
                    SafeRadiusYalms = 2.0f,
                    Probability = 1f,
                    ResolveInSec = resolveInSec
                });
                sink.SetBranchState(activeBranchMask: (byte)(1 << sideBranch), hasResolvedBranch: false, resolvedBranchId: 0);
            }

            var roleOrder = Module.ActiveStrategy.RolePriorityOrder;
            var slots = default(SlotCandidateBuffer8);
            slots[0] = new SlotCandidateSpec { SlotIndex = 0, AnchorXZ = tetherSpot, CoreRadiusYalms = 1.5f, PairGroupId = (byte)(round + 1), PreferredPosition = roleOrder[0], AllowedPositions = PartyPositionMask.All, IsVitalSlot = true, UptimeAffinity = SlotUptimeAffinity.MeleeMaxUptime };
            slots[1] = new SlotCandidateSpec { SlotIndex = 1, AnchorXZ = tetherSpot + new Vector2(sideSign * 2.5f, 0f), CoreRadiusYalms = 1.5f, PairGroupId = (byte)(round + 1), PreferredPosition = roleOrder[4], AllowedPositions = PartyPositionMask.All, IsVitalSlot = true, UptimeAffinity = SlotUptimeAffinity.MeleeMaxUptime };
            slots[2] = new SlotCandidateSpec { SlotIndex = 2, AnchorXZ = tetherSpot + new Vector2(0f, isFire ? 0f : -2.5f), CoreRadiusYalms = 1.5f, PairGroupId = (byte)(round + 1), PreferredPosition = roleOrder[7], AllowedPositions = PartyPositionMask.All, IsVitalSlot = true, UptimeAffinity = SlotUptimeAffinity.CasterLowMove };
            slots[3] = new SlotCandidateSpec { SlotIndex = 3, AnchorXZ = tetherSpot + new Vector2(0f, isFire ? 0f : 2.5f), CoreRadiusYalms = 1.5f, PairGroupId = (byte)(round + 1), PreferredPosition = roleOrder[6], AllowedPositions = PartyPositionMask.All, IsVitalSlot = true, UptimeAffinity = SlotUptimeAffinity.OuterBait };

            sink.SubmitSlotAssignment(new SlotAssignmentSpec
            {
                RuleId = isFire ? AidBmrFallOfFaithFire : AidBmrFallOfFaithLightning,
                StageIndex = (byte)round,
                Mode = SlotAssignmentMode.RoleBalancedPairStack,
                SlotCount = 4,
                Slots = slots,
                ResolveAtSec = resolveSec,
                AllowedPartyMask = targetMask
            });

            sink.SubmitDebuffWave(new DebuffWaveSpec
            {
                WaveId = 0x9CC900u + (uint)round,
                StatusId = isFire ? TetherFire : TetherLightning,
                AffectedPartyMask = targetMask,
                TargetXZ = tetherSpot,
                RadiusYalms = 6f,
                ResolveAtSec = resolveSec,
                RequiresStack = isFire,
                RequiresSpread = !isFire
            });
        }
    }

    // =========================================================================
    // 6. P1 Explosion Towers (1/2/3/4-man towers sorted by Z)
    // =========================================================================
    private sealed class FruP1ExplosionComponent : EncounterComponent
    {
        private struct TowerEntry
        {
            public ulong CasterId;
            public Vector2 PosXZ;
            public int Soakers;
            public float ResolveSec;
        }

        private readonly TowerEntry[] _towers = new TowerEntry[4];
        private int _towerCount;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public FruP1ExplosionComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_towers, 0, _towers.Length);
            _towerCount = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidExplosion11);
            sink.RegisterOwnedActionId(AidExplosion12);
            sink.RegisterOwnedActionId(AidExplosion21);
            sink.RegisterOwnedActionId(AidExplosion22);
            sink.RegisterOwnedActionId(AidExplosion31);
            sink.RegisterOwnedActionId(AidExplosion32);
            sink.RegisterOwnedActionId(AidExplosion41);
            sink.RegisterOwnedActionId(AidExplosion42);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var soakers = cast.ActionId switch
            {
                AidExplosion11 or AidExplosion12 => 1,
                AidExplosion21 or AidExplosion22 => 2,
                AidExplosion31 or AidExplosion32 => 3,
                AidExplosion41 or AidExplosion42 => 4,
                _ => 0
            };
            if (soakers == 0 || _towerCount >= _towers.Length) return;
            var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            _towers[_towerCount++] = new TowerEntry
            {
                CasterId = caster.EntityId,
                PosXZ = pos,
                Soakers = soakers,
                ResolveSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 10.5f
            };

            // Insertion sort by Z (north to south).
            for (var i = _towerCount - 1; i > 0; i--)
            {
                if (_towers[i].PosXZ.Y < _towers[i - 1].PosXZ.Y)
                {
                    var tmp = _towers[i];
                    _towers[i] = _towers[i - 1];
                    _towers[i - 1] = tmp;
                }
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            for (var i = _towerCount - 1; i >= 0; i--)
            {
                if (_towers[i].CasterId == caster.EntityId)
                {
                    var rem = _towerCount - i - 1;
                    if (rem > 0) Array.Copy(_towers, i + 1, _towers, i, rem);
                    _towers[--_towerCount] = default;
                    break;
                }
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _towerCount - 1; i >= 0; i--)
            {
                if (world.NowSec > _towers[i].ResolveSec + 0.3f)
                {
                    var rem = _towerCount - i - 1;
                    if (rem > 0) Array.Copy(_towers, i + 1, _towers, i, rem);
                    _towers[--_towerCount] = default;
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_towerCount == 0) return;

            var nowSec = world.NowSec;
            var center = world.Arena.Shape != ArenaShape.Unbounded ? world.Arena.CenterXZ : ArenaCenterXZ;
            var sumX = 0f;
            var tankMask = PartyBitMask.Empty;
            for (var i = 0; i < world.Actors.Length; i++)
            {
                if ((uint)world.Actors[i].PartySlot < 8u && world.Actors[i].Role == JobRole.Tank)
                    tankMask = tankMask.With(world.Actors[i].PartySlot);
            }

            var slots = default(SlotCandidateBuffer8);
            var earliest = float.MaxValue;
            for (var i = 0; i < _towerCount; i++)
            {
                ref readonly var t = ref _towers[i];
                sumX += t.PosXZ.X - center.X;
                if (t.ResolveSec < earliest) earliest = t.ResolveSec;

                slots[i] = new SlotCandidateSpec
                {
                    SlotIndex = (byte)i,
                    AnchorXZ = t.PosXZ,
                    CoreRadiusYalms = 4f,
                    PairGroupId = (byte)t.Soakers,
                    AllowedPositions = PartyPositionMask.All,
                    ForbiddenPartyMask = tankMask,
                    IsVitalSlot = true
                };

                sink.SubmitRadarMarker(new RadarMarkerSpec
                {
                    Id = 0x9CC000u + (uint)i,
                    Kind = RadarMarkerKind.CircleRing,
                    PosXZ = t.PosXZ,
                    RadiusYalms = 4f,
                    Label = t.Soakers switch { 1 => "T1", 2 => "T2", 3 => "T3", _ => "T4" },
                    ExpiresAtSec = t.ResolveSec
                });
            }

            if (world.Player.Role == JobRole.Tank)
            {
                var oppSign = sumX >= 0f ? -1f : 1f;
                var zSign = world.Player.PartyPosition == PartyPosition.ST ? 1f : -1f;
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = center + new Vector2(oppSign * 8f, zSign * 8f),
                    RadiusYalms = 2f,
                    TargetPartyMask = PartyBitMask.FromSlot(world.PlayerSlot),
                    Weight = 7f,
                    StartSec = nowSec,
                    EndSec = earliest,
                    IsMandatory = true
                });
            }
            else
            {
                sink.SubmitSlotAssignment(new SlotAssignmentSpec
                {
                    RuleId = AidExplosion11,
                    StageIndex = 0,
                    Mode = SlotAssignmentMode.PriorityQueue,
                    SlotCount = (byte)_towerCount,
                    Slots = slots,
                    ResolveAtSec = earliest,
                    AllowedPartyMask = PartyBitMask.All8 & ~tankMask
                });
            }
        }
    }

    // =========================================================================
    // 7. P2 Diamond Dust (Kick, Icicles, Stones, Needles, KB, Holy, Gaze, Ice, Twins)
    // =========================================================================
    private sealed class FruP2DiamondDustComponent : EncounterComponent
    {
        private struct SimpleCast
        {
            public ulong CasterId;
            public uint ActionId;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float StartSec;
            public float EndSec;
        }

        private readonly SimpleCast[] _casts = new SimpleCast[24];
        private int _castCount;

        private readonly ulong[] _stoneTargets = new ulong[4];
        private int _stoneCount;
        private float _stoneEndSec;

        private bool _heavenlyStrikeActive;
        private float _heavenlyStrikeStartSec;
        private float _heavenlyStrikeEndSec;

        private bool _sinboundHolyActive;
        private float _sinboundHolyEndSec;
        private int _sinboundHolyHits;

        private bool _gazeActive;
        private Vector2 _gazeOriginXZ;
        private float _gazeStartSec;
        private float _gazeEndSec;

        private bool _thinIceActive;
        private float _thinIceStartSec;
        private float _thinIceEndSec;

        private bool _twinsActive;
        private Vector2 _twinsOriginXZ;
        private float _twinsFirstFacingRad;
        private float _twinsFirstHalfAngle;
        private float _twinsFirstRadius;
        private float _twinsSecondFacingRad;
        private float _twinsSecondHalfAngle;
        private float _twinsSecondRadius;
        private float _twinsFirstEndSec;
        private float _twinsSecondEndSec;
        private int _twinsHits;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public FruP2DiamondDustComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_casts, 0, _casts.Length);
            _castCount = 0;
            Array.Clear(_stoneTargets, 0, _stoneTargets.Length);
            _stoneCount = 0;
            _stoneEndSec = 0f;
            _heavenlyStrikeActive = false;
            _sinboundHolyActive = false;
            _sinboundHolyHits = 0;
            _gazeActive = false;
            _thinIceActive = false;
            _twinsActive = false;
            _twinsHits = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidAxeKick);
            sink.RegisterOwnedActionId(AidScytheKick);
            sink.RegisterOwnedActionId(AidIcicleImpact);
            sink.RegisterOwnedActionId(AidFrigidStone);
            sink.RegisterOwnedActionId(AidHouseOfLight);
            sink.RegisterOwnedActionId(AidFrigidNeedleCircle);
            sink.RegisterOwnedActionId(AidFrigidNeedleCross);
            sink.RegisterOwnedActionId(AidHeavenlyStrike);
            sink.RegisterOwnedActionId(AidSinboundHoly);
            sink.RegisterOwnedActionId(AidSinboundHolyAoe);
            sink.RegisterOwnedActionId(AidShiningArmor);
            sink.RegisterOwnedActionId(AidTwinStillnessFirst);
            sink.RegisterOwnedActionId(AidTwinStillnessSecond);
            sink.RegisterOwnedActionId(AidTwinSilenceFirst);
            sink.RegisterOwnedActionId(AidTwinSilenceSecond);
            sink.RegisterOwnedHeadmarkerId(IconFrigidStone);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
            var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            switch (cast.ActionId)
            {
                case AidAxeKick:
                case AidScytheKick:
                case AidIcicleImpact:
                case AidFrigidNeedleCircle:
                case AidFrigidNeedleCross:
                    if (_castCount < _casts.Length)
                    {
                        _casts[_castCount++] = new SimpleCast
                        {
                            CasterId = caster.EntityId,
                            ActionId = cast.ActionId,
                            OriginXZ = pos,
                            FacingRad = cast.RotationRad,
                            StartSec = nowSec,
                            EndSec = endSec
                        };
                    }
                    if (cast.ActionId is AidAxeKick or AidScytheKick)
                    {
                        _heavenlyStrikeActive = false;
                    }
                    break;
                case AidHeavenlyStrike:
                    _heavenlyStrikeActive = true;
                    _heavenlyStrikeStartSec = nowSec;
                    _heavenlyStrikeEndSec = endSec;
                    break;
                case AidSinboundHoly:
                    _sinboundHolyActive = true;
                    _sinboundHolyHits = 0;
                    _sinboundHolyEndSec = endSec + 5.5f;
                    break;
                case AidTwinStillnessFirst:
                    _twinsActive = true;
                    _twinsHits = 0;
                    _twinsOriginXZ = pos;
                    _twinsFirstFacingRad = cast.RotationRad;
                    _twinsFirstRadius = 30f;
                    _twinsFirstHalfAngle = 135f * DegToRad;
                    _twinsSecondFacingRad = MechanicsMath.NormalizeSignedAngle(cast.RotationRad + MathF.PI);
                    _twinsSecondRadius = 40f;
                    _twinsSecondHalfAngle = 45f * DegToRad;
                    _twinsFirstEndSec = endSec;
                    _twinsSecondEndSec = endSec + 2.1f;
                    break;
                case AidTwinSilenceFirst:
                    _twinsActive = true;
                    _twinsHits = 0;
                    _twinsOriginXZ = pos;
                    _twinsFirstFacingRad = cast.RotationRad;
                    _twinsFirstRadius = 40f;
                    _twinsFirstHalfAngle = 45f * DegToRad;
                    _twinsSecondFacingRad = MechanicsMath.NormalizeSignedAngle(cast.RotationRad + MathF.PI);
                    _twinsSecondRadius = 30f;
                    _twinsSecondHalfAngle = 135f * DegToRad;
                    _twinsFirstEndSec = endSec;
                    _twinsSecondEndSec = endSec + 2.1f;
                    break;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            for (var i = _castCount - 1; i >= 0; i--)
            {
                if (_casts[i].CasterId == caster.EntityId && _casts[i].ActionId == cast.ActionId)
                {
                    RemoveCast(i);
                }
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidFrigidStone:
                    _stoneCount = 0;
                    _heavenlyStrikeActive = true;
                    _heavenlyStrikeStartSec = nowSec;
                    _heavenlyStrikeEndSec = nowSec + 4.3f;
                    break;
                case AidHeavenlyStrike:
                    _heavenlyStrikeActive = false;
                    break;
                case AidSinboundHolyAoe:
                    _sinboundHolyHits++;
                    if (_sinboundHolyHits >= 4) _sinboundHolyActive = false;
                    break;
                case AidShiningArmor:
                    _gazeActive = false;
                    break;
                case AidTwinStillnessFirst:
                case AidTwinSilenceFirst:
                    _twinsHits = 1;
                    break;
                case AidTwinStillnessSecond:
                case AidTwinSilenceSecond:
                    _twinsHits = 2;
                    _twinsActive = false;
                    break;
            }
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId == IconFrigidStone && _stoneCount < 4)
            {
                _stoneTargets[_stoneCount++] = targetEntityId != 0UL ? targetEntityId : actor.EntityId;
                _stoneEndSec = nowSec + 8.1f;
            }
        }

        public override void OnActorPlayActionTimeline(in EncounterActor actor, ushort timelineId, float nowSec)
        {
            if (actor.DataId == OidBossP2 && timelineId == 0x1E43)
            {
                _gazeActive = true;
                _gazeOriginXZ = actor.PosXZ;
                _gazeStartSec = nowSec;
                _gazeEndSec = nowSec + 7.2f;
            }
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (actor.IsLocalPlayer && status.StatusId == SidThinIce)
            {
                _thinIceActive = true;
                _thinIceStartSec = nowSec;
                _thinIceEndSec = nowSec + MathF.Max(0.5f, status.RemainingSec);
            }
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (actor.IsLocalPlayer && status.StatusId == SidThinIce)
                _thinIceActive = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            var nowSec = world.NowSec;
            for (var i = _castCount - 1; i >= 0; i--)
            {
                if (nowSec > _casts[i].EndSec + 0.25f) RemoveCast(i);
            }
            if (_stoneCount > 0 && nowSec > _stoneEndSec + 0.25f) _stoneCount = 0;
            if (_heavenlyStrikeActive && nowSec > _heavenlyStrikeEndSec + 0.25f) _heavenlyStrikeActive = false;
            if (_sinboundHolyActive && nowSec > _sinboundHolyEndSec + 1.0f) _sinboundHolyActive = false;
            if (_gazeActive && nowSec > _gazeEndSec + 0.25f) _gazeActive = false;
            if (_thinIceActive && nowSec > _thinIceEndSec + 0.2f) _thinIceActive = false;
            if (_twinsActive && nowSec > _twinsSecondEndSec + 0.3f) _twinsActive = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var nowSec = world.NowSec;
            var center = world.Arena.Shape != ArenaShape.Unbounded ? world.Arena.CenterXZ : ArenaCenterXZ;
            var selfId = world.Player.EntityId;

            for (var i = 0; i < _castCount; i++)
            {
                ref readonly var c = ref _casts[i];
                var id = c.ActionId ^ (uint)(i * 2654435761u);
                switch (c.ActionId)
                {
                    case AidAxeKick:
                        sink.SubmitHazard(HazardSpec.Circle(c.OriginXZ, 16f, c.StartSec, c.EndSec, ownerEntityId: c.CasterId, id: id, dangerWeight: 4f, actionId: c.ActionId));
                        break;
                    case AidScytheKick:
                        sink.SubmitHazard(HazardSpec.Donut(c.OriginXZ, 4f, 20f, c.StartSec, c.EndSec, ownerEntityId: c.CasterId, id: id, dangerWeight: 4f, actionId: c.ActionId));
                        break;
                    case AidIcicleImpact:
                        sink.SubmitHazard(HazardSpec.Circle(c.OriginXZ, 10f, c.StartSec, c.EndSec, ownerEntityId: c.CasterId, id: id, dangerWeight: 3f, actionId: c.ActionId));
                        break;
                    case AidFrigidNeedleCircle:
                        sink.SubmitHazard(HazardSpec.Circle(c.OriginXZ, 5f, c.StartSec, c.EndSec, ownerEntityId: c.CasterId, id: id, dangerWeight: 3f, actionId: c.ActionId));
                        break;
                    case AidFrigidNeedleCross:
                        sink.SubmitHazard(HazardSpec.Cross(c.OriginXZ, c.FacingRad, 40f, 2.5f, c.StartSec, c.EndSec, ownerEntityId: c.CasterId, id: id, dangerWeight: 3f, actionId: c.ActionId));
                        break;
                }
            }

            // Frigid Stone spreads on non-self holders.
            for (var i = 0; i < _stoneCount; i++)
            {
                var tid = _stoneTargets[i];
                if (tid == selfId) continue;
                if (world.TryFindActor(tid, out var ta) && !ta.IsDead)
                {
                    sink.SubmitHazard(HazardSpec.Circle(ta.PosXZ, 5f, nowSec, _stoneEndSec,
                        HazardCertainty.AllyOwnedDynamic, tid, AidFrigidStone + (uint)i, dangerWeight: 3f, actionId: AidFrigidStone));
                }
            }

            if (_heavenlyStrikeActive)
            {
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Knockback,
                    OriginXZ = center,
                    DistanceYalms = 12f,
                    StartSec = _heavenlyStrikeStartSec,
                    EndSec = _heavenlyStrikeEndSec,
                    IsRadial = true,
                    ImmuneCanNegate = true,
                    TargetPartyMask = PartyBitMask.All8
                });
            }

            // Sinbound Holy voidzones (6y, despawn EventState == 7).
            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var a = ref world.Actors[i];
                if (a.DataId == OidSinboundHolyVoidzone && a.EventState != 7)
                {
                    sink.SubmitHazard(HazardSpec.Circle(a.PosXZ, 6f, nowSec, nowSec + 2.0f,
                        id: 0x1EBC4Fu ^ unchecked((uint)a.EntityId), dangerWeight: 3f, actionId: AidSinboundHolyAoe));
                }
            }

            if (_sinboundHolyActive)
            {
                sink.SubmitDebuffWave(new DebuffWaveSpec
                {
                    WaveId = AidSinboundHolyAoe,
                    StatusId = AidSinboundHoly,
                    AffectedPartyMask = PartyBitMask.All8,
                    TargetXZ = center,
                    RadiusYalms = 6f,
                    ResolveAtSec = _sinboundHolyEndSec,
                    RequiresStack = true
                });
            }

            if (_gazeActive)
            {
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Gaze,
                    OriginXZ = _gazeOriginXZ,
                    StartSec = _gazeStartSec,
                    EndSec = _gazeEndSec,
                    ExtraParam = 0,
                    TargetPartyMask = PartyBitMask.All8
                });
            }

            if (_thinIceActive)
            {
                var optFacing = ForcedMarch.SolveOptimalFacingRad(in world, 0f, 32f);
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.ThinIce,
                    OriginXZ = world.Player.PosXZ,
                    DirectionRad = optFacing,
                    DistanceYalms = 32f,
                    StartSec = _thinIceStartSec,
                    EndSec = _thinIceEndSec,
                    TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8
                });
            }

            if (_twinsActive)
            {
                if (_twinsHits == 0)
                {
                    sink.SubmitHazard(HazardSpec.Cone(_twinsOriginXZ, _twinsFirstFacingRad, _twinsFirstRadius,
                        _twinsFirstHalfAngle, nowSec, _twinsFirstEndSec, id: AidTwinStillnessFirst, dangerWeight: 4f, actionId: AidTwinStillnessFirst));
                    var future = HazardSpec.Cone(_twinsOriginXZ, _twinsSecondFacingRad, _twinsSecondRadius,
                        _twinsSecondHalfAngle, MathF.Max(nowSec, _twinsSecondEndSec - 0.35f), _twinsSecondEndSec,
                        id: AidTwinStillnessSecond, dangerWeight: 4f, actionId: AidTwinStillnessSecond);
                    sink.SubmitFutureHazard(in future);
                }
                else
                {
                    sink.SubmitHazard(HazardSpec.Cone(_twinsOriginXZ, _twinsSecondFacingRad, _twinsSecondRadius,
                        _twinsSecondHalfAngle, nowSec, _twinsSecondEndSec, id: AidTwinStillnessSecond, dangerWeight: 4f, actionId: AidTwinStillnessSecond));
                }
            }
        }

        private void RemoveCast(int idx)
        {
            var rem = _castCount - idx - 1;
            if (rem > 0) Array.Copy(_casts, idx + 1, _casts, idx, rem);
            _casts[--_castCount] = default;
        }
    }

    // =========================================================================
    // 8. P2 Hallowed Ray, Mirror Mirror, Banish & House of Light Boss
    // =========================================================================
    private sealed class FruP2HallowedRayAndMirrorComponent : EncounterComponent
    {
        private bool _hallowedActive;
        private ulong _hallowedSourceId;
        private ulong _hallowedTargetId;
        private float _hallowedStartSec;
        private float _hallowedEndSec;

        private bool _hasBlueMirror;
        private Vector2 _blueMirrorDirXZ;
        private bool _blueDonutActive;
        private float _blueDonutStartSec;
        private float _blueDonutEndSec;

        private struct RedMirrorDonut
        {
            public ulong CasterId;
            public Vector2 OriginXZ;
            public float StartSec;
            public float EndSec;
        }

        private readonly RedMirrorDonut[] _redMirrors = new RedMirrorDonut[4];
        private int _redCount;

        private int _banishKind; // 0=none, 1=stack, 2=spread
        private float _banishResolveSec;

        private bool _bossProteansActive;
        private Vector2 _bossProteanOrigin;
        private float _bossProteanEndSec;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public FruP2HallowedRayAndMirrorComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _hallowedActive = false;
            _hasBlueMirror = false;
            _blueMirrorDirXZ = Vector2.Zero;
            _blueDonutActive = false;
            Array.Clear(_redMirrors, 0, _redMirrors.Length);
            _redCount = 0;
            _banishKind = 0;
            _banishResolveSec = 0f;
            _bossProteansActive = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidHallowedRay);
            sink.RegisterOwnedActionId(AidHallowedRayAoe);
            sink.RegisterOwnedActionId(AidMirrorMirror);
            sink.RegisterOwnedActionId(AidReflectedScytheKickBlue);
            sink.RegisterOwnedActionId(AidReflectedScytheKickRed);
            sink.RegisterOwnedActionId(AidBanishStack);
            sink.RegisterOwnedActionId(AidBanishStackAoe);
            sink.RegisterOwnedActionId(AidBanishSpread);
            sink.RegisterOwnedActionId(AidBanishSpreadAoe);
            sink.RegisterOwnedActionId(AidHouseOfLightBoss);
            sink.RegisterOwnedActionId(AidHouseOfLightBossAoe);
            sink.RegisterOwnedHeadmarkerId(IconHallowedRay);
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            if (mapEffect.Index is >= 1 and <= 8 && mapEffect.State == 0x00020001u)
            {
                _hasBlueMirror = true;
                var rad = (225f - (mapEffect.Index * 45f)) * DegToRad;
                _blueMirrorDirXZ = MechanicsMath.DirectionFromFacing(rad);
            }
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId == IconHallowedRay)
            {
                _hallowedActive = true;
                _hallowedSourceId = actor.EntityId;
                _hallowedTargetId = targetEntityId;
                _hallowedStartSec = nowSec;
                _hallowedEndSec = nowSec + 5.7f;
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
            switch (cast.ActionId)
            {
                case AidMirrorMirror:
                    _hasBlueMirror = false;
                    _blueDonutActive = false;
                    _redCount = 0;
                    break;
                case AidScytheKick:
                    if (_hasBlueMirror)
                    {
                        _blueDonutActive = true;
                        _blueDonutStartSec = nowSec;
                        _blueDonutEndSec = endSec;
                    }
                    break;
                case AidReflectedScytheKickRed:
                    if (_redCount < _redMirrors.Length)
                    {
                        _redMirrors[_redCount++] = new RedMirrorDonut
                        {
                            CasterId = caster.EntityId,
                            OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                            StartSec = nowSec,
                            EndSec = endSec
                        };
                    }
                    break;
                case AidBanishStack:
                    _banishKind = 1;
                    _banishResolveSec = endSec + 0.1f;
                    break;
                case AidBanishSpread:
                    _banishKind = 2;
                    _banishResolveSec = endSec + 0.1f;
                    break;
                case AidHouseOfLightBoss:
                    _bossProteansActive = true;
                    _bossProteanOrigin = caster.PosXZ;
                    _bossProteanEndSec = endSec + 0.9f;
                    break;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidReflectedScytheKickRed)
            {
                for (var i = _redCount - 1; i >= 0; i--)
                {
                    if (_redMirrors[i].CasterId == caster.EntityId)
                    {
                        var rem = _redCount - i - 1;
                        if (rem > 0) Array.Copy(_redMirrors, i + 1, _redMirrors, i, rem);
                        _redMirrors[--_redCount] = default;
                    }
                }
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidHallowedRayAoe:
                    _hallowedActive = false;
                    break;
                case AidReflectedScytheKickBlue:
                    _blueDonutActive = false;
                    break;
                case AidBanishStackAoe:
                case AidBanishSpreadAoe:
                    _banishKind = 0;
                    break;
                case AidHouseOfLightBossAoe:
                    _bossProteansActive = false;
                    break;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            var nowSec = world.NowSec;
            if (_hallowedActive && nowSec > _hallowedEndSec + 0.5f) _hallowedActive = false;
            if (_blueDonutActive && nowSec > _blueDonutEndSec + 0.5f) _blueDonutActive = false;
            for (var i = _redCount - 1; i >= 0; i--)
            {
                if (nowSec > _redMirrors[i].EndSec + 0.3f)
                {
                    var rem = _redCount - i - 1;
                    if (rem > 0) Array.Copy(_redMirrors, i + 1, _redMirrors, i, rem);
                    _redMirrors[--_redCount] = default;
                }
            }
            if (_banishKind != 0 && nowSec > _banishResolveSec + 0.5f) _banishKind = 0;
            if (_bossProteansActive && nowSec > _bossProteanEndSec + 0.5f) _bossProteansActive = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var nowSec = world.NowSec;
            var center = world.Arena.Shape != ArenaShape.Unbounded ? world.Arena.CenterXZ : ArenaCenterXZ;
            var selfId = world.Player.EntityId;

            if (_hallowedActive && _hallowedTargetId != selfId && world.TryFindActor(_hallowedTargetId, out var hTarget))
            {
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.StackOnAlly,
                    TargetXZ = hTarget.PosXZ,
                    RadiusYalms = 3f,
                    TargetEntityId = _hallowedTargetId,
                    TargetPartyMask = PartyBitMask.All8,
                    Weight = 7f,
                    StartSec = _hallowedStartSec,
                    EndSec = _hallowedEndSec,
                    IsMandatory = true
                });
            }

            if (_hasBlueMirror && _blueDonutActive)
            {
                var mirrorPos = center + (_blueMirrorDirXZ * 20f);
                sink.SubmitHazard(HazardSpec.Donut(mirrorPos, 4f, 20f, _blueDonutStartSec, _blueDonutEndSec,
                    id: AidReflectedScytheKickBlue, dangerWeight: 4f, actionId: AidReflectedScytheKickBlue));
            }

            for (var i = 0; i < _redCount; i++)
            {
                ref readonly var rm = ref _redMirrors[i];
                sink.SubmitHazard(HazardSpec.Donut(rm.OriginXZ, 4f, 20f, rm.StartSec, rm.EndSec,
                    ownerEntityId: rm.CasterId, id: AidReflectedScytheKickRed + (uint)i, dangerWeight: 4f, actionId: AidReflectedScytheKickRed));
            }

            if (_banishKind != 0)
            {
                sink.SubmitDebuffWave(new DebuffWaveSpec
                {
                    WaveId = _banishKind == 1 ? AidBanishStackAoe : AidBanishSpreadAoe,
                    StatusId = _banishKind == 1 ? AidBanishStack : AidBanishSpread,
                    AffectedPartyMask = PartyBitMask.All8,
                    TargetXZ = center,
                    RadiusYalms = 5f,
                    ResolveAtSec = _banishResolveSec,
                    RequiresStack = _banishKind == 1,
                    RequiresSpread = _banishKind == 2
                });
            }

            if (_bossProteansActive)
            {
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var a = ref world.Actors[i];
                    if ((uint)a.PartySlot >= 8u || a.IsDead || a.EntityId == selfId) continue;
                    var facing = MechanicsMath.FacingBetween(_bossProteanOrigin, a.PosXZ);
                    sink.SubmitHazard(HazardSpec.Cone(_bossProteanOrigin, facing, 60f, 15f * DegToRad,
                        nowSec, _bossProteanEndSec, HazardCertainty.AllyOwnedDynamic, a.EntityId,
                        AidHouseOfLightBossAoe + (uint)a.PartySlot, dangerWeight: 3f, actionId: AidHouseOfLightBossAoe));
                }
            }
        }
    }

    // =========================================================================
    // 9. P2 Light Rampant (PRESERVED H1/H2 + _links logic + orbs/puddles/stack)
    // =========================================================================
    private sealed class FruP2LightRampantComponent : EncounterComponent
    {
        public const float MinChainLengthYalms = 8f;

        private static readonly PartyPosition[] RolesGame8 =
        [
            PartyPosition.MT, PartyPosition.H1, PartyPosition.D1, PartyPosition.D2,
            PartyPosition.ST, PartyPosition.H2, PartyPosition.D4, PartyPosition.D3
        ];

        private static readonly PartyPosition[] RolesDefault =
        [
            PartyPosition.H1, PartyPosition.MT, PartyPosition.ST, PartyPosition.D1,
            PartyPosition.D2, PartyPosition.D4, PartyPosition.D3, PartyPosition.H2
        ];

        private struct ChainLink
        {
            public ulong SourceId;
            public ulong TargetId;
        }

        private struct OrbCast
        {
            public ulong CasterId;
            public Vector2 OriginXZ;
            public float StartSec;
            public float EndSec;
        }

        private readonly ChainLink[] _links = new ChainLink[8];
        private int _linkCount;
        private readonly OrbCast[] _orbs = new OrbCast[8];
        private int _orbCount;
        private readonly ulong[] _weightStacks = new ulong[2];
        private int _weightCount;
        private float _weightEndSec;
        private PartyBitMask _puddleBaiters;
        private PartyBitMask _highLightsteeped;
        private bool _active;
        private bool _suppressForDarklit;
        private bool _centerTowerActive;
        private float _centerTowerEndSec;
        private float _resolveSec;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public FruP2LightRampantComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_links, 0, _links.Length);
            _linkCount = 0;
            Array.Clear(_orbs, 0, _orbs.Length);
            _orbCount = 0;
            Array.Clear(_weightStacks, 0, _weightStacks.Length);
            _weightCount = 0;
            _weightEndSec = 0f;
            _puddleBaiters = PartyBitMask.Empty;
            _highLightsteeped = PartyBitMask.Empty;
            _active = false;
            _suppressForDarklit = false;
            _centerTowerActive = false;
            _centerTowerEndSec = 0f;
            _resolveSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidBmrLightRampant);
            sink.RegisterOwnedActionId(AidBmrBrightHunger);
            sink.RegisterOwnedActionId(AidPowerfulLight);
            sink.RegisterOwnedActionId(AidBmrLuminousHammer);
            sink.RegisterOwnedActionId(AidHolyLightBurst);
            sink.RegisterOwnedHeadmarkerId(IconBmrLuminousHammer);
            sink.RegisterOwnedHeadmarkerId(IconLuminousHammer);
            sink.RegisterOwnedTetherId(TetherLightRampantChains);
            sink.RegisterOwnedTetherId(TetherLightRampantCurse);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidDarklitDragonsongUsurper)
            {
                _suppressForDarklit = true;
                _active = false;
                _linkCount = 0;
            }
            else if (cast.ActionId is AidLightRampant or AidBmrLightRampant)
            {
                _suppressForDarklit = false;
                _active = true;
                _resolveSec = nowSec + 15f;
                _highLightsteeped = PartyBitMask.Empty;
                _centerTowerActive = false;
            }
            else if (cast.ActionId == AidHolyLightBurst && _orbCount < _orbs.Length)
            {
                _orbs[_orbCount++] = new OrbCast
                {
                    CasterId = caster.EntityId,
                    OriginXZ = caster.PosXZ,
                    StartSec = nowSec,
                    EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f
                };
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidHolyLightBurst)
            {
                for (var i = _orbCount - 1; i >= 0; i--)
                {
                    if (_orbs[i].CasterId == caster.EntityId)
                    {
                        var rem = _orbCount - i - 1;
                        if (rem > 0) Array.Copy(_orbs, i + 1, _orbs, i, rem);
                        _orbs[--_orbCount] = default;
                    }
                }
                if (!_centerTowerActive)
                {
                    _centerTowerActive = true;
                    _centerTowerEndSec = nowSec + 6.5f;
                }
            }
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId is IconLuminousHammer or IconBmrLuminousHammer)
            {
                _active = true;
                if ((uint)actor.PartySlot < 8u)
                    _puddleBaiters = _puddleBaiters.With(actor.PartySlot);
            }
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidWeightOfLight && _weightCount < 2)
            {
                _weightStacks[_weightCount++] = actor.EntityId;
                _weightEndSec = nowSec + (status.RemainingSec > 0.2f ? status.RemainingSec : 8f);
            }
            else if (status.StatusId == SidLightsteeped && status.Stacks >= 3 && (uint)actor.PartySlot < 8u)
            {
                _highLightsteeped = _highLightsteeped.With(actor.PartySlot);
            }
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (_suppressForDarklit || tether.TetherId is not (TetherLightRampantChains or TetherLightRampantCurse))
                return;

            _active = true;
            if (_resolveSec <= nowSec)
                _resolveSec = nowSec + 10.3f;

            for (var i = 0; i < _linkCount; i++)
            {
                if (_links[i].SourceId == source.EntityId) { _links[i].TargetId = tether.TargetEntityId; return; }
            }
            if (_linkCount < _links.Length)
                _links[_linkCount++] = new ChainLink { SourceId = source.EntityId, TargetId = tether.TargetEntityId };
        }

        public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            for (var i = _linkCount - 1; i >= 0; i--)
            {
                if (_links[i].SourceId == source.EntityId)
                {
                    var rem = _linkCount - i - 1;
                    if (rem > 0) Array.Copy(_links, i + 1, _links, i, rem);
                    _links[--_linkCount] = default;
                }
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidBrightHunger or AidBmrBrightHunger)
            {
                _active = false;
                _centerTowerActive = false;
            }
            else if (cast.ActionId == AidPowerfulLight)
            {
                _weightCount = 0;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            var nowSec = world.NowSec;
            for (var i = _orbCount - 1; i >= 0; i--)
            {
                if (nowSec > _orbs[i].EndSec + 0.3f)
                {
                    var rem = _orbCount - i - 1;
                    if (rem > 0) Array.Copy(_orbs, i + 1, _orbs, i, rem);
                    _orbs[--_orbCount] = default;
                }
            }
            if (_centerTowerActive && nowSec > _centerTowerEndSec + 0.5f) _centerTowerActive = false;
            if (_weightCount > 0 && nowSec > _weightEndSec + 0.5f) _weightCount = 0;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var nowSec = world.NowSec;
            var center = world.Arena.Shape != ArenaShape.Unbounded ? world.Arena.CenterXZ : ArenaCenterXZ;
            var selfId = world.Player.EntityId;

            for (var i = 0; i < _orbCount; i++)
            {
                ref readonly var orb = ref _orbs[i];
                sink.SubmitHazard(HazardSpec.Circle(orb.OriginXZ, 11f, orb.StartSec, orb.EndSec,
                    ownerEntityId: orb.CasterId, id: AidHolyLightBurst + (uint)i, dangerWeight: 4f, actionId: AidHolyLightBurst));
            }

            if (_weightCount > 0)
            {
                sink.SubmitDebuffWave(new DebuffWaveSpec
                {
                    WaveId = AidPowerfulLight,
                    StatusId = SidWeightOfLight,
                    AffectedPartyMask = PartyBitMask.All8,
                    TargetXZ = center,
                    RadiusYalms = 5f,
                    ResolveAtSec = _weightEndSec,
                    RequiresStack = true
                });
            }

            if (_centerTowerActive)
            {
                var selfForbidden = world.PlayerSlot >= 0 && _highLightsteeped.Has(world.PlayerSlot);
                if (selfForbidden)
                {
                    sink.SubmitHazard(HazardSpec.Circle(center, 4f, nowSec, _centerTowerEndSec, id: 0x9D1599u, dangerWeight: 5f, actionId: AidBmrBrightHunger));
                }
                else
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.SoakDisk,
                        TargetXZ = center,
                        RadiusYalms = 4f,
                        TargetPartyMask = PartyBitMask.All8 & ~_highLightsteeped,
                        Weight = 8f,
                        StartSec = nowSec,
                        EndSec = _centerTowerEndSec,
                        IsMandatory = true
                    });
                }
            }

            if (!_active && _linkCount == 0)
                return;

            var resolveSec = _resolveSec > nowSec ? _resolveSec : nowSec + 6f;

            var chainedMask = PartyBitMask.Empty;
            for (var i = 0; i < _linkCount; i++)
            {
                ref readonly var link = ref _links[i];
                if (world.TryFindPartySlot(link.SourceId, out var sSlot))
                    chainedMask = chainedMask.With(sSlot);
                if (world.TryFindPartySlot(link.TargetId, out var tSlot))
                    chainedMask = chainedMask.With(tSlot);

                if (world.TryFindActor(link.SourceId, out var src) && world.TryFindActor(link.TargetId, out var dst))
                {
                    sink.SubmitRadarMarker(new RadarMarkerSpec
                    {
                        Id = 0x9D1400u + (uint)i,
                        Kind = RadarMarkerKind.LineLink,
                        PosXZ = src.PosXZ,
                        SecondaryXZ = dst.PosXZ,
                        Label = "LR-CHAIN",
                        ExpiresAtSec = resolveSec + 0.5f
                    });

                    if (selfId == link.SourceId || selfId == link.TargetId)
                    {
                        var partner = selfId == link.SourceId ? dst : src;
                        sink.SubmitCoupledBand(new CoupledBandSpec
                        {
                            RuleId = AidLightRampant + (uint)i,
                            Kind = CoupledBandKind.PairDistanceBand,
                            PartnerEntityId = partner.EntityId,
                            AnchorXZ = partner.PosXZ,
                            MinDistanceYalms = MinChainLengthYalms,
                            MaxDistanceYalms = 24f,
                            StartSec = nowSec,
                            EndSec = resolveSec,
                            Weight = 9.0f
                        });
                    }
                }
            }

            var strat = Module.ActiveStrategy;
            var rule = strat.GetOption("p2.light_rampant", "MoogleSwap");
            var isGame8 = string.Equals(rule, "Game8Box", StringComparison.OrdinalIgnoreCase);

            var slots = default(SlotCandidateBuffer8);
            var fullRoles = isGame8 ? RolesGame8 : RolesDefault;

            for (var i = 0; i < 6; i++)
            {
                var preferred = fullRoles[i];
                var deg = isGame8 ? (270f - (i * 60f)) : (240f - (i * 60f));
                var rad = deg * DegToRad;
                var radius = isGame8 && preferred is PartyPosition.MT or PartyPosition.ST or PartyPosition.D1 or PartyPosition.D2 ? 12.5f : 16.0f;
                var affinity = preferred is PartyPosition.MT or PartyPosition.ST or PartyPosition.D1 or PartyPosition.D2
                    ? SlotUptimeAffinity.MeleeMaxUptime
                    : (preferred == PartyPosition.D3 ? SlotUptimeAffinity.OuterBait : SlotUptimeAffinity.CasterLowMove);

                slots[i] = new SlotCandidateSpec
                {
                    SlotIndex = (byte)i,
                    AnchorXZ = center + (MechanicsMath.DirectionFromFacing(rad) * radius),
                    CoreRadiusYalms = 4f,
                    PairGroupId = (byte)(i / 3),
                    PreferredPosition = preferred,
                    AllowedPositions = PartyPositionMask.All,
                    IsVitalSlot = true,
                    UptimeAffinity = affinity
                };
            }

            var allowedMask = chainedMask.Bits != 0UL
                ? (chainedMask & ~_puddleBaiters)
                : (PartyBitMask.All8 & ~_puddleBaiters);

            var lrResolveInSec = resolveSec - nowSec;
            var lrBranchRadius = isGame8 ? 12.5f : 16.0f;
            for (var b = 0; b < 4; b++)
            {
                var rad = (45f + (b * 90f)) * DegToRad;
                sink.SubmitBranchSafeRegion(new BranchSafeRegion
                {
                    BranchId = (byte)b,
                    IsValid = true,
                    SlidecastAllowanceSteps = 2,
                    SafeCenterXZ = center + (MechanicsMath.DirectionFromFacing(rad) * lrBranchRadius),
                    SafeRadiusYalms = 4.0f,
                    Probability = 0.25f,
                    ResolveInSec = lrResolveInSec
                });
            }
            sink.SetBranchState(activeBranchMask: 0b0000_1111, hasResolvedBranch: false, resolvedBranchId: 0);

            sink.SubmitSlotAssignment(new SlotAssignmentSpec
            {
                RuleId = AidLightRampant,
                StageIndex = 0,
                Mode = SlotAssignmentMode.TopologyUncrossing,
                SlotCount = 6,
                Slots = slots,
                ResolveAtSec = resolveSec,
                AllowedPartyMask = allowedMask
            });
        }
    }

    // =========================================================================
    // 10. P2 Intermission (SwellingFrost, Crystals, Blizzard, Hiemal, EndlessIceAge)
    // =========================================================================
    private sealed class FruP2IntermissionComponent : EncounterComponent
    {
        private struct InterCast
        {
            public ulong CasterId;
            public uint ActionId;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float StartSec;
            public float EndSec;
        }

        private readonly InterCast[] _casts = new InterCast[16];
        private int _castCount;
        private bool _swellingFrostActive;
        private float _swellingFrostStartSec;
        private float _swellingFrostEndSec;
        private bool _enrageActive;
        private float _enrageEndSec;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public FruP2IntermissionComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_casts, 0, _casts.Length);
            _castCount = 0;
            _swellingFrostActive = false;
            _enrageActive = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidSwellingFrost);
            sink.RegisterOwnedActionId(AidEndlessIceAge);
            sink.RegisterOwnedActionId(AidSinboundBlizzard);
            sink.RegisterOwnedActionId(AidSinboundBlizzardAoe);
            sink.RegisterOwnedActionId(AidHiemalStormAoe);
            sink.RegisterOwnedActionId(AidHiemalRay);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 3.3f;
            if (cast.ActionId is AidSinboundBlizzardAoe or AidHiemalStormAoe && _castCount < _casts.Length)
            {
                _casts[_castCount++] = new InterCast
                {
                    CasterId = caster.EntityId,
                    ActionId = cast.ActionId,
                    OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                    FacingRad = cast.RotationRad,
                    StartSec = nowSec,
                    EndSec = endSec
                };
            }
            else if (cast.ActionId == AidEndlessIceAge)
            {
                _enrageActive = true;
                _enrageEndSec = endSec;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            for (var i = _castCount - 1; i >= 0; i--)
            {
                if (_casts[i].CasterId == caster.EntityId && _casts[i].ActionId == cast.ActionId)
                {
                    var rem = _castCount - i - 1;
                    if (rem > 0) Array.Copy(_casts, i + 1, _casts, i, rem);
                    _casts[--_castCount] = default;
                }
            }
            if (cast.ActionId == AidEndlessIceAge)
                _enrageActive = false;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidAbsoluteZeroAoe)
            {
                _swellingFrostActive = true;
                _swellingFrostStartSec = nowSec;
                _swellingFrostEndSec = nowSec + 3.2f;
            }
            else if (cast.ActionId == AidSwellingFrost)
            {
                _swellingFrostActive = false;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            var nowSec = world.NowSec;
            for (var i = _castCount - 1; i >= 0; i--)
            {
                if (nowSec > _casts[i].EndSec + 0.25f)
                {
                    var rem = _castCount - i - 1;
                    if (rem > 0) Array.Copy(_casts, i + 1, _casts, i, rem);
                    _casts[--_castCount] = default;
                }
            }
            if (_swellingFrostActive && nowSec > _swellingFrostEndSec + 0.25f) _swellingFrostActive = false;
            if (_enrageActive && nowSec > _enrageEndSec + 0.5f) _enrageActive = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var nowSec = world.NowSec;
            var center = world.Arena.Shape != ArenaShape.Unbounded ? world.Arena.CenterXZ : ArenaCenterXZ;

            if (_swellingFrostActive)
            {
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Knockback,
                    OriginXZ = center,
                    DistanceYalms = 10f,
                    StartSec = _swellingFrostStartSec,
                    EndSec = _swellingFrostEndSec,
                    IsRadial = true,
                    ImmuneCanNegate = false,
                    TargetPartyMask = PartyBitMask.All8
                });
            }

            if (_enrageActive)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Raidwide,
                    ActionOrStatusId = AidEndlessIceAge,
                    TriggerAtSec = _enrageEndSec,
                    Severity = 5,
                    HintCode = "fru_endless_ice_age_enrage"
                });
            }

            for (var i = 0; i < _castCount; i++)
            {
                ref readonly var c = ref _casts[i];
                if (c.ActionId == AidSinboundBlizzardAoe)
                {
                    sink.SubmitHazard(HazardSpec.Cone(c.OriginXZ, c.FacingRad, 50f, 10f * DegToRad,
                        c.StartSec, c.EndSec, ownerEntityId: c.CasterId, id: AidSinboundBlizzardAoe + (uint)i, dangerWeight: 3f, actionId: AidSinboundBlizzardAoe));
                }
                else
                {
                    sink.SubmitHazard(HazardSpec.Circle(c.OriginXZ, 7f,
                        c.StartSec, c.EndSec, ownerEntityId: c.CasterId, id: AidHiemalStormAoe + (uint)i, dangerWeight: 3f, actionId: AidHiemalStormAoe));
                }
            }

            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var a = ref world.Actors[i];
                if (a.DataId == OidHiemalRayVoidzone && a.EventState != 7)
                {
                    sink.SubmitHazard(HazardSpec.Circle(a.PosXZ, 4f, nowSec, nowSec + 2.0f,
                        id: 0x1EA1CBu ^ unchecked((uint)a.EntityId), dangerWeight: 3f, actionId: AidHiemalRay));
                }
                else if (a.DataId == OidCrystalOfLight && !a.IsDead && a.IsTargetable)
                {
                    sink.SubmitHazard(HazardSpec.Circle(a.PosXZ, 4f, nowSec, nowSec + 1.5f,
                        id: 0x45A300u ^ unchecked((uint)a.EntityId), dangerWeight: 2f, actionId: AidIcecrusher));
                }
            }
        }
    }

    // =========================================================================
    // 11. P3 Ultimate Relativity (Debuffs, Return, Shadoweye, Meltdown, ShellCrusher)
    // =========================================================================
    private sealed class FruP3UltimateRelativityComponent : EncounterComponent
    {
        private struct PlayerRelState
        {
            public int FireOrder;
            public int RewindOrder;
            public bool HaveDarkBlizzard;
            public bool HaveDarkEruption;
            public bool HaveShadoweye;
            public float FireExpireSec;
            public float UnholyExpireSec;
            public float BlizzardExpireSec;
            public float EruptionExpireSec;
            public float ReturnExpireSec;
            public Vector2 ReturnPosXZ;
            public bool HasReturnPos;
        }

        private struct LaserEntry
        {
            public ulong HourglassId;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float StepRad;
            public float NextHitSec;
            public int StepsLeft;
        }

        private readonly PlayerRelState[] _states = new PlayerRelState[8];
        private readonly Vector2[] _hgPosXZ = new Vector2[8];
        private readonly float[] _hgStepRad = new float[8];
        private int _hgCount;

        private readonly LaserEntry[] _lasers = new LaserEntry[8];
        private int _laserCount;

        private Vector2 _relNorthSum;
        private int _yellowTethers;
        private bool _relActive;
        private float _relEndSec;

        private bool _shellActive;
        private ulong _shellTargetId;
        private float _shellStartSec;
        private float _shellEndSec;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public FruP3UltimateRelativityComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_states, 0, _states.Length);
            Array.Clear(_hgPosXZ, 0, _hgPosXZ.Length);
            Array.Clear(_hgStepRad, 0, _hgStepRad.Length);
            _hgCount = 0;
            Array.Clear(_lasers, 0, _lasers.Length);
            _laserCount = 0;
            _relNorthSum = Vector2.Zero;
            _yellowTethers = 0;
            _relActive = false;
            _relEndSec = 0f;
            _shellActive = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidUltimateRelativity);
            sink.RegisterOwnedActionId(AidUltimateRelativitySpeed);
            sink.RegisterOwnedActionId(AidUltimateRelativityDarkFire);
            sink.RegisterOwnedActionId(AidUltimateRelativityUnholyDarkness);
            sink.RegisterOwnedActionId(AidUltimateRelativityMeltdownFirst);
            sink.RegisterOwnedActionId(AidUltimateRelativityMeltdownRest);
            sink.RegisterOwnedActionId(AidUltimateRelativityDarkBlizzard);
            sink.RegisterOwnedActionId(AidUltimateRelativityShadoweye);
            sink.RegisterOwnedActionId(AidShellCrusher);
            sink.RegisterOwnedActionId(AidShellCrusherAoe);
            sink.RegisterOwnedTetherId(TetherUltimateRelativityQuicken);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidUltimateRelativity)
            {
                Array.Clear(_states, 0, _states.Length);
                _hgCount = 0;
                _laserCount = 0;
                _relNorthSum = Vector2.Zero;
                _yellowTethers = 0;
                _relActive = true;
                _relEndSec = nowSec + 55f;
            }
            else if (cast.ActionId == AidShellCrusher)
            {
                _relActive = false;
                _shellActive = true;
                _shellTargetId = cast.TargetEntityId != 0UL ? cast.TargetEntityId : caster.TargetId;
                _shellStartSec = nowSec;
                _shellEndSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 3f) + 0.4f;
            }
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (_relActive && source.DataId == OidDelightsHourglass && tether.TetherId == TetherUltimateRelativityQuicken)
            {
                _relNorthSum += source.PosXZ - ArenaCenterXZ;
                _yellowTethers++;
            }
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidDelightsHourglassRotation)
            {
                var step = status.ExtraParam switch
                {
                    0x10D => 15f * DegToRad,
                    0x15C => -15f * DegToRad,
                    _ => 0f
                };
                if (step != 0f && _hgCount < _hgPosXZ.Length)
                {
                    _hgPosXZ[_hgCount] = actor.PosXZ;
                    _hgStepRad[_hgCount] = step;
                    _hgCount++;
                }
                return;
            }

            if ((uint)actor.PartySlot >= 8u) return;
            ref var st = ref _states[actor.PartySlot];
            var exp = nowSec + MathF.Max(0.2f, status.RemainingSec);

            switch (status.StatusId)
            {
                case SidDarkFire:
                    st.FireExpireSec = exp;
                    st.FireOrder = status.RemainingSec < 15f ? 1 : (status.RemainingSec < 25f ? 2 : 3);
                    break;
                case SidUnholyDarkness:
                    st.UnholyExpireSec = exp;
                    break;
                case SidDarkBlizzard:
                    st.HaveDarkBlizzard = true;
                    st.BlizzardExpireSec = exp;
                    break;
                case SidDarkEruption:
                    st.HaveDarkEruption = true;
                    st.EruptionExpireSec = exp;
                    break;
                case SidShadoweye:
                    st.HaveShadoweye = true;
                    break;
                case SidSpellInWaitingReturn:
                    st.RewindOrder = status.RemainingSec < 20f ? 1 : 2;
                    st.ReturnExpireSec = exp;
                    break;
                case SidReturn:
                    st.ReturnPosXZ = actor.PosXZ;
                    st.HasReturnPos = true;
                    st.ReturnExpireSec = exp;
                    break;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidUltimateRelativityMeltdownFirst && _laserCount < _lasers.Length)
            {
                var step = FindHourglassStep(caster.PosXZ);
                _lasers[_laserCount++] = new LaserEntry
                {
                    HourglassId = caster.EntityId,
                    OriginXZ = caster.PosXZ,
                    FacingRad = cast.RotationRad,
                    StepRad = step,
                    NextHitSec = nowSec + 1.0f,
                    StepsLeft = 9
                };
            }
            else if (cast.ActionId == AidUltimateRelativityMeltdownRest)
            {
                for (var i = _laserCount - 1; i >= 0; i--)
                {
                    if (Vector2.DistanceSquared(_lasers[i].OriginXZ, caster.PosXZ) <= 1.5f)
                    {
                        _lasers[i].StepsLeft--;
                        if (_lasers[i].StepsLeft <= 0)
                        {
                            RemoveLaser(i);
                        }
                        else
                        {
                            _lasers[i].FacingRad = MechanicsMath.NormalizeSignedAngle(_lasers[i].FacingRad + _lasers[i].StepRad);
                            _lasers[i].NextHitSec = nowSec + 1.0f;
                        }
                        break;
                    }
                }
            }
            else if (cast.ActionId == AidUltimateRelativityShadoweye)
            {
                for (var i = 0; i < 8; i++) _states[i].HaveShadoweye = false;
            }
            else if (cast.ActionId == AidShellCrusherAoe)
            {
                _shellActive = false;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            var nowSec = world.NowSec;
            for (var i = _laserCount - 1; i >= 0; i--)
            {
                if (nowSec > _lasers[i].NextHitSec + 2.5f) RemoveLaser(i);
            }
            if (_relActive && nowSec > _relEndSec + 2.0f) _relActive = false;
            if (_shellActive && nowSec > _shellEndSec + 0.5f) _shellActive = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var nowSec = world.NowSec;
            var selfId = world.Player.EntityId;

            if (_yellowTethers >= 3 && _relNorthSum.LengthSquared() > 1f)
            {
                var relN = ArenaCenterXZ + (Vector2.Normalize(_relNorthSum) * 16f);
                sink.SubmitRadarMarker(new RadarMarkerSpec
                {
                    Id = 0x9D4A00u,
                    Kind = RadarMarkerKind.Landmark,
                    PosXZ = relN,
                    RadiusYalms = 1.5f,
                    Label = "UR-N",
                    ExpiresAtSec = _relEndSec
                });
            }

            // Rotating Meltdown lasers (50y x 2.5y half-width rect).
            for (var i = 0; i < _laserCount; i++)
            {
                ref readonly var l = ref _lasers[i];
                var hazard = HazardSpec.Rect(l.OriginXZ, l.FacingRad, 50f, 2.5f,
                    MathF.Max(nowSec, l.NextHitSec - 0.35f), l.NextHitSec, id: 0x9D2B00u + (uint)i, dangerWeight: 4f, actionId: AidUltimateRelativityMeltdownFirst);
                sink.SubmitHazard(in hazard);

                if (l.StepsLeft > 1 && MathF.Abs(l.StepRad) > 1e-4f)
                {
                    var nextFacing = MechanicsMath.NormalizeSignedAngle(l.FacingRad + l.StepRad);
                    var nextHit = l.NextHitSec + 1.0f;
                    var future = HazardSpec.Rect(l.OriginXZ, nextFacing, 50f, 2.5f,
                        MathF.Max(nowSec, nextHit - 0.35f), nextHit, id: 0x9D6400u + (uint)i, dangerWeight: 3f, actionId: AidUltimateRelativityMeltdownRest);
                    sink.SubmitFutureHazard(in future);
                }
            }

            // Debuff tracking waves (imminent <= 6s).
            if (_relActive)
            {
                var selfSlot = world.PlayerSlot;
                if ((uint)selfSlot < 8u)
                {
                    ref readonly var selfState = ref _states[selfSlot];
                    if (selfState.HasReturnPos && selfState.ReturnExpireSec > nowSec)
                    {
                        sink.SubmitTemporalAnchor(new TemporalAnchorSpec
                        {
                            RuleId = SidReturn,
                            AnchorXZ = selfState.ReturnPosXZ,
                            ReturnAtSec = selfState.ReturnExpireSec,
                            FreezeBeforeSec = selfState.ReturnExpireSec - 1f,
                            AnchorRadiusYalms = 1.5f
                        });
                    }
                }

                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var a = ref world.Actors[i];
                    if ((uint)a.PartySlot >= 8u || a.IsDead) continue;
                    ref readonly var st = ref _states[a.PartySlot];

                    if (st.FireExpireSec > nowSec && st.FireExpireSec - nowSec <= 4.0f && a.EntityId != selfId)
                    {
                        sink.SubmitHazard(HazardSpec.Circle(a.PosXZ, 8f, nowSec, st.FireExpireSec,
                            HazardCertainty.AllyOwnedDynamic, a.EntityId, AidUltimateRelativityDarkFire + (uint)a.PartySlot, dangerWeight: 3f, actionId: AidUltimateRelativityDarkFire));
                    }
                    if (st.HaveDarkBlizzard && st.BlizzardExpireSec > nowSec && st.BlizzardExpireSec - nowSec <= 4.0f)
                    {
                        sink.SubmitHazard(HazardSpec.Donut(a.PosXZ, 3f, 12f, nowSec, st.BlizzardExpireSec,
                            HazardCertainty.AllyOwnedDynamic, a.EntityId, AidUltimateRelativityDarkBlizzard + (uint)a.PartySlot, dangerWeight: 3f, actionId: AidUltimateRelativityDarkBlizzard));
                    }
                    if (st.UnholyExpireSec > nowSec && st.UnholyExpireSec - nowSec <= 4.5f)
                    {
                        sink.SubmitDebuffWave(new DebuffWaveSpec
                        {
                            WaveId = AidUltimateRelativityUnholyDarkness,
                            StatusId = SidUnholyDarkness,
                            AffectedPartyMask = PartyBitMask.All8,
                            TargetXZ = a.PosXZ,
                            RadiusYalms = 6f,
                            ResolveAtSec = st.UnholyExpireSec,
                            RequiresStack = true
                        });
                    }
                    if (st.HaveShadoweye && st.HasReturnPos && st.ReturnExpireSec > nowSec && st.ReturnExpireSec - nowSec <= 5.0f && a.EntityId != selfId)
                    {
                        sink.SubmitKinematicsOverride(new KinematicsSpec
                        {
                            Kind = KinematicsKind.Gaze,
                            OriginXZ = st.ReturnPosXZ,
                            StartSec = nowSec,
                            EndSec = st.ReturnExpireSec,
                            ExtraParam = 0,
                            TargetPartyMask = PartyBitMask.All8
                        });
                    }
                }
            }

            if (_shellActive && _shellTargetId != selfId && world.TryFindActor(_shellTargetId, out var sTarget))
            {
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.StackOnAlly,
                    TargetXZ = sTarget.PosXZ,
                    RadiusYalms = 5f,
                    TargetEntityId = _shellTargetId,
                    TargetPartyMask = PartyBitMask.All8,
                    Weight = 8f,
                    StartSec = _shellStartSec,
                    EndSec = _shellEndSec,
                    IsMandatory = true
                });
            }
        }

        private float FindHourglassStep(Vector2 posXZ)
        {
            for (var i = 0; i < _hgCount; i++)
            {
                if (Vector2.DistanceSquared(_hgPosXZ[i], posXZ) <= 1.5f)
                    return _hgStepRad[i];
            }
            return 15f * DegToRad;
        }

        private void RemoveLaser(int idx)
        {
            var rem = _laserCount - idx - 1;
            if (rem > 0) Array.Copy(_lasers, idx + 1, _lasers, idx, rem);
            _lasers[--_laserCount] = default;
        }
    }

    // =========================================================================
    // 12. P3 Apocalypse (Water stacks, triple rotating exaflares, SpiritTaker, DarkestDance)
    // =========================================================================
    private sealed class FruP3ApocalypseComponent : EncounterComponent
    {
        private struct ExaCircle
        {
            public Vector2 OriginXZ;
            public float HitAtSec;
        }

        private readonly ExaCircle[] _circles = new ExaCircle[36];
        private int _circleCount;
        private bool _hasStartAngle;
        private float _startAngleRad;
        private float _rotStepRad;

        private readonly int[] _waterOrder = new int[8];
        private readonly float[] _waterExpire = new float[8];
        private int _waterCount;

        private bool _spiritTakerActive;
        private float _spiritTakerEndSec;

        private readonly ulong[] _eruptionTargets = new ulong[8];
        private int _eruptionCount;
        private float _eruptionEndSec;

        private bool _ddBaitActive;
        private ulong _ddCasterId;
        private float _ddBaitEndSec;
        private bool _ddKbActive;
        private Vector2 _ddKbOriginXZ;
        private float _ddKbStartSec;
        private float _ddKbEndSec;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public FruP3ApocalypseComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_circles, 0, _circles.Length);
            _circleCount = 0;
            _hasStartAngle = false;
            _startAngleRad = 0f;
            _rotStepRad = 0f;
            Array.Clear(_waterOrder, 0, _waterOrder.Length);
            Array.Clear(_waterExpire, 0, _waterExpire.Length);
            _waterCount = 0;
            _spiritTakerActive = false;
            Array.Clear(_eruptionTargets, 0, _eruptionTargets.Length);
            _eruptionCount = 0;
            _ddBaitActive = false;
            _ddKbActive = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidSpellInWaitingRefrain);
            sink.RegisterOwnedActionId(AidApocalypseDarkWater);
            sink.RegisterOwnedActionId(AidDarkWater);
            sink.RegisterOwnedActionId(AidApocalypse);
            sink.RegisterOwnedActionId(AidApocalypseAoe);
            sink.RegisterOwnedActionId(AidSpiritTaker);
            sink.RegisterOwnedActionId(AidSpiritTakerAoe);
            sink.RegisterOwnedActionId(AidApocalypseDarkEruption);
            sink.RegisterOwnedActionId(AidDarkEruption);
            sink.RegisterOwnedActionId(AidDarkestDance);
            sink.RegisterOwnedActionId(AidDarkestDanceBait);
            sink.RegisterOwnedActionId(AidDarkestDanceKnockback);
            sink.RegisterOwnedHeadmarkerId(IconDelayedDarkWater);
            sink.RegisterOwnedHeadmarkerId(IconDarkWater);
            sink.RegisterOwnedHeadmarkerId(IconDarkEruption);
        }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId != OidApocalypseLight) return;
            var off = actor.PosXZ - ArenaCenterXZ;
            if (off.LengthSquared() <= 1.0f)
            {
                if (!_hasStartAngle)
                {
                    _startAngleRad = actor.FacingRad;
                    _hasStartAngle = true;
                }
            }
            else if (_rotStepRad == 0f)
            {
                var fromCenter = MechanicsMath.FacingFromDirection(off);
                _rotStepRad = 0.5f * MechanicsMath.NormalizeSignedAngle(actor.FacingRad - fromCenter);
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f;
            switch (cast.ActionId)
            {
                case AidApocalypse:
                    _hasStartAngle = false;
                    _rotStepRad = 0f;
                    _circleCount = 0;
                    break;
                case AidSpiritTaker:
                    _spiritTakerActive = true;
                    _spiritTakerEndSec = endSec + 0.3f;
                    break;
                case AidApocalypseDarkEruption:
                    BuildApocalypseWaves(nowSec + 8.5f);
                    break;
                case AidDarkestDance:
                    _ddBaitActive = true;
                    _ddCasterId = caster.EntityId;
                    _ddBaitEndSec = endSec + 0.4f;
                    break;
            }
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId == IconDarkEruption && _eruptionCount < 8)
            {
                _eruptionTargets[_eruptionCount++] = targetEntityId != 0UL ? targetEntityId : actor.EntityId;
                _eruptionEndSec = nowSec + 5.1f;
            }
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidDarkWater && (uint)actor.PartySlot < 8u)
            {
                var order = status.RemainingSec < 15f ? 1 : (status.RemainingSec < 34f ? 2 : 3);
                _waterOrder[actor.PartySlot] = order;
                _waterExpire[actor.PartySlot] = nowSec + status.RemainingSec;
                _waterCount++;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidApocalypseAoe:
                    var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    for (var i = _circleCount - 1; i >= 0; i--)
                    {
                        if (Vector2.DistanceSquared(_circles[i].OriginXZ, pos) <= 1.5f)
                        {
                            RemoveCircle(i);
                            break;
                        }
                    }
                    break;
                case AidSpiritTakerAoe:
                    _spiritTakerActive = false;
                    break;
                case AidDarkEruption:
                    _eruptionCount = 0;
                    break;
                case AidDarkestDanceBait:
                    _ddBaitActive = false;
                    _ddKbActive = true;
                    _ddKbOriginXZ = caster.PosXZ;
                    _ddKbStartSec = nowSec;
                    _ddKbEndSec = nowSec + 2.8f;
                    break;
                case AidDarkestDanceKnockback:
                    _ddKbActive = false;
                    break;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            var nowSec = world.NowSec;
            for (var i = _circleCount - 1; i >= 0; i--)
            {
                if (nowSec > _circles[i].HitAtSec + 0.35f) RemoveCircle(i);
            }
            if (_spiritTakerActive && nowSec > _spiritTakerEndSec + 0.4f) _spiritTakerActive = false;
            if (_eruptionCount > 0 && nowSec > _eruptionEndSec + 0.4f) _eruptionCount = 0;
            if (_ddBaitActive && nowSec > _ddBaitEndSec + 0.4f) _ddBaitActive = false;
            if (_ddKbActive && nowSec > _ddKbEndSec + 0.4f) _ddKbActive = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var nowSec = world.NowSec;
            var selfId = world.Player.EntityId;

            // Emit up to 6 imminent Apocalypse circles and next wave as future hazards.
            var emitted = 0;
            var futureEmitted = 0;
            var earliest = _circleCount > 0 ? _circles[0].HitAtSec : 0f;
            for (var i = 0; i < _circleCount; i++)
            {
                ref readonly var c = ref _circles[i];
                if (c.HitAtSec <= earliest + 0.2f && emitted < 6)
                {
                    sink.SubmitHazard(HazardSpec.Circle(c.OriginXZ, 9f, MathF.Max(nowSec, c.HitAtSec - 0.35f),
                        c.HitAtSec, id: AidApocalypseAoe + (uint)i, dangerWeight: 4f, actionId: AidApocalypseAoe));
                    emitted++;
                }
                else if (c.HitAtSec > earliest + 0.2f && c.HitAtSec <= earliest + 2.5f && futureEmitted < 6)
                {
                    var fut = HazardSpec.Circle(c.OriginXZ, 9f, MathF.Max(nowSec, c.HitAtSec - 0.35f),
                        c.HitAtSec, id: 0x9D6900u + (uint)i, dangerWeight: 3f, actionId: AidApocalypseAoe);
                    sink.SubmitFutureHazard(in fut);
                    futureEmitted++;
                }
            }

            if (_spiritTakerActive)
            {
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var a = ref world.Actors[i];
                    if ((uint)a.PartySlot >= 8u || a.IsDead || a.EntityId == selfId) continue;
                    sink.SubmitHazard(HazardSpec.Circle(a.PosXZ, 5f, nowSec, _spiritTakerEndSec,
                        HazardCertainty.AllyOwnedDynamic, a.EntityId, AidSpiritTakerAoe + (uint)a.PartySlot, dangerWeight: 4f, actionId: AidSpiritTakerAoe));
                }
            }

            for (var i = 0; i < _eruptionCount; i++)
            {
                var tid = _eruptionTargets[i];
                if (tid == selfId) continue;
                if (world.TryFindActor(tid, out var ta) && !ta.IsDead)
                {
                    sink.SubmitHazard(HazardSpec.Circle(ta.PosXZ, 6f, nowSec, _eruptionEndSec,
                        HazardCertainty.AllyOwnedDynamic, tid, AidDarkEruption + (uint)i, dangerWeight: 3f, actionId: AidDarkEruption));
                }
            }

            if (_waterCount > 0)
            {
                for (var i = 0; i < 8; i++)
                {
                    var exp = _waterExpire[i];
                    if (_waterOrder[i] > 0 && exp > nowSec && exp - nowSec <= 4.0f)
                    {
                        sink.SubmitDebuffWave(new DebuffWaveSpec
                        {
                            WaveId = AidDarkWater + (uint)_waterOrder[i],
                            StatusId = SidDarkWater,
                            AffectedPartyMask = PartyBitMask.All8,
                            TargetXZ = ArenaCenterXZ,
                            RadiusYalms = 6f,
                            ResolveAtSec = exp,
                            RequiresStack = true
                        });
                        break;
                    }
                }
            }

            if (_ddBaitActive && world.TryFindActor(_ddCasterId, out var ddCaster))
            {
                ulong farthestId = 0UL;
                var farthestPos = Vector2.Zero;
                var bestDistSq = -1f;
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var a = ref world.Actors[i];
                    if ((uint)a.PartySlot >= 8u || a.IsDead) continue;
                    var dSq = Vector2.DistanceSquared(a.PosXZ, ddCaster.PosXZ);
                    if (dSq > bestDistSq)
                    {
                        bestDistSq = dSq;
                        farthestId = a.EntityId;
                        farthestPos = a.PosXZ;
                    }
                }
                if (farthestId != 0UL && farthestId != selfId)
                {
                    sink.SubmitHazard(HazardSpec.Circle(farthestPos, 8f, nowSec, _ddBaitEndSec,
                        HazardCertainty.AllyOwnedDynamic, farthestId, AidDarkestDanceBait, dangerWeight: 4f, actionId: AidDarkestDanceBait));
                }
            }

            if (_ddKbActive)
            {
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Knockback,
                    OriginXZ = _ddKbOriginXZ,
                    DistanceYalms = 21f,
                    StartSec = _ddKbStartSec,
                    EndSec = _ddKbEndSec,
                    IsRadial = true,
                    ImmuneCanNegate = false,
                    TargetPartyMask = PartyBitMask.All8
                });
            }
        }

        private void BuildApocalypseWaves(float firstWaveSec)
        {
            if (!_hasStartAngle || _rotStepRad == 0f) return;
            _circleCount = 0;
            for (var wave = -1; wave < 5; wave++)
            {
                var hitAt = firstWaveSec + ((wave + 1) * 2.0f);
                AddApocPair(wave + 1, hitAt);
                AddApocPair(wave, hitAt);
                AddApocPair(wave - 1, hitAt);
            }
        }

        private void AddApocPair(int position, float hitAtSec)
        {
            if (_circleCount + 2 > _circles.Length) return;
            Vector2 offset;
            if (position == -1)
            {
                offset = Vector2.Zero;
            }
            else if (position >= 0)
            {
                var ang = _startAngleRad + (_rotStepRad * position);
                offset = MechanicsMath.DirectionFromFacing(ang) * 14f;
            }
            else
            {
                return;
            }

            _circles[_circleCount++] = new ExaCircle { OriginXZ = ArenaCenterXZ + offset, HitAtSec = hitAtSec };
            _circles[_circleCount++] = new ExaCircle { OriginXZ = ArenaCenterXZ - offset, HitAtSec = hitAtSec };
        }

        private void RemoveCircle(int idx)
        {
            var rem = _circleCount - idx - 1;
            if (rem > 0) Array.Copy(_circles, idx + 1, _circles, idx, rem);
            _circles[--_circleCount] = default;
        }
    }

    // =========================================================================
    // 13. P4 Akh Rhai, Darklit Dragonsong, Hallowed Wings, Somber Dance, Akh Morn, Morn Afah
    // =========================================================================
    private sealed class FruP4DarklitAndAkhComponent : EncounterComponent
    {
        private struct PuddleEntry
        {
            public Vector2 OriginXZ;
            public float EndSec;
            public int HitsLeft;
        }

        private struct ChainLink
        {
            public ulong SourceId;
            public ulong TargetId;
        }

        private readonly PuddleEntry[] _akhRhai = new PuddleEntry[8];
        private int _akhRhaiCount;

        private bool _darklitActive;
        private readonly ChainLink[] _links = new ChainLink[4];
        private int _linkCount;
        private PartyBitMask _tetherSoakers;
        private float _darklitTowerEndSec;
        private ulong _pathSourceId;
        private float _pathEndSec;

        private bool _wingsActive;
        private Vector2 _wingsOriginXZ;
        private float _wingsFacingRad;
        private float _wingsStartSec;
        private float _wingsEndSec;

        private bool _somberActive;
        private ulong _somberCasterId;
        private int _somberHits;
        private float _somberEndSec;

        private bool _akhMornActive;
        private ulong _akhMornTargetId;
        private float _akhMornEndSec;
        private int _akhMornHits;

        private bool _mornAfahActive;
        private ulong _mornAfahTargetId;
        private float _mornAfahEndSec;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public FruP4DarklitAndAkhComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_akhRhai, 0, _akhRhai.Length);
            _akhRhaiCount = 0;
            _darklitActive = false;
            Array.Clear(_links, 0, _links.Length);
            _linkCount = 0;
            _tetherSoakers = PartyBitMask.Empty;
            _wingsActive = false;
            _somberActive = false;
            _somberHits = 0;
            _akhMornActive = false;
            _akhMornHits = 0;
            _mornAfahActive = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidMaterialization);
            sink.RegisterOwnedActionId(AidAkhRhai);
            sink.RegisterOwnedActionId(AidAkhRhaiAoe);
            sink.RegisterOwnedActionId(AidPathOfLight);
            sink.RegisterOwnedActionId(AidPathOfLightAoe);
            sink.RegisterOwnedActionId(AidHallowedWingsL);
            sink.RegisterOwnedActionId(AidHallowedWingsR);
            sink.RegisterOwnedActionId(AidSomberDance);
            sink.RegisterOwnedActionId(AidSomberDanceAoe1);
            sink.RegisterOwnedActionId(AidSomberDanceAoe2);
            sink.RegisterOwnedActionId(AidAkhMornUsurper);
            sink.RegisterOwnedActionId(AidAkhMornOracle);
            sink.RegisterOwnedActionId(AidAkhMornAoeUsurper);
            sink.RegisterOwnedActionId(AidAkhMornAoeOracle);
            sink.RegisterOwnedActionId(AidMornAfahUsurper);
            sink.RegisterOwnedActionId(AidMornAfahOracle);
            sink.RegisterOwnedActionId(AidMornAfahAoe);
            sink.RegisterOwnedTetherId(TetherLightRampantChains);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
            switch (cast.ActionId)
            {
                case AidAkhRhai:
                    if (_akhRhaiCount < _akhRhai.Length)
                    {
                        _akhRhai[_akhRhaiCount++] = new PuddleEntry
                        {
                            OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                            EndSec = endSec + 5.5f,
                            HitsLeft = 10
                        };
                    }
                    break;
                case AidDarklitDragonsongUsurper:
                    _darklitActive = true;
                    _linkCount = 0;
                    _tetherSoakers = PartyBitMask.Empty;
                    _pathSourceId = caster.EntityId;
                    _pathEndSec = endSec + 12f;
                    _darklitTowerEndSec = endSec + 11.2f;
                    break;
                case AidHallowedWingsL:
                case AidHallowedWingsR:
                    _wingsActive = true;
                    _wingsOriginXZ = caster.PosXZ;
                    _wingsFacingRad = cast.RotationRad;
                    _wingsStartSec = nowSec;
                    _wingsEndSec = endSec;
                    break;
                case AidSomberDance:
                    _somberActive = true;
                    _somberCasterId = caster.EntityId;
                    _somberHits = 0;
                    _somberEndSec = endSec + 0.4f;
                    break;
                case AidAkhMornUsurper:
                case AidAkhMornOracle:
                    _akhMornActive = true;
                    _akhMornTargetId = cast.TargetEntityId != 0UL ? cast.TargetEntityId : caster.TargetId;
                    _akhMornHits = 0;
                    _akhMornEndSec = endSec + 4.5f;
                    break;
                case AidMornAfahUsurper:
                    _mornAfahActive = true;
                    _mornAfahTargetId = cast.TargetEntityId != 0UL ? cast.TargetEntityId : caster.TargetId;
                    _mornAfahEndSec = endSec + 0.9f;
                    break;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidHallowedWingsL or AidHallowedWingsR)
                _wingsActive = false;
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (!_darklitActive || tether.TetherId != TetherLightRampantChains || _linkCount >= 4)
                return;
            _links[_linkCount++] = new ChainLink { SourceId = source.EntityId, TargetId = tether.TargetEntityId };
            if ((uint)source.PartySlot < 8u)
                _tetherSoakers = _tetherSoakers.With(source.PartySlot);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidAkhRhaiAoe:
                    var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    for (var i = _akhRhaiCount - 1; i >= 0; i--)
                    {
                        if (Vector2.DistanceSquared(_akhRhai[i].OriginXZ, pos) <= 1.5f)
                        {
                            _akhRhai[i].HitsLeft--;
                            if (_akhRhai[i].HitsLeft <= 0)
                            {
                                var rem = _akhRhaiCount - i - 1;
                                if (rem > 0) Array.Copy(_akhRhai, i + 1, _akhRhai, i, rem);
                                _akhRhai[--_akhRhaiCount] = default;
                            }
                            break;
                        }
                    }
                    break;
                case AidPathOfLightAoe:
                    _pathSourceId = 0UL;
                    break;
                case AidSomberDanceAoe1:
                    _somberHits = 1;
                    _somberEndSec = nowSec + 3.2f;
                    break;
                case AidSomberDanceAoe2:
                    _somberHits = 2;
                    _somberActive = false;
                    _darklitActive = false;
                    break;
                case AidAkhMornAoeOracle:
                    _akhMornHits++;
                    if (_akhMornHits >= 4) _akhMornActive = false;
                    break;
                case AidMornAfahAoe:
                    _mornAfahActive = false;
                    break;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            var nowSec = world.NowSec;
            for (var i = _akhRhaiCount - 1; i >= 0; i--)
            {
                if (nowSec > _akhRhai[i].EndSec + 0.5f)
                {
                    var rem = _akhRhaiCount - i - 1;
                    if (rem > 0) Array.Copy(_akhRhai, i + 1, _akhRhai, i, rem);
                    _akhRhai[--_akhRhaiCount] = default;
                }
            }
            if (_wingsActive && nowSec > _wingsEndSec + 0.3f) _wingsActive = false;
            if (_somberActive && nowSec > _somberEndSec + 0.5f) _somberActive = false;
            if (_akhMornActive && nowSec > _akhMornEndSec + 0.5f) _akhMornActive = false;
            if (_mornAfahActive && nowSec > _mornAfahEndSec + 0.5f) _mornAfahActive = false;
            if (_darklitActive && nowSec > _darklitTowerEndSec + 10f) _darklitActive = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var nowSec = world.NowSec;
            var center = world.Arena.Shape != ArenaShape.Unbounded ? world.Arena.CenterXZ : ArenaCenterXZ;
            var selfId = world.Player.EntityId;

            for (var i = 0; i < _akhRhaiCount; i++)
            {
                ref readonly var p = ref _akhRhai[i];
                sink.SubmitHazard(HazardSpec.Circle(p.OriginXZ, 4f, nowSec, p.EndSec,
                    id: AidAkhRhaiAoe + (uint)i, dangerWeight: 4f, actionId: AidAkhRhaiAoe));
            }

            if (_darklitActive)
            {
                for (var i = 0; i < _linkCount; i++)
                {
                    ref readonly var l = ref _links[i];
                    if (world.TryFindActor(l.SourceId, out var src) && world.TryFindActor(l.TargetId, out var dst))
                    {
                        sink.SubmitRadarMarker(new RadarMarkerSpec
                        {
                            Id = 0x9D2F00u + (uint)i,
                            Kind = RadarMarkerKind.LineLink,
                            PosXZ = src.PosXZ,
                            SecondaryXZ = dst.PosXZ,
                            Label = "DL-CHAIN",
                            ExpiresAtSec = _darklitTowerEndSec
                        });
                    }
                }

                if (_linkCount == 4 && nowSec < _darklitTowerEndSec)
                {
                    var slots = default(SlotCandidateBuffer8);
                    var forbid = PartyBitMask.All8 & ~_tetherSoakers;
                    slots[0] = new SlotCandidateSpec { SlotIndex = 0, AnchorXZ = center + new Vector2(0f, -8f), CoreRadiusYalms = 4f, ForbiddenPartyMask = forbid, AllowedPositions = PartyPositionMask.All, IsVitalSlot = true };
                    slots[1] = new SlotCandidateSpec { SlotIndex = 1, AnchorXZ = center + new Vector2(0f, 8f), CoreRadiusYalms = 4f, ForbiddenPartyMask = forbid, AllowedPositions = PartyPositionMask.All, IsVitalSlot = true };
                    sink.SubmitSlotAssignment(new SlotAssignmentSpec
                    {
                        RuleId = AidDarklitDragonsongUsurper,
                        StageIndex = 0,
                        Mode = SlotAssignmentMode.TopologyUncrossing,
                        SlotCount = 2,
                        Slots = slots,
                        ResolveAtSec = _darklitTowerEndSec,
                        AllowedPartyMask = _tetherSoakers
                    });
                }

                if (_pathSourceId != 0UL && world.TryFindActor(_pathSourceId, out var pSrc))
                {
                    var usedMask = 0u;
                    for (var b = 0; b < 4; b++)
                    {
                        var bestIdx = -1;
                        var bestDistSq = float.MaxValue;
                        for (var i = 0; i < world.Actors.Length; i++)
                        {
                            ref readonly var a = ref world.Actors[i];
                            if ((uint)a.PartySlot >= 8u || a.IsDead || _tetherSoakers.Has(a.PartySlot) || (usedMask & (1u << a.PartySlot)) != 0u) continue;
                            var dSq = Vector2.DistanceSquared(a.PosXZ, pSrc.PosXZ);
                            if (dSq < bestDistSq) { bestDistSq = dSq; bestIdx = i; }
                        }
                        if (bestIdx < 0) break;
                        ref readonly var baiter = ref world.Actors[bestIdx];
                        usedMask |= 1u << baiter.PartySlot;
                        if (baiter.EntityId != selfId)
                        {
                            var facing = MechanicsMath.FacingBetween(pSrc.PosXZ, baiter.PosXZ);
                            sink.SubmitHazard(HazardSpec.Cone(pSrc.PosXZ, facing, 60f, 30f * DegToRad,
                                nowSec, _pathEndSec, HazardCertainty.AllyOwnedDynamic, baiter.EntityId,
                                AidPathOfLightAoe + (uint)b, dangerWeight: 3f, actionId: AidPathOfLightAoe));
                        }
                    }
                }
            }

            if (_wingsActive)
            {
                sink.SubmitHazard(HazardSpec.Rect(_wingsOriginXZ, _wingsFacingRad, 80f, 20f,
                    _wingsStartSec, _wingsEndSec, id: AidHallowedWingsL, dangerWeight: 4f, actionId: AidHallowedWingsL));
            }

            if (_somberActive && world.TryFindActor(_somberCasterId, out var sCaster))
            {
                ulong targetId = 0UL;
                var targetPos = Vector2.Zero;
                var bestDist = _somberHits == 0 ? -1f : float.MaxValue;
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var a = ref world.Actors[i];
                    if ((uint)a.PartySlot >= 8u || a.IsDead) continue;
                    var d = Vector2.DistanceSquared(a.PosXZ, sCaster.PosXZ);
                    if (_somberHits == 0 ? d > bestDist : d < bestDist)
                    {
                        bestDist = d;
                        targetId = a.EntityId;
                        targetPos = a.PosXZ;
                    }
                }
                if (targetId != 0UL && targetId != selfId)
                {
                    sink.SubmitHazard(HazardSpec.Circle(targetPos, 8f, nowSec, _somberEndSec,
                        HazardCertainty.AllyOwnedDynamic, targetId, AidSomberDanceAoe1, dangerWeight: 5f, actionId: AidSomberDanceAoe1));
                }
            }

            if (_akhMornActive && _akhMornTargetId != selfId && world.TryFindActor(_akhMornTargetId, out var amTarget))
            {
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.StackOnAlly,
                    TargetXZ = amTarget.PosXZ,
                    RadiusYalms = 3.5f,
                    TargetEntityId = _akhMornTargetId,
                    TargetPartyMask = PartyBitMask.All8,
                    Weight = 7f,
                    StartSec = nowSec,
                    EndSec = _akhMornEndSec,
                    IsMandatory = true
                });
            }

            if (_mornAfahActive && _mornAfahTargetId != selfId && world.TryFindActor(_mornAfahTargetId, out var maTarget))
            {
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.StackOnAlly,
                    TargetXZ = maTarget.PosXZ,
                    RadiusYalms = 3.5f,
                    TargetEntityId = _mornAfahTargetId,
                    TargetPartyMask = PartyBitMask.All8,
                    Weight = 9f,
                    StartSec = nowSec,
                    EndSec = _mornAfahEndSec,
                    IsMandatory = true
                });
            }
        }
    }

    // =========================================================================
    // 14. P4 Crystallize Time (Hourglasses, Heads, Aero KB, TidalLight, Rewind, Wings)
    // =========================================================================
    private sealed class FruP4CrystallizeTimeComponent : EncounterComponent
    {
        private struct HourglassEntry
        {
            public ulong EntityId;
            public Vector2 PosXZ;
            public float HitAtSec;
        }

        private struct TidalLine
        {
            public ulong CasterId;
            public Vector2 NextPosXZ;
            public Vector2 DirXZ;
            public float FacingRad;
            public float NextHitSec;
            public int StepsLeft;
        }

        private readonly HourglassEntry[] _hourglasses = new HourglassEntry[8];
        private int _hgCount;

        private readonly TidalLine[] _tidalLines = new TidalLine[4];
        private int _tidalCount;
        private Vector2 _tidalOffsetSum;

        private readonly ulong[] _aeroHolders = new ulong[2];
        private int _aeroCount;
        private float _aeroEndSec;

        private bool _ctActive;
        private float _ctEndSec;
        private Vector2 _returnPosXZ;
        private float _returnEndSec;
        private bool _hasReturn;

        private bool _ctWingsActive;
        private Vector2 _ctWingsOriginXZ;
        private float _ctWingsFacingRad;
        private float _ctWingsEndSec;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public FruP4CrystallizeTimeComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_hourglasses, 0, _hourglasses.Length);
            _hgCount = 0;
            Array.Clear(_tidalLines, 0, _tidalLines.Length);
            _tidalCount = 0;
            _tidalOffsetSum = Vector2.Zero;
            Array.Clear(_aeroHolders, 0, _aeroHolders.Length);
            _aeroCount = 0;
            _ctActive = false;
            _hasReturn = false;
            _ctWingsActive = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidCrystallizeTimeMaelstrom);
            sink.RegisterOwnedActionId(AidCrystallizeTimeDarkAero);
            sink.RegisterOwnedActionId(AidTidalLight);
            sink.RegisterOwnedActionId(AidTidalLightAoeFirst);
            sink.RegisterOwnedActionId(AidTidalLightAoeRest);
            sink.RegisterOwnedActionId(AidLongingOfTheLost);
            sink.RegisterOwnedActionId(AidCrystallizeTimeHallowedWings1);
            sink.RegisterOwnedActionId(AidCrystallizeTimeHallowedWings2);
            sink.RegisterOwnedActionId(AidCrystallizeTimeHallowedWingsAoe);
            sink.RegisterOwnedTetherId(TetherUltimateRelativitySlow);
            sink.RegisterOwnedTetherId(TetherUltimateRelativityQuicken);
        }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (_ctActive && actor.DataId == OidSorrowsHourglass && _hgCount < _hourglasses.Length)
            {
                _hourglasses[_hgCount++] = new HourglassEntry
                {
                    EntityId = actor.EntityId,
                    PosXZ = actor.PosXZ,
                    HitAtSec = nowSec + 13.2f
                };
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 3f;
            switch (cast.ActionId)
            {
                case AidCrystallizeTimeOracle:
                case AidCrystallizeTimeUsurper:
                    _ctActive = true;
                    _ctEndSec = nowSec + 55f;
                    _hgCount = 0;
                    _tidalCount = 0;
                    _tidalOffsetSum = Vector2.Zero;
                    _aeroCount = 0;
                    _hasReturn = false;
                    break;
                case AidTidalLightAoeFirst:
                    if (_tidalCount < _tidalLines.Length)
                    {
                        var dup = false;
                        for (var i = 0; i < _tidalCount; i++)
                        {
                            if (_tidalLines[i].CasterId == caster.EntityId && MathF.Abs(_tidalLines[i].NextHitSec - endSec) <= 0.5f)
                            {
                                dup = true;
                                break;
                            }
                        }
                        if (!dup)
                        {
                            var dir = MechanicsMath.DirectionFromFacing(cast.RotationRad);
                            _tidalLines[_tidalCount++] = new TidalLine
                            {
                                CasterId = caster.EntityId,
                                NextPosXZ = caster.PosXZ,
                                DirXZ = dir,
                                FacingRad = cast.RotationRad,
                                NextHitSec = endSec,
                                StepsLeft = 4
                            };
                            _tidalOffsetSum += caster.PosXZ - ArenaCenterXZ;
                        }
                    }
                    break;
                case AidCrystallizeTimeHallowedWings1:
                case AidCrystallizeTimeHallowedWings2:
                    _ctWingsActive = true;
                    _ctWingsOriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    _ctWingsFacingRad = cast.RotationRad;
                    _ctWingsEndSec = endSec + 2.0f;
                    break;
                case AidCrystallizeTimeHallowedWingsAoe:
                    _ctWingsActive = true;
                    _ctWingsOriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    _ctWingsFacingRad = cast.RotationRad;
                    _ctWingsEndSec = endSec;
                    break;
            }
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (!_ctActive) return;
            var delay = tether.TetherId switch
            {
                TetherUltimateRelativitySlow => 18.3f,
                TetherUltimateRelativityQuicken => 7.7f,
                _ => 0f
            };
            if (delay <= 0f) return;
            for (var i = 0; i < _hgCount; i++)
            {
                if (Vector2.DistanceSquared(_hourglasses[i].PosXZ, source.PosXZ) <= 1.5f)
                {
                    _hourglasses[i].HitAtSec = nowSec + delay;
                    break;
                }
            }
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (!_ctActive) return;
            if (status.StatusId == SidDarkAero && _aeroCount < 2)
            {
                _aeroHolders[_aeroCount++] = actor.EntityId;
                _aeroEndSec = nowSec + MathF.Max(0.5f, status.RemainingSec);
            }
            else if (status.StatusId == SidReturn && actor.IsLocalPlayer)
            {
                _returnPosXZ = actor.PosXZ;
                _returnEndSec = nowSec + MathF.Max(0.5f, status.RemainingSec);
                _hasReturn = true;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidCrystallizeTimeMaelstrom:
                    for (var i = _hgCount - 1; i >= 0; i--)
                    {
                        if (Vector2.DistanceSquared(_hourglasses[i].PosXZ, caster.PosXZ) <= 1.5f)
                        {
                            var rem = _hgCount - i - 1;
                            if (rem > 0) Array.Copy(_hourglasses, i + 1, _hourglasses, i, rem);
                            _hourglasses[--_hgCount] = default;
                            break;
                        }
                    }
                    break;
                case AidCrystallizeTimeDarkAero:
                    _aeroCount = 0;
                    break;
                case AidTidalLightAoeFirst:
                case AidTidalLightAoeRest:
                    for (var i = _tidalCount - 1; i >= 0; i--)
                    {
                        if (Vector2.DistanceSquared(_tidalLines[i].NextPosXZ, caster.PosXZ) <= 2.0f)
                        {
                            _tidalLines[i].StepsLeft--;
                            if (_tidalLines[i].StepsLeft <= 0)
                            {
                                var rem = _tidalCount - i - 1;
                                if (rem > 0) Array.Copy(_tidalLines, i + 1, _tidalLines, i, rem);
                                _tidalLines[--_tidalCount] = default;
                            }
                            else
                            {
                                _tidalLines[i].NextPosXZ += _tidalLines[i].DirXZ * 10f;
                                _tidalLines[i].NextHitSec = nowSec + 2.1f;
                            }
                            break;
                        }
                    }
                    break;
                case AidCrystallizeTimeHallowedWingsAoe:
                    _ctWingsActive = false;
                    break;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            var nowSec = world.NowSec;
            for (var i = _hgCount - 1; i >= 0; i--)
            {
                if (nowSec > _hourglasses[i].HitAtSec + 0.5f)
                {
                    var rem = _hgCount - i - 1;
                    if (rem > 0) Array.Copy(_hourglasses, i + 1, _hourglasses, i, rem);
                    _hourglasses[--_hgCount] = default;
                }
            }
            for (var i = _tidalCount - 1; i >= 0; i--)
            {
                if (nowSec > _tidalLines[i].NextHitSec + 2.5f)
                {
                    var rem = _tidalCount - i - 1;
                    if (rem > 0) Array.Copy(_tidalLines, i + 1, _tidalLines, i, rem);
                    _tidalLines[--_tidalCount] = default;
                }
            }
            if (_aeroCount > 0 && nowSec > _aeroEndSec + 0.5f) _aeroCount = 0;
            if (_ctWingsActive && nowSec > _ctWingsEndSec + 0.5f) _ctWingsActive = false;
            if (_ctActive && nowSec > _ctEndSec + 2.0f) _ctActive = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var nowSec = world.NowSec;
            var selfId = world.Player.EntityId;

            for (var i = 0; i < _hgCount; i++)
            {
                ref readonly var hg = ref _hourglasses[i];
                if (hg.HitAtSec - nowSec <= 6.0f)
                {
                    sink.SubmitHazard(HazardSpec.Circle(hg.PosXZ, 12f, MathF.Max(nowSec, hg.HitAtSec - 0.5f),
                        hg.HitAtSec, ownerEntityId: hg.EntityId, id: AidCrystallizeTimeMaelstrom + (uint)i, dangerWeight: 4f, actionId: AidCrystallizeTimeMaelstrom));
                }
            }

            for (var i = 0; i < _tidalCount; i++)
            {
                ref readonly var tl = ref _tidalLines[i];
                var activeActionId = tl.StepsLeft == 4 ? AidTidalLightAoeFirst : AidTidalLightAoeRest;
                sink.SubmitHazard(HazardSpec.Rect(tl.NextPosXZ, tl.FacingRad, 10f, 20f,
                    nowSec, tl.NextHitSec, id: activeActionId + (uint)i, dangerWeight: 4f, actionId: activeActionId));
                var futureSteps = Math.Min(2, tl.StepsLeft - 1);
                for (var f = 1; f <= futureSteps; f++)
                {
                    var futStart = tl.NextHitSec + ((f - 1) * 2.1f);
                    var futEnd = tl.NextHitSec + (f * 2.1f);
                    var fut = HazardSpec.Rect(tl.NextPosXZ + (tl.DirXZ * (10f * f)), tl.FacingRad, 10f, 20f,
                        futStart, futEnd, id: AidTidalLightAoeRest + (uint)(i * 2 + f), dangerWeight: 3f, actionId: AidTidalLightAoeRest);
                    sink.SubmitFutureHazard(in fut);
                }
            }

            if (_tidalOffsetSum.LengthSquared() > 1f && _ctActive)
            {
                var safeCorner = ArenaCenterXZ + (_tidalOffsetSum * 0.5f);
                sink.SubmitRadarMarker(new RadarMarkerSpec
                {
                    Id = 0x9D3B00u,
                    Kind = RadarMarkerKind.Landmark,
                    PosXZ = safeCorner,
                    RadiusYalms = 2f,
                    Label = "CT-REWIND",
                    ExpiresAtSec = _ctEndSec
                });
            }

            if (_aeroCount > 0 && _aeroEndSec - nowSec <= 4.0f)
            {
                for (var i = 0; i < _aeroCount; i++)
                {
                    var aid = _aeroHolders[i];
                    if (aid == selfId) continue;
                    if (world.TryFindActor(aid, out var holder) && !holder.IsDead)
                    {
                        sink.SubmitHazard(HazardSpec.Circle(holder.PosXZ, 15f, nowSec, _aeroEndSec,
                            HazardCertainty.AllyOwnedDynamic, aid, AidCrystallizeTimeDarkAero + (uint)i, dangerWeight: 3f, actionId: AidCrystallizeTimeDarkAero));
                    }
                }
            }

            if (_hasReturn && _returnEndSec > nowSec)
            {
                sink.SubmitTemporalAnchor(new TemporalAnchorSpec
                {
                    RuleId = SidReturn,
                    AnchorXZ = _returnPosXZ,
                    ReturnAtSec = _returnEndSec,
                    FreezeBeforeSec = _returnEndSec - 1f,
                    AnchorRadiusYalms = 1.5f
                });
            }

            if (_ctWingsActive)
            {
                // Full-arena directional knockback wave (20y) telegraphed by 40229/40230 and resolved by 40332.
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Knockback,
                    OriginXZ = _ctWingsOriginXZ,
                    DirectionRad = _ctWingsFacingRad,
                    DistanceYalms = 20f,
                    StartSec = nowSec,
                    EndSec = _ctWingsEndSec,
                    IsRadial = false,
                    ImmuneCanNegate = false,
                    TargetPartyMask = PartyBitMask.All8
                });
            }

            if (_ctActive)
            {
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var a = ref world.Actors[i];
                    if (a.DataId == OidDrachenWanderer && !a.IsDead)
                    {
                        sink.SubmitRadarMarker(new RadarMarkerSpec
                        {
                            Id = 0x45AC00u ^ unchecked((uint)a.EntityId),
                            Kind = RadarMarkerKind.CircleRing,
                            PosXZ = a.PosXZ,
                            RadiusYalms = 3f,
                            Label = "HEAD",
                            ExpiresAtSec = nowSec + 1.5f
                        });
                    }
                    else if (a.DataId == OidDragonPuddle && a.EventState != 7)
                    {
                        sink.SubmitRadarMarker(new RadarMarkerSpec
                        {
                            Id = 0x1EBD41u ^ unchecked((uint)a.EntityId),
                            Kind = RadarMarkerKind.CircleRing,
                            PosXZ = a.PosXZ,
                            RadiusYalms = 1.5f,
                            Label = "CLEANSE",
                            ExpiresAtSec = nowSec + 1.5f
                        });
                    }
                }
            }
        }
    }

    // =========================================================================
    // 15. P5 Fulgent Blade, Akh Morn, Paradise Regained, Polarizing Strikes
    // =========================================================================
    private sealed class FruP5Component : EncounterComponent
    {
        private struct ExaLine
        {
            public Vector2 NextPosXZ;
            public Vector2 DirXZ;
            public float FacingRad;
            public float NextHitSec;
            public int StepsLeft;
        }

        private struct TowerEntry
        {
            public Vector2 PosXZ;
            public float ResolveSec;
        }

        private struct AfterglowRect
        {
            public Vector2 OriginXZ;
            public float FacingRad;
            public float EndSec;
        }

        private readonly ExaLine[] _exaLines = new ExaLine[8];
        private int _exaCount;

        private bool _akhMornActive;
        private ulong _akhMornSourceId;
        private float _akhMornEndSec;

        private readonly TowerEntry[] _prTowers = new TowerEntry[4];
        private int _prTowerCount;
        private bool _wingsActive;
        private ulong _wingsSourceId;
        private bool _wingsLightFirst;
        private int _wingsHits;
        private float _wingsEndSec;

        private bool _polarActive;
        private ulong _polarSourceId;
        private float _polarEndSec;
        private readonly AfterglowRect[] _afterglows = new AfterglowRect[4];
        private int _afterglowCount;
        private PartyBitMask _lightVuln;
        private PartyBitMask _darkVuln;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public FruP5Component(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_exaLines, 0, _exaLines.Length);
            _exaCount = 0;
            _akhMornActive = false;
            Array.Clear(_prTowers, 0, _prTowers.Length);
            _prTowerCount = 0;
            _wingsActive = false;
            _wingsHits = 0;
            _polarActive = false;
            Array.Clear(_afterglows, 0, _afterglows.Length);
            _afterglowCount = 0;
            _lightVuln = PartyBitMask.Empty;
            _darkVuln = PartyBitMask.Empty;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidPathOfLightFirst);
            sink.RegisterOwnedActionId(AidPathOfLightRest);
            sink.RegisterOwnedActionId(AidPathOfDarknessFirst);
            sink.RegisterOwnedActionId(AidPathOfDarknessRest);
            sink.RegisterOwnedActionId(AidAkhMornPandora);
            sink.RegisterOwnedActionId(AidAkhMornPandoraAoe1);
            sink.RegisterOwnedActionId(AidAkhMornPandoraAoe2);
            sink.RegisterOwnedActionId(AidParadiseRegained);
            sink.RegisterOwnedActionId(AidWingsDarkAndLightDL);
            sink.RegisterOwnedActionId(AidWingsDarkAndLightLD);
            sink.RegisterOwnedActionId(AidWingsDarkAndLightExplosion);
            sink.RegisterOwnedActionId(AidWingsDarkAndLightCleaveLight);
            sink.RegisterOwnedActionId(AidWingsDarkAndLightCleaveDark);
            sink.RegisterOwnedActionId(AidWingsDarkAndLightTetherLight);
            sink.RegisterOwnedActionId(AidWingsDarkAndLightTetherDark);
            sink.RegisterOwnedActionId(AidPolarizingStrikes);
            sink.RegisterOwnedActionId(AidPolarizingPaths);
            sink.RegisterOwnedActionId(AidCruelPathOfLightBait);
            sink.RegisterOwnedActionId(AidCruelPathOfDarknessBait);
            sink.RegisterOwnedActionId(AidCruelPathOfLightAoe);
            sink.RegisterOwnedActionId(AidCruelPathOfDarknessAoe);
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            if (mapEffect.Index is >= 51 and <= 53 && mapEffect.State == 0x00020001u && _prTowerCount < _prTowers.Length)
            {
                var rad = mapEffect.Index switch
                {
                    51 => -120f * DegToRad,
                    52 => 120f * DegToRad,
                    _ => 0f
                };
                _prTowers[_prTowerCount++] = new TowerEntry
                {
                    PosXZ = ArenaCenterXZ + (MechanicsMath.DirectionFromFacing(rad) * 7f),
                    ResolveSec = mapEffect.ObservedAtSec + 9.5f
                };
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6f;
            switch (cast.ActionId)
            {
                case AidFulgentBlade:
                    _exaCount = 0;
                    break;
                case AidPathOfLightFirst:
                case AidPathOfDarknessFirst:
                    if (_exaCount < _exaLines.Length)
                    {
                        var dir = MechanicsMath.DirectionFromFacing(cast.RotationRad);
                        _exaLines[_exaCount++] = new ExaLine
                        {
                            NextPosXZ = caster.PosXZ,
                            DirXZ = dir,
                            FacingRad = cast.RotationRad,
                            NextHitSec = endSec,
                            StepsLeft = 7
                        };
                    }
                    break;
                case AidAkhMornPandora:
                    _akhMornActive = true;
                    _akhMornSourceId = caster.EntityId;
                    _akhMornEndSec = endSec + 0.1f;
                    break;
                case AidParadiseRegained:
                    _prTowerCount = 0;
                    break;
                case AidWingsDarkAndLightDL:
                    _wingsActive = true;
                    _wingsSourceId = caster.EntityId;
                    _wingsLightFirst = false;
                    _wingsHits = 0;
                    _wingsEndSec = endSec + 0.3f;
                    break;
                case AidWingsDarkAndLightLD:
                    _wingsActive = true;
                    _wingsSourceId = caster.EntityId;
                    _wingsLightFirst = true;
                    _wingsHits = 0;
                    _wingsEndSec = endSec + 0.3f;
                    break;
                case AidPolarizingStrikes:
                    _polarActive = true;
                    _polarSourceId = caster.EntityId;
                    _polarEndSec = endSec + 1.0f;
                    _afterglowCount = 0;
                    _lightVuln = PartyBitMask.Empty;
                    _darkVuln = PartyBitMask.Empty;
                    break;
                case AidPolarizingPaths:
                    _polarActive = true;
                    _polarSourceId = caster.EntityId;
                    _polarEndSec = endSec + 1.0f;
                    break;
            }
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if ((uint)actor.PartySlot >= 8u) return;
            if (status.StatusId == SidLightResistanceDown)
                _lightVuln = _lightVuln.With(actor.PartySlot);
            else if (status.StatusId == SidDarkResistanceDown)
                _darkVuln = _darkVuln.With(actor.PartySlot);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidPathOfLightFirst:
                case AidPathOfLightRest:
                case AidPathOfDarknessFirst:
                case AidPathOfDarknessRest:
                    for (var i = _exaCount - 1; i >= 0; i--)
                    {
                        if (Vector2.DistanceSquared(_exaLines[i].NextPosXZ, caster.PosXZ) <= 2.25f)
                        {
                            _exaLines[i].StepsLeft--;
                            if (_exaLines[i].StepsLeft <= 0)
                            {
                                RemoveExa(i);
                            }
                            else
                            {
                                _exaLines[i].NextPosXZ += _exaLines[i].DirXZ * 5f;
                                _exaLines[i].NextHitSec = nowSec + 2.0f;
                            }
                            break;
                        }
                    }
                    break;
                case AidAkhMornPandoraAoe1:
                case AidAkhMornPandoraAoe2:
                    _akhMornActive = false;
                    break;
                case AidWingsDarkAndLightExplosion:
                    if (_prTowerCount > 0)
                    {
                        var rem = _prTowerCount - 1;
                        if (rem > 0) Array.Copy(_prTowers, 1, _prTowers, 0, rem);
                        _prTowers[--_prTowerCount] = default;
                    }
                    break;
                case AidWingsDarkAndLightCleaveLight:
                case AidWingsDarkAndLightCleaveDark:
                    _wingsHits++;
                    _wingsEndSec = nowSec + 3.7f;
                    if (_wingsHits >= 2) _wingsActive = false;
                    break;
                case AidCruelPathOfLightBait:
                case AidCruelPathOfDarknessBait:
                    if (_afterglowCount < _afterglows.Length)
                    {
                        _afterglows[_afterglowCount++] = new AfterglowRect
                        {
                            OriginXZ = caster.PosXZ,
                            FacingRad = cast.RotationRad,
                            EndSec = nowSec + 2.0f
                        };
                    }
                    break;
                case AidCruelPathOfLightAoe:
                case AidCruelPathOfDarknessAoe:
                    _afterglowCount = 0;
                    break;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            var nowSec = world.NowSec;
            for (var i = _exaCount - 1; i >= 0; i--)
            {
                if (nowSec > _exaLines[i].NextHitSec + 2.5f) RemoveExa(i);
            }
            for (var i = _prTowerCount - 1; i >= 0; i--)
            {
                if (nowSec > _prTowers[i].ResolveSec + 0.5f)
                {
                    var rem = _prTowerCount - i - 1;
                    if (rem > 0) Array.Copy(_prTowers, i + 1, _prTowers, i, rem);
                    _prTowers[--_prTowerCount] = default;
                }
            }
            for (var i = _afterglowCount - 1; i >= 0; i--)
            {
                if (nowSec > _afterglows[i].EndSec + 0.3f)
                {
                    var rem = _afterglowCount - i - 1;
                    if (rem > 0) Array.Copy(_afterglows, i + 1, _afterglows, i, rem);
                    _afterglows[--_afterglowCount] = default;
                }
            }
            if (_akhMornActive && nowSec > _akhMornEndSec + 0.5f) _akhMornActive = false;
            if (_wingsActive && nowSec > _wingsEndSec + 0.5f) _wingsActive = false;
            if (_polarActive && nowSec > _polarEndSec + 3.0f) _polarActive = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var nowSec = world.NowSec;

            // Fulgent Blade exalines (5y length x 40y half-width rect).
            for (var i = 0; i < _exaCount; i++)
            {
                ref readonly var ex = ref _exaLines[i];
                sink.SubmitHazard(HazardSpec.Rect(ex.NextPosXZ, ex.FacingRad, 5f, 40f,
                    MathF.Max(nowSec, ex.NextHitSec - 0.35f), ex.NextHitSec,
                    id: AidPathOfLightFirst + (uint)i, dangerWeight: 4f, actionId: AidPathOfLightFirst));
                if (ex.StepsLeft > 1)
                {
                    var nextHit = ex.NextHitSec + 2.0f;
                    var fut = HazardSpec.Rect(ex.NextPosXZ + (ex.DirXZ * 5f), ex.FacingRad, 5f, 40f,
                        MathF.Max(nowSec, nextHit - 0.35f), nextHit,
                        id: AidPathOfLightRest + (uint)i, dangerWeight: 3f, actionId: AidPathOfLightRest);
                    sink.SubmitFutureHazard(in fut);
                }
            }

            // Akh Morn Pandora left/right 4-man stack.
            if (_akhMornActive && world.TryFindActor(_akhMornSourceId, out var amSrc))
            {
                var isG2 = IsGroup2Position(world.Player.PartyPosition, world.PlayerSlot);
                var rad = amSrc.FacingRad + ((isG2 ? 45f : -45f) * DegToRad);
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = amSrc.PosXZ + (MechanicsMath.DirectionFromFacing(rad) * 7f),
                    RadiusYalms = 2f,
                    TargetPartyMask = PartyBitMask.FromSlot(world.PlayerSlot),
                    Weight = 7f,
                    StartSec = nowSec,
                    EndSec = _akhMornEndSec,
                    IsMandatory = true
                });
            }

            // Paradise Regained towers (r=3, 2 non-tanks each).
            if (_prTowerCount > 0)
            {
                var tankMask = PartyBitMask.Empty;
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    if ((uint)world.Actors[i].PartySlot < 8u && world.Actors[i].Role == JobRole.Tank)
                        tankMask = tankMask.With(world.Actors[i].PartySlot);
                }

                ref readonly var nextTower = ref _prTowers[0];
                if (world.Player.Role != JobRole.Tank)
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.SoakDisk,
                        TargetXZ = nextTower.PosXZ,
                        RadiusYalms = 3f,
                        TargetPartyMask = PartyBitMask.All8 & ~tankMask,
                        Weight = 6f,
                        StartSec = nowSec,
                        EndSec = nextTower.ResolveSec,
                        IsMandatory = false
                    });
                }
                for (var i = 0; i < _prTowerCount; i++)
                {
                    sink.SubmitRadarMarker(new RadarMarkerSpec
                    {
                        Id = 0x9D8000u + (uint)i,
                        Kind = RadarMarkerKind.CircleRing,
                        PosXZ = _prTowers[i].PosXZ,
                        RadiusYalms = 3f,
                        Label = "PR-TWR",
                        ExpiresAtSec = _prTowers[i].ResolveSec
                    });
                }
            }

            // Wings Dark and Light alternating 100y +/-120 deg cleave + tank tether bait (4y circle).
            if (_wingsActive && world.TryFindActor(_wingsSourceId, out var wSrc))
            {
                var isLight = _wingsHits == 0 ? _wingsLightFirst : !_wingsLightFirst;
                var dirOff = (isLight ? 60f : -60f) * DegToRad;
                var facing = MechanicsMath.NormalizeSignedAngle(wSrc.FacingRad + dirOff);
                if (world.Player.Role != JobRole.Tank)
                {
                    sink.SubmitHazard(HazardSpec.Cone(wSrc.PosXZ, facing, 100f, 120f * DegToRad,
                        nowSec, _wingsEndSec, ownerEntityId: _wingsSourceId,
                        id: isLight ? AidWingsDarkAndLightCleaveLight : AidWingsDarkAndLightCleaveDark, dangerWeight: 5f, actionId: isLight ? AidWingsDarkAndLightCleaveLight : AidWingsDarkAndLightCleaveDark));
                }
                else
                {
                    sink.SubmitCombatHint(new CombatHintSpec
                    {
                        Kind = CombatHintKind.TankSwap,
                        SourceEntityId = _wingsSourceId,
                        ActionOrStatusId = isLight ? AidWingsDarkAndLightCleaveLight : AidWingsDarkAndLightCleaveDark,
                        TriggerAtSec = _wingsEndSec,
                        Severity = 5,
                        HintCode = isLight ? "fru_pr_cleave_light" : "fru_pr_cleave_dark"
                    });
                }

                // Tank tether bait: farthest player for light cleave, closest for dark cleave (4y circle).
                var tetherTargetIdx = -1;
                var bestTetherDistSq = isLight ? -1f : float.MaxValue;
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var a = ref world.Actors[i];
                    if ((uint)a.PartySlot >= 8u || a.IsDead) continue;
                    var dSq = Vector2.DistanceSquared(a.PosXZ, wSrc.PosXZ);
                    if (isLight ? dSq > bestTetherDistSq : dSq < bestTetherDistSq)
                    {
                        bestTetherDistSq = dSq;
                        tetherTargetIdx = i;
                    }
                }
                if (tetherTargetIdx >= 0 && world.Actors[tetherTargetIdx].EntityId != world.Player.EntityId)
                {
                    ref readonly var tActor = ref world.Actors[tetherTargetIdx];
                    sink.SubmitHazard(HazardSpec.Circle(tActor.PosXZ, 4f, nowSec, _wingsEndSec + 0.7f,
                        HazardCertainty.AllyOwnedDynamic, tActor.EntityId,
                        isLight ? 39879u : 39880u, dangerWeight: 4f, actionId: isLight ? AidWingsDarkAndLightTetherLight : AidWingsDarkAndLightTetherDark));
                }
            }

            // Polarizing Strikes afterglows (100y x 3y half-width rect).
            for (var i = 0; i < _afterglowCount; i++)
            {
                ref readonly var ag = ref _afterglows[i];
                sink.SubmitHazard(HazardSpec.Rect(ag.OriginXZ, ag.FacingRad, 100f, 3f,
                    nowSec, ag.EndSec, id: AidCruelPathOfLightBait + (uint)i, dangerWeight: 5f, actionId: AidCruelPathOfLightBait));
            }

            if (_polarActive && _afterglowCount == 0 && world.TryFindActor(_polarSourceId, out var pSrc))
            {
                var selfSlot = world.PlayerSlot;
                var hasLightVuln = selfSlot >= 0 && _lightVuln.Has(selfSlot);
                var hasDarkVuln = selfSlot >= 0 && _darkVuln.Has(selfSlot);
                var goLeft = hasDarkVuln || (!hasLightVuln && !IsGroup2Position(world.Player.PartyPosition, selfSlot));
                var rad = pSrc.FacingRad + ((goLeft ? 135f : -135f) * DegToRad);
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = pSrc.PosXZ + (MechanicsMath.DirectionFromFacing(rad) * 7f),
                    RadiusYalms = 2f,
                    TargetPartyMask = PartyBitMask.FromSlot(selfSlot),
                    Weight = 6f,
                    StartSec = nowSec,
                    EndSec = _polarEndSec,
                    IsMandatory = false
                });
            }
        }

        private void RemoveExa(int idx)
        {
            var rem = _exaCount - idx - 1;
            if (rem > 0) Array.Copy(_exaLines, idx + 1, _exaLines, idx, rem);
            _exaLines[--_exaCount] = default;
        }
    }
}

/// <summary>Stateless ECS rule transformer enforcing FRU Ice Veil cutout cleanup.</summary>
public sealed class FruArenaRuleTransformer : IDutyRuleTransformer
{
    public void Transform(ReadOnlySpan<MechEvent> events, MechWorld world, DutyEcsBlueprint blueprint)
    {
        for (var i = 0; i < events.Length; i++)
        {
            ref readonly var ev = ref events[i];
            if (ev.Kind == MechEventKind.MapEffect && ev.Id == 0x18u && ev.AuxParam == 0x00080004u)
            {
                var idx = world.ArenaModifiers.FindByModifierId(FruEncounterScript.ModIdIceVeilHole);
                if (idx >= 0)
                    world.MarkDestroyBySlot(world.ArenaModifiers.DenseToSlot[idx]);
            }
        }
    }
}
