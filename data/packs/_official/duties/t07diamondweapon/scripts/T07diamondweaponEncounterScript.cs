using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T07diamondweapon;

/// <summary>
/// Encounter script for The Cloud Deck Normal ('t07diamondweapon', Territory 950, CFC 781).
/// Verified against Lumina sqpack, planmap.lgb (two disjoint decks: Left 80+/-10, Right 120+/-10, Z=100+/-20),
/// and cross-checked against ex8diamondweapon (zero Extreme-only IDs).
/// Clean Omen circle Diamond Shrapnel (24545, Omen 1) is intentionally left to AutoHazardSensor.
/// </summary>
public sealed class T07diamondweaponEncounterScript : EcsEncounterModule
{
    public const string Key = "t07diamondweapon";
    public const uint MapTerritoryId = 950u;

    private const uint OidDiamondWeapon = 0x32DCu;

    private const uint AidDiamondRainCast = 24487u;
    private const uint AidRestoringArmor = 24494u;
    private const uint AidDiamondFlashStack = 24532u;
    private const uint AidDiamondFlashAux = 22393u;
    private const uint AidAetherialBullet = 24533u;
    private const uint AidAdamantRaidwide = 24535u;
    private const uint AidAuriDoomTb = 24536u;
    private const uint AidClawSwipeA = 24537u;
    private const uint AidClawSwipeB = 24538u;
    private const uint AidHomingLaserSpread = 24539u;
    private const uint AidPhotonBurstTb = 24544u;
    private const uint AidVerticalCleaveKb = 24549u;
    private const uint AidAuriCycloneA = 24550u;
    private const uint AidAuriCycloneB = 24551u;
    private const uint AidAirshipsBane = 24552u;
    private const uint AidAuriArtsSlam = 24914u;

    // Shared Normal cast wrappers and instant/non-telegraphed resolves (zero Extreme-only IDs).
    private static readonly uint[] OwnedShellIds =
    [
        24474u, 24475u, 24476u, 24477u, 24482u, 24483u, 24484u, 24485u,
        24488u, 24489u, AidRestoringArmor, 24495u, 24498u, 24501u, 24505u, 24513u,
        24534u, 24540u, 24541u, 24542u, 24543u, 24547u, 24548u, 24900u
    ];

    // Two disjoint ship decks matching planmap.lgb LVD_maprange_01 (no bridge edges crossing island centers).
    private static readonly ArenaBoundsSpec LeftShip = ArenaBoundsSpec.Rect(new Vector2(80f, 100f), 10f, 20f);
    private static readonly ArenaBoundsSpec RightShip = ArenaBoundsSpec.Rect(new Vector2(120f, 100f), 10f, 20f);
    private static readonly ArenaBoundsSpec BothShips = ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create(
    [
        [new Vector2(70f, 80f), new Vector2(90f, 80f), new Vector2(90f, 120f), new Vector2(70f, 120f)],
        [new Vector2(110f, 80f), new Vector2(130f, 80f), new Vector2(130f, 120f), new Vector2(110f, 120f)]
    ]));

    public T07diamondweaponEncounterScript()
        : base(BothShips)
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(BothShips);
        b.Oid(OidDiamondWeapon, 10, isBoss: true);

        // Explicit Lumina cast durations (fixes 4.0s default truncation/inflation).
        b.SimpleAoe(AidAuriArtsSlam, HazardShape.Circle, 16f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 6.9f);
        b.SimpleAoe(AidAirshipsBane, HazardShape.Rect, 42f, 11f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 4.5f);
        b.SimpleAoe(AidAuriCycloneA, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5.9f);
        b.SimpleAoe(AidAuriCycloneB, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 7.4f);
        b.SimpleAoe(AidAetherialBullet, HazardShape.Rect, 40f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5f);

        // No-Omen Claw Swipe deck sweeps (Lumina CT=12, ER=22, XA=42 -> hw=21, cast=0.8s, omen=0).
        b.SimpleAoe(AidClawSwipeA, HazardShape.Rect, 22f, 21f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 0.8f);
        b.SimpleAoe(AidClawSwipeB, HazardShape.Rect, 22f, 21f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 0.8f);

        b.CombatHint(CombatHintKind.Raidwide, actionId: AidAdamantRaidwide, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidDiamondRainCast, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new DiamondWeaponOwnershipComponent(this, OwnedShellIds));
        ActivatePersistentComponent(new ArenaChangesComponent(this));
        ActivatePersistentComponent(new KnockbackComponent(this, AidVerticalCleaveKb, 15f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new LineStackComponent(
            this, 0u, AidDiamondFlashStack, lengthYalms: 40f, halfWidthYalms: 3f,
            durationSec: 8.4f, castActionId: AidDiamondFlashAux));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, AidHomingLaserSpread, 5f, defaultDurationSec: 5f));
        ActivatePersistentComponent(new BaitAwayComponent(
            this, HazardShape.Circle, 15f, 0f, actionId: AidPhotonBurstTb, iconId: 0u, tetherId: 0u,
            isTankBuster: true, defaultDurationSec: 6f));
        ActivatePersistentComponent(new BaitAwayComponent(
            this, HazardShape.Circle, 5f, 0f, actionId: AidAuriDoomTb, iconId: 0u, tetherId: 0u,
            isTankBuster: true, defaultDurationSec: 5f));
    }

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    private sealed class DiamondWeaponOwnershipComponent : EncounterComponent
    {
        private readonly uint[] _actionIds;

        public DiamondWeaponOwnershipComponent(EncounterModule module, uint[] actionIds)
            : base(module)
        {
            _actionIds = actionIds;
        }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            for (var i = 0; i < _actionIds.Length; i++)
                sink.RegisterOwnedActionId(_actionIds[i]);
        }
    }

    private sealed class ArenaChangesComponent : EncounterComponent
    {
        private const ushort ModIdShip = 10;
        private const short ModPrioShip = 20;

        // Shared map (TerritoryType 950/951 -> n4fh, Map 670): 4 deck teleporter pads.
        private static readonly Vector2[] PadPositions =
        [
            new Vector2(111.5f, 110f),
            new Vector2(111.5f, 90f),
            new Vector2(88.5f, 110f),
            new Vector2(88.5f, 90f)
        ];

        private static readonly Vector2[] PadLandings =
        [
            new Vector2(88.5f, 110f),
            new Vector2(88.5f, 90f),
            new Vector2(111.5f, 110f),
            new Vector2(111.5f, 90f)
        ];

        private bool _leftRemains;
        private bool _leftWalkable = true;
        private bool _rightWalkable = true;

        public ArenaChangesComponent(EncounterModule module) : base(module) { }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            _leftRemains = false;
            _leftWalkable = true;
            _rightWalkable = true;
            Module.ClearArenaModifier(ModIdShip);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidAirshipsBane && cast.HasLocation)
                _leftRemains = cast.LocationXZ.X > 100f;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidAirshipsBane)
            {
                _leftWalkable = _leftRemains;
                _rightWalkable = !_leftRemains;
                var ship = _leftRemains ? LeftShip : RightShip;
                Module.SetArenaModifier(ModIdShip, ModPrioShip, ArenaModifierOp.ReplaceOuter, in ship);
            }
            else if (cast.ActionId == AidRestoringArmor)
            {
                _leftWalkable = true;
                _rightWalkable = true;
                Module.ClearArenaModifier(ModIdShip);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var elevY = world.Player.PositionYalms.Y;
            sink.SubmitPlatformIsland(new PlatformIslandSpec { IslandId = 0, Bounds = LeftShip, ElevationY = elevY, IsWalkableNow = _leftWalkable });
            sink.SubmitPlatformIsland(new PlatformIslandSpec { IslandId = 1, Bounds = RightShip, ElevationY = elevY, IsWalkableNow = _rightWalkable });

            if (_leftWalkable && _rightWalkable)
            {
                for (var i = 0; i < 4; i++)
                {
                    var fromRight = i < 2;
                    sink.SubmitAffordance(new AffordanceSpec
                    {
                        Id = 2400u + (uint)i,
                        TriggerKind = AffordanceTriggerKind.WalkInZone,
                        LaunchMode = AffordanceLaunchMode.FixedLanding,
                        FromIslandId = (byte)(fromRight ? 1 : 0),
                        ToIslandId = (byte)(fromRight ? 0 : 1),
                        TriggerXZ = PadPositions[i],
                        TriggerRadiusYalms = 1f,
                        LandingXZ = PadLandings[i],
                        IsPortal = true
                    });
                }
            }
        }
    }
}
