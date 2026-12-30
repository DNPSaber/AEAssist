using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D27sastashahard;

/// <summary>
/// Encounter script for 'd27sastashahard' (Sastasha Hard, Territory 387, CFC 28).
/// Strictly isolated from normal Sastasha (d01sastasha, Territory 1036, CFC 4).
/// </summary>
public sealed class D27sastashahardEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d27sastashahard";
    public const uint MapTerritoryId = 387u;

    // Boss & add DataIds (BMR D27SastashaHard, CFC 28).
    public const uint OidKarlabos = 0xCBAu;
    public const uint OidKarlabosTail = 0xD08u;

    public const uint OidCaptainMadison = 0xCBBu;
    public const uint OidCaptainsGuard = 0xCBCu;
    public const uint OidCaptainsBoy = 0xCBDu;
    public const uint OidCaptainsLeech = 0xCBEu;
    public const uint OidCaptainsSlave = 0xCBFu;

    public const uint OidKraken = 0xCC0u;
    public const uint OidTentacle = 0xCC1u;
    public const uint OidKrakensArm = 0xCC2u;

    // Boss 1 (Karlabos) ActionIds & StatusIds.
    public const uint AidMarkOfDeath = 3055u;
    public const uint AidTailScrew = 3060u;
    public const uint SidSlime = 569u;

    // Boss 2 (Captain Madison) ActionIds.
    public const uint AidWater = 971u;
    public const uint AidBloodstain = 1099u;
    public const uint AidRive = 1299u;
    public const uint AidHornswaggle = 3062u;
    public const uint AidKeelhaul = 3064u;

    // Boss 3 (Kraken) ActionIds.
    public const uint AidInkJet = 3069u;
    public const uint AidInkBlot = 3070u;
    public const uint AidWallop = 3076u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D27sastashahardEncounterScript()
    {
        RegisterBoss(new D271KarlabosModule(), [OidKarlabos]);
        RegisterBoss(new D272CaptainMadisonModule(), [OidCaptainMadison]);
        RegisterBoss(new D273KrakenModule(), [OidKraken]);
    }

    private sealed class D271KarlabosModule : EncounterModule
    {
        public D271KarlabosModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(166f, -85f), 21f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // Source: RealmReborn/Dungeon/D27SastashaHard/D271Karlabos.cs cross-checked with CN Lumina and planmap.lgb MR 5018506.
            // Note: Tail Screw (3060, 3.0s cast) is stun-vulnerable rather than interruptible; mapped to Interrupt hint kind.
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = AidMarkOfDeath, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
                new CombatHintRule { Kind = CombatHintKind.Interrupt, ActionId = AidTailScrew, StatusId = 0u, Severity = 4, HintCode = "interrupt" },
                new CombatHintRule { Kind = CombatHintKind.Cleanse, ActionId = 0u, StatusId = SidSlime, Severity = 4, HintCode = "cleanse" }
            ]));
        }
    }

    private sealed class D272CaptainMadisonModule : EncounterModule
    {
        public D272CaptainMadisonModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-103f, 136f), 18f, 20f, 0f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // Source: RealmReborn/Dungeon/D27SastashaHard/D272CaptainMadison.cs cross-checked with CN Lumina and planmap.lgb MR 4768073.
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidBloodstain, HazardShape.Circle, 5f, originSource: AoeOriginSource.CastLocation, defaultDurationSec: 2.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidRive, HazardShape.Rect, 30.5f, 1f, originSource: AoeOriginSource.SourceActor, defaultDurationSec: 2.5f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = AidWater, StatusId = 0u, Severity = 4, HintCode = "tankbuster" }
            ]));
            ActivatePersistentComponent(new CleaveComponent(this, AidKeelhaul, HazardShape.Cone, 14f, 1.047f, activeOnlyDuringCast: false, enemyOids: [OidCaptainMadison], originAtTarget: false));
            ActivatePersistentComponent(new CleaveComponent(this, AidHornswaggle, HazardShape.Cone, 7f, 0.785f, activeOnlyDuringCast: false, enemyOids: [OidCaptainMadison], originAtTarget: false));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [OidCaptainsGuard, OidCaptainsBoy, OidCaptainsLeech, OidCaptainsSlave], priority: 10));
        }
    }

    private sealed class D273KrakenModule : EncounterModule
    {
        private static readonly Vector2[] OuterVertices =
        [
            new(-325.5f, 279f), new(-321f, 279f), new(-318.5f, 280f), new(-317f, 279f), new(-314f, 279f),
            new(-312f, 280.5f), new(-305.5f, 280.5f), new(-303.5f, 279f), new(-297f, 279f), new(-291.5f, 285f),
            new(-291.5f, 307f), new(-294.5f, 308f), new(-298f, 312f), new(-298f, 317f), new(-295.5f, 320.5f),
            new(-293f, 322f), new(-291f, 322f), new(-291f, 344f), new(-299f, 344f), new(-303f, 341.5f),
            new(-306.5f, 342f), new(-309.5f, 344f), new(-327.5f, 343.5f), new(-328f, 341f), new(-333f, 337f),
            new(-338.5f, 338f), new(-340f, 335.5f), new(-345f, 336f), new(-346f, 337f), new(-350.5f, 335.5f),
            new(-350.5f, 334f), new(-348f, 334f), new(-345f, 332.5f), new(-336f, 332.5f), new(-331.5f, 330f),
            new(-328.5f, 327f), new(-327f, 320f), new(-328.5f, 310.5f), new(-330.5f, 307.5f), new(-336f, 304f),
            new(-347f, 303.5f), new(-349.5f, 304f), new(-352f, 304f), new(-352.5f, 302f), new(-351.5f, 299.5f),
            new(-346.5f, 299.8f), new(-342f, 299.6f), new(-332.5f, 299.5f), new(-330.5f, 299f), new(-327.5f, 294.5f),
            new(-329f, 286.5f), new(-328f, 285.5f), new(-328.5f, 283.5f)
        ];

        // 20-vertex central pillar cutout at (-311.5, 319.3), radius 6.8y (BMR + planmap.lgb EventRange 4981650).
        private static readonly Vector2[] CentralPillarHole =
        [
            new(-304.70f, 319.30f), new(-305.03f, 321.40f), new(-306.00f, 323.30f), new(-307.50f, 324.80f),
            new(-309.40f, 325.77f), new(-311.50f, 326.10f), new(-313.60f, 325.77f), new(-315.50f, 324.80f),
            new(-317.00f, 323.30f), new(-317.97f, 321.40f), new(-318.30f, 319.30f), new(-317.97f, 317.20f),
            new(-317.00f, 315.30f), new(-315.50f, 313.80f), new(-313.60f, 312.83f), new(-311.50f, 312.50f),
            new(-309.40f, 312.83f), new(-307.50f, 313.80f), new(-306.00f, 315.30f), new(-305.03f, 317.20f)
        ];

        public D273KrakenModule()
            : base(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([OuterVertices], [CentralPillarHole])))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // Source: RealmReborn/Dungeon/D27SastashaHard/D273Kraken.cs cross-checked with CN Lumina and planmap.lgb MR 5018528.
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidInkBlot, HazardShape.Circle, 5f, originSource: AoeOriginSource.CastLocation, defaultDurationSec: 2.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidInkJet, HazardShape.Cone, 34f, 1.047f, originSource: AoeOriginSource.SourceActor, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [OidTentacle, OidKrakensArm], priority: 10));
            ActivatePersistentComponent(new CleaveComponent(this, AidWallop, HazardShape.Rect, 27.2f, 4f, activeOnlyDuringCast: false, enemyOids: [OidKrakensArm], originAtTarget: false));
        }
    }
}
