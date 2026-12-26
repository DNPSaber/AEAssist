using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.P6shegemone;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 881 for duty 'p6shegemone' (Territory 1084).
/// </summary>
public sealed class P6shegemoneEncounterScript : EcsEncounterModule
{
    public const string Key = "p6shegemone";
    public const uint MapTerritoryId = 1084u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public P6shegemoneEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Savage/P6SHegemone/P6S.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f));
        b.Oid(0x3A37u, 10, isBoss: true);
        b.SimpleAoe(30860u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);

        // Synergy tankbusters and Chelic Synergy cone tankbuster (range 60 60-deg cone -> halfAngle 0.524 rad)
        b.CombatHint(CombatHintKind.TankBuster, actionId: 30856u, severity: 5, hintCode: "synergy_mt");
        b.CombatHint(CombatHintKind.TankBuster, actionId: 30857u, severity: 5, hintCode: "synergy_ot");
        b.SimpleAoe(30858u, HazardShape.Cone, 60f, 0.524f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 7f);
        // Polyominous Dark squares (centered rect: 5 forward, 5 back, halfWidth 5)
        b.SimpleAoe(30823u, HazardShape.Rect, 5f, 5f, 5f, AoeOriginSource.CastLocation, defaultDurationSec: 1f);
        // Exocleaver rotating cones (range 30 30-deg cone -> halfAngle 0.262 rad)
        b.SimpleAoe(30826u, HazardShape.Cone, 30f, 0.262f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 4f);
        b.SimpleAoe(30827u, HazardShape.Cone, 30f, 0.262f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 2f);
        // Pathogenic Cells baited 90-deg cones (range 40 -> halfAngle 0.785 rad)
        b.SimpleAoe(30821u, HazardShape.Cone, 40f, 0.785f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 2f);
        // Choros Ixou front/sides 90-deg cones (range 40 -> halfAngle 0.785 rad)
        b.SimpleAoe(30853u, HazardShape.Cone, 40f, 0.785f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 5f);
        b.SimpleAoe(30854u, HazardShape.Cone, 40f, 0.785f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 5f);
        b.SimpleAoe(31211u, HazardShape.Cone, 40f, 0.785f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 0.5f);
        b.SimpleAoe(31212u, HazardShape.Cone, 40f, 0.785f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 0.5f);
        // Transmission snake cone (ReekHavoc: range 60 30-deg cone)
        b.SimpleAoe(31214u, HazardShape.Cone, 60f, 0.262f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 0.5f);
        // Cachexia: Glossal Predation (5y), Ptera Ixou snake half-arena (range 30 180-deg cone)
        b.SimpleAoe(30842u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.TargetActor, defaultDurationSec: 2f);
        b.SimpleAoe(30845u, HazardShape.Cone, 30f, 1.571f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 2f);
        // Agonies donuts (6-15)
        b.SimpleAoe(30835u, HazardShape.Donut, 15f, 6f, 0f, AoeOriginSource.TargetActor, defaultDurationSec: 7f);
        b.SimpleAoe(30837u, HazardShape.Donut, 15f, 6f, 0f, AoeOriginSource.TargetActor, defaultDurationSec: 7f);
        // Pathogenic Cells order icons (1 and 8)
        b.Icon(79u, 1079, 40f, 8f);
        b.Icon(86u, 1086, 40f, 8f);
        // Cachexia and Transmission status debuffs
        b.Status(3315u, 1315); // Chelomorph
        b.Status(3316u, 1316); // OutOfControlSnake
        b.Status(3319u, 1319); // GlossalResistanceDown
        b.Status(3320u, 1320); // ChelicResistanceDown
        b.Status(3321u, 1321); // Aetheronecrosis
        b.Status(3362u, 1362); // OutOfControlWing
        b.Status(3400u, 1400); // Glossomorph
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 30862u, 6f));
        ActivatePersistentComponent(new StackWithCastComponent(this, 30866u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 30864u, 10f));
        ActivatePersistentComponent(new StackWithCastComponent(this, 30829u, 6f, defaultDurationSec: 7f));
        ActivatePersistentComponent(new StackWithCastComponent(this, 30830u, 6f, defaultDurationSec: 7f));
        ActivatePersistentComponent(new StackWithCastComponent(this, 31247u, 6f, defaultDurationSec: 7f));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 30832u, 15f, defaultDurationSec: 7f));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 30833u, 15f, defaultDurationSec: 7f));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 30834u, 15f, defaultDurationSec: 7f));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 30839u, 8f));
        ActivatePersistentComponent(new StackWithCastComponent(this, 30847u, 6f, defaultDurationSec: 6f));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 30848u, 10f, defaultDurationSec: 6f));
        ActivatePersistentComponent(new TetherComponent(this, 207u, TetherMechanicKind.StretchTether, distanceYalms: 15f));
        ActivatePersistentComponent(new TetherComponent(this, 208u, TetherMechanicKind.InterceptTether, distanceYalms: 15f));
        ActivatePersistentComponent(new TetherComponent(this, 209u, TetherMechanicKind.InterceptTether, distanceYalms: 15f));
    }
}
