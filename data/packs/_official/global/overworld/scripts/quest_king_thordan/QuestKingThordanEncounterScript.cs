using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestKingThordan;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 69311 for duty 'quest_king_thordan' (Territory 0).
/// </summary>
public sealed class QuestKingThordanEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_king_thordan";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestKingThordanEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(-247f, 321f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Shadowbringers/Quest/MSQ/FadedMemories/KingThordan.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-247f, 321f), 20f));
        b.Oid(0x2F1Du, 10, isBoss: true);
        b.SimpleAoe(21086u, HazardShape.Rect, 45f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new Gaze(this, 21090u, invertLookAt: false));
    }
}
