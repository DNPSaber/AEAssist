using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.M12nlindwurm;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 1074 for duty 'm12nlindwurm' (Territory 1326).
/// </summary>
public sealed class M12nlindwurmEncounterScript : EcsEncounterModule
{
    public const string Key = "m12nlindwurm";
    public const uint MapTerritoryId = 1326u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public M12nlindwurmEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 15f, 0f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Dawntrail/Raid/M12NLindwurm/M12NLindwurm.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 15f, 0f));
        b.Oid(0x4AF7u, 10, isBoss: true);
        b.Status(2056u, 200);
        b.Status(2518u, 201);
        b.Status(4751u, 202);
        // BloodshedLeft/Right telegraphs and SerpentineScourge resolve (30x20 rect)
        b.Action(46181u, 100, HazardShape.Rect, 30f, 10f, 0f, AoeOriginSource.CastLocation);
        b.Action(46182u, 101, HazardShape.Rect, 30f, 10f, 0f, AoeOriginSource.CastLocation);
        b.SimpleAoe(47547u, HazardShape.Rect, 30f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        // Burst blob explosions (radius 12), Skinsplitter prep, Constrictor/CruelCoil (radius 13)
        b.SimpleAoe(46191u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.Action(46195u, 102, HazardShape.Donut, 13f, 0f, 0f, AoeOriginSource.SourceActor);
        b.SimpleAoe(46198u, HazardShape.Circle, 13f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(46199u, HazardShape.Circle, 13f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        // DirectedGrotesquerie HemorrhagicProjection cone (range 60, 30 deg)
        b.SimpleAoe(46213u, HazardShape.Cone, 60f, 0.262f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(48095u, HazardShape.Rect, 30f, 17.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(48090u, HazardShape.Rect, 30f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(48091u, HazardShape.Rect, 30f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(48092u, HazardShape.Rect, 30f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(48093u, HazardShape.Rect, 30f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(48094u, HazardShape.Rect, 30f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(46202u, HazardShape.Circle, 2f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(46203u, HazardShape.Circle, 2f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(46207u, HazardShape.Rect, 30f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(46205u, HazardShape.Rect, 15f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(46189u, HazardShape.Cone, 35f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 47552u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 48096u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 47549u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 47557u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 48097u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 46228u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new StackWithIconComponent(this, 93u, 46212u, 6f, durationSec: 5f));
        ActivatePersistentComponent(new SpreadFromIconComponent(this, 139u, 6f, durationSec: 5.1f, clearActionId: 46211u));
        ActivatePersistentComponent(new SpreadFromIconComponent(this, 139u, 6f, durationSec: 5.1f, clearActionId: 48371u));
        ActivatePersistentComponent(new SpreadFromIconComponent(this, 376u, 5f, durationSec: 5f, clearActionId: 46208u));
        ActivatePersistentComponent(new ForcedMarchComponent(this, 4747u, backwardStatusId: 4748u, leftStatusId: 0u, rightStatusId: 0u, marchDistanceYalms: 15f));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 6f, 0f, actionId: 46227u, iconId: 344u, tetherId: 0u, isTankBuster: false));
    }
}
