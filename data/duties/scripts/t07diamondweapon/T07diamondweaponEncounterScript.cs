using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T07diamondweapon;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 781 for duty 't07diamondweapon' (Territory 950).
/// </summary>
public sealed class T07diamondweaponEncounterScript : EcsEncounterModule
{
    public const string Key = "t07diamondweapon";
    public const uint MapTerritoryId = 950u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    private static readonly ArenaBoundsSpec LeftShip = ArenaBoundsSpec.Rect(new Vector2(80f, 100f), 11f, 21f);
    private static readonly ArenaBoundsSpec RightShip = ArenaBoundsSpec.Rect(new Vector2(120f, 100f), 11f, 21f);
    private static readonly ArenaBoundsSpec BothShips = ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create(
    [
        [new Vector2(69f, 79f), new Vector2(91f, 79f), new Vector2(91f, 121f), new Vector2(69f, 121f)],
        [new Vector2(109f, 79f), new Vector2(131f, 79f), new Vector2(131f, 121f), new Vector2(109f, 121f)]
    ]));

    public T07diamondweaponEncounterScript()
        : base(BothShips)
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Shadowbringers/Trial/T07DiamondWeapon/T07DiamondWeapon.cs
        // 2-deck arena (BothShips): LeftShip (80,100) 11x21, RightShip (120,100) 11x21
        b.BaseArena(BothShips);
        b.Oid(0x32DCu, 10, isBoss: true);
        b.SimpleAoe(24914u, HazardShape.Circle, 16f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(24552u, HazardShape.Rect, 42f, 11f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(24550u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(24551u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(24533u, HazardShape.Rect, 40f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 24535u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 24487u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new ArenaChangesComponent(this));
        ActivatePersistentComponent(new KnockbackComponent(this, 24549u, 15f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new LineStackComponent(this, 0u, 24532u, lengthYalms: 40f, halfWidthYalms: 3f, durationSec: 8.4f, castActionId: 22393u));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 24539u, 5f));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 15f, 0f, actionId: 24544u, iconId: 0u, tetherId: 0u, isTankBuster: true));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 5f, 0f, actionId: 24536u, iconId: 0u, tetherId: 0u, isTankBuster: true));
    }

    private sealed class ArenaChangesComponent : EncounterComponent
    {
        private const ushort ModIdShip = 10;
        private const short ModPrioShip = 20;
        private const uint AidAirshipsBane = 24552u;
        private const uint AidRestoringArmor = 24494u;
        private bool _leftRemains;
        private bool _leftWalkable = true;
        private bool _rightWalkable = true;

        public ArenaChangesComponent(EncounterModule module) : base(module) { }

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
        }
    }
}
