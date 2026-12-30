using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.A6nblaster;

/// <summary>
/// Encounter script for Alexander - The Cuff of the Son (Normal), duty 'a6nblaster' (Territory 521, CFC 137).
/// Four sequential mini-boss stages: Blaster (0x15CB), Brawler (0x15CE), Swindler (0x15CF), Vortexer (0x15D0).
/// Verified against FFLogs Zone 9 (enc 5003/5004/5005/23, diff=100), Lumina Excel, and T521 planmap.lgb.
/// Strictly excludes A6S Zone 10 IDs (5617-5642, OIDs 0x1511-0x1524).
/// </summary>
public sealed class A6nblasterEncounterScript : MultiBossEncounterScript
{
    public const string Key = "a6nblaster";
    public const uint MapTerritoryId = 521u;

    private const uint OidBlaster = 0x15CBu;
    private const uint OidSteamBomb = 5581u;
    private const uint OidBrawler = 0x15CEu;
    private const uint OidSwindler = 0x15CFu;
    private const uint OidVortexer = 0x15D0u;
    private const uint OidIceBlock = 0x15D1u;

    private const uint AidMinefield = 5901u;
    private const uint AidMirageSystem = 5906u;
    private const uint AidSupercharge = 5907u;
    private const uint AidSingleBuster = 5911u;
    private const uint AidEnumeration = 5918u;
    private const uint AidBioArithmeticks = 5919u;
    private const uint AidUltraFlash = 5922u;
    private const uint AidCrashingWave = 5924u;
    private const uint AidEarthMissile = 5926u;
    private const uint AidIceMissile = 5927u;
    private const uint AidSuperCyclone = 5928u;

    private const uint IconMirage = 8u;
    private const uint IconHeight = 37u;
    private const uint IconEnumerationAlt = 64u;
    private const uint IconEnumeration = 66u;
    private const uint IconIceMissile = 67u;
    private const uint IconCrashingWave = 68u;

    private const uint EobjIcePuddle = 2004365u;
    private const uint EobjSludgePuddle = 2004364u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public A6nblasterEncounterScript()
    {
        RegisterBoss(new A6NBlasterModule(), [OidBlaster]);
        RegisterBoss(new A6NBrawlerModule(), [OidBrawler]);
        RegisterBoss(new A6NSwindlerModule(), [OidSwindler]);
        RegisterBoss(new A6NVortexerModule(), [OidVortexer]);
    }

    private sealed class A6NBlasterModule : EcsEncounterModule
    {
        // Matches planmap.lgb MapRange 6236500 (c=(0,-119.63), hl=19.55).
        private static readonly ArenaBoundsSpec BlasterArena =
            ArenaBoundsSpec.Circle(new Vector2(0f, -120f), 19.5f);

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A6NBlasterModule()
            : base(BlasterArena)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            b.BaseArena(BlasterArena);
            b.Oid(OidBlaster, 10, isBoss: true);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // Supercharge (Blaster Mirage 0x15CC): ct=4, ER=70 (+2.3y hitbox = 72.3f), halfWidth=2.5f, castSec=5.0.
            ActivatePersistentComponent(new SimpleAoeComponent(
                this,
                AidSupercharge,
                HazardShape.Rect,
                72.3f,
                2.5f,
                originSource: AoeOriginSource.SourceActor,
                defaultDurationSec: 5.0f));

            // Minefield (helper 0x15D3): ct=2, ER=5, targetArea=true, castSec=3.0.
            ActivatePersistentComponent(new SimpleAoeComponent(
                this,
                AidMinefield,
                HazardShape.Circle,
                5f,
                originSource: AoeOriginSource.CastLocation,
                defaultDurationSec: 3.0f));

            // HM 8 -> Mirage System 5906: verified +5.13s in xVWj4t97Z1KLYh63#2.
            ActivatePersistentComponent(new SpreadFromIconComponent(
                this,
                IconMirage,
                5f,
                durationSec: 5.1f,
                clearActionId: AidMirageSystem));

            ActivatePersistentComponent(new VoidzoneComponent(this, 5f, entityDataId: OidSteamBomb, dropActionId: 0u));
        }
    }

    private sealed class A6NBrawlerModule : EcsEncounterModule
    {
        // Matches planmap.lgb MapRange 6236501 (c=(0,-183.8), hl=19.5).
        private static readonly ArenaBoundsSpec BrawlerArena =
            ArenaBoundsSpec.Circle(new Vector2(0f, -184f), 19.5f);

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A6NBrawlerModule()
            : base(BrawlerArena)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            b.BaseArena(BrawlerArena);
            b.Oid(OidBrawler, 10, isBoss: true);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // Single Buster (5911): ct=4, ER=70, xAxis=8 (halfWidth=4f), castSec=0, omen=0 (instant frontal line cleave).
            ActivatePersistentComponent(new CleaveComponent(
                this,
                AidSingleBuster,
                HazardShape.Rect,
                70f,
                4f,
                activeOnlyDuringCast: false,
                enemyOids: [OidBrawler],
                originAtTarget: false));
        }
    }

    private sealed class A6NSwindlerModule : EcsEncounterModule
    {
        // Matches planmap.lgb MapRange 6236504 (c=(0,-247.9), hl=20.05) and FFLogs Z down to -267.38.
        private static readonly ArenaBoundsSpec SwindlerArena =
            ArenaBoundsSpec.Rect(new Vector2(0f, -248f), 19.5f, 19.5f);

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A6NSwindlerModule()
            : base(SwindlerArena)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            b.BaseArena(SwindlerArena);
            b.Oid(OidSwindler, 10, isBoss: true);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // Suppress generic 5y spread circles for HM 37 (Height indicator on all 7-8 players at 5916 begincast).
            ActivatePersistentComponent(new SwindlerHeightMarkerComponent(this));

            // Enumeration (5918): verified HM 64 (2x) and HM 66 (6x) across 8 fights, both +5.1s to 5918.
            ActivatePersistentComponent(new StackWithIconComponent(this, IconEnumerationAlt, AidEnumeration, 5f, durationSec: 5.1f));
            ActivatePersistentComponent(new StackWithIconComponent(this, IconEnumeration, AidEnumeration, 5f, durationSec: 5.1f));

            ActivatePersistentComponent(new CombatHintsComponent(
                this,
                [
                    new CombatHintRule
                    {
                        Kind = CombatHintKind.Raidwide,
                        ActionId = AidBioArithmeticks,
                        Severity = 3,
                        HintCode = "bio_arithmeticks"
                    }
                ]));
        }
    }

    private sealed class SwindlerHeightMarkerComponent : EncounterComponent
    {
        public SwindlerHeightMarkerComponent(EncounterModule module)
            : base(module)
        {
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            // Own HM 37 so AutoHazardSensor does not emit spurious 5y spread circles on every player during Height.
            sink.RegisterOwnedHeadmarkerId(IconHeight);
        }
    }

    private sealed class A6NVortexerModule : EcsEncounterModule
    {
        // Matches planmap.lgb MapRange 6236506 (c=(0,-312.14), hl=24.55) and FFLogs X[-22.84,23.67].
        private static readonly ArenaBoundsSpec VortexerArena =
            ArenaBoundsSpec.Circle(new Vector2(0f, -312f), 24f);

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A6NVortexerModule()
            : base(VortexerArena)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            b.BaseArena(VortexerArena);
            b.Oid(OidVortexer, 10, isBoss: true);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // Earth Missile: ct=2, ER=5, targetArea=true, castSec=3.0 (FFLogs dur=2700ms).
            ActivatePersistentComponent(new SimpleAoeComponent(
                this,
                AidEarthMissile,
                HazardShape.Circle,
                5f,
                originSource: AoeOriginSource.CastLocation,
                defaultDurationSec: 3.0f));

            ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: EobjIcePuddle, dropActionId: 0u));
            ActivatePersistentComponent(new VoidzoneComponent(this, 5f, entityDataId: EobjSludgePuddle, dropActionId: 0u));
            ActivatePersistentComponent(new LineOfSightAoeComponent(this, AidUltraFlash, 80f, [OidIceBlock], mode: LineOfSightMode.Radial));
            ActivatePersistentComponent(new SpreadFromIconComponent(this, IconIceMissile, 6f, durationSec: 5.3f, clearActionId: AidIceMissile));
            ActivatePersistentComponent(new StackWithIconComponent(this, IconCrashingWave, AidCrashingWave, 8f, durationSec: 21.1f));
            ActivatePersistentComponent(new KnockbackComponent(this, AidSuperCyclone, 20f, isRadial: true, ignoreImmunity: false, isDrawIn: false, stopAtWall: true));
            ActivatePersistentComponent(new CombatHintsComponent(
                this,
                [
                    new CombatHintRule
                    {
                        Kind = CombatHintKind.Raidwide,
                        ActionId = AidSuperCyclone,
                        Severity = 3,
                        HintCode = "super_cyclone"
                    }
                ]));
        }
    }
}
