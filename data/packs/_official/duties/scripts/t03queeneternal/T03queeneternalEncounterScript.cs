using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T03queeneternal;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 984 for duty 't03queeneternal' (Territory 1202).
/// </summary>
public sealed class T03queeneternalEncounterScript : EcsEncounterModule
{
    public const string Key = "t03queeneternal";
    public const uint MapTerritoryId = 1202u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T03queeneternalEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Dawntrail/Trial/T03QueenEternal/T03QueenEternal.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f));
        b.Oid(0x41C0u, 10, isBoss: true);
        b.SimpleAoe(36647u, HazardShape.Cone, 100f, 0.262f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(40059u, HazardShape.Donut, 70f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.StayMoveStatus(4130u, StatusFactPolarity.Pyretic);
        b.SimpleAoe(36622u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(36633u, HazardShape.Donut, 60f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(36632u, HazardShape.Rect, 14f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 36612u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 36610u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 36606u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 36607u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 36608u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 36603u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.TankBuster, actionId: 36602u, statusId: 0u, severity: 4, hintCode: "tankbuster");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new ArenaChangesComponent(this));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 12f, 0f, actionId: 39518u, iconId: 327u, tetherId: 0u, isTankBuster: false));
        ActivatePersistentComponent(new KnockbackComponent(this, 36612u, 20f, isRadial: false, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new KnockbackComponent(this, 36610u, 10f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
    }

    private sealed class ArenaChangesComponent : EncounterComponent
    {
        private const ushort ModIdArena = 10;
        private const short ModPrioArena = 20;
        private static readonly ArenaBoundsSpec DefaultSquare = ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f);
        private static readonly ArenaBoundsSpec LeftSplit = ArenaBoundsSpec.Rect(new Vector2(92f, 94f), 4f, 8f);
        private static readonly ArenaBoundsSpec RightSplit = ArenaBoundsSpec.Rect(new Vector2(108f, 94f), 4f, 8f);
        private static readonly ArenaBoundsSpec SplitArena = ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create(
        [
            [new Vector2(88f, 86f), new Vector2(96f, 86f), new Vector2(96f, 102f), new Vector2(88f, 102f)],
            [new Vector2(104f, 86f), new Vector2(112f, 86f), new Vector2(112f, 102f), new Vector2(104f, 102f)]
        ]));
        private static readonly ArenaBoundsSpec XArena = ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create(
        [
            [new Vector2(87.5f, 80f), new Vector2(112.5f, 80f), new Vector2(112.5f, 85f), new Vector2(87.5f, 85f)],
            [new Vector2(87.5f, 100f), new Vector2(112.5f, 100f), new Vector2(112.5f, 105f), new Vector2(87.5f, 105f)],
            MakeRotatedRect(new Vector2(100f, 92.5f), 15f, 2.5f, 45f * (MathF.PI / 180f)),
            MakeRotatedRect(new Vector2(100f, 92.5f), 2.5f, 15f, 45f * (MathF.PI / 180f))
        ]));

        private bool _splitActive;

        public ArenaChangesComponent(EncounterModule module) : base(module) { }

        private static Vector2[] MakeRotatedRect(Vector2 center, float halfW, float halfL, float rad)
        {
            var (sin, cos) = MathF.SinCos(rad);
            var rx = new Vector2(cos, -sin) * halfW;
            var rz = new Vector2(sin, cos) * halfL;
            return [center - rx - rz, center + rx - rz, center + rx + rz, center - rx + rz];
        }

        public override void Reset()
        {
            _splitActive = false;
            Module.ClearArenaModifier(ModIdArena);
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            if (mapEffect.Index == 0x01 && mapEffect.State == 0x00040004u)
            {
                _splitActive = false;
                Module.SetArenaModifier(ModIdArena, ModPrioArena, ArenaModifierOp.ReplaceOuter, in DefaultSquare);
            }
            else if (mapEffect.State == 0x00020001u)
            {
                if (mapEffect.Index == 0x00)
                {
                    _splitActive = false;
                    Module.SetArenaModifier(ModIdArena, ModPrioArena, ArenaModifierOp.ReplaceOuter, in XArena);
                }
                else if (mapEffect.Index == 0x02)
                {
                    _splitActive = true;
                    Module.SetArenaModifier(ModIdArena, ModPrioArena, ArenaModifierOp.ReplaceOuter, in SplitArena);
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_splitActive)
                return;
            var elevY = world.Player.PositionYalms.Y;
            sink.SubmitPlatformIsland(new PlatformIslandSpec { IslandId = 0, Bounds = LeftSplit, ElevationY = elevY, IsWalkableNow = true });
            sink.SubmitPlatformIsland(new PlatformIslandSpec { IslandId = 1, Bounds = RightSplit, ElevationY = elevY, IsWalkableNow = true });
        }
    }
}
