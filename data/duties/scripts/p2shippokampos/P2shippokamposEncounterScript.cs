using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.P2shippokampos;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 811 for duty 'p2shippokampos' (Territory 1005).
/// </summary>
public sealed class P2shippokamposEncounterScript : EcsEncounterModule
{
    public const string Key = "p2shippokampos";
    public const uint MapTerritoryId = 1005u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public P2shippokamposEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 17.5f, 22.5f, 0f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Savage/P2SHippokampos/P2S.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 17.5f, 22.5f, 0f));
        b.Oid(0x359Bu, 10, isBoss: true);
        b.SimpleAoe(26673u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);

        // Winged Cataract center rect (50 forward, 50 back, halfWidth 7.5)
        b.SimpleAoe(26648u, HazardShape.Rect, 50f, 7.5f, 50f, AoeOriginSource.SourceActor, defaultDurationSec: 5f);
        // Kampeos Harma boss charge cue
        b.CombatHint(CombatHintKind.Raidwide, actionId: 26660u, severity: 3, hintCode: "kampeos_harma_charge");
        // Dissociation half-arena rect from head (range 50 halfWidth 10)
        b.SimpleAoe(26670u, HazardShape.Rect, 50f, 10f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 4f);
        // Status debuffs: Stun, Predatory Avarice marks, Channeling Flow directional marks
        b.Status(2656u, 1656); // Stun
        b.Status(2768u, 1768); // MarkOfTides (spread 10y)
        b.Status(2769u, 1769); // MarkOfDepths (stack 6y)
        b.Status(2770u, 1770); // MarkFlowN
        b.Status(2771u, 1771); // MarkFlowS
        b.Status(2772u, 1772); // MarkFlowW
        b.Status(2773u, 1773); // MarkFlowE
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new SharedTankbusterComponent(this, 6f, actionId: 26674u, iconId: 0u));
        ActivatePersistentComponent(new LineStackComponent(this, 0u, 26652u, lengthYalms: 50f, halfWidthYalms: 3f, castActionId: 26652u));
        ActivatePersistentComponent(new StackWithCastComponent(this, 26667u, 6f));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 26680u, 6f));
        ActivatePersistentComponent(new TetherComponent(this, 84u, TetherMechanicKind.InterceptTether, distanceYalms: 10f));
    }
}
