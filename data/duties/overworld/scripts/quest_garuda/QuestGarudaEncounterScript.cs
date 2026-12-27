using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestGaruda;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 68696 for duty 'quest_garuda' (Territory 0).
/// </summary>
public sealed class QuestGarudaEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_garuda";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestGarudaEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 22f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Global/Quest/FF15Collab/Garuda.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 22f));
        b.Oid(0x257Au, 10, isBoss: true);
        b.SimpleAoe(14613u, HazardShape.Donut, 20f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(14619u, HazardShape.Circle, 18f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(14616u, HazardShape.Cone, 20f, 1.309f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(14611u, HazardShape.Circle, 30f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Mitigation, actionId: 14621u, statusId: 0u, severity: 3, hintCode: "mitigation");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new KnockbackComponent(this, 14612u, 50f, isRadial: true, ignoreImmunity: false, isDrawIn: false, stopAtWall: true));
        ActivatePersistentComponent(new LineStackComponent(this, 0u, 14612u, lengthYalms: 45f, halfWidthYalms: 3f, durationSec: 5f, castActionId: 14588u));
        ActivatePersistentComponent(new VoidzoneComponent(this, 5f, entityDataId: 2003393u, dropActionId: 14615u));
    }
}
