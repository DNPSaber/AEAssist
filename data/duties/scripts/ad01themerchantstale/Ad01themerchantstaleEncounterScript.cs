using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Ad01themerchantstale;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 1084 for duty 'ad01themerchantstale' (Territory 1316).
/// </summary>
public sealed class Ad01themerchantstaleEncounterScript : MultiBossEncounterScript
{
    public const string Key = "ad01themerchantstale";
    public const uint MapTerritoryId = 1316u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public Ad01themerchantstaleEncounterScript()
    {
        RegisterBoss(new PariOfPlentyModule(), [0x4A6Du]);
        RegisterBoss(new Ad012DaryaTheSeamaidModule(), [0x4A94u]);
        RegisterBoss(new Ad013LoneSwordmasterModule(), [0x4B17u]);
    }

    private sealed class PariOfPlentyModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public PariOfPlentyModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-760f, -805f), 20f, 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Dawntrail/Advanced/Ad01TheMerchantsTale/Ad011PariofPlenty/Ad011PariofPlenty.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(-760f, -805f), 20f, 20f));
            b.Oid(0x4A6Du, 10, isBoss: true);
            b.Status(3619u, 200);
            b.Status(4615u, 201);
            b.Status(4616u, 202);
            b.Icon(624u, 300);
            b.Icon(625u, 301);
            b.Icon(644u, 302);
            b.Icon(645u, 303);
            b.SimpleAoe(45526u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(45487u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(45462u, HazardShape.Rect, 40f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(45461u, HazardShape.Rect, 40f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            // Fireflight / Fableflight dash rects (40x4) and WheelOfFireflight half-room cones (40, 180 deg)
            b.SimpleAoe(45426u, HazardShape.Rect, 40f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(45427u, HazardShape.Rect, 40f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(47025u, HazardShape.Rect, 40f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(47026u, HazardShape.Rect, 40f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(46946u, HazardShape.Rect, 40f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(46947u, HazardShape.Rect, 40f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(45447u, HazardShape.Donut, 60f, 7.7f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(45463u, HazardShape.Cone, 40f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(45464u, HazardShape.Cone, 40f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(45465u, HazardShape.Cone, 40f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(45466u, HazardShape.Cone, 40f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            // CarpetRide jump triggers associated with Fireflight 180-deg cones (metadata only)
            b.Action(45425u, 100, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation);
            b.Action(45430u, 101, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation);
            b.Action(45431u, 102, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation);
            b.Action(45432u, 103, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation);
            b.Action(45433u, 104, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation);
            b.Action(46948u, 105, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation);
            b.Action(46949u, 106, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation);
            b.Action(46950u, 107, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation);
            b.Action(46951u, 108, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation);
            b.Action(47020u, 109, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation);
            b.Action(47021u, 110, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation);
            b.Action(47024u, 111, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation);
            b.SimpleAoe(45429u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(45428u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(45499u, HazardShape.Cross, 40f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(47397u, HazardShape.Cross, 40f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(45043u, HazardShape.Cross, 40f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 45490u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 45481u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 45516u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 45520u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x4A6Eu], priority: -1));
            ActivatePersistentComponent(new StackWithIconComponent(this, 318u, 45528u, 6f, durationSec: 3f));
            ActivatePersistentComponent(new VoidzoneComponent(this, 10f, entityDataId: 2015008u, dropActionId: 0u));
            ActivatePersistentComponent(new TetherComponent(this, 45475u, TetherMechanicKind.InterceptTether, distanceYalms: 20f));
            ActivatePersistentComponent(new TetherComponent(this, 84u, TetherMechanicKind.InterceptTether, distanceYalms: 20f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 45518u, 4f));
            ActivatePersistentComponent(new TetherComponent(this, 9u, TetherMechanicKind.Chains, distanceYalms: 20f));
        }
    }

    private sealed class Ad012DaryaTheSeamaidModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Ad012DaryaTheSeamaidModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(375f, 530f), 20f, 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Dawntrail/Advanced/Ad01TheMerchantsTale/Ad012DaryaTheSeamaid/Ad012DaryaTheSeamaid.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(375f, 530f), 20f, 20f));
            b.Oid(0x4A94u, 10, isBoss: true);
            b.SimpleAoe(45835u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(45827u, HazardShape.Cone, 60f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            // Watersong familiar line casts (40x8), Hydrofall (12), SunkenTreasure (18 / 4-20), AquaSpear (8x8), CeaselessCurrent (8x40)
            b.SimpleAoe(45805u, HazardShape.Rect, 40f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(45806u, HazardShape.Rect, 40f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(45807u, HazardShape.Rect, 40f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(45808u, HazardShape.Rect, 40f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(45810u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(45813u, HazardShape.Circle, 18f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(45814u, HazardShape.Donut, 20f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(45818u, HazardShape.Rect, 4f, 4f, 4f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(45824u, HazardShape.Rect, 4f, 20f, 4f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(45825u, HazardShape.Rect, 4f, 20f, 4f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 45773u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 45837u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new ForcedMarchComponent(this, 2161u, backwardStatusId: 2162u, leftStatusId: 2163u, rightStatusId: 2164u, marchDistanceYalms: 4f));
            ActivatePersistentComponent(new StackWithCastComponent(this, 47089u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 45811u, 15f));
            ActivatePersistentComponent(new KnockbackComponent(this, 45820u, 25f, isRadial: false, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new TetherComponent(this, 25u, TetherMechanicKind.StretchTether, distanceYalms: 30f));
            ActivatePersistentComponent(new TetherComponent(this, 376u, TetherMechanicKind.StretchTether, distanceYalms: 25f, durationSec: 30f));
            ActivatePersistentComponent(new TetherComponent(this, 377u, TetherMechanicKind.StretchTether, distanceYalms: 25f, durationSec: 30f));
            ActivatePersistentComponent(new VoidzoneComponent(this, 4f, entityDataId: 0x1EBF1Eu, dropActionId: 45818u));
            ActivatePersistentComponent(new ConcentricAoeComponent(this, [45829u, 45833u], [0f, 10f], [10f, 40f], intervalSec: 3.0f));
            ActivatePersistentComponent(new ConcentricAoeComponent(this, [45832u, 45830u], [10f, 0f], [40f, 10f], intervalSec: 3.0f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 45816u, 15f));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 70f, 3f, actionId: 45836u, iconId: 471u, tetherId: 0u, isTankBuster: false));
        }
    }

    private sealed class Ad013LoneSwordmasterModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Ad013LoneSwordmasterModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(170f, -815f), 20f, 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Dawntrail/Advanced/Ad01TheMerchantsTale/Ad013LoneSwordmaster/Ad013LoneSwordmaster.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(170f, -815f), 20f, 20f));
            b.Oid(0x4B17u, 10, isBoss: true);
            // Malefic directional statuses (E, W, EW, S, SE, SW, SEW, N, NE, NW, NEW, NS, NSE, NSW, NSEW)
            b.Status(4773u, 200);
            b.Status(4774u, 201);
            b.Status(4775u, 202);
            b.Status(4776u, 203);
            b.Status(4777u, 204);
            b.Status(4778u, 205);
            b.Status(4779u, 206);
            b.Status(4780u, 207);
            b.Status(4781u, 208);
            b.Status(4782u, 209);
            b.Status(4783u, 210);
            b.Status(4784u, 211);
            b.Status(4785u, 212);
            b.Status(4786u, 213);
            b.Status(4787u, 214);
            b.Icon(648u, 300, radiusYalms: 5f, durationSec: 7f);
            b.Action(46653u, 100);
            b.Action(46658u, 101, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation);
            b.Action(46659u, 102, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation);
            b.Action(46660u, 103, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation);
            b.Action(46661u, 104, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation);
            b.SimpleAoe(46656u, HazardShape.Rect, 40f, 2f, 0f, AoeOriginSource.SourceActor, isCharge: true);
            b.SimpleAoe(46683u, HazardShape.Rect, 40f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(47762u, HazardShape.Rect, 40f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(46676u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(46673u, HazardShape.Cone, 40f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(46671u, HazardShape.Cross, 40f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(46747u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(46667u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(46669u, HazardShape.Cross, 40f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(46655u, HazardShape.Cone, 40f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(46680u, HazardShape.Rect, 80f, 40f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 46646u, statusId: 0u, severity: 4, hintCode: "tankbuster");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 48136u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 46681u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new TetherComponent(this, 20u, TetherMechanicKind.StretchTether, distanceYalms: 30f));
            ActivatePersistentComponent(new TetherComponent(this, 163u, TetherMechanicKind.Chains, distanceYalms: 20f, durationSec: 30f));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 40f, 2f, actionId: 46656u, iconId: 0u, tetherId: 371u, isTankBuster: false));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 8f, 0f, actionId: 46678u, iconId: 499u, tetherId: 0u, isTankBuster: false));
            ActivatePersistentComponent(new ConcentricAoeComponent(this, [46662u, 46665u], [0f, 8f], [8f, 60f], intervalSec: 2.0f));
            ActivatePersistentComponent(new ConcentricAoeComponent(this, [46663u, 46664u], [8f, 0f], [60f, 8f], intervalSec: 2.0f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 47562u, 5f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 47563u, 5f));
            ActivatePersistentComponent(new StackWithCastComponent(this, 47564u, 5f, isDonutStack: false, donutInnerRadiusYalms: 0f));
            ActivatePersistentComponent(new StackWithCastComponent(this, 47565u, 5f, isDonutStack: false, donutInnerRadiusYalms: 0f));
            ActivatePersistentComponent(new VoidzoneComponent(this, 8f, entityDataId: 2015091u, dropActionId: 0u));
        }
    }
}
