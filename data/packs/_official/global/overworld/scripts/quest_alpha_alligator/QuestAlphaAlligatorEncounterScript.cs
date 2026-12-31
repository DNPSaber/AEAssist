using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestAlphaAlligator;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 70785 for duty 'quest_alpha_alligator' (Territory 0).
/// </summary>
public sealed class QuestAlphaAlligatorEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_alpha_alligator";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestAlphaAlligatorEncounterScript()
        : base(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(423.82f, -140.6f), new Vector2(424.36f, -140.47f), new Vector2(424.85f, -140.23f), new Vector2(425.3f, -139.93f), new Vector2(425.72f, -139.59f), new Vector2(426.11f, -139.22f), new Vector2(428.76f, -135.75f), new Vector2(431.02f, -134.76f), new Vector2(431.56f, -134.39f), new Vector2(432.07f, -134.19f), new Vector2(432.65f, -134.45f), new Vector2(433.39f, -134.54f), new Vector2(433.85f, -134.25f), new Vector2(434.04f, -133.76f), new Vector2(433.22f, -132.93f), new Vector2(433.21f, -132.34f), new Vector2(434.86f, -128.51f), new Vector2(436.71f, -120.31f), new Vector2(436.79f, -119.61f), new Vector2(436.78f, -118.91f), new Vector2(433.47f, -109.77f), new Vector2(432.97f, -109.24f), new Vector2(427.74f, -105.89f), new Vector2(427.25f, -105.74f), new Vector2(421.41f, -104.22f), new Vector2(420.9f, -103.86f), new Vector2(420.39f, -102.69f), new Vector2(419.25f, -102.22f), new Vector2(418.97f, -101.65f), new Vector2(406.66f, -81.87f), new Vector2(401.18f, -81.39f), new Vector2(400.67f, -81.47f), new Vector2(400.29f, -81.88f), new Vector2(397.38f, -88.17f), new Vector2(395.23f, -98.38f), new Vector2(395.06f, -98.95f), new Vector2(389.16f, -103.32f), new Vector2(389.03f, -103.81f), new Vector2(388.7f, -106.85f), new Vector2(388.77f, -107.49f), new Vector2(388.92f, -108.11f), new Vector2(389.11f, -108.73f), new Vector2(389.38f, -109.32f), new Vector2(390.8f, -111.52f), new Vector2(404.33f, -119.98f), new Vector2(405.71f, -121.94f), new Vector2(405.65f, -122.46f), new Vector2(405.73f, -123.2f), new Vector2(406.51f, -124.25f), new Vector2(406.71f, -124.75f), new Vector2(406.61f, -125.4f), new Vector2(407.32f, -126.66f), new Vector2(407.47f, -127.25f), new Vector2(407.42f, -127.82f), new Vector2(406.67f, -128.79f), new Vector2(406.44f, -129.39f), new Vector2(407.78f, -134.79f), new Vector2(408.15f, -135.35f), new Vector2(420.82f, -140.11f), new Vector2(423.33f, -140.59f) }])))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Dawntrail/Quest/MSQ/TheWarmthOfTheFamily/AlphaAlligator.cs
        b.BaseArena(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(423.82f, -140.6f), new Vector2(424.36f, -140.47f), new Vector2(424.85f, -140.23f), new Vector2(425.3f, -139.93f), new Vector2(425.72f, -139.59f), new Vector2(426.11f, -139.22f), new Vector2(428.76f, -135.75f), new Vector2(431.02f, -134.76f), new Vector2(431.56f, -134.39f), new Vector2(432.07f, -134.19f), new Vector2(432.65f, -134.45f), new Vector2(433.39f, -134.54f), new Vector2(433.85f, -134.25f), new Vector2(434.04f, -133.76f), new Vector2(433.22f, -132.93f), new Vector2(433.21f, -132.34f), new Vector2(434.86f, -128.51f), new Vector2(436.71f, -120.31f), new Vector2(436.79f, -119.61f), new Vector2(436.78f, -118.91f), new Vector2(433.47f, -109.77f), new Vector2(432.97f, -109.24f), new Vector2(427.74f, -105.89f), new Vector2(427.25f, -105.74f), new Vector2(421.41f, -104.22f), new Vector2(420.9f, -103.86f), new Vector2(420.39f, -102.69f), new Vector2(419.25f, -102.22f), new Vector2(418.97f, -101.65f), new Vector2(406.66f, -81.87f), new Vector2(401.18f, -81.39f), new Vector2(400.67f, -81.47f), new Vector2(400.29f, -81.88f), new Vector2(397.38f, -88.17f), new Vector2(395.23f, -98.38f), new Vector2(395.06f, -98.95f), new Vector2(389.16f, -103.32f), new Vector2(389.03f, -103.81f), new Vector2(388.7f, -106.85f), new Vector2(388.77f, -107.49f), new Vector2(388.92f, -108.11f), new Vector2(389.11f, -108.73f), new Vector2(389.38f, -109.32f), new Vector2(390.8f, -111.52f), new Vector2(404.33f, -119.98f), new Vector2(405.71f, -121.94f), new Vector2(405.65f, -122.46f), new Vector2(405.73f, -123.2f), new Vector2(406.51f, -124.25f), new Vector2(406.71f, -124.75f), new Vector2(406.61f, -125.4f), new Vector2(407.32f, -126.66f), new Vector2(407.47f, -127.25f), new Vector2(407.42f, -127.82f), new Vector2(406.67f, -128.79f), new Vector2(406.44f, -129.39f), new Vector2(407.78f, -134.79f), new Vector2(408.15f, -135.35f), new Vector2(420.82f, -140.11f), new Vector2(423.33f, -140.59f) }])));
        b.Oid(0x4632u, 10, isBoss: true);
        b.SimpleAoe(40563u, HazardShape.Cone, 10f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new TetherComponent(this, 84u, TetherMechanicKind.InterceptTether,
            actionId: 40562u, tanksOnlyIntercept: false, durationSec: 8f)
        { ProtectedTargetDataId = 0x4632u });
    }
}
