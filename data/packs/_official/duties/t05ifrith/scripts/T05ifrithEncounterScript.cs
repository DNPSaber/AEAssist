using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T05ifrith;

/// <summary>
/// Encounter script for The Bowl of Embers (Hard) (Ifrit Hard), duty 't05ifrith' (Territory 292, CFC 59).
/// Replaces legacy Unbounded() with Circle(0, 0, 19.5) matching shared w1fa flow geometry (t_w1fa_1045)
/// and T292 bg.lgb envlocation center (0, 0).
/// Verified against CN Lumina Excel (1353-1359) and BMR CFC 59.
/// Strictly excludes 4p MSQ Ifrit (t_w1fa_1045: 0xCF/0xD0, 453-458, 733-734) and EX4-only IDs (0xD3, 1528-1536, 1677).
/// Note: 1359 (Radiant Plume) is an SE-shared ActionId used by both Ifrit Hard and Ifrit Extreme.
/// </summary>
public sealed class T05ifrithEncounterScript : EcsEncounterModule
{
    public const string Key = "t05ifrith";
    public const uint MapTerritoryId = 292u;

    private const uint OidIfritHard = 0xD1u;

    private const uint AidIncinerate = 1353u;
    private const uint AidVulcanBurst = 1354u;
    private const uint AidEruptionShell = 1355u;
    private const uint AidRadiantPlumeShell = 1356u;
    private const uint AidHellfire = 1357u;
    private const uint AidEruption = 1358u;
    private const uint AidRadiantPlume = 1359u;

    // Shared bgPath ffxiv/wil_w1/fld/w1fa/level/w1fa with t_w1fa_1045/flow.json (Circle(0,0,19.5)) and envlocation (0,0).
    private static readonly ArenaBoundsSpec IfritArena =
        ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 19.5f);

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T05ifrithEncounterScript()
        : base(IfritArena)
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(IfritArena);
        b.Oid(OidIfritHard, 10, isBoss: true);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // Incinerate: ct=3, ER=10 (+5y hitbox = 15f), castSec=0, omen=0 (instant frontal cleave).
        ActivatePersistentComponent(new CleaveComponent(
            this,
            AidIncinerate,
            HazardShape.Cone,
            15f,
            1.047f,
            activeOnlyDuringCast: false,
            enemyOids: [OidIfritHard],
            originAtTarget: false));

        // Eruption: ct=2, ER=8, targetArea=true, castSec=3.0, omen=6.
        ActivatePersistentComponent(new SimpleAoeComponent(
            this,
            AidEruption,
            HazardShape.Circle,
            8f,
            originSource: AoeOriginSource.CastLocation,
            defaultDurationSec: 3.0f));

        // Radiant Plume: ct=2, ER=8, targetArea=true, castSec=3.0, omen=7 (SE-shared with EX4).
        ActivatePersistentComponent(new SimpleAoeComponent(
            this,
            AidRadiantPlume,
            HazardShape.Circle,
            8f,
            originSource: AoeOriginSource.CastLocation,
            defaultDurationSec: 3.0f));

        // Hellfire: ct=5, ER=30, castSec=2.0, omen=0 (phase transition raidwide).
        ActivatePersistentComponent(new CombatHintsComponent(
            this,
            [
                new CombatHintRule
                {
                    Kind = CombatHintKind.Raidwide,
                    ActionId = AidHellfire,
                    Severity = 4,
                    HintCode = "hellfire"
                }
            ]));

        ActivatePersistentComponent(new IfritHOwnershipComponent(this));
    }

    private sealed class IfritHOwnershipComponent : EncounterComponent
    {
        public IfritHOwnershipComponent(EncounterModule module)
            : base(module)
        {
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            // Verified instant knockback / cast-bar shell actions in the 1353-1359 block.
            sink.RegisterOwnedActionId(AidVulcanBurst);
            sink.RegisterOwnedActionId(AidEruptionShell);
            sink.RegisterOwnedActionId(AidRadiantPlumeShell);
        }
    }
}
