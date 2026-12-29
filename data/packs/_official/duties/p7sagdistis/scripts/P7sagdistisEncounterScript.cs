using System.Collections.Generic;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.P7sagdistis;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 877 for duty 'p7sagdistis' (Territory 1086).
/// </summary>
public sealed class P7sagdistisEncounterScript : EcsEncounterModule
{
    public const string Key = "p7sagdistis";
    public const uint MapTerritoryId = 1086u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public P7sagdistisEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Savage/P7SAgdistis/P7S.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f));
        b.Oid(0x3A2Du, 10, isBoss: true);
        b.SimpleAoe(30754u, HazardShape.Circle, 19f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(30757u, HazardShape.Rect, 50f, 12.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(30759u, HazardShape.Circle, 25f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(30752u, HazardShape.Donut, 30f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(30751u, HazardShape.Circle, 25f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);

        // Dispersed/Condensed Aero tankbusters
        b.CombatHint(CombatHintKind.TankBuster, actionId: 30774u, severity: 5, hintCode: "condensed_aero");
        b.CombatHint(CombatHintKind.TankBuster, actionId: 30775u, severity: 5, hintCode: "dispersed_aero_aoe");
        // Inviolate Bonds and Purgation status debuffs
        b.Status(3308u, 1308); // InviolateWinds1
        b.Status(3309u, 1309); // HolyBonds1
        b.Status(3310u, 1310); // PurgatoryWinds1
        b.Status(3311u, 1311); // HolyPurgation1
        b.Status(3391u, 1391); // PurgatoryWinds2
        b.Status(3392u, 1392); // PurgatoryWinds3
        b.Status(3393u, 1393); // PurgatoryWinds4
        b.Status(3394u, 1394); // HolyPurgation2
        b.Status(3395u, 1395); // HolyPurgation3
        b.Status(3396u, 1396); // HolyPurgation4
        b.Status(3397u, 1397); // InviolateWinds2
        b.Status(3398u, 1398); // HolyBonds2
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new BorderComponent(this));
        ActivatePersistentComponent(new StackWithCastComponent(this, 30779u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        ActivatePersistentComponent(new KnockbackComponent(this, 30772u, 16f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 30770u, 6f));
        ActivatePersistentComponent(new KnockbackComponent(this, 31243u, 16f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new StackWithCastComponent(this, 30748u, 6f));
        ActivatePersistentComponent(new ExaflareComponent(this, 30767u, 30768u, radiusYalms: 7f, stepDistanceYalms: 7f, intervalSec: 2f, totalExplosions: 5));
        ActivatePersistentComponent(new SharedTankbusterComponent(this, 6f, actionId: 30776u, iconId: 0u));
    }

    private sealed class BorderComponent : EncounterComponent
    {
        private const ushort ModIdBorder = 10;
        private const short ModPrioBorder = 20;
        private static readonly Vector2 CenterNW = new(85.71058f, 91.75f);
        private static readonly Vector2 CenterS = new(100f, 116.5f);
        private static readonly Vector2 CenterNE = new(114.28942f, 91.75f);
        private static readonly Vector2 ArenaCenter = new(100f, 100f);

        private static readonly ArenaBoundsSpec IslandNW = ArenaBoundsSpec.Circle(CenterNW, 10f);
        private static readonly ArenaBoundsSpec IslandS = ArenaBoundsSpec.Circle(CenterS, 10f);
        private static readonly ArenaBoundsSpec IslandNE = ArenaBoundsSpec.Circle(CenterNE, 10f);

        private static readonly Vector2[] PolyNW = MakeCircle(CenterNW, 10f, 32);
        private static readonly Vector2[] PolyS = MakeCircle(CenterS, 10f, 32);
        private static readonly Vector2[] PolyNE = MakeCircle(CenterNE, 10f, 32);
        private static readonly Vector2[] BridgeN = MakeBridge(CenterNW, CenterNE, 4f);
        private static readonly Vector2[] BridgeW = MakeBridge(CenterNW, CenterS, 4f);
        private static readonly Vector2[] BridgeE = MakeBridge(CenterNE, CenterS, 4f);
        private static readonly Vector2[] BridgeCNW = MakeBridge(ArenaCenter, CenterNW, 4f);
        private static readonly Vector2[] BridgeCS = MakeBridge(ArenaCenter, CenterS, 4f);
        private static readonly Vector2[] BridgeCNE = MakeBridge(ArenaCenter, CenterNE, 4f);

        private bool _splitActive;
        private bool _bridgeN;
        private bool _bridgeEW;
        private bool _bridgeCenter;

        public BorderComponent(EncounterModule module) : base(module) { }

        private static Vector2[] MakeCircle(Vector2 center, float radius, int sides)
        {
            var pts = new Vector2[sides];
            var step = (MathF.PI * 2f) / sides;
            for (var i = 0; i < sides; i++)
            {
                var (sin, cos) = MathF.SinCos(i * step);
                pts[i] = new Vector2(center.X + (radius * sin), center.Y + (radius * cos));
            }
            return pts;
        }

        private static Vector2[] MakeBridge(Vector2 a, Vector2 b, float halfWidth)
        {
            var dir = b - a;
            var len = dir.Length();
            if (len < 1e-4f)
                return [a, a, a];
            var n = new Vector2(-dir.Y / len, dir.X / len) * halfWidth;
            return [a - n, b - n, b + n, a + n];
        }

        public override void Reset()
        {
            _splitActive = false;
            _bridgeN = false;
            _bridgeEW = false;
            _bridgeCenter = false;
            Module.ClearArenaModifier(ModIdBorder);
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            switch (mapEffect.Index)
            {
                case 0:
                    if (mapEffect.State == 0x00800040u)
                    {
                        _splitActive = true;
                        ApplyBounds();
                    }
                    else if (mapEffect.State == 0x08000004u)
                    {
                        _splitActive = false;
                        _bridgeN = false;
                        _bridgeEW = false;
                        _bridgeCenter = false;
                        Module.ClearArenaModifier(ModIdBorder);
                    }
                    break;
                case 1:
                    if (mapEffect.State == 0x00020001u) { _bridgeN = true; ApplyBounds(); }
                    else if (mapEffect.State == 0x00800004u) { _bridgeN = false; ApplyBounds(); }
                    break;
                case 2:
                    if (mapEffect.State == 0x00020001u) { _bridgeEW = true; ApplyBounds(); }
                    else if (mapEffect.State == 0x00800004u) { _bridgeEW = false; ApplyBounds(); }
                    break;
                case 6:
                    if (mapEffect.State == 0x00020001u) { _bridgeCenter = true; ApplyBounds(); }
                    else if (mapEffect.State == 0x00800004u) { _bridgeCenter = false; ApplyBounds(); }
                    break;
            }
        }

        private void ApplyBounds()
        {
            if (!_splitActive)
                return;
            var parts = new List<Vector2[]>(9) { PolyNW, PolyS, PolyNE };
            if (_bridgeN) parts.Add(BridgeN);
            if (_bridgeEW) { parts.Add(BridgeW); parts.Add(BridgeE); }
            if (_bridgeCenter) { parts.Add(BridgeCNW); parts.Add(BridgeCS); parts.Add(BridgeCNE); }
            var bounds = ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create(parts));
            Module.SetArenaModifier(ModIdBorder, ModPrioBorder, ArenaModifierOp.ReplaceOuter, in bounds);
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_splitActive)
                return;
            var elevY = world.Player.PositionYalms.Y;
            sink.SubmitPlatformIsland(new PlatformIslandSpec { IslandId = 0, Bounds = IslandNW, ElevationY = elevY, IsWalkableNow = true });
            sink.SubmitPlatformIsland(new PlatformIslandSpec { IslandId = 1, Bounds = IslandS, ElevationY = elevY, IsWalkableNow = true });
            sink.SubmitPlatformIsland(new PlatformIslandSpec { IslandId = 2, Bounds = IslandNE, ElevationY = elevY, IsWalkableNow = true });

            if (_bridgeN)
            {
                sink.SubmitAffordance(new AffordanceSpec { Id = 7001u, TriggerKind = AffordanceTriggerKind.WalkInZone, LaunchMode = AffordanceLaunchMode.FixedLanding, FromIslandId = 0, ToIslandId = 2, TriggerXZ = new Vector2(95.7f, 91.75f), TriggerRadiusYalms = 2f, LandingXZ = new Vector2(104.3f, 91.75f) });
                sink.SubmitAffordance(new AffordanceSpec { Id = 7002u, TriggerKind = AffordanceTriggerKind.WalkInZone, LaunchMode = AffordanceLaunchMode.FixedLanding, FromIslandId = 2, ToIslandId = 0, TriggerXZ = new Vector2(104.3f, 91.75f), TriggerRadiusYalms = 2f, LandingXZ = new Vector2(95.7f, 91.75f) });
            }
            if (_bridgeEW)
            {
                sink.SubmitAffordance(new AffordanceSpec { Id = 7003u, TriggerKind = AffordanceTriggerKind.WalkInZone, LaunchMode = AffordanceLaunchMode.FixedLanding, FromIslandId = 0, ToIslandId = 1, TriggerXZ = new Vector2(90.7f, 100.4f), TriggerRadiusYalms = 2f, LandingXZ = new Vector2(95f, 107.8f) });
                sink.SubmitAffordance(new AffordanceSpec { Id = 7004u, TriggerKind = AffordanceTriggerKind.WalkInZone, LaunchMode = AffordanceLaunchMode.FixedLanding, FromIslandId = 1, ToIslandId = 0, TriggerXZ = new Vector2(95f, 107.8f), TriggerRadiusYalms = 2f, LandingXZ = new Vector2(90.7f, 100.4f) });
                sink.SubmitAffordance(new AffordanceSpec { Id = 7005u, TriggerKind = AffordanceTriggerKind.WalkInZone, LaunchMode = AffordanceLaunchMode.FixedLanding, FromIslandId = 2, ToIslandId = 1, TriggerXZ = new Vector2(109.3f, 100.4f), TriggerRadiusYalms = 2f, LandingXZ = new Vector2(105f, 107.8f) });
                sink.SubmitAffordance(new AffordanceSpec { Id = 7006u, TriggerKind = AffordanceTriggerKind.WalkInZone, LaunchMode = AffordanceLaunchMode.FixedLanding, FromIslandId = 1, ToIslandId = 2, TriggerXZ = new Vector2(105f, 107.8f), TriggerRadiusYalms = 2f, LandingXZ = new Vector2(109.3f, 100.4f) });
            }
        }
    }
}
